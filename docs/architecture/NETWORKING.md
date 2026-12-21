# Сетевая архитектура VibeEngine2

**Статус:** архитектурная основа для ROADMAP NET; transport и опциональный Peer Protocol (NET-01) реализованы, остальные слои целевой модели развиваются отдельно.  
**Дата:** 2026-12-17, уточнение NET-01 — 2026-12-20  
**Репозиторий:** Kostosik/VibeEngine2  
**База аудита:** актуальная ветка `master` на момент подготовки документа.

## 1. Назначение документа

Документ фиксирует текущее устройство сетевых подсистем VibeEngine2, целевую архитектуру многопользовательской игры и границы ответственности между проектами движка.

Связанная дорожная карта реализации находится в [../roadmaps/NET.md](../roadmaps/NET.md). Этот документ не утверждает, что все предлагаемые контракты уже существуют, и не разрешает автоматически менять публичный API.

Основная целевая модель — Server-Authoritative Client–Server, не привязанная к способу размещения сервера. Она должна поддерживать как Dedicated Server в отдельном headless-процессе, так и Player-Hosted / Listen Server, где один из игроков запускает серверную роль внутри своего игрового приложения. В обоих случаях используется одна серверная игровая логика; различается композиция приложения и наличие локального игрока на серверном процессе.

Документ рассматривает общие механизмы движка. Правила конкретной игры, модель персонажа, допустимые действия, правила матча и обработка игровых событий остаются ответственностью Game.

## 2. Архитектурные принципы

1. **Один общий игровой Runtime.** Сервер и клиент используют общую игровую модель, ECS, Simulation, Physics и игровые системы. Dedicated Server и Player-Hosted Server используют одну серверную игровую логику; отдельный игровой движок для серверной роли не нужен.
2. **Сервер — источник авторитетного состояния.** Клиент отправляет намерения/команды. Сервер проверяет их и изменяет мир. Клиент не может объявить собственное состояние авторитетным.
3. **Networking не становится частью игровых правил.** Сетевая инфраструктура доставляет сообщения и предоставляет контракты; Game определяет смысл команд и реакцию на игровые события.
4. **Явные границы между подсистемами.** Transport, соединения, admission, игровая сессия, команды Simulation и ECS Replication имеют разные обязанности.
5. **Сетевые callbacks не должны произвольно менять игровой мир.** Полученные данные валидируются и передаются в контролируемую точку применения — обычно в очередь команд и фиксированный шаг Simulation.
6. **Платформенные сервисы не определяют серверную логику.** Dedicated Server работает без графики, окна, ввода, камеры и аудио. Player-Hosted Server может использовать Desktop-сервисы для локального игрока и отображения, но авторитетная Simulation и сетевой серверный контур не должны зависеть от этих сервисов.
7. **Никакой обязательной сетевой зависимости у Engine.Runtime.** Runtime не должен содержать протокол, транспорт, правила подключения или специфическую сетевую политику.
8. **Не создавать абстракции без потребителя.** P2P, lockstep, prediction, rollback и серверная модель должны оставаться отдельными вариантами, а не объединяться в один универсальный сетевой цикл.

## 3. Текущее состояние репозитория

### 3.1. Проекты и прямые зависимости

Текущие прямые ссылки из проверенных project-файлов:

| Проект | Прямые зависимости | Текущая ответственность |
|---|---|---|
| `Engine.Networking` | `Engine.Core`, `Engine.Serialization` | Transport, connections, NetworkSession, optional Peer Protocol, typed messaging, topology, authority и сетевые каналы |
| `Engine.Networking.Replication` | `Engine.ECS`, `Engine.Networking`, `Engine.Serialization` | Network identity, mapping сущностей и передача ECS-состояния |
| `Engine.Simulations` | `Engine.Core`, `Engine.ECS`, `Engine.Networking`, `Engine.World` | Simulation, LockstepCoordinator, NetworkLockstep и RollbackBuffer |
| `Engine.Runtime` | Включает `Engine.Simulations` и общие игровые подсистемы | Композиция ECS, Simulation, Physics, Scripts и других Runtime-систем |
| `Engine.Hosting.Server` | `Engine.Content`, `Engine.Core`, `Engine.Runtime`, `Engine.Serialization` | Headless запуск приложения и Content Pipeline |
| `Engine.Hosting.Desktop` | Клиентские сервисы, Content и Runtime | Desktop lifecycle и создание клиентского окружения |

**Архитектурное замечание:** у `Engine.Runtime` нет прямой ссылки на `Engine.Networking`, но есть транзитивная зависимость через `Engine.Simulations`, поскольку в этом проекте находится `NetworkLockstep`. Это ослабляет желаемую границу «базовая Simulation не требует Networking». Предпочтительное направление для отдельного решения — вынести сетевой адаптер `NetworkLockstep` в интеграционный проект (например, `Engine.Networking.Simulations`), оставив обычный `Simulation` и `LockstepCoordinator` в `Engine.Simulations`. До отдельного согласования это наблюдение, а не задача на немедленное перемещение файлов.

### 3.2. Уже реализованные механизмы

**Transport**
- `INetworkTransport` задаёт Start/Stop, Connect/Accept, Send/Receive и Disconnect.
- Есть `LoopbackTransport`, `UdpTransport` и `ReliableNetworkTransport`.
- UDP сейчас IPv4-only и сам предоставляет только Unreliable delivery.
- Reliable wrapper добавляет ACK, sequence numbers, повторную отправку, фильтрацию дубликатов и упорядочивание.

**Connections и NetworkSession**
- `NetworkEndpoint` для удалённого адреса, `NetworkListenEndpoint` для локального прослушивания, локальный `ConnectionId`, направление и состояние соединения.
- `NetworkSession` владеет переданным transport, принимает/отправляет пакеты и публикует события.
- Сеть обслуживается polling-вызовом `NetworkSession.Update()`; выделенного сетевого потока внутри Session нет.
- NET-01 добавляет опциональный `NetworkPeerProtocol` с независимыми состояниями, проверкой совместимости и admission, временным серверным ID, ограничением игрового обмена и heartbeat/close. Raw-режим и transport lifecycle остаются доступными.

**Messages и topology**
- Типизированные сообщения сериализуются через `IBinarySerializer<T>` и `SerializationContext`.
- Есть заранее построенные топологии Client–Server, Star и Full Mesh/P2P.
- `NetworkConfiguration` получает полный список известных узлов; discovery и динамический matchmaking не реализованы.
- `FixedNetworkAuthority` определяет фиксированный authority node, но сам по себе не обеспечивает проверку полномочий.

**Simulation integration**
- `NetworkCommandChannel` передаёт командные batches с привязкой к Tick.
- `NetworkStateHashChannel` передаёт хеши состояния; `NetworkDesyncDetector` сравнивает их.
- `LockstepCoordinator` ожидает команды каждого участника для тика.
- `NetworkLockstep` связывает coordinator с сетевыми каналами.
- `RollbackBuffer` сохраняет snapshot ECS World, но не полный снимок Simulation и всех внешних игровых состояний.

**ECS Replication**
- `NetworkIdentity`, `NetworkEntityMap` и `NetworkIdentityMapSynchronizer` связывают локальные сущности с сетевыми ID.
- `ReplicatedComponentRegistry` содержит явно зарегистрированные value-type компоненты и serializers.
- `ReplicationStateService` захватывает и применяет полный набор зарегистрированных компонентов сущности.
- `ReplicationChannel` поддерживает Spawn/Update/Despawn и автоматическую отправку начального Spawn для уже известных сущностей готовому соединению на authority (`ApplicationConnectionReady`, после admission в protocol mode).
- Последующие Update/Despawn и выбор клиентов для рассылки определяет приложение.

Подробности текущих API и ограничений описаны в [Networking API](../API/Networking.md), [Networking Replication API](../API/Networking-Replication.md) и [Simulation API](../API/Simulations.md).

### 3.3. Что уже проверяется

В тестах есть отдельные сценарии для Loopback, реального локального UDP, Reliable UDP, NetworkSession, typed messaging, topology, authority, command/hash channels, lockstep и ECS Replication. NET-01 проверен через unit/Loopback и реальные Reliable UDP / WebSocket Kestrel-соединения в headless Linux. Это подтверждает peer protocol, но не внешнюю сеть, browser WASM в protocol mode и полный Listen/Dedicated Game Session workflow.

В `Game.Sandbox` есть probes для UDP ping/pong, Spawn/Update/Despawn и потока позиции игрока. Это полезные интеграционные полигоны. Текущий `Game.Sandbox` запускается через `SilkNetDesktopHost` и для server-role, и для client-role, то есть показывает, что сетевые роли можно компоновать в Desktop-приложении. Однако это ещё не оформленный повторно используемый Listen Server workflow и не сквозной тест полноценной кооперативной игры. Пробы также не доказывают работу через `DedicatedServerHost`.

## 4. Целевая модель: Server-Authoritative Client–Server

Для первого полноценного multiplayer-сценария рекомендуется авторитетная клиент-серверная модель. В этой модели **Server** — роль, владеющая авторитетным игровым миром и выполняющая серверную Simulation. Она не означает, что сервер обязательно является отдельным процессом.

- **Server** принимает игровые намерения/команды, проверяет их и изменяет авторитетный мир.
- **Remote Client** владеет локальным вводом и представлением мира. Он отправляет игровые намерения/команды и применяет полученные от сервера snapshots.
- **Game** определяет команды, их валидацию, правила, компоненты для репликации и поведение игрока.
- **Engine** предоставляет соединения, сообщения, общие механизмы жизненного цикла подключений, контролируемую передачу команд в Simulation и механизмы репликации.

### 4.1. Авторитетность не равна способу размещения сервера

Одна и та же Server-Authoritative модель должна поддерживать два способа размещения серверной роли:

| Режим | Где работает Server | Локальный игрок на серверной машине |
|---|---|---|
| **Dedicated Server** | В отдельном headless-процессе через `DedicatedServerHost` | Нет; все игроки подключаются как клиенты |
| **Player-Hosted / Listen Server** | В процессе игрового приложения одного из игроков, обычно через Desktop Host | Да; игрок-хост одновременно играет и владеет авторитетным миром |

В Player-Hosted режиме отдельный серверный executable не требуется. Игровое приложение хоста компонует серверную роль и локальную клиентскую презентацию. Локальный ввод игрока-хоста должен попадать в тот же авторитетный command ingress и проходить те же правила применения, что и ввод удалённых клиентов. При этом для локального игрока не требуется создавать вторую сетевую копию авторитетного World: его представление может использовать тот же World, если архитектура конкретной игры не требует иного.

Remote Clients в обоих режимах работают одинаково: отправляют намерения/команды и получают authoritative replication. Отличается только composition root приложения, а не игровой серверный контур.

Сервер не должен ожидать, что каждый клиент пришлёт пакет для каждого Tick. В отличие от peer lockstep, серверная Simulation продолжает идти по своему fixed timestep. Для отсутствующего, просроченного или некорректного ввода Game/серверная политика определяет безопасное поведение: пустой ввод, удержание допустимого состояния, отклонение команды или отключение клиента.

### 4.2. Разделять идентификаторы и понятия

Следующие понятия не следует смешивать:

| Понятие | Значение | Существующий аналог |
|---|---|---|
| Remote endpoint | Адрес узла для исходящего подключения и адрес удалённого peer | `NetworkEndpoint` |
| Local listen endpoint | Локальные host и port транспорта, если backend принимает входящие подключения | `NetworkListenEndpoint?` |
| Connection ID | Локальный ID транспорта/соединения в одном процессе | `ConnectionId` |
| Network Node | Участник топологии/процесс | `NetworkNodeId` |
| `NetworkClientId` | Назначенная сервером временная идентичность после admission | `Engine.Networking.Protocol.NetworkClientId`; уникальна в пределах экземпляра серверной сессии |
| Player ID | Игровая идентичность персонажа/участника; правила принадлежат Game | Определяется игрой |
| Network Entity ID | Идентификатор реплицируемой сущности между экземплярами World | `NetworkEntityId` |
| Game Session | Логическая игровая сессия/экземпляр матча с участниками и lifecycle | Пока отдельного контракта нет |

`NetworkSession` управляет транспортными соединениями и опционально компонует верхний `NetworkPeerProtocol`. Не следует превращать её в логическую игровую сессию или перегружать новым смыслом. Для игровой сессии нужен отдельный сервис/контракт с собственным lifecycle.

Связи между понятиями должны задаваться явно. Сервер хранит соответствие admitted client → connection → player/owned entities. Сетевой ID сущности не является удостоверением клиента и не доказывает право клиента управлять этой сущностью.

### 4.3. Authority и ownership

**Server authority** означает, что только сервер применяет окончательные изменения авторитетного мира и отправляет authoritative replication.

**Ownership** означает, что конкретный клиент имеет право отправлять определённый набор игровых намерений для назначенного ему игрового объекта или игрока. Ownership не предоставляет права сериализовать и перезаписывать произвольные ECS-компоненты.

`INetworkAuthority` и `FixedNetworkAuthority` полезны для выбора узла-авторитета в текущих механизмах. Они не заменяют:
- проверку того, что соединение прошло admission;
- проверку `NetworkClientId` и привязки к Game Session;
- проверку принадлежности игровой сущности клиенту;
- проверку допустимости конкретной команды и её параметров.

Эти проверки должны выполняться на серверной границе команд и игровой логикой, а не только внутри `ReplicationChannel`.

## 5. Логические слои целевой системы

### 5.1. Transport

Отвечает за datagrams/packets, локальные соединения, доступные каналы доставки и транспортные ошибки. Не знает о сущностях, игроках или игровых сессиях.

### 5.2. Peer Connection и Protocol Lifecycle

NET-01 реализует опциональный надтранспортный протокол в существующем проекте `Engine.Networking` (namespace Protocol). Он различает «transport Connected» и «peer допущен к прикладному обмену», не вводя новую platform/host зависимость.

```
Transport: Connecting -> Connected -----------------------> Disconnected
                            |
Protocol peer:        Negotiating -> AwaitingConfirmation -> Admitted
                           |                  |                |
                           +------------------+----------------+
                                              |
                                           Closing -> Closed
```

`Closing` возможен при отказе, timeout или отключении в любом незавершённом состоянии. `NetworkPeerState` не подменяет `NetworkConnectionState`; состояния authentication и InGame не входят в его API.

ClientHello несёт версию общего протокола, стабильный ID приложения, версию прикладного протокола и ограниченные opaque admission data. Сервер проверяет совместимость и capacity, вызывает синхронную application policy и при успехе резервирует `NetworkClientId`. Клиент подтверждает AdmissionAccepted через AdmissionAck и становится locally Admitted после принятия отправки Ack транспортом; сервер — после получения Ack. Отказ передаётся структурированным кодом и подтверждается CloseAck. Входящие/исходящие прикладные пакеты фильтруются самой NetworkSession, а управляющий PacketId изолирован от game handlers. Авторитетный initial Spawn запускается при ApplicationConnectionReady.

Допуск отзывается сразу при переходе в Closing. Heartbeat и дедлайны обслуживаются в session pump, без внешнего фонового протокольного цикла. При reconnect ID не переиспользуется в пределах экземпляра серверного контроллера; логическая идентичность игрока и восстановление участия остаются у Game Session.

Одна protocol session использует один reliable-ordered transport. Для Dedicated Server и Listen Server используется одинаковая серверная роль; локальный игрок-хост не получает автоматически сетевой ID. Его будущая привязка и общий command ingress определяются при server composition. Подробные опции, события, тайм-ауты и ограничения — в [Networking API](../API/Networking.md#опциональный-режим-peer-protocol-net-01).

Аутентификация и криптографическая защита — разные обязанности. Для недоверенных сетей нельзя считать самодельный magic/version header или случайный Connection ID защитой. До production-доступа необходимы аутентификация peer, целостность и конфиденциальность трафика, защита от replay и явная политика отказа. Криптографические примитивы не следует реализовывать самостоятельно: нужно выбрать и интегрировать проверенное решение/защищённый транспорт.

### 5.3. Game Session

Логическая Game Session управляет жизненным циклом конкретного игрового экземпляра и admitted participants:
- создание/запуск и завершение;
- добавление и удаление участника;
- назначение Player ID или вызов игрового callback для создания игрока;
- связь `NetworkClientId` с принадлежащими ему игровыми объектами;
- передача жизненного цикла участника в Game.

Точки интеграции с NET-01: server-side AdmissionPolicy решает предварительный допуск; PeerAdmitted предоставляет ID для регистрации участника; PeerLeft передаёт отозванный ID для удаления привязок; PeerClosed/PeerRejected дают сведения о завершении и отказе. Это события протокола, не готовый контракт membership, ownership или восстановление конкретного игрока.

Matchmaking, список серверов и глобальные lobby не обязательны для первой версии. Движку нужен минимальный lifecycle одного экземпляра игры; доменные правила лобби и матчей остаются за Game.

### 5.4. Command Ingress и Simulation

Сетевой callback не должен напрямую менять ECS World. Рекомендуемый поток:

```
Client Message
  -> Protocol / Admission validation
  -> Client identity and ownership validation
  -> Game command validation
  -> Authoritative command queue
  -> Simulation.FixedUpdate
  -> Game systems update authoritative World
```

Команда должна быть привязана к отправителю и иметь политику по Tick/sequence. Сервер проверяет, что клиент допущен, команда разрешена этому игроку, значения и частота допустимы, а Tick не находится вне согласованного окна.

Точный формат input frame, назначение server tick, допустимое опоздание и политика повторов нужно определить при проектировании command API. Не нужно автоматически считать существующий `NetworkCommandChannel` готовым публичным протоколом управления игроком: сейчас он передаёт произвольные зарегистрированные `ICommand` batches, но не выполняет admission, ownership validation и server scheduling.

В authoritative MVP сервер выполняет fixed ticks независимо от того, получили ли команды от всех клиентов. `NetworkLockstep` остаётся отдельным механизмом для игр, которым действительно нужен peer lockstep.

### 5.5. Replication и Client World

Рекомендуемый поток состояния:

```
Authoritative Server World
  -> Replication capture
  -> Per-client visibility / interest decision
  -> Replication messages
  -> Client receive queue
  -> Controlled apply point
  -> Client replica World
  -> Client presentation
```

Первый рабочий сценарий может использовать уже существующие Spawn/Update/Despawn и полные component snapshots. Сразу вводить delta compression и interest management не требуется.

При этом нужно формализовать:
- какие сущности видит конкретный клиент;
- кто может инициировать Spawn/Update/Despawn;
- как клиент получает начальное состояние при позднем подключении;
- как обрабатываются пропуски, повторные snapshots и устаревшие обновления;
- в какой точке игрового цикла применяется входящая репликация.

Текущий `ReplicationChannel` применяет сообщение в обработчике `NetworkSession.PacketReceived` во время polling и фильтрует отправителя по authority endpoint. Для конечной модели следует рассмотреть очередь принятых replication operations и применение в контролируемой точке Client World update, чтобы сетевой callback не менял ECS в произвольном месте.

Клиентская интерполяция и prediction могут быть добавлены позднее как отдельные механизмы представления/отклика. Они не должны менять серверный источник истины.

## 6. Композиция Server и Host

Серверный игровой контур должен быть общим для Dedicated Server и Player-Hosted режима. В него входят авторитетная Simulation, обработка входящих игровых намерений, проверка команд, управление сетевыми peer и отправка репликации. Этот контур не должен быть частью `Engine.Runtime` и не должен предполагать наличие конкретного Host.

На первом этапе серверная композиция может собираться приложением. Если обе модели размещения покажут повторяющуюся инфраструктуру, её можно оформить отдельными composition/hosting-механизмами без переноса сетевой политики в базовый Runtime.

### 6.1. Dedicated Server

Текущий `DedicatedServerHost` предназначен именно для выделенного headless-сервера: он создаёт Content-only `EngineRuntime`, запускает общий `GameLoop` и не зависит от Networking. Его назначение — запускать серверное приложение без Desktop и клиентских сервисов.

Серверное приложение владеет `NetworkSession`, сетевыми каналами и их lifecycle, вызывает polling в Update и передаёт принятые команды через очередь в Simulation. Подключение Networking к `DedicatedServerHost` или создание отдельного adapter/composition layer можно рассмотреть позже, когда появится подтверждённая потребность в общей повторно используемой инфраструктуре.

### 6.2. Player-Hosted / Listen Server

В этом режиме один из игроков запускает обычное игровое приложение и одновременно выполняет серверную роль. Отдельный `DedicatedServerHost` не используется: composition root приложения на базе Desktop Host создаёт/запускает серверную сетевую часть и локальную презентацию игрока-хоста.

Требования к модели:
- серверная Simulation и авторитетный World принадлежат процессу игрока-хоста;
- удалённые игроки подключаются как обычные клиенты и получают репликацию;
- локальный ввод игрока-хоста поступает в тот же серверный command ingress и проходит общую валидацию/обработку;
- локальный игрок не должен обходить игровые правила и напрямую менять авторитетный World из UI/input callback;
- локальная презентация хоста может читать авторитетный World без создания второй копии клиентского World;
- завершение игрового приложения хоста завершает размещённую им Game Session и соединения удалённых участников.

Это кооперативный сценарий размещения игры игроком, а не «облегчённый Dedicated Server».

### 6.3. Desktop Remote Client

Desktop Host отвечает за окно, графику, ввод, аудио и Content. Удалённая клиентская композиция использует эти сервисы для локального ввода и презентации, но не владеет авторитетным состоянием. Desktop Host не должен содержать игровые правила, игровую авторизацию, Player ownership или ECS Replication.

### 6.4. Владение ресурсами

Владелец каждого объекта освобождает его явно:
- Host — созданные им Runtime/Content и платформенные ресурсы;
- приложение или отдельная network composition — NetworkSession, transports, channels и session services;
- Runtime — свои runtime-системы и кеши, но не injected services;
- Game — собственные subscriptions, игровых handlers и доменные ресурсы.

Порядок Shutdown/Dispose должен гарантировать, что polling прекращён, callbacks отключены, игровая сессия завершена, затем освобождаются каналы и Session, а после этого — остальные ресурсы приложения и Host.

## 7. Надёжность и безопасность транспорта

Перед публикацией игры в недоверенной сети необходимо закрыть ограничения текущего транспорта независимо от того, размещён сервер на отдельной машине или у одного из игроков.

Минимальная область проверки:
- корректная обработка потерянных, дублированных и переупорядоченных datagrams;
- ACK только после принятия пакета в bounded receive buffer;
- ограничения pending sends, receive queues и памяти на peer;
- конечная политика повторной передачи, timeout и disconnect;
- heartbeat и обнаружение недоступного peer;
- flow/congestion control;
- безопасные размеры пакетов с учётом MTU и фрагментации/сборки;
- защита от некорректных, слишком больших и чрезмерно частых сообщений;
- versioning protocol и сериализованных сообщений.

### 7.1. NET-02: bounded transport baseline

NET-02 закрывает дефект ACK при заполненном буфере, вводит ограниченные send/reorder windows, ready queues, per-peer/global byte budgets и connection capacity. `ReliableNetworkTransport` подтверждает только сохранённые или уже принятые reliable sequences; selective ACK не сдвигает send window через неподтверждённый head. Ready budget не зависит от reorder budget, чтобы будущие пакеты не блокировали сохранение отсутствующего head. Истечение delivery deadline или retry budget закрывает всё соединение, сохраняя ordered-stream semantics. Локальное событие disconnect не зависит от доставки уведомления удалённому peer.

UDP использует настраиваемый datagram limit (1200 байт по умолчанию) и bounded receive queue; при отказе сохранения datagram отбрасывается, reliable wrapper восстанавливает потерю только в пределах окна и retry/deadline. Фрагментация engine-пакетов не введена. WebSocket сохраняет надёжный канал TCP: bounded queues, backpressure, лимиты сообщения/receive segments, учёт closing sockets и ещё не полученных lifecycle events, round-robin выдача готовых пакетов известных peers. Loopback предоставляет ограниченные очереди для тестов и in-process сценариев.

`NetworkSession.Update()` ограничивает lifecycle/packet polling, а UDP/reliable wrapper — объём входных batches. Lifecycle backlog не должен приводить к преждевременной потере пакетов ожидающих регистрации peers; delivery и protocol deadlines продолжают обслуживаться. Это не гарантия hard real-time и не per-peer bandwidth scheduler. Admission сохраняет fail-closed поведение при отказе управляющей отправки; heartbeat может сохранить один ожидающий Pong, не продлевая timeout. Initial replication после admission отклоняет соединение, если весь набор Spawn не удалось поставить на отправку; атомарный snapshot, streaming и восстановление replica World здесь не реализованы.

Параметры и точные пределы приведены в [Networking API](../API/Networking.md#3-transport-api). Изменения локализованы в существующих Engine.Networking/Engine.Networking.Replication и тестах: общие Runtime/Hosting contracts и INetworkTransport не расширены, отдельный Game Session не введён.

### 7.2. Production gates

Bounded flow и ограниченные повторы не означают полноценный adaptive congestion control для собственного UDP wrapper. До публичного deployment остаются обязательными validated security stack (WSS для browser WebSocket с корректно настроенными TLS/host и authentication; отдельное решение для недоверенного UDP), проверка сериализаторов и полномочий, per-peer rate/byte limits, защита от ресурсного истощения на host/ingress, измерения fairness и нагрузки в реальной сети. `AllowedOrigins`, endpoint matching, sequence и admission data сами по себе не аутентифицируют peer. Локальный UDP/WebSocket тест не подтверждает прохождение этих проверок. Для raw WebSocket transport также нет protocol heartbeat: lifetime и idle policy должны задаваться приложением/host.

Успешный `Send` означает только принятие отправки локальным транспортным слоем, но не обработку сообщения игровым кодом удалённой стороны. Для критичных игровых операций нужны прикладные ответы/подтверждения.

Не следует самостоятельно разрабатывать криптографические алгоритмы, систему ключей или протокол защищённого канала. Выбор готового security/transport решения — отдельное проектное решение с анализом платформ, лицензирования и сопровождения.

## 8. Первый целевой сценарий (MVP)

MVP должен проверить не только передачу данных между процессами, но и независимость серверной игровой логики от способа размещения сервера. Минимальная кооперативная игра должна запускаться в двух composition modes.

### 8.1. Player-Hosted / Listen Server

1. Один игрок запускает игровое Desktop-приложение и создаёт игровую сессию как хост.
2. Процесс хоста запускает авторитетную Simulation и серверную сетевую часть; локальный игрок использует тот же авторитетный World.
3. Один или несколько удалённых клиентов устанавливают соединение, проходят protocol/admission и присоединяются к игровой сессии.
4. Сервер назначает admitted clients сетевые идентификаторы; Game создаёт игровых участников и связывает их с клиентами.
5. Локальный игрок-хост и удалённые игроки отправляют намерения движения через общий серверный command ingress.
6. Сервер проверяет команды и применяет их в FixedUpdate; сервер не ждёт команды от каждого клиента для выполнения тика.
7. Авторитетные Spawn/Update/Despawn и начальное состояние доставляются удалённым клиентам.
8. Отключение удалённого клиента очищает только его состояние и не останавливает хостовую Simulation и остальных участников.

### 8.2. Dedicated Server

1. Тот же серверный игровой контур запускается отдельным процессом через `DedicatedServerHost`, без Desktop, окна, Graphics, Input, Camera и Audio.
2. Два независимых клиента проходят admission, получают разные `NetworkClientId` и присоединяются к одной игровой сессии.
3. Сервер создаёт участников, принимает и проверяет их команды, выполняет FixedUpdate и отправляет авторитетную репликацию.
4. Отключение одного клиента не останавливает Simulation и второго клиента; позднее подключившийся клиент получает начальное состояние существующего мира.

### 8.3. Общие критерии

Оба режима используют одинаковые игровые команды, правила проверки, authoritative Simulation и replication contracts. Различаться могут composition root, платформенные сервисы и наличие локального игрока на серверной машине.

Это проверка инфраструктуры и потоков данных, а не законченная игровая система. Правила движения, создание игрока и его игровые данные предоставляет тестовая Game.

## 9. Что не входит в первый сценарий

Отложить до появления конкретного требования:
- P2P Full Mesh и миграцию authority;
- peer lockstep как основной режим серверной игры;
- полноценный rollback netcode;
- client-side prediction и reconciliation;
- сложный interest management и spatial subscriptions;
- matchmaking, lobby browser, relay и NAT traversal;
- распределённые серверы, transfer между shard/instance и persistence между серверами;
- voice chat и платформенные сервисы аккаунтов.

Отложенные возможности не удаляются из общего видения движка. Они не должны блокировать первый корректный server-authoritative сценарий.

## 10. Основные архитектурные решения для ROADMAP NET

Следующие направления считаются рекомендуемой целевой моделью:

| Область | Рекомендация |
|---|---|
| Модель сетевой игры | Server-Authoritative Client–Server как первый полностью поддерживаемый сценарий |
| Авторитетность | Сервер изменяет authoritative World; клиент отправляет игровые намерения/команды |
| Сетевая сессия | Сохранить текущую `NetworkSession` как transport/session manager; логическую Game Session моделировать отдельно |
| Подключение | Опциональный Peer Protocol с handshake/admission и фильтром прикладных сообщений реализован в NET-01 |
| Идентичность | Разделить Connection ID, `NetworkClientId`, Player ID и Network Entity ID |
| Ownership | Проверять права на команды и игровые сущности на серверной границе |
| Simulation | Серверный fixed tick не ждёт всех клиентов; входящие команды применяются в контролируемой фазе |
| Replication | Сначала authoritative full snapshots и lifecycle; delta/interest optimization — позже |
| Host integration | Общий серверный игровой контур; отдельные composition modes для Dedicated Server и Player-Hosted / Listen Server |
| Зависимости | Не добавлять Networking в Engine.Runtime; отдельно рассмотреть вынос NetworkLockstep из Engine.Simulations |
| P2P/Lockstep/Rollback | Сохранить как отдельные варианты, не делать зависимостью первого MVP |

Эти рекомендации требуют принятия при переходе к конкретным API. Они не означают, что соответствующие новые типы и контракты уже утверждены.

## 11. Вопросы, которые нужно закрыть при детализации плана

1. **Граница Game Session:** один процесс Dedicated Server обслуживает один игровой экземпляр или должен уметь размещать несколько экземпляров/матчей?
2. **Идентичность клиента:** достаточно выдаваемого сервером `NetworkClientId` на время соединения или нужен внешний account/authentication provider уже для первого публичного сценария?
3. **Нативный transport и security stack:** для Browser → Dedicated Server первого MVP выбран WebSocket. Выбор UDP backend и security stack для нативных клиентов остаётся открытым; LiteNetLib — необязательный кандидат, не обязательная зависимость.
4. **Модель команд:** передавать input frames по Tick или типизированные игровые команды; какие правила для late/missing input?
5. **Ownership:** нужна ли общая engine-level связь `NetworkClientId` → Entity ID, или на первом этапе достаточно Game-owned service с проверяемым контрактом?
6. **Масштаб MVP:** подтвердить целевой минимальный состав кооперативной игры (игрок-хост плюс удалённые клиенты) и ожидаемое число участников; не смешивать это с будущими лимитами масштабирования Dedicated Server.

Эти вопросы не блокируют архитектурный прототип на localhost, но влияют на окончательные API и production-готовность.

## 12. Переход к ROADMAP NET

На основании этого документа следующий этап планирования должен идти в таком порядке:

1. Принять Server-Authoritative модель и явно разделить серверную роль и способ её размещения.
2. Зафиксировать общую серверную композицию и различия Dedicated Server / Player-Hosted (Listen Server).
3. Детализировать protocol lifecycle: handshake, admission, `NetworkClientId`, disconnect и security requirements.
4. Определить server command ingress, включая ввод локального игрока-хоста, и правила применения команд по Tick.
5. Определить минимальный replication lifecycle и момент применения snapshots на удалённом клиенте.
6. Согласовать ownership network resources и границы Game Session.
7. Отдельно решить судьбу транзитивной зависимости `Engine.Runtime -> Engine.Simulations -> Engine.Networking`.
8. Сформировать этапы ROADMAP NET, критерии завершения и точечные тесты для каждого этапа.

Дорожная карта создана в [../roadmaps/NET.md](../roadmaps/NET.md). Она разбивает работу на этапы и оставляет открытые архитектурные решения контрольными точками перед реализацией зависимых API.


## 13. Transport connection lifecycle и сторонние реализации

Транспортная реализация подключается к Engine через собственный контракт и adapter. В частности, transport connection не означает, что peer уже прошёл protocol negotiation/admission или вступил в Game Session.

Состояния NetworkConnection описывают только транспортный уровень. Исходящий Connect начинает попытку; подтверждённый успех и отказ должны быть отражены асинхронно. Входящее соединение передаётся NetworkSession после установления transport connection. Пользовательские lifecycle events обрабатываются через polling point NetworkSession.Update(), а типы конкретного provider не выходят за пределы adapter.

Подробная целевая модель, переходы состояний, требования к INetworkTransport и проверки зафиксированы в [NETWORK_CONNECTION_LIFECYCLE.md](NETWORK_CONNECTION_LIFECYCLE.md).

## 14. Browser transports и расширяемость

**Дата решения:** 2026-12-17.  
**Статус на 2026-12-17:** WebSocket baseline реализован в `Engine.Networking` и отдельном `Engine.Hosting.Server.WebSockets`; .NET Kestrel test и ручной Browser WebAssembly → Kestrel localhost echo smoke test подтверждены. WSS/public deployment не проверялись и не входят в текущий localhost-first MVP. WebTransport остаётся отдельным не реализованным backend.

### 14.1. Целевой маршрут

Первый проверяемый браузерный сценарий — **Browser Client → локальный Kestrel process**. Целевой рабочий маршрут для localhost-first разработки остаётся совместимым с будущим **Browser Client → Dedicated Server**, но smoke test не использует `DedicatedServerHost`.

Рассматриваются два альтернативных backend:

- **WebSocket** — двусторонний надёжный упорядоченный канал поверх TCP. Для локальной разработки подтверждён `ws://localhost`; WSS нужен при размещении за HTTPS-origin или в публичной сети, но не является требованием текущего localhost-first MVP.
- **WebTransport** — отдельный браузерный API поверх HTTP/3 / QUIC. Предоставляет надёжные streams и ненадёжные datagrams; его следует исследовать, если игровому трафику потребуется Unreliable browser delivery.

WebTransport не является надстройкой над WebSocket. Это отдельный транспортный backend с другим набором возможностей и другим server handshake. Браузерный WebTransport требует secure context и HTTPS endpoint, поэтому его локальная проверка также потребует локального TLS и HTTP/3.

Оба backend должны отображаться на общие engine-level contracts. Game, Game Session, Simulation и игровые правила не должны знать, какой backend выбран.

### 14.2. Сопоставление delivery capabilities

Текущий `NetworkTransportCapabilities` различает `Reliable` и `Unreliable`, а `NetworkPacket` содержит `PacketId`, `NetworkChannel` и payload.

Предварительное отображение:

| Engine contract | WebSocket | WebTransport |
|---|---|---|
| `NetworkChannel.Reliable` | Binary WebSocket message | Reliable WebTransport stream |
| `NetworkChannel.Unreliable` | Не поддерживается | WebTransport datagram |
| `Reliable` capability | Да | Да, если доступен reliable stream |
| `Unreliable` capability | Нет | Да, если сервер поддерживает datagrams |

WebSocket backend должен отклонять отправку `Unreliable` пакетов, а не маскировать их под Reliable.

Для WebTransport одна транспортная сессия соответствует одному engine-level connection. Reliable stream(s) и datagrams являются каналами передачи внутри этой сессии и не создают отдельные игровые connections.

Для первого контракта достаточно одного надёжного двунаправленного stream на соединение и datagrams для Unreliable. Поддержку нескольких параллельных streams и отдельных классов трафика можно оценить позже; она не должна преждевременно расширять `NetworkChannel`.

### 14.3. Существующий UDP и LiteNetLib

Существующие `UdpTransport` и `ReliableNetworkTransport` сохраняются. Они не заменяются WebSocket или WebTransport и не требуют немедленного перепроектирования ради браузерного MVP.

LiteNetLib не входит в текущую браузерную задачу. Его можно оценить позднее как отдельный необязательный `INetworkTransport` backend для нативных клиентов. Подключение LiteNetLib напрямую к базовому `Engine.Networking`, `Engine.Runtime` или игровым правилам не планируется.

### 14.4. Endpoint и listener boundary

Разделение удалённого адреса и локального прослушивания реализовано в `Engine.Networking`:

- `NetworkEndpoint` используется для исходящего `Connect()` и хранится в `NetworkNode.Endpoint` как адрес узла. Он поддерживает host/port и абсолютные URI со схемами `ws`, `wss` и `https`.
- `NetworkListenEndpoint` содержит локальные host и port и передаётся в `INetworkTransport.Start(NetworkListenEndpoint?)`.
- `null` в `Start()` означает, что транспорт запускается без локального listener. Это допускается общим контрактом для клиентских backend; текущие `UdpTransport` и `LoopbackTransport` требуют ненулевой endpoint.
- `NetworkConnection.Endpoint` и `TryAccept()` продолжают представлять адрес удалённого peer через `NetworkEndpoint`; это не локальный listen endpoint.

`NetworkConfiguration.LocalListenEndpoint` хранится отдельно от `LocalNode.Endpoint`. Четырёхаргументный конструктор сохранён для совместимости и выводит listen endpoint из host/port локального узла; для URI-based node endpoint требуется новый конструктор с явным `NetworkListenEndpoint?`. Фасады ClientServer/P2P предоставляют overload с явным listen endpoint.

Это разделение задаёт локальный bind, но не реализует автоматическое advertised endpoint mapping, NAT traversal или discovery. `NetworkTopologyConnector` остаётся механизмом для заранее известных узлов и использует их `NetworkNode.Endpoint` при подключении и точном сопоставлении принятых peers. Для server adapter будущего WebSocket потребуется отдельно определить, как accepted peer address сопоставляется с известной идентичностью/узлом, если URL и фактический remote address не совпадают.

### 14.5. WebSocket server boundary

Kestrel выполняет HTTP Upgrade и остаётся активным на протяжении обработки WebSocket-запроса. Принятый WebSocket передаётся transport adapter через отдельную границу, не передавая в базовый Networking `HttpContext` или ASP.NET Core types.

Transport adapter выполняет асинхронный I/O; события и пакеты становятся видимыми для `NetworkSession` через polling/update boundary. Игровой поток не должен блокироваться на сетевом I/O.

`WebSocketTransport.AcceptAsync(WebSocket, NetworkEndpoint, CancellationToken)` принимает ownership уже upgraded socket и ожидает завершения его жизненного цикла. Kestrel extension остаётся в `Engine.Hosting.Server.WebSockets`: он выполняет Upgrade, передаёт remote IP/port и связывает lifetime соединения с `HttpContext.RequestAborted`. Transport не получает `HttpContext` и ASP.NET Core types.

### 14.6. WebTransport streams, datagrams и server feasibility

Предварительная модель WebTransport:

- `NetworkChannel.Reliable` передаётся по надёжному bidirectional stream;
- reliable stream является byte stream, поэтому для восстановления границ `NetworkPacket` требуется прикладное framing (например, длина + packet header + payload); точный формат пока не утверждён;
- `NetworkChannel.Unreliable` передаётся одним WebTransport datagram на пакет;
- потеря, дублирование или изменение порядка datagrams допустимы в соответствии с Unreliable semantics;
- datagram не должен автоматически фрагментироваться движком: payload должен укладываться в эффективный datagram size limit; слишком большой пакет отклоняется или разбивается на прикладном уровне после отдельного решения;
- WebTransport session даёт один engine-level connection; streams/datagrams внутри неё не должны порождать дополнительные `ConnectionId`.

Параметры datagram lifetime/expiration, максимального размера и очередей должны быть частью transport configuration после проверки платформенных лимитов.

**Серверная реализуемость требует отдельной проверки.** Документация Kestrel указывает на реализацию WebTransport draft-02 и отсутствие WebTransport datagrams. В Kestrel также присутствует отдельный experimental switch для WebTransport и HTTP/3 datagrams, но его наличие само по себе не доказывает совместимость полного WebTransport datagram path с актуальным браузерным API. Перед выбором backend нужно проверить конкретную версию ASP.NET Core, wire compatibility и реальный обмен datagrams.

Для текущего localhost-first сценария WebTransport не блокирует разработку: WebSocket уже подтверждён для Reliable delivery. Возвращаться к WebTransport следует при наличии конкретной потребности в Unreliable browser delivery. Браузерный API WebTransport доступен только в secure context, а URL сервера использует HTTPS; для localhost это означает отдельную настройку локального TLS и HTTP/3.

Источники для повторной проверки: [MDN WebTransport API](https://developer.mozilla.org/en-US/docs/Web/API/WebTransport_API), [MDN WebTransport constructor](https://developer.mozilla.org/en-US/docs/Web/API/WebTransport/WebTransport), [Kestrel WebTransport status](https://github.com/dotnet/aspnetcore/blob/main/docs/WebTransport.md), [Kestrel experimental WebTransport/HTTP3 datagrams switch](https://github.com/dotnet/aspnetcore/blob/main/src/Servers/Kestrel/Core/src/KestrelServerOptions.cs).

### 14.7. Ограничения MVP и будущая композиция

В первом vertical slice одна `NetworkSession` использует одну транспортную реализацию. WebSocket и WebTransport проектируются как альтернативные backend; они не агрегируются друг с другом и не запускаются одновременно на одном серверном composition root в рамках текущего этапа.

Возможность будущей композиции из нескольких независимых transport sessions сохраняется. Не добавлять сейчас `CompositeNetworkTransport`, общую маршрутизацию или обязательную поддержку нескольких протоколов на одном сервере.

### 14.8. Предварительный формат сообщений

**WebSocket:**
- одно бинарное WebSocket message соответствует одному `NetworkPacket`;
- текстовые WebSocket messages не принимаются;
- `PacketId` передаётся первыми двумя байтами little-endian, payload сохраняется без изменений;
- channel восстанавливается как `Reliable`;
- WebSocket fragments собираются внутри adapter до публикации полного пакета.

**WebTransport:**
- reliable stream использует отдельное framing, так как это поток байтов, а не message-oriented channel;
- datagram boundaries соответствуют отдельным Unreliable packets;
- точная структура header, byte order, datagram size и stream framing остаются предметом отдельного согласования.

Для обоих backend входящие/исходящие буферы должны быть ограничены. Приём должен применять backpressure там, где transport semantics это допускают; отбрасывание устаревших datagrams должно соответствовать их Unreliable семантике, а не использовать политику reliable stream.

### 14.9. Реализованный WebSocket baseline

`WebSocketTransport` — отдельный `INetworkTransport` backend в `Engine.Networking`:

- исходящий `Connect()` принимает только URI `ws` / `wss` и использует `ClientWebSocket`;
- `Start(null)` запускает клиентский / hosting-owned transport без bind listener; ненулевой `NetworkListenEndpoint` отклоняется;
- `AcceptAsync` получает WebSocket после успешного HTTP Upgrade и публикует inbound connection через существующий `TryAccept()`;
- единственная capability — `Reliable`; `Unreliable` не поддерживается;
- бинарное framing окончательно определено: `[PacketId: UInt16 little-endian][Payload]`, одно полное WebSocket message на один `NetworkPacket`;
- fragments собираются до формирования packet; text, некорректный заголовок, превышение размера сообщения или лимита receive segments закрывают соединение;
- send и receive queues ограничены на каждое соединение; заполненная outbound queue возвращает `false`, заполненная inbound queue создаёт backpressure без отбрасывания сообщения из-за заполнения очереди; закрытие соединения всё ещё может прервать доставку;
- асинхронные send/receive выполняются вне игрового потока; `NetworkSession.Update()` продолжает получать lifecycle и пакеты через прежний polling contract;
- `Disconnect()` пытается выполнить штатное закрытие с timeout; `Stop()` отменяет операции и делает abort без блокирующего ожидания задач.

Серверная интеграция находится в optional проекте `Engine.Hosting.Server.WebSockets`, который ссылается на `Engine.Networking` и `Microsoft.AspNetCore.App`. `UseWebSocketTransport` регистрирует Kestrel route и оставляет HTTP request активным на время соединения. Базовый `Engine.Hosting.Server` и `DedicatedServerHost` не изменены.

`WebSocketTransportOptions` задаёт лимит connection slots (включая closing и completed peers с неполученными lifecycle events), send/receive queue capacity, размер сообщения (64 KiB по умолчанию с header), число receive segments, connect timeout и close timeout. `WebSocketTransportHostingOptions.AllowedOrigins` задаёт необязательный allow-list browser Origin; это не аутентификация.

В `Engine.Tests` добавлена проверка реального локального Kestrel WebSocket handshake и двунаправленного `NetworkPacket` exchange, а также capability, `Start(null)` и URI validation. Дополнительно выполнен ручной Browser WebAssembly smoke test через отдельный `Game.Browser.Integration.Server` process; подробности приведены в следующем подразделе.


### 14.10. Подтверждённый Browser WebAssembly localhost smoke test (17.12.2026)

Ручная проверка выполнена на одной машине и использует следующие компоненты:

| Компонент | Локальная конфигурация |
|---|---|
| Browser integration page | `http://localhost:8090` |
| WebSocket server | Kestrel в отдельном процессе `Game.Browser.Integration.Server`, `http://127.0.0.1:8080` |
| WebSocket route | `/network` |
| Browser client endpoint | `ws://127.0.0.1:8080/network` |
| Browser client transport | `WebSocketTransport` через `ClientWebSocket` в Browser WebAssembly; отдельный JavaScript transport не создаётся |
| Server session | `NetworkSession` с polling loop (`NetworkSession.Update()`) |

Browser game отправляет бинарный пакет с `PacketId = 100` и четырёхбайтовым probe payload. Сервер получает его через `NetworkSession.PacketReceived` и отправляет тот же `NetworkPacket` обратно. Клиент проверяет `PacketId`, `Reliable` channel и неизменность payload. Результат в интерфейсе: `PASS: WebSocket echo received`.

На браузерной стороне `NetworkSession.Update()` вызывается из `BrowserIntegrationGame.OnUpdate`; серверный процесс обновляет сессию отдельным периодическим polling loop. Таким образом подтверждены WASM → `ClientWebSocket` → Kestrel Upgrade → `WebSocketTransport.AcceptAsync` → `NetworkSession` → echo → Browser WASM.

**Границы подтверждения:** это ручной локальный smoke test transport path, не автоматический CI сценарий и не полноценная multiplayer-интеграция. Он не проверяет `DedicatedServerHost`, WSS, внешнюю сеть, NAT traversal, authentication/admission, Game Session, server command ingress или ECS Replication. `WebSocketTransport` предоставляет только Reliable delivery; `Unreliable` остаётся неподдерживаемым и не должен эмулироваться через Reliable.

**Локальный deployment policy:** для текущей разработки и большинства локальных запусков достаточно `ws://` по loopback. Не добавлять TLS/WSS в обязательный путь только ради localhost. При переходе к HTTPS-origin или публичному размещению потребуется WSS и отдельная проверка сертификатов, origin policy и server security.

WebTransport не требуется блокировать текущую работу. Возвращаться к нему следует после появления конкретной потребности в Unreliable browser delivery; его локальная проверка потребует HTTPS/secure context, локального сертификата и HTTP/3. См. [WebTransport API](https://developer.mozilla.org/en-US/docs/Web/API/WebTransport_API).
