# Engine.Networking.Replication API

Документ описывает публичный API ECS-репликации из проекта `Engine.Networking.Replication`. Это отдельный слой поверх базовой сетевой подсистемы: он связывает локальные ECS-сущности с сетевыми идентификаторами, сериализует выбранные компоненты и применяет операции создания, обновления и удаления сущностей.

Проект напрямую зависит от:

- `Engine.ECS` — `World`, сущности и компоненты;
- `Engine.Networking` — sessions, connections, authority, typed messaging и packets;
- `Engine.Serialization` — бинарные serializers и `SerializationContext`.

Базовый `NetworkSession` не обнаруживает ECS-компоненты и не запускает репликацию автоматически. Для работы нужны явная регистрация реплицируемых типов, карта сущностей, сервисы состояния и соответствующие ServerReplicationChannel / ClientReplicationChannel.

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
| `ServerReplicationService` / `ClientReplicationService` | Управляемая публикация и применение потока |
| `ServerReplicationChannel` / `ClientReplicationChannel` | Интеграция с admitted NetworkSession |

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

После World restore прежние отображения недействительны; Clear сбрасывает карту для текущей версии World.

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
- NetworkIdentity не регистрируется как обычный реплицируемый компонент.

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

После проверки сервис удаляет с целевой сущности зарегистрированные реплицируемые компоненты, которых нет во входящем состоянии, и применяет компоненты из snapshot. Существующий компонент обновляется на месте; отсутствующий добавляется.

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

## 7. Протокол и сервисы NET-06

`ReplicationEnvelope` содержит Epoch, Sequence, ServerTick, Operation, State и SnapshotEntityCount. `ReplicationEnvelopeSerializer.Serialize/Deserialize` используют protocol version 1, little-endian header 26 B (version, operation, epoch, sequence, tick). Spawn=1, Update=2, Despawn=3 содержат ID сущности и список компонентов; Despawn требует пустой список. SnapshotBegin=4 и SnapshotEnd=5 содержат Int32 count; SnapshotApplied=6 содержит только header. ID компонентов — строгий UTF-8 с Int32 длиной, payload — Int32 длина и байты. Проверяются границы, версия, операция, ненулевые epoch/sequence, ID, counts, UTF-8, усечённые и лишние данные.

`ReplicationProtocolLimits`: по умолчанию MaxPacketBytes=16 KiB, MaxComponentsPerEntity=64, MaxComponentIdBytes=128, MaxComponentPayloadBytes=8 KiB, MaxSnapshotEntities=16384.

`ServerReplicationService` управляет захватом завершённого tick (`CaptureCompletedState`), peer lifecycle (`TryAddPeer`, `RemovePeer`), публикацией (`Update`) и подтверждением snapshot (`TryAcceptSnapshotConfirmation`). `ServerReplicationOptions` ограничивает число сущностей/peers, encoded bytes, отправки за Update, concurrent initial sync и timeout. Один захваченный кадр и его encoded cache могут использоваться несколькими peers; latest frame заменяется более свежим, а каждый peer независимо удерживает свой активный кадр и курсор. Initial snapshot фиксирован для данного peer; после подтверждения выполняется catch-up. Restore требует `ResetAfterWorldRestore` и новых потоков.

`ClientReplicationService` предоставляет Begin, EnqueuePacket, Update, TrySendSnapshotConfirmation, Disconnect, Dispose; State, Fault, Epoch, LastSequence, LastServerTick, ReplicaCount, PendingPackets, PendingBytes, IsReady. `ClientReplicationOptions` ограничивает очередь, число реплик и обработку за Update. EnqueuePacket копирует пакет, не меняя World. Update проверяет последовательность и применяет операции. Повторные sequence игнорируются; пропуск, неправильный lifecycle, invalid payload или restore приводят к fault и очистке принадлежащих потоку реплик. Локальные сущности вне потока сохраняются. Ready на клиенте означает применение полного initial snapshot; серверный Ready требует подтверждения. Snapshot не является атомарной заменой всего World.

`ServerReplicationChannel(session, replication, resolveBindingVersion)` требует server protocol. `TryRegisterPeer(connectionId)` допускает только admitted peer с ненулевой текущей binding version. Update проверяет отзыв/смену привязки и отправляет пакеты. Сервер принимает только подтверждение snapshot, не клиентские authoritative updates.

`ClientReplicationChannel(session, replication)` требует client protocol. `TryBindAuthority(connectionId)` явно выбирает admitted соединение. Callback только ставит пакеты выбранного соединения в очередь. Update применяет их и отправляет подтверждение; Disconnect очищает поток. LastFault сохраняет причину ошибки. Каналы не владеют session и сервисами.

Оба канала используют Reliable `ReplicationStreamProtocol.EnvelopePacketId` (5). Старый PacketId 3 и ReplicationChannel удалены; совместимость со старым форматом не предоставляется.


### Server Replication Backpressure & Diagnostics (NET-06.1)

- `ReplicationPacketSender(ConnectionId, ReadOnlyMemory<byte>)` возвращает true, если reliable-пакет принят транспортом, или false при отказе принять его. False не является terminal fault: sequence и курсор не меняются, пакет может быть повторён. Исключение отправителя считается SendFailure и распространяется вызывающему коду; первичный fault не перезаписывается. Restore World во время отправки инвалидирует поток (WorldRestored при возврате отправителя, независимо от true/false).
- Активные публикации и initial sync имеют независимый per-peer lifecycle; `PublicationTimeout` (10 с) и `InitialSyncTimeout` (30 с) ограничивают время, `MaxConcurrentInitialSyncs` (8) — число одновременных initial sync. Общие и per-peer packet/byte budgets сохраняются; медленный peer не удерживает глобальный барьер публикации.
- `ServerReplicationOptions.MaxRetainedFrameBytes` (128 MiB по умолчанию, не меньше `MaxCapturedBytes`) ограничивает суммарный encoded size уникальных кадров, включая latest. Общий кадр учитывается один раз. При превышении удерживаемые более старые кадры освобождаются по возрастанию tick с переводом удерживающих их peers в Faulted; latest сохраняется. `ServerReplicationService.RetainedFrameBytes` возвращает текущее значение, не точное managed memory.
- `TryGetPeerFaultReason(connectionId, out reason)` доступен для ещё существующего Faulted peer. `ReplicationPeerFaultReason`: None, InitialSyncTimeout, PublicationTimeout, InvalidSnapshotConfirmation, RetainedFrameBudgetExceeded, WorldRestored, SendFailure.
- `ServerReplicationChannel.PeerFaulted` и `ServerComposition.PeerFaulted` имеют тип `Action<ReplicationPeerFault>`; payload содержит ConnectionId и Reason. Событие вызывается на owning application thread в Update после удаления replication state и связанного запроса disconnect (если требуется). Причина захватывается до удаления; один fault уведомляется один раз на lifecycle регистрации. Обычный disconnect и Dispose сами по себе не создают fault. Исключения подписчиков изолируются; обработчикам запрещён reentrancy операций канала/композиции. Событие не гарантирует завершение transport disconnect и не является логгером.
- `ServerReplicationService.GetMetrics()` и `ServerComposition.GetReplicationMetrics()` возвращают `ServerReplicationMetrics` — snapshot на owning thread. `RejectedSendCount` считает отклонённые попытки (включая повторные), а не уникальные пакеты. `GetFaultCount(reason)` и счётчики причин отражают terminal transitions один раз за lifecycle peer; counters накопительные за жизнь сервиса и насыщаются на ulong.MaxValue. `ActivePublicationCount`, `ActiveInitialSyncCount`, `RetainedFrameBytes` — текущие gauges (нулевые при invalidated World). Успешные отправки не генерируют диагностических событий или дополнительных объектов на пакет. Чтение metrics не является потокобезопасным контрактом.

Приложение самостоятельно выбирает способ логирования и частоту чтения metrics; Game.Sandbox подписывается на событие для вывода ConnectionId и Reason. Сетевой формат и threading contract не изменены.

## 8. Типовой порядок интеграции

1. Создать World, NetworkEntityMap, registry и зарегистрировать одинаковые схемы компонентов на сервере и клиенте.
2. Создать ReplicationStateService и ReplicationEntityService. На сервере создать synchronizer и ServerReplicationService, на клиенте ClientReplicationService.
3. Создать соответствующие каналы поверх protocol-enabled NetworkSession. Серверная функция binding version связывает допуск с актуальной Game Session membership.
4. После admission и игровой привязки вызвать серверный TryRegisterPeer; на клиенте явно выбрать admitted authority через TryBindAuthority до получения snapshot.
5. После завершения simulation tick на сервере выполнить Reconcile и CaptureCompletedState с возрастающим tick. Частоту захвата определяет композиция приложения.
6. В сетевой фазе вызывать NetworkSession.Update и соответствующий channel.Update. Клиентское применение выполняется на owning application thread, вне сетевого callback.
7. При disconnect/restore обработать lifecycle до нового потока. Освобождать каналы до сервисов и session/World.

Игровые команды передаются отдельно через command ingress NET-05. Локальный игрок Listen Server может представлять authoritative World напрямую. См. [Game Sessions API](Networking-GameSessions.md).

## 9. Ограничения текущей реализации

- Full-state publication: нет delta, compression, per-client interest, interpolation, prediction или rollback.
- Registry требует согласованных ID и бинарных схем; NetworkIdentity управляется lifecycle и не регистрируется как обычный replicated component.
- Owning application thread; конкурентное изменение registry не поддерживается. Lookup кэширует только зарегистрированные IDs, а не входящие строки.
- Admission и binding не заменяют authentication, encryption и production transport security.
- Encoded byte budgets не являются пределом полного heap footprint. Payload копируется; кэш encoded state живёт в пределах кадра.
- Нет гарантии атомарного применения всего snapshot или rollback при исключении ECS mutation. При fault очищаются принадлежащие потоку реплики.
- Полная Desktop/Browser игровая композиция и WASM performance отдельно не подтверждены.

## 10. Проверки реализации

NET-06 проверен на master `81fb57272199e592c8bfb76f948313d2075cf4cf`. Тесты Replication охватывают identity, state apply, envelope validation, lookup Unicode/unknown/invalid UTF-8/new registration, snapshot lifecycle, reconnect/restore и bounded queues; интеграционные сценарии включают ServerComposition, loopback и UDP. Локальная регрессия Release подтверждена разработчиком; независимый повторный запуск не выполнялся. Финальные измерения и ограничения приведены в [ROADMAP NET](../roadmaps/NET.md#этап-7-authoritative-replication).

NET-06.1 интегрирован через [PR #34](https://github.com/Kostosik/VibeEngine2/pull/34), проверенный SHA `c0f6585bcb0b14e8cf9ff1387a4556204a5384db`, merge SHA `8229a7303b7de552683ff8f29cf7cdf27881f2d6`. Release: 335/335 Networking до merge; 120/120 Replication и ServerComposition после merge на идентичном дереве. Benchmark и ограничения (включая незавершённый Windows GUI smoke) описаны в [ROADMAP NET](../roadmaps/NET.md#результат-net-061--replication-backpressure--peer-isolation-31122026).

## 11. Связанные документы

- [Networking API](Networking.md) — transport, sessions, connections, топологии, authority и базовый typed messaging API.
- [Serialization API](Serialization.md) — бинарные serializers, `SerializationContext` и ECS Save/Load.
- [ECS API](ECS/README.md) — World, сущности и компоненты.
- [Core API](Core.md) — базовые контракты движка.
- [API README](README.md) — индекс документации подсистем.
