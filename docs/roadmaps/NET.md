# ROADMAP NET — сетевая инфраструктура VibeEngine2

**Дата формирования:** 2026-12-15  
**Ветка:** `master`  
**Исходная ревизия:** `0d78d73ccf05eae73bee7947c03ef642e6b16862`  
**Связанный документ:** [Сетевая архитектура](../architecture/NETWORKING.md)  
**Статус:** WebSocket localhost transport подтверждён; Browser WebAssembly → Kestrel используется в реальном BomberMan sample. Архитектурный server-authoritative baseline NET-01–06 реализован; end-to-end MVP и production gates остаются открытыми.  
**Последнее обновление:** 31.12.2026.  
**Проверочные ревизии:** VibeEngine2 `5e57dc106f9168447fa8e064c58c3854c924e9e2`; BomberMan `97e2aba43e196ccc871d1e2423d205ef030ba7e1`.

---

## 1. Цель

Развить существующие сетевые подсистемы VibeEngine2 до полноценной основы для многопользовательских игр разных жанров.

Движок должен позволять разработчику выбрать подходящую модель размещения сервера, не переписывая игровые правила и серверную Simulation:

1. **Player-Hosted / Listen Server:** один из игроков запускает игровое приложение, становится авторитетным сервером и одновременно играет. Остальные игроки подключаются к нему.
2. **Dedicated Server:** авторитетный сервер работает в отдельном headless-процессе через `DedicatedServerHost`. Игроки подключаются как независимые клиенты.

Это два способа размещения одной серверной роли, а не две разные сетевые архитектуры. Обработка команд, авторитетная Simulation, правила валидации и репликация должны быть общими.

**Главный критерий:** разработчик может создать кооперативную игру с игроком-хостом, а затем запустить тот же серверный игровой контур на Dedicated Server без переписывания игровых систем.

## 2. Архитектурные принципы и границы

- Server Authority не означает Dedicated Server. Авторитетный сервер может находиться в отдельном процессе или в Desktop-приложении игрока-хоста.
- Серверный игровой контур должен быть независим от конкретного Host и платформенных сервисов.
- Dedicated Server использует headless Host. Player-Hosted / Listen Server использует Desktop Host и совмещает авторитетную Simulation с локальной презентацией игрока-хоста.
- Локальный ввод игрока-хоста и команды удалённых игроков проходят через общий серверный command ingress и одинаковые правила игрового уровня.
- Локальный игрок-хост может использовать авторитетный World напрямую для презентации. Не требуется создавать вторую клиентскую копию мира только ради симметрии.
- Удалённый клиент не изменяет авторитетное игровое состояние напрямую. Он отправляет игровые намерения/команды и получает authoritative replication.
- Networking предоставляет общие механизмы доставки, протокола и сетевой идентичности. Правила игры, Player ID, игровые сущности и доменные ограничения принадлежат Game.
- Сетевые callbacks не должны произвольно изменять ECS World. Полученные команды и replication operations применяются в контролируемых фазах.
- Базовый `Engine.Runtime` не должен получать обязательную зависимость от Networking.
- Не объединять server-authoritative, peer lockstep, P2P и rollback в один универсальный сетевой цикл. Это разные модели с разными гарантиями.
- Не разрабатывать собственную криптографию. Защита публичных соединений должна опираться на проверенный transport/security stack.

## 3. Исходное состояние

Сверено с `master` VibeEngine2 (`5e57dc1`) и интеграционным игровым проектом [BomberMan](https://github.com/Kostosik/BomberMan) (`97e2aba`) по состоянию на 18.12.2026. BomberMan используется как внешний validation sample, а не как место для дальнейшего развития Engine API.

### 3.1. Уже реализовано в Engine

- `Engine.Networking`: `INetworkTransport`, `LoopbackTransport`, `UdpTransport`, `ReliableNetworkTransport`, `WebSocketTransport`, `NetworkSession`, typed messaging, topology, authority и simulation channels.
- `Engine.Hosting.Server.WebSockets`: отдельный ASP.NET Core/Kestrel adapter для принятия WebSocket connections без зависимости базового Networking от ASP.NET Core.
- `Engine.Networking.Replication`: ECS Network Identity, mapping сущностей, registry сериализуемых компонентов, захват/применение состояния и Spawn/Update/Despawn operations.
- `Engine.Simulations`: `Simulation`, `LockstepCoordinator`, `NetworkLockstep` и `RollbackBuffer`.
- `Engine.Hosting.Server`: headless `DedicatedServerHost` и Content-only Runtime.
- `Engine.Hosting.Desktop`: основа для Desktop приложения, в которое может быть скомпонован Player-Hosted / Listen Server.
- Transport connection lifecycle отделён от локального listen endpoint; WebSocket работает через `Start(null)`.
- WebSocket localhost smoke test через Browser WASM и Kestrel echo подтверждён 17.12.2026; transport и hosting integration tests добавлены в Engine.Tests.

### 3.2. Подтверждение на BomberMan

BomberMan подтверждает, что текущие сетевые transport API пригодны для более полного игрового сценария:

- Browser-клиент использует `WebSocketTransport` / `ClientWebSocket` и подключается к Kestrel endpoint `/network`.
- Сервер обслуживает WebSocket через `Engine.Hosting.Server.WebSockets`, а игровую логику запускает через `DedicatedServerHost`.
- Соединение отделено от допуска в лобби: клиент отправляет `JoinRequest`, сервер отвечает назначением или отказом.
- В игровом протоколе реализованы lobby state, игровые input packets, snapshot broadcast и explosion events.
- Для повторного подключения в самом BomberMan используются opaque reconnect tokens, связанные с PlayerId и сроком ожидания.
- Серверная игровая логика и browser presentation используют разные процессы/слои; browser отображает серверные snapshots и интерполирует движение.

Это подтверждает конкретную реальную интеграцию Browser Client → WebSocket → Kestrel → DedicatedServerHost, но не завершённую multiplayer-систему Engine. Код протокола BomberMan остаётся игровым кодом и не считается готовым общим API.

### 3.3. Не считать готовым по исходному аудиту

Это исторический снимок до NET-01; статус реализованного peer protocol указан отдельно в этапе 2.

- Общий protocol handshake/admission API и выдачу server-side NetworkClientId.
- Общий lifecycle peer/participant и привязку допущенного клиента к участнику игры и его сущностям.
- Универсальную reconnect/resume policy; BomberMan token handshake — частная реализация игры.
- Server command ingress с identity/ownership validation, bounded queues и политикой late/missing/duplicate input.
- Общую server composition для Player-Hosted / Listen Server и Dedicated Server.
- Завершённый authoritative replication lifecycle, автоматическое обнаружение изменений и initial sync для нового клиента.
- Управляемую очередь применения replication operations в согласованной фазе World update.
- Production-level limits, flow control, публичную transport security и наблюдаемость сети.
- Сквозной Listen Server сценарий с локальным игроком-хостом и удалённым клиентом.

### 3.4. Архитектурные выводы из BomberMan

| Наблюдение в игре | Вывод для Engine |
|---|---|
| Join/admission, lobby и reconnect управляются игровым `ServerLobby` и `Program.cs` | Engine нужен reusable peer protocol lifecycle и admission contract, но не игровой Lobby или PlayerSlot |
| GameInputPacketHandler вручную фильтрует packet IDs и преобразует input в команды | Нужен общий контролируемый command ingress; конкретные команды, валидация правил и cooldown принадлежат Game |
| Игра отправляет собственные `BomberManMatchSnapshot`, а не использует готовую автоматическую репликацию компонентов | Текущий Replication API — низкоуровневая основа; не хватает orchestration, lifecycle, initial sync и scheduling. Игровые DTO snapshots должны оставаться допустимой альтернативой |
| Клиент самостоятельно хранит предыдущие/текущие позиции и интерполирует снимки | Нужны общие механизмы client presentation/interpolation только после уточнения scope; не переносить game-specific render state в authoritative Simulation |
| Server timeout, lobby roster и reconnect identity объединены игровыми правилами | Engine должен предоставлять lifecycle hooks и bounded timeout primitives, но не определять, что означает исключение игрока из конкретного матча |

Основной принцип остаётся неизменным: Engine предоставляет transport/protocol/session/replication mechanisms; Game определяет lobby policy, PlayerId, команды, сущности, ownership rules и содержание реплицируемого состояния.

### 3.5. Текущие архитектурные ограничения

- `NetworkSession.Update()` обслуживает сеть через polling.
- `NetworkSession.Connect()` начинает транспортное подключение; успешный transport result при Update не является protocol admission.
- `NetworkConfiguration` рассчитана на известные заранее узлы; discovery и matchmaking отсутствуют.
- `FixedNetworkAuthority` не заменяет admission, authentication и ownership validation.
- `NetworkCommandChannel` передаёт `ICommand` batches, но не проверяет полномочия и не задаёт серверную политику применения.
- `NetworkLockstep` ожидает batch каждого участника и не подходит как обязательный серверный цикл для обычной client-server игры.
- `RollbackBuffer` сохраняет ECS World, а не полное состояние Simulation.
- NET-06 предоставляет per-client lifecycle и полный snapshot flow; delta replication и interest management отсутствуют.
- В NET-02 добавлены bounded ACK/reorder/ready buffers, pending sends и retransmit limits; adaptive congestion control для UDP, per-peer rate limiting и production security остаются открытыми.
- Существует транзитивная зависимость `Engine.Runtime -> Engine.Simulations -> Engine.Networking` из-за размещения `NetworkLockstep` в `Engine.Simulations`; её архитектурное решение остаётся отдельной задачей.

Подробное описание существующих контрактов находится в [NETWORKING.md](../architecture/NETWORKING.md) и API-документах Networking, Replication и Simulation.

## 4. Этапы реализации

Статусы: **[x] Завершено**, **[~] Частично подтверждено**, **[ ] Не начато**.  
Статус документации или отдельного probe не означает готовность полноценного игрового сценария.

## Этап 0. Архитектурная основа

**Цель:** зафиксировать существующие механизмы, целевую модель и границы ответственности до изменения API.

- [x] Провести аудит текущих Networking, Replication, Simulation и Hosting.
- [x] Зафиксировать текущие ограничения и целевую Server-Authoritative Client–Server модель.
- [x] Разделить Dedicated Server и Player-Hosted / Listen Server как два способа размещения одной серверной роли.
- [x] Зафиксировать требование общего command ingress для локального игрока-хоста и удалённых клиентов.
- [x] Создать [архитектурный документ NETWORKING.md](../architecture/NETWORKING.md).
- [ ] Закрыть оставшиеся архитектурные решения из раздела 5 до закрепления новых публичных API.

**Критерий завершения:** целевая модель согласована; открытые решения перечислены, а не скрыты внутри предположений реализации.

## Этап 1. Выбор транспортной основы и протокольных требований

**Цель:** принять решение о transport/security stack и определить минимальный protocol envelope до разработки новых сетевых API.

### Задачи

1.1. Сравнить два направления: развитие текущего UDP + `ReliableNetworkTransport` и интеграция готового transport stack. Оценить поддерживаемые платформы, лицензирование, поддержку NAT/MTU, надёжность, безопасность, диагностику и стоимость сопровождения.

1.2. Определить требования к протоколу: protocol version, game/application compatibility, message kind, bounded message size, сериализация и правила отклонения неизвестных/некорректных сообщений.

1.3. Разделить транспортное подключение, protocol negotiation, authentication/admission и присоединение к Game Session. Успешный transport connect не должен автоматически означать допуск в игру.

1.4. Определить обязательные меры защиты публичных соединений: peer authentication, integrity, confidentiality, replay protection, rate limits и безопасная обработка недоверенных данных.

1.5. Зафиксировать, какие гарантии предоставляет транспорт, а какие требуют прикладного ответа/подтверждения.

1.6. Зафиксировать независимый от provider transport connection lifecycle: исходящий Connect начинает Connecting, подтверждение/отказ приходит асинхронно, входящее соединение считается принятым только после transport-level establishment. Состояния transport не смешивать с protocol admission и Game Session membership. См. [NETWORK_CONNECTION_LIFECYCLE.md](../architecture/NETWORK_CONNECTION_LIFECYCLE.md).

### Принятое решение: браузерные transport backend (17–18.12.2026)

Целевой сетевой маршрут первого browser baseline: **Browser Client → Dedicated Server**.

1. **WebSocket** — основной backend для localhost-first сценария. Browser WASM использует `WebSocketTransport` / `ClientWebSocket`; сервер принимает соединения через отдельный Kestrel adapter. Для одной машины используется `ws://localhost` / `ws://127.0.0.1`.
2. **WebSocket browser path подтверждён двумя уровнями.** 17.12.2026 интеграционный проект Engine обменялся бинарным `NetworkPacket` с Kestrel echo server. 18.12.2026 BomberMan использует тот же транспорт в реальной игре с lobby, server input и snapshots. Это ручное подтверждение конкретных интеграций, а не автоматический multiplayer E2E движка.
3. **WSS** требуется для размещения за HTTPS-origin и публичного защищённого доступа. TLS, сертификаты, reverse proxy, Origin policy и deployment security не входят в подтверждение localhost сценария.
4. **WebTransport** остаётся альтернативным backend для ситуации, когда browser game потребует Unreliable datagrams наряду с Reliable streams. Его server feasibility и совместимость datagrams не подтверждены. Не реализовывать WebTransport только ради симметрии transport API.
5. Существующие UDP и `ReliableNetworkTransport` сохраняются. LiteNetLib не добавляется в текущий MVP.
6. Одна `NetworkSession` использует одну транспортную реализацию в текущем baseline. WebSocket и WebTransport — альтернативные backend, а не автоматически объединяемые каналы. Одновременное обслуживание подключений разных backend через одну составную транспортную реализацию запланировано в этапе 11.

Для localhost-first multiplayer WebSocket считается достаточной отправной точкой для Reliable сообщений. Переход к WebTransport определяется потребностью конкретной игры в Unreliable browser delivery.

### Подтверждение реальной игры BomberMan (18.12.2026)

В актуальном игровом проекте:

- Browser-клиент создаёт `NetworkSession(new WebSocketTransport())` и подключается к серверу.
- Сервер использует `WebSocketTransport` и `UseWebSocketTransport("/network", ...)`.
- `NetworkSession.PacketReceived` используется как транспортная граница для игровых protocol handlers.
- Клиент отправляет JoinRequest; сервер возвращает PlayerAssigned либо JoinRejected.
- Во время матча сервер принимает игровое направление/действия, выполняет authoritative Simulation и отправляет сериализованные snapshots.
- В браузере snapshots обновляют presentation state и интерполируются при рендеринге.

**Что это подтверждает:** Browser WASM ClientWebSocket, Kestrel transport adapter и базовый реальный игровой exchange работают в одной интеграции.

**Что это не подтверждает:** reusable Engine admission API, универсальные Player/Participant lifecycle, ownership validation, Engine ReplicationChannel orchestration, Listen Server, WSS/public hosting, NAT traversal и устойчивость под нагрузкой.

Reconnect tokens, lobby, PlayerId, match snapshot DTO и правила disconnect timeout в BomberMan не переносить в Engine как готовые игровые abstractions. Они являются материалом для выделения нейтральных contracts.

**Результат:** Browser WebSocket baseline для localhost больше не блокирует переход к protocol/session архитектуре. Следующие этапы — общий peer lifecycle/admission, затем participant/ownership и server command ingress.

## Этап 2. Peer Protocol Lifecycle и Admission

**Цель:** отличить открытое транспортное соединение от клиента, которому разрешено участвовать в игре.

### Задачи

2.1. Спроектировать lifecycle верхнего протокола поверх текущего transport connection. Не подменять им без необходимости существующий `NetworkConnectionState`.

2.2. Реализовать handshake с согласованием версии протокола и совместимости игры/приложения.

2.3. Ввести результат admission: accept/reject с кодом причины и безопасной обработкой отказа.

2.4. Назначать серверный `NetworkClientId` только после успешного admission. Он отличается от локального `ConnectionId`, `NetworkNodeId`, игрового `PlayerId` и `NetworkEntityId`.

2.5. Запретить игровые команды и replication до допуска клиента. Сообщения до admission должны ограничиваться протоколом подключения.

2.6. Определить timeout, heartbeat, orderly disconnect, unexpected disconnect и очистку protocol state.

2.7. Проверить повторные handshake, дублированные сообщения, некорректную версию, отказ admission и потерю соединения.

**Критерий завершения:** сервер может принять или отклонить peer, выдать уникальный временный NetworkClientId и гарантированно не пропускать игровые сообщения до admission.

**NET-01 — завершён и интегрирован в master (20.12.2026, [PR #14](https://github.com/Kostosik/VibeEngine2/pull/14)).** Пункты 2.1–2.7 реализованы как опциональный protocol mode существующей NetworkSession, не как Game Session. Введены независимые состояния peer, точная проверка protocol/application identity, bounded admission data и политика допуска, временный server-issued ID (резервация до Ack, публичная выдача после локального admission), общий фильтр прикладного обмена, запуск initial replication после готовности, heartbeat, timeout и Close/CloseAck. Raw-режим сохранён.

Проверено: Debian 13 / .NET 8.0.428; 155/155 тестов (Networking + NetworkLockstep — 146, включая 8 новых интеграционных проверок на UDP с reliable wrapper и WebSocket/Kestrel; Dedicated Server — 9). Регрессионные тесты перед интеграцией пройдены на обновлённой ветке `28b77abd4f685981bdc0289c9583968595a6fa26`; дерево merge-коммита `d50322bc79a7ff24b39c3235324f861827f37218` идентично протестированному. Тесты Dedicated Server подтверждают отсутствие регрессий headless host, но не сквозную игровую интеграцию NET-01 с ним.

Контракты и способы использования зафиксированы в [Networking API](../API/Networking.md) и [NETWORKING.md](../architecture/NETWORKING.md). Не считать проверенными browser WASM в protocol mode, WSS/public security, потери/перегрузку внешней сети и Game Session membership/reconnect policy. Изменения не добавляют прямую зависимость Runtime от Networking; существующая транзитивная зависимость через Simulations остаётся отдельной задачей.

## Этап 3. Надёжность, ограничения и безопасность транспорта

**Цель:** сделать выбранную транспортную основу предсказуемой при потерях, задержках и некорректном сетевом трафике.

### Задачи

3.1. Исправить порядок ACK и приёма: пакет не должен подтверждаться как принятый, если он не помещён в доступный bounded receive buffer.

3.2. Ввести явные лимиты на pending sends, receive queues, reorder buffers, число peer и объём памяти на соединение.

3.3. Определить ограниченную политику retransmit, timeout и окончательного disconnect. Повторная отправка не должна быть бесконечной.

3.4. Реализовать или интегрировать heartbeat и обнаружение недоступного peer.

3.5. Определить flow/congestion control и реакцию на перегрузку.

3.6. Установить максимальные размеры сообщений и безопасный packet budget с учётом MTU. Отдельно решить, нужна ли фрагментация/сборка больших сообщений или они должны разбиваться на прикладные блоки.

3.7. Валидировать длины, типы, sequence numbers и сериализованные данные до выделения крупных буферов и передачи данных игровому коду.

3.8. Добавить защиту от чрезмерной частоты сообщений и исчерпания ресурсов одним peer.

3.9. Провести целевые проверки потери, дублирования, переупорядочивания, заполнения буферов, timeout и disconnect.

**Критерий завершения:** очереди и память ограничены, доставка имеет документированные гарантии, peer корректно отключается при нарушении лимитов или потере связи. Для публичного multiplayer обязательно применён выбранный защищённый transport/security stack.

### NET-02: Transport Reliability — завершён и интегрирован в master (21.12.2026)

Ветка: `feature/net-02-transport-reliability`; интеграция [PR #19](https://github.com/Kostosik/VibeEngine2/pull/19). Проверенная обновлённая ветка: [`910a78e2b18950738a27b88e236a80afb7bffc2b`](https://github.com/Kostosik/VibeEngine2/commit/910a78e2b18950738a27b88e236a80afb7bffc2b). Merge-коммит master: [`3a953c81ede29486f66f104d0bd5b4cb361e69f2`](https://github.com/Kostosik/VibeEngine2/commit/3a953c81ede29486f66f104d0bd5b4cb361e69f2); его git tree `6f1a42262f6dc9670b5bbf97c82cb7f4216b7122` идентичен проверенной ветке.

| Пункт | Результат NET-02 |
|---|---|
| 3.1 | ACK только после сохранения или для ранее принятого sequence; ordered delivery и bounded windows. |
| 3.2 | Ограничения pending, reorder, ready queues, размеров, connection slots, per-peer/global payload budgets. |
| 3.3 | Ограниченные retries/backoff/absolute deadline; закрытие соединения при необратимом разрыве ordered stream, освобождение ресурсов и локальный disconnect. |
| 3.4 | NET-01 heartbeat сохранён; один отложенный Pong при временном backpressure, без продления deadline; отзыв admission/ClientId и новый ID при reconnect подтверждены. |
| 3.5 | Bounded send window, отказ Send при перегрузке, WebSocket/TCP backpressure; полноценный adaptive congestion control собственного UDP не реализован. |
| 3.6 | UDP payload budget 1200 байт с engine framing по умолчанию (1181 Unreliable / 1160 Reliable прикладных байт); WebSocket 64 KiB вместе с header. Без engine fragmentation/reassembly. |
| 3.7 | Проверка transport/control envelope, размеров, типов и sequences до сохранения данных. Полный аудит прикладных сериализаторов не проведён. |
| 3.8 | Bounded polling, per-peer queues, connection capacity и WebSocket segment limit/fair reads; полноценной per-peer rate limiting и host-level DoS protection нет. |
| 3.9 | Автоматические unit/integration проверки потерь, дубликатов, reorder, backpressure, timeout, disconnect, admission/reconnect и initial replication. |

**Интеграционная проверка 21.12.2026:** Debian 13, .NET SDK 8.0.428, Release; после обновления относительно master `a02787533c7e0bdab8bd0a8379152f236780f129` успешно выполнены целевая сборка и регрессия 185/185: Networking 135, Replication 34, NetworkLockstep 7, Dedicated Server 9. После merge повторный прогон на идентичном дереве с ранее собранными DLL (без пересборки) — 185/185. Включены реальные localhost UDP/reliable и WebSocket/Kestrel, а также детерминированные loss/reorder/timeout проверки. Dedicated Server тесты подтверждают отсутствие регрессий host, не сквозной игровой сценарий. Полная Windows-сборка и browser WASM с новой реализацией не проверялись в рамках этой интеграции.

**Архитектурное решение:** сохранить INetworkTransport и существующее разделение transport/protocol/replication; новые Runtime/Hosting dependencies не требуются. Полный initial sync пока отправляется одним burst; при отклонённом Spawn соединение прекращается, а не остаётся допущенным с заведомо неполной репликой.

**Граница готовности:** NET-02 завершает согласованный localhost/trusted-network baseline, но не закрывает весь production security gate этапа 3. Перед публичным deployment отдельно требуется защищённый transport stack/authentication, per-peer rate limits, проверка прикладного deserialization/command ingress, host resource limits и проверка в условиях внешней сети. Browser WASM с новой реализацией, WSS, длительная нагрузка и полномасштабный multiplayer не проверены. Streaming initial sync и очистка принадлежащих потоку реплик реализованы в NET-06; атомарная замена всего World не заявляется.

Контракты: [Networking API](../API/Networking.md), [Networking Replication API](../API/Networking-Replication.md), [NETWORKING.md](../architecture/NETWORKING.md).

## Этап 4. Общая Server Composition для разных Host (NET-03)

**Статус: [~] архитектурная основа реализована; Desktop Listen Server требует фактического запуска.**

**Цель:** сделать серверную игровую композицию независимой от того, где размещён Server.

### Задачи

4.1. Скомпоновать серверный контур на уровне приложения: NetworkSession/transport, protocol lifecycle, command ingress, authoritative Simulation и replication.

4.2. Не добавлять Networking в базовый `Engine.Runtime` и не заставлять `DedicatedServerHost` знать о Game Session или игровых правилах.

4.3. Проверить запуск одной и той же серверной композиции из Desktop-приложения в режиме Listen Server.

4.4. Проверить запуск той же серверной композиции через `DedicatedServerHost` без Graphics, Input, Camera, Audio и окна.

4.5. Зафиксировать, какие части composition повторяются настолько, чтобы оправдать отдельный reusable adapter/hosting layer. Не вводить новый Host API до появления подтверждённого повторного использования.

4.6. Описать владение ресурсами и порядок shutdown для обоих режимов.

4.7. Отдельно оценить вынос `NetworkLockstep` из `Engine.Simulations` в integration project, чтобы базовая Simulation не тянула Networking транзитивно. Сам перенос не должен блокировать первый server-authoritative MVP, если нет прямой необходимости.

**Критерий завершения:** одинаковые серверные игровые системы и правила могут запускаться как в Player-Hosted / Listen Server, так и в Dedicated Server composition без изменений игрового кода.

### Результат NET-03 (24.12.2026)

Проверенная ревизия: `2391560011dcd72e57ca9f082ace019926e165f3` (master).

- `EngineGame.OnAfterFixedUpdate(SimulationTime)` — универсальный hook после успешного фиксированного шага, без новых сетевых зависимостей Runtime.
- `Engine.Tests/Networking/Server/ServerCompositionTests.cs` — интеграционный прототип композиции на уровне приложения: единый polling NetworkSession, admission, локальные и удалённые команды через Simulation.Submit, публикация состояния после fixed step с отдельной периодичностью, один захват на сущность для получателей.
- DedicatedServerHost проверен тестом выполнения Simulation и shutdown без Graphics/Input/Camera/Audio. Полный сетевой обмен внутри реального Host и фактический Desktop Listen Server не подтверждены; сетевые сценарии проверены отдельно через Loopback.
- Приложение владеет композицией, композиция — каналами, синхронизатором и NetworkSession, сессия — транспортом; Host владеет Runtime и World. Сетевые ресурсы освобождаются до Runtime. Проверены повторный Dispose, освобождение endpoint и ошибка запуска.
- Публичный ServerComposition API и новый проект не вводятся до подтверждения повторного использования после Game Session и Command Ingress. Перенос NetworkLockstep отложен; существующая транзитивная зависимость сохраняется.
- Целевые локальные тесты NET-03.1–03.6 успешны по сообщению разработчика; независимое ревью исходников выполнено. Полная Release-регрессия и измерения производительности не подтверждены. Статически выявлены аллокации RemoveBefore, неограниченное накопление batches, повторная сериализация для получателей и пиковая нагрузка initial sync; решения относятся к этапам 6, 7 и 10. Ошибка отправки в прототипе завершает цикл; production policy не реализована.

**Оставшиеся проверки:** 4.3 — запуск Desktop Listen Server; полная целевая регрессия и последующая сквозная проверка обоих Host. Архитектурная часть NET-03 не блокирует начало разработки небольшой MMO; это не означает готовность production multiplayer или полное закрытие этапа 4.

## Этап 5. Game Session, участники и ownership

**NET-04 — завершён (READY WITH LIMITATIONS), интегрирован 24.12.2026 через [PR #31](https://github.com/Kostosik/VibeEngine2/pull/31).** Проверенная ревизия `53a375af976ae1c98fce0efd1d96caec37cd97ac`, merge `7c8f0ea3a1e3c9de528e124e6352a2c2e7a3666f`; сравнение деревьев не выявило изменений. Локальные тесты прошли по подтверждению разработчика; повторное независимое ревью подтвердило устранение блокирующих дефектов. Повторный запуск не выполнялся.

Реализованы GameSession, ParticipantId (доменный PlayerId остаётся в Game), membership, ownership с очисткой при уничтожении Entity и инвалидацией при восстановлении World, явный авторизованный Resume, fail-closed admission и manual initial sync с версией привязки. См. [Game Sessions API](../API/Networking-GameSessions.md).

Ограничения: Game определяет authentication, retention и правила команд; ownership не заменяет authority или command authorization. Initial sync остаётся burst без подтверждения применения клиентом; полный replica lifecycle, interest, публичная безопасность, реальные Desktop/Browser E2E и измерения производительности не подтверждены этим этапом. NET-04 закрывает архитектурную основу membership/ownership; следующий этап — NET-05 (этап 6), отдельно согласуемый.

**Цель:** формализовать связь между допущенным сетевым клиентом и игровым участником, не смешивая транспортную и игровую идентичность.

### Задачи

5.1. Определить границу Game Session: логический экземпляр игры, его lifecycle, участников и завершение. Отдельно решить, какие общие механизмы предоставляет Engine, а какие правила и операции остаются у Game/приложения.

5.2. Зафиксировать модель идентификаторов: `ConnectionId`, `NetworkNodeId`, `NetworkClientId`, `PlayerId` и `NetworkEntityId`.

5.3. Реализовать явную связь admitted client → connection → game participant → owned entities. Не считать NetworkEntityId удостоверением клиента или доказательством ownership.

5.4. Определить создание и удаление игрового участника через контракт между инфраструктурой и Game. Engine не должен самостоятельно создавать игровой Player или задавать правила персонажа.

5.5. Разделить Server Authority и client ownership. Сервер определяет окончательное состояние; ownership ограничивает допустимые намерения конкретного клиента.

5.6. Определить поведение при отказе Game Session в присоединении, disconnect, повторном подключении и завершении игры.

5.7. Для первого MVP использовать временную NetworkClientId. Внешние аккаунты и платформенные identity providers подключать через заменяемый admission/authentication adapter, а не делать обязательной зависимостью Networking.

**Критерий завершения:** сервер может однозначно определить, какой admitted client отправил команду, к какому игровому участнику он привязан и какие действия этому участнику разрешены.

## Этап 6. Server Command Ingress и Simulation Tick

**Цель:** безопасно и предсказуемо передавать игровые намерения в авторитетную Simulation.

### Задачи

6.1. Определить модель сетевого игрового ввода: input frames по Tick, типизированные игровые команды или их комбинация. Выбор должен учитывать жанры, детерминизм, частоту сообщений и требования к bandwidth.

6.2. Ввести входную очередь с привязкой к peer/client identity, sequence и при необходимости server/client Tick.

6.3. Реализовать pipeline: protocol/admission validation → identity/ownership validation → Game command validation → bounded queue → Simulation.FixedUpdate.

6.4. Сетевой callback не должен изменять ECS World или запускать игровые правила непосредственно.

6.5. Локальный ввод Player-Hosted хоста должен поступать в тот же command ingress и проходить те же игровые проверки. Не отправлять локальный ввод через искусственное сетевое loopback-соединение без реальной необходимости.

6.6. Серверная Simulation продолжает fixed ticks без ожидания пакета от каждого клиента. Определить политику missing, late, duplicate и invalid input.

6.7. Ограничить частоту и объём команд от каждого peer; отклонение недопустимого ввода не должно останавливать Simulation.

6.8. Не использовать `NetworkLockstep` как обязательную основу этой модели.

**Критерий завершения:** локальный игрок-хост и удалённые клиенты управляют своими игровыми объектами через общий серверный pipeline; потеря или опоздание ввода одного peer не блокирует серверный Tick и других игроков.

**NET-05 — архитектурно завершён (READY WITH LIMITATIONS, 24.12.2026).** Статически проверенная ревизия master: [`4561c0384b5caab0f611f1e27c86b5c4749a97e3`](https://github.com/Kostosik/VibeEngine2/commit/4561c0384b5caab0f611f1e27c86b5c4749a97e3). Разработчик подтвердил успешные локальные тесты; независимый повторный запуск не выполнялся, точное число тестов не предоставлено.

- Типизированные команды, отдельный registry разрешённых сетевых типов, NetworkCommandEnvelope (Sequence, TargetTick), ограничения размера и количества команд, индивидуальный и глобальный packet/byte rate limit до десериализации.
- ServerCommandIngress: общий локальный/удалённый путь, доверенный ParticipantId/BindingVersion, ограниченная кольцевая очередь, атомарный приём batch, отклонение поздних, слишком ранних и повторных команд. Отсутствующий ввод не задерживает Tick.
- Guarded Dispatch проверяет membership, binding, версию восстановления World и обязательную Game authorization непосредственно перед обработчиком. Ownership и игровые правила проверяет Game. Disconnect удаляет pending state; World restore очищает pending state и инвалидирует уже переданные команды, сохраняя sequence.
- Интеграционный прототип ServerCompositionTests использует Runtime.Commands, OnFixedUpdate и OnAfterFixedUpdate; публичный ServerComposition API не введён. NetworkLockstep сохранён независимо.
- NET-05 снят как архитектурный блокер начала разработки MMO. Реальные Desktop/Browser/Dedicated E2E, полный replication lifecycle, синхронизация клиентских Tick, fairness, диагностика, публичная безопасность и нагрузка полного серверного цикла остаются открытыми. Десериализаторы/конструкторы зарегистрированных команд должны безопасно обрабатывать недоверенные данные; произвольные исключения пользовательского кода не изолируются.

**Производительность (локальный Release benchmark, .NET 8.0.34, 16 логических процессоров):** после прогрева устранено 128 Б на команду. При 1000 команд/Tick (500 локальных участников) аллокации снизились с 128040 до 40 Б/Tick (99,97%), время 68,66–69,06 мкс/Tick после оптимизации. При 100/400 командах также 40 Б/Tick; время 58,99–66,50 / 124,74–159,69 мкс. Plain Dispatch: 100/1000/10000 команд — 3,13/30,45/186,32 мкс, 0 Б/Tick. Сравнительного baseline Plain Dispatch до оптимизации нет; ускорение CPU не гарантируется. Замер не включает transport, JSON, реальные игровые проверки, Physics и Replication. Guard storage сохраняет достигнутую capacity.

## Этап 7. Authoritative Replication

**Цель:** обеспечить управляемую доставку авторитетного состояния от сервера к удалённым клиентам.

### Задачи

7.1. Определить минимальный replication lifecycle: начальное состояние, Spawn, Update, Despawn и удаление/сброс replica при disconnect.

7.2. Использовать существующий `ReplicationStateService` и registry компонентов как исходную основу. Не вводить delta compression до работающего полного snapshot flow.

7.3. Добавить серверный orchestration для выбора клиентов-получателей и отправки актуальных изменений. Для первого MVP допустима одна общая видимость всем участникам.

7.4. Реализовать initial sync для уже существующих сущностей при присоединении нового клиента.

7.5. Вводить sequence/tick/version для определения устаревших, повторных и пропущенных обновлений там, где это требуется выбранным replication protocol.

7.6. Принимать replication operations в очередь и применять их в согласованной фазе Client World update, а не произвольно внутри `NetworkSession.PacketReceived`.

7.7. Подтвердить, что клиент принимает authoritative replication только от допущенного сервера/peer с нужной authority, а удалённый клиент не может отправлять authoritative component updates.

7.8. Сохранить одинаковую модель удалённых клиентов для Listen Server и Dedicated Server.

**Критерий завершения:** удалённый клиент получает начальное состояние и последующие Spawn/Update/Despawn, корректно применяет их к своему replica World и не может подменить авторитетное состояние сервера.

### Результат NET-06 (25.12.2026)

Проверенная ревизия master: `81fb57272199e592c8bfb76f948313d2075cf4cf`. Статус: READY WITH LIMITATIONS; архитектурный блокер начала небольшой MMO снят.

- ServerReplicationService захватывает завершённый simulation tick один раз, публикует полное состояние с per-peer lifecycle и ограниченными бюджетами. Initial snapshot имеет Begin/End и подтверждение применения SnapshotApplied; после подтверждения выполняется catch-up к актуальному кадру.
- ClientReplicationService принимает ограниченную очередь пакетов и применяет их вне сетевого callback. Epoch, sequence, tick, admission и binding version защищают lifecycle; ошибки, disconnect и restore инвалидируют поток и очищают принадлежащие ему реплики.
- ServerReplicationChannel и ClientReplicationChannel используют Reliable PacketId 5. Старый ReplicationChannel и PacketId 3 выведены из эксплуатации. Интеграция проверялась в ServerCompositionTests, loopback и UDP; устаревший сетевой сценарий Game.Sandbox удалён.
- Оптимизации: повторное использование serialization buffer, Apply Workspace и Prepared Components, кэш encoded state на кадр, однопроходная валидация и ограниченный lookup зарегистрированных UTF-8 IDs.
- Локальные регрессионные тесты Release подтверждены разработчиком (Networking, ECS, Serialization, Runtime, World); точное число тестов и отдельный результат полной сборки не предоставлены. Независимый повторный запуск не выполнялся.

**Финальный benchmark:** .NET 8.0.34, 16 logical processors, 9 samples; три компонента на сущность, 108 B/packet.

| Сценарий | Baseline, мс | Финал, мс | Baseline, B/op | Финал, B/op |
|---|---:|---:|---:|---:|
| Capture 10 000 | 14.251 | 9.640 | 14363439 | 3483475 |
| Publish 1 000 × 100 peers | 15.496 | 6.802 | 13600337 | 13743342 |
| Initial Snapshot 10 000 | 6.932 | 6.460 | 8000209 | 3200104 |
| Live Update 10 000 | 6.150 | 5.646 | 8000209 | 3200104 |

Client Apply: 320 B/entity вместо 800 (−60%). Live Update 10 000: диапазон 5.599–7.800 мс; ориентир 5 мс не достигнут. Initial Snapshot 1 000: медиана 1.605 мс, диапазон 0.636–1.749 мс; измерения нестабильны. Benchmark исключает реальный transport и enqueue; не является оценкой production throughput. Browser WASM отдельно не измерялся.

**Ограничения:** full-state replication без delta, compression, per-client spatial interest, interpolation/prediction; бюджеты encoded bytes не равны полному heap footprint. Registry не поддерживает конкурентное изменение регистраций. Полная Desktop/Browser игровая композиция, публичная безопасность и нагрузочная проверка остаются открытыми.


### Результат NET-06.1 — Replication Backpressure & Peer Isolation (31.12.2026)

**Статус:** реализация BP-01–BP-04 завершена; интеграция в master выполнена с ограничениями (READY WITH LIMITATIONS). BP-05: автоматические проверки и benchmark пройдены, реальная проверка Windows Desktop Client и графического Listen Server остаётся открытой.

- BP-01: отказ транспорта принять пакет — временный backpressure, не terminal fault. Sequence и курсор продвигаются только после принятия пакета; отклонённая отправка может быть повторена.
- BP-02: публикации и их таймауты независимы для каждого peer; медленный участник не удерживает глобальный барьер. Кадр и encoded cache могут совместно использоваться несколькими peers.
- BP-03: независимый initial sync с сохранением `MaxConcurrentInitialSyncs`; общий бюджет `MaxRetainedFrameBytes` учитывает уникальные encoded frames (включая последний). При превышении освобождается старейший удерживаемый кадр, кроме последнего; удерживающие его peers переходят в Faulted.
- BP-04: первичная причина `ReplicationPeerFaultReason` сохраняется до удаления состояния. `ServerReplicationChannel.PeerFaulted` / `ServerComposition.PeerFaulted` передают структурированное уведомление после очистки и запроса disconnect, если он необходим; исключения подписчиков изолированы. `GetMetrics()` / `GetReplicationMetrics()` предоставляют счётчики отклонённых попыток, terminal faults по причинам и текущие gauges. Способ логирования определяет приложение; Game.Sandbox пишет причину replication fault в консоль. Restore во время отправки классифицируется как WorldRestored независимо от принятия пакета.
- Протокол, transport architecture и модель потоков не изменены. Engine.Runtime не получил обязательную зависимость от Networking.

**Интеграция:** [PR #34](https://github.com/Kostosik/VibeEngine2/pull/34). Согласованный SHA `89535a9bdd7d7e2b8fb5ff5654f9af35e8fc8b6e`; проверенный SHA после обновления относительно master `c0f6585bcb0b14e8cf9ff1387a4556204a5384db`; merge SHA `8229a7303b7de552683ff8f29cf7cdf27881f2d6`. Дерево merge совпадает с проверенным деревом `e8e1eb3125f29009c1fbbd323aba46fb123df3b2`.

**Проверки:** облачный Debian 13, .NET SDK 8.0.428, runtime 8.0.34. Целевая Release-сборка Engine.Tests (включая Game.Sandbox и Networking/Replication/Composition) успешна; фильтр `Engine.Tests.Networking` — 335/335, 0 ошибок, 0 пропущенных. После merge на идентичном дереве Replication и ServerCompositionTests — 120/120, 0 ошибок, 0 пропущенных. Сборка Engine.Benchmarks Release — 0 ошибок. Это целевые Linux-проверки, не полная Windows/Browser сборка.

**Replication Performance Benchmark:** baseline до NET-06.1 `41286af5dd398e22ac5e9b7f0f3358e46b6e53b6` (два сохранённых прогона); итоговый проверенный SHA выше; .NET 8.0.34, 9 logical processors, 9 samples. Диапазон baseline в таблице — медианы двух прогонов.

| Сценарий | Baseline, мс/op | NET-06.1, мс/op | Baseline, B/op | NET-06.1, B/op |
|---|---:|---:|---:|---:|
| Capture 10 000 | 10.318–11.753 | 10.266 | 3483225–3483270 | 3483226 |
| Publish 1 000 × 100 peers | 10.229–10.904 | 11.386 | 13743648–13743649 | 13743637 |
| Initial Snapshot 10 000 | 8.547–9.627 | 10.048 | 3200197 | 3200197 |
| Live Update 10 000 | 7.245–8.226 | 7.253 | 3200197 | 3200197 |

Аллокации практически неизменны; диапазоны времени отдельных samples перекрываются (Publish 1 000 × 100: baseline 8.624–15.934 мс, итог 10.802–15.953 мс). Существенной воспроизводимой регрессии не выявлено; небольшое отличие медиан не подтверждает ускорение или замедление на production. Benchmark не измеряет transport throughput под реальной нагрузкой.

**Предшествующая headless-проверка BP-05:** Dedicated Server + два удалённых клиента через Reliable UDP — при остановке Update одного клиента на 6 с второй продолжал получать tick 10 → 130; медленный после возобновления дошёл до tick 150. Headless-эквивалент Listen Server (локальный участник и два удалённых клиента) восстановился после 3 с остановки одного клиента. При длительной остановке подтверждён HeartbeatTimeout с сохранением Ready у быстрого peer. Эти проверки проводились до финального исправления классификации WorldRestored и не заменяют реальный Windows/Desktop GUI smoke.

**Оставшиеся ограничения:** бюджет учитывает serialized/encoded bytes, а не точное managed memory; timeouts и transport limits по-прежнему могут завершить соединение при длительной остановке клиента. Требуется завершить BP-05 реальным длительным перемещением окна Windows Desktop Client, проверить Dedicated Server с двумя Desktop Client и графический Listen Server. Исправление оконного цикла Windows, отдельный networking thread, автоматический reconnect, delta, interest management, prediction/interpolation и изменение packet format вне NET-06.1. После условной интеграции вернуться к финальной проверке NET-09 по отдельному согласованию.

## Этап 8. End-to-End MVP: Player-Hosted / Listen Server

**Цель:** подтвердить пользовательский сценарий кооперативной игры, где один из игроков является хостом.

### Сценарий

8.1. Игрок запускает Desktop-игру и создаёт сессию как хост.

8.2. Хостовая композиция запускает серверный сетевой контур и авторитетную Simulation; локальный игрок играет в том же процессе и использует авторитетный World.

8.3. Второй игрок подключается как удалённый клиент, проходит handshake/admission и присоединяется к Game Session.

8.4. Хост и удалённый игрок управляют своими игровыми объектами. Ввод обоих проходит общий command ingress.

8.5. Клиенты видят авторитетное состояние друг друга через replication. Хостовая презентация использует локальный authoritative World.

8.6. Отключение удалённого клиента очищает только его connection, participant и ownership state.

8.7. Позднее подключение получает начальное состояние уже существующих участников.

8.8. Завершение приложения-хоста корректно закрывает Game Session и подключения.

**Критерий завершения:** рабочая простая кооперативная игра с игроком-хостом и хотя бы одним удалённым игроком. Это первый обязательный end-to-end сценарий для проверки Player-Hosted архитектуры.

## Этап 9. End-to-End MVP: Dedicated Server

**Цель:** подтвердить, что тот же серверный игровой контур работает без локального игрока и без Desktop.

### Сценарий

9.1. Тестовая Game запускается в отдельном процессе через `DedicatedServerHost`.

9.2. Не менее двух независимых Desktop Clients проходят handshake/admission и присоединяются к одной Game Session.

9.3. Клиенты отправляют намерения, сервер валидирует и применяет их в общей Simulation, а затем отправляет authoritative replication.

9.4. Отключение одного клиента не останавливает Simulation и второго клиента; позднее подключение получает initial sync.

9.5. Сервер не создаёт Graphics, Input, Camera, Audio или Desktop window.

**Критерий завершения:** тот же игровой код и серверная логика работают в Dedicated Server composition; отличие от Listen Server ограничивается composition root и отсутствием локального игрока-хоста.

## Этап 10. Надёжность, производительность и расширение

**Цель:** подготовить проверенную основу к реальным сетевым условиям и увеличить её возможности без преждевременной реализации всех multiplayer-механизмов.

### Задачи

10.1. Измерить CPU, allocations, memory per peer, bandwidth, packet rate и latency на целевом количестве игроков.

10.2. Провести длительные прогоны с потерями, задержкой, jitter, переупорядочиванием и частыми connect/disconnect.

10.3. Добавить диагностические счётчики и события: peer lifecycle, RTT/timeout, queue saturation, retransmit, rejected messages, replication volume и command rejection.

10.4. Определить лимиты и поведение при достижении server capacity. Проверить устойчивость к некорректному и чрезмерному вводу.

10.5. Проверить безопасность протокола и транспортной интеграции до использования на публичных серверах.

10.6. После измерений рассмотреть приоритетные оптимизации: delta replication, compression, interest management, bandwidth budgets и более эффективное snapshot scheduling.

**Граница Interest Management:** этап 7 владеет общим authoritative replication lifecycle и выбором получателей (для MVP допустима общая видимость). Этап 10 владеет расширенным per-client interest management после подтверждения baseline и измерений. При согласовании реализации определить per-client sets, enter/leave, Spawn/Update/Despawn, глобальную релевантность, серверную авторизацию и bandwidth budgets. Выход из interest не уничтожает authoritative entity. Проверить reconnect, смену видимости и отсутствие доставки неразрешённого состояния. World предоставляет пространственных кандидатов через [WORLD-07](WORLD.md#world-07--network-interest-management); Game определяет источники интереса и игровую политику релевантности в пределах серверной авторизации. Не переносить сетевую политику в World и не дублировать пространственный индекс в Replication.

10.7. После работающего baseline отдельно оценивать client-side prediction/reconciliation, rollback netcode и P2P. Не включать их в обязательный server-authoritative MVP.

**Критерий завершения:** известны измеренные пределы выбранной конфигурации, есть диагностические средства и документированная политика отказов/перегрузки.

## Этап 11. Multi-Transport Server Composition

**Статус:** [ ] Запланирован.

**Цель:** обеспечить одновременное подключение клиентов с разными сетевыми транспортами к одному авторитетному серверу, одной Game Session и одному World. Первый целевой сценарий — Desktop Client через UDP + `ReliableNetworkTransport` и Browser Client через WebSocket + Kestrel.

### Архитектурное направление

- Реализовать композицию нескольких transport backend через общий `INetworkTransport` (рабочее название — `CompositeNetworkTransport`) в `Engine.Networking`, сохранив одну `NetworkSession` и существующий серверный контур. Не дублировать protocol admission, Game Session, ownership, command ingress, replication и Simulation.
- Композиция не должна зависеть от конкретных UDP/WebSocket реализаций, ASP.NET Core или браузерных API. Конкретные backend, listener endpoints и их конфигурацию выбирает серверное приложение. Поддержать произвольное число backend; обычный single-transport сценарий сохраняется.
- Один peer использует один транспорт в рамках своего подключения. Не вводить автоматическое объединение каналов разных backend для одного peer, миграцию транспорта или резервирование соединения в этом этапе.
- Сохранить общую архитектуру Dedicated Server и Listen Server; transport-specific поведение не должно проникать в игровые правила или ECS.

### Задачи

11.1. После стабилизации end-to-end baseline этапов 8/9 и устранения известных проблем replication backpressure (NET-06.1) проверить актуальные transport/session contracts, ownership ресурсов и активные изменения. До реализации согласовать минимальные изменения публичного API.

11.2. Реализовать маршрутизацию подключений и пакетов: уникальный в пределах композиции ConnectionId, двустороннее соответствие глобального идентификатора паре (backend, локальный ConnectionId), корректные receive/send/disconnect events, защита от устаревших событий при переиспользовании идентификаторов. Не смешивать transport identity с NetworkClientId и ParticipantId.

11.3. Определить возможности доставки и допустимый размер payload для конкретного соединения, а не только для всей NetworkSession. Сохранять семантику Reliable/Unreliable и ordering; не подменять Unreliable на Reliable молча. Согласовать общую политику выбора режима доставки для UDP и WebSocket. Учитывать реальные лимиты transport, protocol envelope и replication packetization; initial sync и обычная репликация должны укладываться в эффективный бюджет соответствующего peer без скрытой зависимости от более крупного лимита другого backend. Не вводить новую универсальную фрагментацию без отдельного обоснования.

11.4. Обеспечить независимую конфигурацию listener endpoints, запуск, polling, остановку и освобождение ресурсов backend. Определить владение transport и Kestrel lifecycle, поведение при частичном отказе запуска и корректную очистку mappings. Не допускать starvation при polling, общих неограниченных очередей и распространения временного backpressure или отказа одного peer/backend на исправные подключения; использовать механизмы NET-06.1.

11.5. Подключить композицию к существующей Server Composition. Оба транспорта должны использовать одинаковые protocol/game admission, reconnect/resume, ownership, command ingress и initial synchronization. Проверить одновременную работу Desktop и Browser клиентов в одном Game Session/World, общую Simulation, взаимную репликацию и независимое отключение/повторное подключение. Не ослаблять авторизацию или transport/security ограничения этапа 3.

11.6. Добавить целевые тесты маршрутизации, коллизий локальных ConnectionId, stale events, delivery capabilities, payload budgets, lifecycle и изоляции отказов. Выполнить один сквозной сценарий с реальными UDP и Browser WebSocket клиентами на одном Dedicated Server; проверить также существующую single-transport и Listen Server композицию. Оценить overhead маршрутизации, аллокации, polling fairness и рост bounded collections при смешанной нагрузке относительно single-transport baseline. Документировать конфигурацию, гарантии и ограничения.

**Границы:** WebTransport не реализуется в рамках этапа. Он может быть добавлен позже как ещё один независимый backend после подтверждения потребности и feasibility. Не включать matchmaking, transport switching, multi-server/sharding, новые модели Simulation, расширенный interest management или замену существующих transport providers. Production WSS и безопасность публичных UDP соединений остаются самостоятельными обязательными условиями публичного deployment.

**Зависимости и приоритет:** этап следует за устойчивым single-transport MVP и peer isolation; завершение всех независимых оптимизаций этапа 10 не является обязательной архитектурной предпосылкой. Этап не блокирует начало разработки игры на одном транспорте, но необходим для целевого сценария одновременного кроссплатформенного multiplayer на общем сервере с UDP и WebSocket.

**Критерий завершения:** один Dedicated Server одновременно принимает UDP и WebSocket клиентов, допускает их в одну Game Session и реплицирует один World через существующий authoritative pipeline. Маршрутизация, delivery guarantees и размеры пакетов корректны для каждого peer; отключение, перегрузка или отказ одного подключения не нарушают обслуживание остальных. Существующие single-transport сценарии сохраняют работоспособность; ограничения и результаты целевых проверок документированы.

## 5. Архитектурные решения, которые нужно закрыть до соответствующих этапов

Эти пункты намеренно не превращены в заранее утверждённые API. Решения принимаются перед реализацией зависимого этапа.

| Решение | Когда требуется | Что нужно определить |
|---|---|---|
| Собственный UDP/reliable wrapper или готовый transport stack | До этапов 1–3 | Платформы, гарантии, безопасность, лицензии, сопровождение |
| Protocol version и application compatibility | До этапа 2 | Совместимость клиента/сервера и формат отказа |
| Внешняя аутентификация | До публичного multiplayer | Интерфейс интеграции и политика доверия; не обязательна для localhost MVP |
| Граница Game Session | До этапа 5 | Какие общие механизмы принадлежат Engine, а какие — Game/приложению |
| NetworkClientId lifecycle | До этапа 5 | Область уникальности, выдача, отзыв, reconnect semantics |
| Input frames или typed commands | До этапа 6 | Tick model, sequence, late/missing input policy |
| Ownership contract | До этапа 6 | Проверка прав на уровне Engine-механизма и/или Game |
| Replication apply point и ordering | До этапа 7 | Tick/sequence, initial sync, stale update handling |
| Целевое число игроков | До настройки лимитов и этапа 10 | Расчёт очередей, памяти, bandwidth и частоты обновления |
| Multi-Transport Composition | До этапа 11 | Глобальная transport identity, per-connection delivery capabilities и payload budgets, конфигурация endpoints, ownership и изоляция backend |

## 6. Что не входит в обязательный первый baseline

Не блокировать Listen Server и Dedicated Server MVP следующими возможностями:

- P2P Full Mesh и миграция authority.
- Peer lockstep как основной режим client-server игры.
- Полный rollback netcode.
- Client-side prediction и reconciliation.
- Сложный interest management и spatial subscriptions.
- Matchmaking, lobby browser, relay и NAT traversal.
- Одновременное обслуживание разных transport backend одной NetworkSession (этап 11).
- Несколько независимых Game Sessions в одном серверном процессе.
- Перемещение игроков между серверными процессами/shards.
- Persistence между серверными инстансами.
- Voice chat и интеграция с платформенными аккаунтами.

Эти направления не исключаются из будущего движка. Они требуют самостоятельных сценариев и решений после устойчивого базового multiplayer.

## 7. Правила выполнения ROADMAP NET

- Каждый этап начинается с проверки актуального кода и контрактов в репозитории. Документ не заменяет повторный аудит перед реализацией.
- До изменения публичных API закрываются решения из соответствующих architecture gates.
- Не перемещать проекты, типы или зависимости только ради теоретической чистоты. Сначала определить реального потребителя и целевую границу.
- Не добавлять Networking в `Engine.Runtime` ради удобства одной игры.
- Не смешивать правила конкретной Game с универсальной сетевой инфраструктурой.
- На каждом этапе добавлять целевые unit/integration tests, подтверждающие новый контракт и существенные отказные сценарии. Не дублировать тесты без причины.
- Для сетевого поведения использовать Loopback и автоматические локальные тесты там, где это возможно; реальный UDP и отдельные процессы — для интеграционных критериев.
- После каждого вертикального этапа проверять оба режима размещения: Listen Server и Dedicated Server, если изменение затрагивает общую серверную композицию.
- Не считать успешную сериализацию или локальную отправку пакета доказательством end-to-end обработки сообщения.
- Не объявлять multiplayer готовым только по тестам отдельных низкоуровневых механизмов. Обязательны оба сквозных сценария из этапов 8 и 9.

## 8. Текущий следующий шаг

**Закрыто для localhost baseline:** транспортный WebSocket connection lifecycle, Browser WASM → Kestrel packet exchange и использование транспорта в реальном BomberMan игровом проекте. Повторно проектировать WebSocket framing, transport ownership и remote/listen endpoint separation не требуется без конкретного дефекта.

### NET-01: завершён

Peer Protocol Lifecycle и Admission (этап 2) реализован, прошёл необходимые регрессионные проверки и интегрирован в master через согласованный PR #14. Состав объединённого дерева совпадает с проверенным до merge.

### NET-02: завершён

Bounded transport baseline этапа 3 интегрирован в master через согласованный PR #19. Проверенный SHA, результаты до и после merge и оставшиеся production security gates приведены выше. Архитектурная основа этапа 4 (NET-03) реализована; оставшиеся проверки перечислены ниже. Game Session membership, ownership и восстановление участника после reconnect реализованы в NET-04.

### NET-03: архитектурная основа реализована

См. результат этапа 4. NET-03 снят как архитектурный блокер начала разработки MMO; интеграционные критерии остаются открытыми. Game Session (этап 5) интегрирован в NET-04.

### NET-04: завершён с ограничениями

См. результат этапа 5. NET-05 реализован.

### NET-05: архитектурно завершён

См. результат этапа 6.

### NET-06: завершён с ограничениями

См. результат этапа 7. Архитектурный блокер начала небольшой MMO снят. Следующие задачи — end-to-end MVP этапов 8/9 и расширения этапа 10, после отдельного согласования.

### NET-06.1: интегрирован с ограничениями

BP-01–BP-04 завершены; BP-05 ожидает оставшуюся Windows Desktop/Listen Server GUI-проверку. См. результат этапа 7. Финальная проверка NET-09 выполняется после отдельного согласования.

### Что отложено

- **WebTransport:** не блокирует localhost-first сценарий. Вернуться к feasibility spike только при подтверждённой потребности в Unreliable browser delivery и наличии совместимого server provider.
- **WSS и публичная безопасность:** отдельная задача перед публичным deployment; localhost `ws://` не является production security proof.
- **Listen Server:** остаётся обязательным end-to-end критерием архитектуры, фактический запуск общей композиции остаётся проверкой этапа 4, полный игровой сценарий зависит от Game Session и Command Ingress.
- **Delta replication, compression и interest management:** после полного snapshot lifecycle и измерений.

**Критерии следующих этапов:** приведены в этапах 8–11. Multi-Transport Server Composition запланирован после стабилизации базового multiplayer; приоритет сохраняется за финальной проверкой MVP и оставшимся GUI-сценарием BP-05. Незакрытые production gates этапа 3 и проверки этапа 4 сохраняются.

