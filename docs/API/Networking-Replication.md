# Engine.Networking.Replication API

Документ описывает публичный API ECS-репликации из проекта `Engine.Networking.Replication`. Это отдельный слой поверх базовой сетевой подсистемы: он связывает локальные ECS-сущности с сетевыми идентификаторами, сериализует выбранные компоненты и применяет операции создания, обновления и удаления сущностей.

Проект напрямую зависит от:

- `Engine.ECS` — `World`, сущности и компоненты;
- `Engine.Networking` — sessions, connections, authority, typed messaging и packets;
- `Engine.Serialization` — бинарные serializers и `SerializationContext`.

Базовый `NetworkSession` не обнаруживает ECS-компоненты и не запускает репликацию автоматически. Для работы нужны явная регистрация реплицируемых типов, карта сущностей, сервисы состояния и `ReplicationChannel`.

## 1. Модель и границы ответственности

В подсистеме разделены несколько задач:

| Компонент | Ответственность |
|---|---|
| `NetworkIdentity` | Сетевой идентификатор, хранящийся в ECS-компоненте |
| `NetworkEntityMap` | Двунаправленное соответствие локальных `EntityId` и `NetworkEntityId` |
| `NetworkIdentityMapSynchronizer` | Согласование компонентов идентичности с картой |
| `ReplicatedComponentRegistry` | Список типов компонентов и их бинарных serializers |
| `ReplicationStateService` | Захват и применение полного набора реплицируемых компонентов сущности |
| `ReplicationEntityService` | Создание, обновление и удаление локальной сущности по сетевому состоянию |
| `ReplicationChannel` | Передача операций через `NetworkSession` и фильтрация источника сообщений |

Репликация не является ECS-системой и не добавляется в `World` автоматически. Приложение само задаёт момент вызова `Reconcile()`, захвата состояния и отправки обновлений.

## 2. Сетевые идентификаторы

### NetworkEntityId

`NetworkEntityId` — readonly record struct с полем `ulong Value`.

- Значение `0` зарезервировано как невалидное.
- `IsValid` проверяет ненулевое значение.
- `Invalid` возвращает значение по умолчанию.
- Конструктор record struct не запрещает нулевое значение, поэтому API, принимающие идентификатор, отдельно проверяют `IsValid`.

### NetworkIdentity

`NetworkIdentity` — ECS-компонент, связывающий сущность с `NetworkEntityId`.

- `new NetworkIdentity(id)` требует валидный ID.
- `NetworkIdentity.Pending` создаёт компонент без назначенного ID.
- `NetworkIdentity.Create()` генерирует ненулевой случайный `ulong` с помощью криптографического генератора.
- `HasAssignedId` показывает, назначен ли ID.

Обычный сценарий — добавить `NetworkIdentity.Pending` новой сущности на authority-узле, после чего вызвать `NetworkIdentityMapSynchronizer.Reconcile()`. Неавторитетный узел не назначает ID компонентам в состоянии Pending: он ожидает идентификатор от authority.

Случайная генерация не заменяет проверку уникальности. Synchronizer проверяет уже назначенные ID в текущем World и карту перед регистрацией нового идентификатора.

### NetworkEntityMap

Карта создаётся для конкретного `World`:

```csharp
var entityMap = new NetworkEntityMap(world);
```

Основные операции:

- `Register(entity, networkId)` — зарегистрировать пару. Локальная сущность должна существовать, ID должен быть валидным, а обе стороны пары — свободными. Повторная регистрация той же пары ничего не меняет.
- `Unregister(entity)` — удалить отображение по локальной сущности.
- `TryGetNetworkId(entity, out networkId)` — получить сетевой ID.
- `TryGetEntity(networkId, out entity)` — найти локальную сущность.
- `GetMappings()` — получить снимок отображений, отсортированный по числовому значению сетевого ID.
- `Count` — число отображений.

Карта не сканирует World самостоятельно и не следит за изменениями компонентов. Её согласование выполняет synchronizer либо код приложения.

## 3. Согласование идентичности

### NetworkIdentityMapSynchronizer

Конструктор принимает `World`, `NetworkEntityMap` и `INetworkAuthority`:

```csharp
using var identitySynchronizer =
    new NetworkIdentityMapSynchronizer(
        world,
        entityMap,
        authority);
```

`Reconcile()` следует вызывать из игрового update loop. Метод:

1. Удаляет отображения, если сущность уничтожена, компонент `NetworkIdentity` удалён или ID стал невалидным.
2. Проверяет, что один назначенный сетевой ID не используется несколькими сущностями.
3. Проверяет соответствие уже существующих записей карты и компонентов.
4. На authority назначает ID компонентам Pending.
5. Регистрирует сущности с назначенными ID в `NetworkEntityMap`.
6. Возвращает количество выполненных назначений, регистраций и удалений.

Несогласованное состояние не исправляется молча: например, если ID компонента отличается от ID в карте или один ID назначен двум сущностям, метод выбрасывает `InvalidOperationException`.

Synchronizer подписывается на `World.EntityDestroyed`, поэтому уничтожение сущности удаляет отображение немедленно. Удаление или замена `NetworkIdentity` обнаруживается при следующем `Reconcile()`. `Dispose()` снимает подписку на событие World.

Сам synchronizer не добавляет `NetworkIdentity` к новым сущностям: компонент Pending или компонент с назначенным ID должен добавить код игры.

### Сериализация NetworkIdentity

`NetworkIdentitySerializer` реализует `IBinarySerializer<NetworkIdentity>` и записывает ID как `UInt64`. Невалидный ID запрещён как при сериализации, так и при десериализации.

Для ECS Save/Load предусмотрено расширение:

```csharp
ecsComponentSerializerRegistry.RegisterNetworkComponents();
```

Оно регистрирует компонент под ID `engine.network.identity` в `EcsComponentSerializerRegistry`. Это регистрация для сериализации ECS-состояния; она **не** добавляет `NetworkIdentity` в `ReplicatedComponentRegistry` и не включает компонент автоматически в сетевые snapshots.

## 4. Реестр реплицируемых компонентов

### ReplicatedComponentRegistry

В сетевое состояние попадают только типы, явно зарегистрированные в `ReplicatedComponentRegistry`:

```csharp
var registry = new ReplicatedComponentRegistry();

registry.Register(
    "game.health",
    new HealthComponentSerializer());
```

`Register<T>(id, serializer)` принимает только value-type компоненты (`where T : struct`) и `IBinarySerializer<T>`.

Ограничения регистрации:

- ID не может быть пустым или состоять из пробелов.
- ID сравниваются с `StringComparer.Ordinal`, то есть регистр символов имеет значение.
- Один ID нельзя зарегистрировать повторно.
- Один тип компонента нельзя зарегистрировать более одного раза.

Реестр предоставляет `Ids`, `GetById(id)` и `GetByType(type)`. Неизвестный ID при чтении приводит к `InvalidDataException`, отсутствие регистрации типа при захвате — к `InvalidOperationException`.

Все участники протокола должны согласовать одинаковые component IDs и совместимые бинарные serializers. Реестр не выполняет negotiation версий схем и не пытается автоматически регистрировать ECS-типы.

## 5. Захват и применение состояния

### ReplicatedComponentState и ReplicatedEntityState

`ReplicatedComponentState` содержит строковый component ID и бинарный payload. При создании payload копируется в собственный массив.

`ReplicatedEntityState` содержит валидный `NetworkEntityId` и список component states. Список копируется при создании состояния.

### ReplicationStateService.Capture

Сервис создаётся с реестром:

```csharp
var stateService =
    new ReplicationStateService(registry);
```

`Capture(world, entityMap, entity, context)`:

- требует существующую локальную сущность;
- требует зарегистрированное сетевое отображение;
- перебирает типы компонентов сущности;
- сериализует только компоненты, найденные в `ReplicatedComponentRegistry`;
- сортирует их по component ID в ordinal-порядке.

Результат — полный снимок зарегистрированных реплицируемых компонентов данной сущности на момент захвата. Это не delta и не история изменений. Незарегистрированные ECS-компоненты в snapshot не попадают.

### ReplicationStateService.Apply

`Apply(world, entityMap, state, context)` применяет состояние к уже отображённой локальной сущности. Целевая сущность должна существовать, а сетевой ID должен присутствовать в карте.

Перед изменением World сервис проверяет:

- отсутствие повторяющихся component IDs в одном состоянии;
- наличие регистрации для каждого входящего ID;
- возможность десериализовать payload каждого компонента.

После проверки сервис удаляет с целевой сущности зарегистрированные реплицируемые компоненты, которых нет во входящем состоянии, и применяет компоненты из snapshot. Для перезаписи существующего компонента реализация удаляет его и добавляет десериализованное значение заново.

Следствие: `Apply` трактует состояние как полный набор зарегистрированных реплицируемых компонентов. Если зарегистрированный компонент отсутствует в snapshot, он будет удалён на принимающей стороне. Компоненты, не включённые в `ReplicatedComponentRegistry`, сервис не удаляет и не изменяет.

## 6. Жизненный цикл сущности

### ReplicationEntityService

Сервис принимает `ReplicationStateService` и предоставляет три операции.

**Spawn(world, entityMap, state, context)**

- Если сетевой ID уже отображён на существующую локальную сущность, обновляет её identity и применяет snapshot к этой сущности.
- Если отображение указывает на уже уничтоженную сущность, удаляет устаревшую запись и создаёт новую.
- Если отображения нет, создаёт ECS-сущность, регистрирует сетевой ID, добавляет `NetworkIdentity` и применяет snapshot.
- Если применение состояния к новой сущности завершается ошибкой, удаляет запись карты и уничтожает созданную сущность, затем повторно выбрасывает исключение.

Повторный Spawn для уже отображённой сущности не создаёт дубликат.

**Update(world, entityMap, state, context)**

Передаёт состояние в `ReplicationStateService.Apply`. Сущность должна быть уже создана и отображена, обычно предыдущим Spawn. Update не создаёт неизвестную сущность.

**Despawn(world, entityMap, networkId)**

Уничтожает локальную ECS-сущность и удаляет её отображение. Возвращает `false`, если отображения нет или оно указывает на уже уничтоженную сущность; иначе возвращает `true`.

Despawn на принимающей стороне не удаляет сущность на отправляющем узле. Отправляющее приложение отдельно решает, уничтожать ли собственную сущность.

## 7. Сообщения и сетевой канал

### ReplicationMessage

Операции задаются `ReplicationOperation`:

| Операция | Значение | Поведение на принимающем узле |
|---|---:|---|
| Spawn | 1 | Создать локальную сущность или применить snapshot к уже отображённой |
| Update | 2 | Применить snapshot к существующей сущности |
| Despawn | 3 | Уничтожить локальную сущность |

Сообщения создаются фабриками `ReplicationMessage.Spawn(state)`, `Update(state)` и `Despawn(networkId)`. Despawn не может содержать component states.

`ReplicationMessageSerializer` использует бинарный формат: байт операции, `UInt64` сетевого ID, `Int32` число компонентов, затем для каждого компонента — строковый ID и бинарный payload. При чтении проверяются операция, ненулевой сетевой ID, границы количества компонентов из `SerializationContext.MaxCollectionLength`, непустые component IDs и пустой список для Despawn.

### ReplicationChannel

`ReplicationChannel` подключает репликацию к существующей `NetworkSession`:

```csharp
using var replicationChannel =
    new ReplicationChannel(
        session,
        world,
        entityMap,
        stateService,
        entityService,
        authority,
        authorityNode,
        SerializationContext.Default);
```

Конструктор требует валидный `authorityNode.Id`, который должен совпадать с `authority.AuthorityNode`.

Канал использует внутренний `NetworkMessageChannel` с зарезервированным `PacketId(3)` и каналом доставки `NetworkChannel.Reliable`. Не используй PacketId 3 для другого прикладного протокола в той же `NetworkSession`, если создан `ReplicationChannel`.

Доступные методы отправки:

- `SendSpawn(connectionId, state)`;
- `SendUpdate(connectionId, state)`;
- `SendDespawn(connectionId, networkId)`.

Отправка разрешена только узлу, для которого `authority.HasAuthority == true`. На неавторитетном узле методы возвращают `false`. При включённом Peer Protocol отправка в negotiating/closing connection также возвращает false через общий фильтр сессии. Методы адресованы конкретному `ConnectionId`; для отправки нескольким клиентам приложение выбирает соединения и вызывает методы для каждого из них.

Канал на authority подписывается на `NetworkSession.ApplicationConnectionReady` и автоматически отправляет этому соединению Spawn-сообщения для всех существующих отображений в карте, чьи локальные сущности ещё существуют. В raw-режиме это происходит после transport establishment, в protocol mode — только после admission (после `PeerAdmitted`, если соединение остаётся допущенным). Создавай канал до наступления Ready. Начальный Spawn — синхронизация уже известных сущностей, но не гарантированная доставка snapshot до клиента или Game Session join. NET-02 обрабатывает отклонённую отправку: если любой initial Spawn возвращает `false` (например, transport window/queue или размер сообщения не позволяют его принять), authority прекращает initial sync и вызывает `NetworkSession.Disconnect`. Raw connection закрывается сразу, protocol admission отзывается с последующим закрытием по CloseAck/deadline либо немедленно при отказе управляющей отправки. Некоторые ранее принятые Spawn могли достичь клиента; атомарной доставки и автоматической очистки replica World при disconnect пока нет. Для сущностей, появившихся после готовности клиента, приложение должно отправить Spawn самостоятельно.

Последующие Update и Despawn автоматически не генерируются. Приложение само определяет частоту синхронизации, вызывает `Capture` и отправляет нужные состояния. Канал не подписывается на изменения произвольных ECS-компонентов и не выполняет обход World каждый кадр.

На принимающей стороне сообщение обрабатывается только при выполнении условий:

1. Локальный узел не является authority.
2. Соединение существует в `NetworkSession`; если включён Peer Protocol, сама сессия пропускает прикладные пакеты только для admitted peers.
3. Endpoint соединения равен endpoint переданного `authorityNode`.

Spawn, Update и Despawn передаются в `ReplicationEntityService`. Некорректные входные состояния, приводящие к `InvalidDataException` или `InvalidOperationException`, игнорируются каналом. Сообщения от endpoint, отличного от настроенного authority endpoint, не применяются.

Endpoint-фильтр не является аутентификацией peer. Он не заменяет проверку подлинности узла, шифрование или защиту транспортного протокола.

`ReplicationChannel.Dispose()` отписывается от событий соединения и освобождает внутренний `NetworkMessageChannel`. Он не владеет `NetworkSession`, `World`, картой или сервисами и не освобождает их.

## 8. Типовой порядок интеграции

Для обычного authority-to-client сценария последовательность настройки выглядит так:

1. Создать `NetworkEntityMap` для игрового `World`.
2. Зарегистрировать каждый реплицируемый value-type компонент и его `IBinarySerializer<T>` в `ReplicatedComponentRegistry`.
3. Создать `ReplicationStateService` и `ReplicationEntityService`.
4. Создать `FixedNetworkAuthority` или другую реализацию `INetworkAuthority`.
5. Создать `NetworkIdentityMapSynchronizer` и `ReplicationChannel`.
6. На authority добавлять сущностям `NetworkIdentity.Pending` и вызывать `Reconcile()`.
7. При создании сущности после подключения клиентов захватить её состояние и отправить Spawn нужным соединениям.
8. При изменении реплицируемых данных захватывать новый полный snapshot и отправлять Update.
9. При удалении сетевой сущности отправлять Despawn каждому клиенту, которому она была известна.

Пример центральной части update loop:

```csharp
// Вызывается на authority после изменения игровых компонентов.
identitySynchronizer.Reconcile();

var snapshot = stateService.Capture(
    world,
    entityMap,
    entity,
    SerializationContext.Default);

replicationChannel.SendUpdate(
    clientConnectionId,
    snapshot);

// В отдельном сценарии удаления:
// replicationChannel.SendDespawn(clientConnectionId, networkId);
```

`NetworkSession.Update()` продолжает вызываться приложением согласно обычному сетевому update loop. `ReplicationChannel` не запускает собственный поток polling и не заменяет обновление session.

Клиентский input, команды игрока и запросы на изменение мира не отправляются через этот канал: текущая реализация разрешает отправку репликационных сообщений только authority. Для клиентских команд требуется отдельный прикладной протокол и отдельные правила проверки authority.

## 8.1. Явный допуск к репликации (NET-04)

Существующий конструктор сохраняет автоматический initial sync. Для Game Session используйте overload с `manualInitialSync: true`, `canReplicate` и `bindingVersion`. Последний возвращает ненулевую версию текущей игровой привязки либо 0 при её отсутствии. После обработки admission приложение вызывает `TryInitialSync(connection)`; публичные SendSpawn/SendUpdate/SendDespawn запрещены до завершения initial sync и при смене/отзыве привязки. Повторный sync той же версии возвращает false. Ready означает успешную отправку baseline, не подтверждение применения клиентом. См. [Game Sessions API](Networking-GameSessions.md).

## 9. Ограничения текущей реализации

1. Репликация ориентирована на authority-to-client; клиент не может через `ReplicationChannel` отправлять Spawn, Update или Despawn на сервер.
2. Нет автоматического обнаружения изменившихся компонентов, периодического snapshot scheduler или автоматической рассылки всем клиентам.
3. Нет delta compression, выборочной релевантности сущностей (interest management), приоритизации, интерполяции, prediction или rollback.
4. Компоненты должны быть явно зарегистрированы. Согласование строковых ID и совместимости бинарных схем между версиями приложения остаётся ответственностью приложения.
5. Update передаёт полный набор зарегистрированных компонентов сущности, а не отдельные изменившиеся поля.
6. Нет встроенной аутентификации peer или шифрования. Проверка endpoint authority в `ReplicationChannel` не должна рассматриваться как механизм безопасности.
7. Authority и его назначение задаются внешней сетевой архитектурой; автоматической выборки нового authority или migration здесь нет.
8. `NetworkIdentityMapSynchronizer.Reconcile()` нужно вызывать явно. Уничтожение сущности очищает карту через событие World сразу, но изменение компонента identity обнаруживается при следующем Reconcile.
9. Начальная синхронизация отправляет Spawn одним burst для текущих записей карты при `ApplicationConnectionReady` в автоматическом режиме или при явном `TryInitialSync` в ручном режиме. Если начальная отправка не помещается в transport limits, соединение закрывается; snapshot scheduling, дробление, transactional apply и очистка replica World остаются будущими задачами. Успешная отправка не означает доставку или обработку всех Spawn. Последующие SendSpawn/SendUpdate/SendDespawn возвращают результат отправки: приложение обрабатывает false самостоятельно.
10. До использования с недоверенными данными требуется отдельная проверка deserialization budgets: текущий ReplicationMessageSerializer ограничивает component count через SerializationContext, но выделяет массив до чтения элементов. Лимит размера transport packet сам по себе не ограничивает такие выделения; задавай контекст под реальные сетевые схемы и проверяй count относительно доступных данных в сериализаторах.

## 10. Проверки реализации

В `Engine.Tests/Networking/Replication` находятся проверки трёх основных сценариев:

- `NetworkIdentityMapSynchronizerTests` — регистрация существующих identity, назначение ID authority, ожидание ID неавторитетным узлом, удаление отображения при удалении компонента, немедленная очистка при уничтожении сущности и обнаружение дублирующихся ID.
- `NetworkIdentityReplicationIntegrationTests` — захват состояния по сетевому ID, отказ захвата после снятия identity и применение Spawn к уже существующей локальной сущности.
- `ReplicationChannelTests` — Spawn/Update/Despawn, отклонение сообщений от не-authority peer, запрет отправки с неавторитетного узла, начальная синхронизация новых соединений, отсутствие отправки до admission, закрытие соединения при переполнении initial sync в raw/protocol modes и порядок начальной синхронизации с последующими Update/Despawn.

Это покрытие проверяет перечисленные сценарии реализации, но не является проверкой безопасности недоверенной сети, совместимости разных версий схем или масштабирования большого числа клиентов.

## 11. Связанные документы

- [Networking API](Networking.md) — transport, sessions, connections, топологии, authority и базовый typed messaging API.
- [Serialization API](Serialization.md) — бинарные serializers, `SerializationContext` и ECS Save/Load.
- [ECS API](ECS/README.md) — World, сущности и компоненты.
- [Core API](Core.md) — базовые контракты движка.
- [API README](README.md) — индекс документации подсистем.
