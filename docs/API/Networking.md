# Engine.Networking — Networking API

Практическое руководство по транспортам, соединениям, сетевым сессиям, топологиям, authority, типизированным сообщениям и каналам синхронизации симуляции.

## 1. Границы подсистемы

Проект Engine.Networking отделяет сетевой обмен от игровых данных и ECS:

| Область | Основные типы | Ответственность |
|---|---|---|
| Transport | INetworkTransport, LoopbackTransport, UdpTransport, ReliableNetworkTransport | Доставка сетевых пакетов и возможности транспорта |
| Connections | NetworkEndpoint, NetworkListenEndpoint, ConnectionId, NetworkConnection | Удалённый адрес, локальный адрес прослушивания, идентификатор, направление и состояние соединения |
| Packets | NetworkPacket, PacketId, NetworkChannel | Низкоуровневый контейнер данных |
| Sessions | NetworkSession | Запуск транспорта, подключение, принятие соединений и события пакетов |
| Messaging | NetworkMessage<T>, NetworkMessageChannel | Типизированная сериализация сообщений и обработчики |
| Topology | INetworkTopology, NetworkTopologyPlan, NetworkTopologyConnector | Предписанный граф соединений между заранее известными узлами |
| Architecture / Authority | NetworkArchitecture, ClientServerNetwork, P2PNetwork, INetworkAuthority | Композиция сессии, топологии и выбранного узла authority |
| Simulation channels | NetworkCommandChannel, NetworkStateHashChannel, NetworkDesyncDetector | Передача команд по tick и сравнение детерминированных хешей |

Engine.Networking непосредственно зависит от Engine.Core и Engine.Serialization. Проект не зависит от Engine.ECS.

**Репликация ECS — отдельная подсистема.** Она находится в проекте Engine.Networking.Replication и непосредственно зависит от Engine.ECS, Engine.Networking и Engine.Serialization. Базовая NetworkSession сама не обнаруживает ECS-компоненты и не реплицирует состояние сущностей. Описание транспортного API здесь не следует трактовать как описание [ReplicationChannel и ReplicatedComponentRegistry](Networking-Replication.md).

## 2. Endpoints, IDs и пакеты

### NetworkEndpoint

`NetworkEndpoint` — readonly record struct для удалённого адреса, к которому транспорт выполняет исходящее подключение, и для адреса удалённого peer, сообщаемого при принятии входящего соединения.

Для обычного сетевого endpoint используются `Host` и `Port`. Дополнительно конструктор принимает абсолютный URI со схемой `ws`, `wss` или `https`; URI должен содержать host и допустимый port.

~~~csharp
using Engine.Networking.Connections;

var udpEndpoint = new NetworkEndpoint("127.0.0.1", 7777);
var webSocketEndpoint = new NetworkEndpoint(
    new Uri("wss://game.example/network"));
~~~

`NetworkEndpoint` используется как адрес узла в `NetworkNode.Endpoint`. Это не локальный адрес прослушивания.

Для `UdpTransport` по-прежнему разрешается IPv4 endpoint: IPv4 literal либо DNS-имя, для которого выбирается IPv4-адрес. Текущий `UdpTransport` не поддерживает IPv6.

### NetworkListenEndpoint

`NetworkListenEndpoint` — readonly record struct, задающий локальные `Host` и `Port` для транспорта, который принимает входящие подключения. Он не содержит URI и не используется для исходящего `Connect()`.

`NetworkSession.Start(NetworkListenEndpoint?)` принимает nullable endpoint. Значение `null` означает, что сессия запускает transport без локального listener; это необходимо клиентским backend, которым требуется только исходящее подключение.

~~~csharp
var serverListenEndpoint = new NetworkListenEndpoint("0.0.0.0", 7777);

// Отдельные серверная и клиентская NetworkSession:
serverSession.Start(serverListenEndpoint);
clientSession.Start();
~~~

`UdpTransport` и `LoopbackTransport` требуют ненулевой listen endpoint и отклоняют `null`. Поддержка запуска без прослушивания зависит от конкретного backend.

### ConnectionId и NetworkConnection

ConnectionId — локальный идентификатор соединения. Значение 0 зарезервировано как Invalid; валидный ID определяется через IsValid.

NetworkConnection создаётся NetworkSession и содержит:

- Id — ConnectionId;
- Endpoint — удалённый endpoint;
- Direction — Outbound или Inbound;
- State — Connecting, Connected, Disconnecting, Disconnected или Failed.

ID соединения создаётся транспортом отдельно на каждой стороне. Не передавай ConnectionId одного процесса другой стороне как универсальный идентификатор peer: используй локальный ID, полученный соответствующей NetworkSession.

### PacketId, NetworkChannel и NetworkPacket

PacketId — ushort, значение 0 невалидно.

NetworkChannel определяет требование к доставке:

| Значение | Назначение |
|---|---|
| Reliable | Требуется доставка с подтверждением и упорядочиванием, если транспорт поддерживает канал |
| Unreliable | Допускается потеря или переупорядочивание пакетов |

NetworkPacket — readonly struct с PacketId, NetworkChannel и ReadOnlyMemory<byte> Payload. Он переносит уже подготовленные данные; сам пакет не знает о типе сообщения и не сериализует объекты.

~~~csharp
using Engine.Networking.Packets;

var packet = new NetworkPacket(
    new PacketId(10),
    NetworkChannel.Reliable,
    new byte[] { 1, 2, 3 });
~~~

## 3. Transport API

### INetworkTransport

Любой транспорт реализует INetworkTransport:

- Capabilities — поддерживаемые NetworkTransportCapabilities;
- IsRunning — состояние запуска;
- Start(NetworkListenEndpoint? listenEndpoint) и Stop();
- Connect(NetworkEndpoint endpoint) — начать исходящее соединение и вернуть локальный ConnectionId;
- TryReceiveConnectResult(out result) — получить асинхронный результат исходящей попытки;
- TryAccept(out connection, out remoteEndpoint) — принять входящее соединение после transport-level establishment;
- Disconnect(connection);
- TryReceiveDisconnect(out connection);
- Send(connection, packet);
- TryReceive(out connection, out packet);
- Dispose().

NetworkTransportCapabilities — flags enum с отдельными битами Reliable и Unreliable. NetworkSession проверяет capability перед отправкой. Если выбранный канал не поддерживается, Send возвращает false.

### Доступные транспорты

| Транспорт | Capabilities | Особенности |
|---|---|---|
| LoopbackTransport | Reliable + Unreliable | In-process транспорт для интеграционных сценариев и тестов; обе стороны должны быть зарегистрированы в одном процессе |
| UdpTransport | Unreliable | Реальный неблокирующий IPv4 UDP socket; принимает только Unreliable пакеты |
| ReliableNetworkTransport | Reliable + Unreliable | Обёртка над транспортом с Unreliable capability; добавляет собственный ACK/sequence протокол для Reliable пакетов |
| WebSocketTransport | Reliable | Клиентский WebSocket backend; серверное принятие подключений выполняет отдельный ASP.NET Core hosting adapter |

LoopbackTransport связывает экземпляры по NetworkEndpoint внутри процесса. Это не сетевой UDP transport и не способ соединения разных процессов или машин.

### UdpTransport

UdpTransport использует IPv4 и UDP datagrams. Он поддерживает только NetworkChannel.Unreliable. Попытка отправить Reliable packet через сам UdpTransport возвращает false.

Текущая реализация ограничивает размер UDP datagram значением 65507 байт и использует 19 байт собственного packet header. Поэтому Payload одного пакета не должен превышать 65488 байт. При передаче через ReliableNetworkTransport поверх UDP дополнительный 21-байтовый data header уменьшает максимальный исходный payload Reliable-пакета до 65467 байт.

UDP Connect начинает асинхронный handshake request/challenge/confirm/established и сразу возвращает локальный `ConnectionId`. Исходящая попытка остаётся в состоянии `Connecting`; после подтверждения transport handshake `UdpTransport` публикует результат `Connected` через `TryReceiveConnectResult()`. Неудачная попытка завершается результатом `Failed` (например, по timeout). Входящий peer публикуется через `TryAccept()` после transport-level establishment. Это подтверждает транспортное соединение, но не protocol admission и не вступление в Game Session.

### ReliableNetworkTransport

ReliableNetworkTransport принимает внутренний INetworkTransport, который обязан поддерживать Unreliable. Unreliable пакеты передаются напрямую. Для Reliable-пакетов wrapper:

1. Добавляет собственный magic/version header, sequence number, исходный PacketId, канал и длину payload.
2. Передаёт обёрнутый пакет через внутренний Unreliable transport.
3. Хранит неподтверждённую отправку и повторяет её примерно через каждые 100 мс.
4. Получает ACK и удаляет соответствующую отправку из pending.
5. На приёмной стороне фильтрует дубликаты и выдаёт данные в порядке sequence number.

На одном соединении последовательности отправки и приёма ведутся независимо. Для переупорядоченных пакетов используется буфер до 1024 пакетов на соединение. В текущей реализации ACK отправляется до проверки свободного места в этом буфере. Если буфер заполнен, внеочередной пакет не сохраняется, несмотря на уже отправленный ACK, поэтому отправитель не запросит его повторно. Это ограничение reliable layer, а не гарантия доставки при произвольной степени переупорядочивания. Wrapper не задаёт публичный лимит количества pending отправок или общего времени повторной отправки.

Повторная отправка и обработка входящих данных выполняются во время polling через TryReceive. Приложение должно регулярно вызывать NetworkSession.Update(), который опрашивает транспорт и тем самым продвигает reliable layer. Если приложение перестало опрашивать сессию, обслуживание ACK и retransmit не выполняется.

Пример композиции для UDP с Reliable и Unreliable каналами:

~~~csharp
using Engine.Networking.Connections;
using Engine.Networking.Sessions;
using Engine.Networking.Transport;

var session = new NetworkSession(
    new ReliableNetworkTransport(
        new UdpTransport()));

session.Start(
    new NetworkListenEndpoint("0.0.0.0", 7777));

// В игровом сетевом pump регулярно вызывай:
session.Update();

// NetworkSession.Dispose() освобождает переданный transport,
// а ReliableNetworkTransport.Dispose() освобождает внутренний UdpTransport.
~~~

Сетевую надёжность не следует путать с гарантией доставки на уровне приложения: wrapper реализует ACK, повторную отправку и упорядочивание, но не предоставляет подтверждение обработки сообщения игровым кодом.

### WebSocketTransport

`WebSocketTransport` использует `ClientWebSocket` для исходящего подключения и принимает уже upgraded `WebSocket` через метод `AcceptAsync`. Он поддерживает только `NetworkChannel.Reliable` и объявляет только `NetworkTransportCapabilities.Reliable`.

Клиентский endpoint должен быть абсолютным URI со схемой `ws` или `wss`. URI `https` зарезервирован для WebTransport и этим backend не принимается. Для публичного соединения используй `wss`; `WebSocketTransport` не реализует пользовательскую аутентификацию.

`Start(null)` запускает транспорт без локального listener. Он не открывает TCP/HTTP порт и не зависит от ASP.NET Core. Входящие подключения принимает отдельная сборка `Engine.Hosting.Server.WebSockets`, которая выполняет HTTP Upgrade и передаёт `WebSocket` в транспорт.

Формат одного WebSocket message:

- только бинарные сообщения;
- первые два байта — `PacketId.Value` как `UInt16` little-endian;
- оставшиеся байты — `NetworkPacket.Payload`;
- один полный WebSocket message соответствует одному `NetworkPacket`;
- `NetworkChannel` восстанавливается как `Reliable`;
- WebSocket fragmentation собирается внутри transport до публикации пакета.

Текстовые сообщения, нулевой `PacketId`, сообщение без заголовка и сообщение, превышающее лимит, закрывают соединение. По умолчанию `MaximumMessageSizeBytes` равен 1 MiB и включает двухбайтовый заголовок.

`WebSocketTransportOptions` позволяет настраивать:

| Свойство | По умолчанию | Назначение |
|---|---:|---|
| `MaximumConnections` | 64 | Максимум одновременных входящих и исходящих соединений |
| `SendQueueCapacity` | 8 | Максимум ожидающих исходящих сообщений на соединение |
| `ReceiveQueueCapacity` | 8 | Максимум ожидающих входящих пакетов на соединение |
| `MaximumMessageSizeBytes` | 64 KiB | Максимальный размер полного бинарного сообщения вместе с заголовком |
| `ConnectTimeout` | 15 секунд | Тайм-аут исходящего WebSocket handshake |
| `CloseTimeout` | 2 секунды | Время на штатное закрытие до abort |

`Send()` копирует payload в собственный буфер и возвращает `false`, если соединение не готово, пакет не относится к Reliable, превышает размер или исходящая очередь заполнена. При переполнении входящей очереди приём приостанавливается до освобождения места: пакет не отбрасывается, а TCP backpressure распространяется на отправителя.

Пример клиентской композиции:

~~~csharp
var session = new NetworkSession(new WebSocketTransport());
session.Start();

var connection = session.Connect(
    new NetworkEndpoint(new Uri("wss://game.example/network")));

// Регулярно вызывай session.Update() из сетевого pump / игрового Update.
~~~

Серверный accept route регистрируется отдельно:

~~~csharp
var transport = new WebSocketTransport();
using var session = new NetworkSession(transport);
session.Start();

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.UseWebSocketTransport(
    "/network",
    transport,
    options => options.AllowedOrigins.Add("https://game.example"));

await app.RunAsync();
~~~

Для этого route серверный проект ссылается на `Engine.Hosting.Server.WebSockets`. Конфигурация Kestrel bind/TLS остаётся ответственностью приложения. `AllowedOrigins` — фильтр browser `Origin`, а не аутентификация клиента. При reverse proxy `RemoteIpAddress` может указывать на proxy; forwarded headers должны быть настроены самим host до WebSocket middleware.

Оба polling pump — приём соединений и пакетов — по-прежнему обслуживаются через `NetworkSession.Update()`. Асинхронный socket I/O не блокирует игровой поток. `NetworkSession.Dispose()` владеет переданным `WebSocketTransport` и останавливает его; серверный `WebApplication` должен быть остановлен до освобождения host resources.


## 4. NetworkSession

NetworkSession — основной объект работы с выбранным транспортом.

~~~csharp
using Engine.Networking.Connections;
using Engine.Networking.Packets;
using Engine.Networking.Sessions;
using Engine.Networking.Transport;

using var session = new NetworkSession(
    new LoopbackTransport());

session.Start(
    new NetworkListenEndpoint("127.0.0.1", 7777));

session.PacketReceived += (connection, packet) =>
{
    // Обработать входящий packet.
};

session.Update();
~~~

Публичные члены:

- IsStarted и ListenEndpoint — локальный endpoint, переданный при запуске (доступен, пока сессия запущена);
- Connections — исходящие pending/active и принятые соединения, известные этой сессии;
- Start(NetworkListenEndpoint? listenEndpoint = null), Stop() и Dispose();
- Для обратной совместимости временно сохранён obsolete overload Start(NetworkEndpoint): он трактует host/port как локальный listen endpoint и отклоняет URI; новый код должен использовать NetworkListenEndpoint.
- Connect(NetworkEndpoint endpoint) — создать исходящий NetworkConnection в состоянии Connecting;
- Disconnect(connectionId);
- Send(connectionId, packet);
- TryReceive(out connectionId, out packet);
- Update();
- TryGetConnection по ConnectionId или NetworkEndpoint.

События:

- ConnectionConnected — исходящая попытка подтвердила transport-level establishment;
- ConnectionFailed — исходящая попытка завершилась неуспешно, с типизированной `NetworkConnectionFailureReason`;
- ConnectionAccepted — входящее соединение принято после transport-level establishment;
- ConnectionDisconnected — ранее установленное соединение отключено локально или удалённо;
- PacketReceived — получен пакет для известного соединения.

### Polling и состояние соединения

NetworkSession не создаёт фонового сетевого потока. Приложение отвечает за вызов Update() из своего игрового цикла или сетевого pump.

Update выполняет последовательность:

1. Забирает результаты исходящих попыток через `TryReceiveConnectResult()`: переводит connection в `Connected` или `Failed` и вызывает соответствующее событие.
2. Забирает входящие соединения через `TryAccept()` и добавляет их в `Connections` в состоянии `Connected`.
3. Обрабатывает удалённые отключения через `TryReceiveDisconnect()` и удаляет завершённые соединения.
4. Забирает доступные пакеты и вызывает `PacketReceived` только для зарегистрированных соединений в состоянии `Connected`.

`Connect(endpoint)` регистрирует исходящее соединение в состоянии `Connecting`. Сам возврат `ConnectionId` не означает, что peer уже подключён. Переход в `Connected` или `Failed` происходит при последующем `NetworkSession.Update()` после получения транспортного результата.

`Disconnect()` отменяет pending попытку либо завершает установленное соединение. `Stop()` завершает и очищает известные соединения, останавливает transport и публикует `ConnectionDisconnected` для соединений, которые к моменту остановки были установлены.

NetworkSession.Dispose() вызывает Stop() и Dispose() переданного INetworkTransport. Сессия тем самым владеет переданным объектом транспорта; не освобождай тот же транспорт отдельно до завершения сессии.

## 5. Топологии и NetworkArchitecture

### Узлы

NetworkNode — пара NetworkNodeId и NetworkEndpoint. NetworkNodeId — ненулевой ulong; 0 означает Invalid.

Приложение передаёт полный список известных NetworkNode. Автоматического обнаружения узлов, matchmaking или получения списка peers из удалённого сервера в этой подсистеме нет.

### INetworkTopology и NetworkTopologyPlan

INetworkTopology.Build(nodes) строит NetworkTopologyPlan:

- Edges — пары узлов с указанным Initiator;
- GetPeers(node) — все соседние узлы;
- GetInitiatedPeers(node) — узлы, к которым именно этот узел должен инициировать соединение.

В текущем API есть следующие реализации:

| Топология | Граф | Кто инициирует |
|---|---|---|
| ClientServerTopology(server) | Звезда с server в центре | Каждый клиент инициирует соединение к server |
| StarTopology(center) | Звезда с указанным center | Каждый leaf инициирует соединение к center |
| FullMeshTopology | Каждый узел связан с каждым другим | Узел с меньшим NetworkNodeId |
| FullMeshP2PTopology | Обёртка над FullMeshTopology | Такое же правило полного mesh |

Topology задаёт граф и направление создания соединения, но не задаёт протокол репликации, правила авторитетности команд или владение ECS-сущностями.

### NetworkConfiguration и authority

NetworkConfiguration получает:

- `LocalNode`, чей `Endpoint` остаётся адресом узла для исходящих подключений и сопоставления известного peer;
- `LocalListenEndpoint` — nullable локальный адрес прослушивания, независимый от `LocalNode.Endpoint`;
- полный список `Nodes`;
- `INetworkTopology`;
- `INetworkAuthority`.

Сохранён четырёхаргументный конструктор для обратной совместимости: он создаёт `LocalListenEndpoint` из `LocalNode.Endpoint.Host/Port` для обычного host/port endpoint. Для URI-based `LocalNode.Endpoint` нужно использовать новый конструктор с явным `NetworkListenEndpoint?`; передача `null` означает отсутствие локального listener.

Фасады `ClientServerNetwork.CreateServer`, `CreateClient` и `P2PNetwork.Create` также имеют overload с явным nullable `NetworkListenEndpoint` в последнем аргументе.

При создании проверяется, что ID всех узлов валидны и уникальны, local node включён в список, authority.LocalNode совпадает с LocalNode.Id, а AuthorityNode присутствует среди Nodes.

INetworkAuthority предоставляет LocalNode, AuthorityNode и HasAuthority. Встроенный FixedNetworkAuthority возвращает true, когда LocalNode == AuthorityNode. Это фиксированное назначение: встроенного выбора нового authority при отключении узла, голосования или миграции authority нет. Приложение может передать собственную реализацию INetworkAuthority, но NetworkArchitecture не превращает этот флаг в enforcement security policy.

### NetworkArchitecture и готовые фасады

NetworkArchitecture объединяет NetworkSession, NetworkConfiguration и NetworkTopologyConnector.

- Start() строит план, запускает сессию и применяет топологию.
- Update() вызывает NetworkSession.Update(), затем обновляет connector.
- Stop() останавливает сессию и очищает план топологии.

NetworkTopologyConnector создаёт исходящие соединения, принимает соединения, инициированные другими peers, связывает их с NodeId и удаляет соединения, которых больше нет в плане. Если инициирующее соединение завершается InvalidOperationException, попытка повторяется при следующем Update(). Сопоставление принятого соединения с узлом выполняется по точному NetworkEndpoint equality, без нормализации DNS-имени и IP-адреса. UdpTransport возвращает для входящего соединения числовой IPv4 endpoint, поэтому для connector важно, чтобы известные endpoints были представлены в сопоставимом виде.

Для типовых конфигураций доступны фасады:

~~~csharp
using Engine.Networking.Architecture;
using Engine.Networking.Connections;
using Engine.Networking.Sessions;
using Engine.Networking.Topology;
using Engine.Networking.Transport;

var serverSession = new NetworkSession(new LoopbackTransport());
var clientSession = new NetworkSession(new LoopbackTransport());

var serverNode = new NetworkNode(
    new NetworkNodeId(1),
    new NetworkEndpoint("server", 7001));

var clientNode = new NetworkNode(
    new NetworkNodeId(2),
    new NetworkEndpoint("client", 7002));

NetworkNode[] nodes = [serverNode, clientNode];

var serverNetwork = ClientServerNetwork.CreateServer(
    serverSession,
    serverNode,
    nodes);

var clientNetwork = ClientServerNetwork.CreateClient(
    clientSession,
    clientNode,
    serverNode.Id,
    nodes);

serverNetwork.Start();
clientNetwork.Start();
serverNetwork.Update(); // принять исходящее соединение клиента
~~~

ClientServerNetwork.CreateServer назначает server authority самому себе. CreateClient назначает serverNode authority для клиента. P2PNetwork.Create(session, localNode, nodes, authority) использует FullMeshP2PTopology и требует явно передать authority.

ClientServerNetwork и P2PNetwork предоставляют Start(), Update(), Stop(), IsStarted, Authority, HasAuthority, Connections и TopologyPlan. Они не владеют NetworkSession и не освобождают её через Dispose: lifecycle самой session остаётся у приложения.

## 6. Типизированные сообщения

### NetworkMessage<T>

NetworkMessage<T> переносит PacketId, NetworkChannel и типизированный Payload. Конструктор без channel использует Reliable по умолчанию.

Сериализация реализована через NetworkMessageSerializer<T>, который использует IBinarySerializer<T> и SerializationContext из Engine.Serialization.

### NetworkMessageChannel

NetworkMessageChannel подключается к событиям NetworkSession.PacketReceived. На одной NetworkSession идентификаторы пакетов являются частью общего прикладного протокола: не переиспользуй PacketId 1 и 2, если работают встроенные NetworkCommandChannel или NetworkStateHashChannel, и PacketId 3, если создан [ReplicationChannel](Networking-Replication.md).

Основные операции:

- Register<T>(id, serializer, handler) — зарегистрировать serializer и обработчик для PacketId;
- Unregister(id) — удалить регистрацию;
- Send(connection, NetworkMessage<T>) — сериализовать Payload и отправить NetworkPacket;
- Dispose() — отписаться от PacketReceived и очистить регистрации.

В рамках одного NetworkMessageChannel PacketId может быть зарегистрирован только один раз. Для получателя должен быть зарегистрирован тот же PacketId и совместимый тип T/serializer. Send возвращает false для неизвестного ID, но выбрасывает InvalidOperationException, если ID зарегистрирован для другого типа T. Входящие сообщения с неизвестным ID игнорируются; ошибки некорректной сериализации, представленные InvalidDataException, отбрасываются без вызова handler.

~~~csharp
using Engine.Networking.Messaging;
using Engine.Networking.Packets;
using Engine.Serialization.Binary;

var messages = new NetworkMessageChannel(
    session,
    SerializationContext.Default);

messages.Register(
    new PacketId(100),
    serializer,
    (connection, payload) =>
    {
        // Typed handler вызывается при обработке входящего пакета.
    });

var message = new NetworkMessage<MyMessage>(
    new PacketId(100),
    NetworkChannel.Reliable,
    payload);

bool sent = messages.Send(
    connectionId,
    message);
~~~

IBinarySerializer<T> и SerializationContext задают двоичный формат полезной нагрузки. NetworkMessageChannel не выполняет negotiation версий схем между клиентом и сервером: совместимую регистрацию и версию контракта должны обеспечить обе стороны приложения.

## 7. Каналы синхронизации симуляции

Namespace Engine.Networking.Simulation содержит прикладные каналы, но не заменяет Engine.Simulations и не выполняет игровой tick вместо приложения.

### NetworkCommandBatch и NetworkCommandChannel

NetworkCommandBatch хранит Tick и список ICommand. Команды сериализуются через ReplayCommandRegistry — тот же реестр типов команд, который используется Replay API.

NetworkCommandChannel:

- использует PacketId 1 и NetworkChannel.Reliable;
- Send(connection, batch) сериализует командный batch и отправляет пакет;
- при получении хранит команды отдельно для каждой ConnectionId и Tick;
- TryGet(connection, tick, out commands) возвращает batch для нужного tick;
- Remove(connection, tick) удаляет один batch;
- RemoveBefore(connection, tick) удаляет все batch с меньшим Tick;
- при отключении соединения очищает накопленные команды этого соединения.

Команды не выполняются автоматически. Приложение само выбирает tick, извлекает команды и применяет их к игровой симуляции. Повторный batch для уже сохранённого Tick от того же соединения игнорируется.

### NetworkStateHashChannel и NetworkDesyncDetector

NetworkStateHashChannel передаёт пару Tick + DeterministicStateHash:

- использует PacketId 2 и NetworkChannel.Unreliable;
- Send(connection, tick, hash) отправляет 16-байтовое payload: два UInt64 little-endian;
- TryGet(connection, tick, out hash) получает известный хеш;
- Remove и RemoveBefore удаляют сохранённые значения;
- при отключении соединения удаляет хеши этого соединения.

Так как канал Unreliable, отсутствие данных для tick не означает mismatch: пакет мог не дойти. NetworkDesyncDetector.Check возвращает NetworkHashComparisonResult:

- NotAvailable — удалённый хеш ещё не получен;
- Match — удалённый хеш совпал с локальным;
- Mismatch — хеши отличаются.

При Match или Mismatch полученный хеш удаляется из канала. Проверку и решение о дальнейшем восстановлении состояния выполняет приложение.

### Общее обновление session

NetworkCommandChannel.Update() и NetworkStateHashChannel.Update() делегируют вызов NetworkSession.Update(). Если несколько channels используют одну session, не рассматривай их как независимые transport loops: централизуй polling общей NetworkSession и используй каналы для отправки/получения своих сообщений.

## 8. Безопасность и границы текущей реализации

Текущая подсистема предоставляет транспорт, адресацию, простые топологии, фиксированную authority и сериализацию сообщений. В ней не следует предполагать наличие функций, которые кодом не реализованы:

1. Встроенного authentication handshake, шифрования, защиты от подмены peer или управления ключами нет.
2. Встроенного discovery, matchmaking, relay, NAT traversal и автоматического восстановления session после разрыва нет.
3. UdpTransport работает только с IPv4 и не реализует надёжность самостоятельно.
4. UDP connect control message не подтверждается отдельным ответом; NetworkSession немедленно считает локальное outbound соединение Connected.
5. ReliableNetworkTransport использует ограниченный буфер переупорядочивания (1024 пакета на соединение); переполнение буфера ограничивает гарантию доставки.
6. Встроенный FixedNetworkAuthority не выполняет выбор нового authority или migration.
7. Топологии строятся по переданному приложением списку узлов, а не по автоматически найденному составу сети.
8. NetworkCommandChannel и NetworkStateHashChannel передают данные, но не запускают tick, не применяют команды и не выполняют rollback.
9. ECS replication находится в отдельном Engine.Networking.Replication и требует собственной настройки компонентов, registries и channel.

Не считай успешный возврат Send подтверждением того, что удалённая игра обработала сообщение. Для прикладных операций, которым нужно подтверждение бизнес-смысла (например, принятие покупки, сохранение результата матча или подтверждение команды), определяй отдельный ответный протокол.

## 9. Проверки реализации

В Engine.Tests/Networking есть проверки для:

- LoopbackTransport — соединение, принятие, отправка и capability;
- UdpTransport — обмен через реальный локальный UDP socket и capability;
- WebSocketTransport — lifecycle, reliable-only capability и обмен с ASP.NET Core/Kestrel hosting adapter через реальное WebSocket-соединение;
- ReliableNetworkTransport — доставка Reliable-пакета через wrapper;
- NetworkSession — соединения, события PacketReceived и обнаружение disconnect;
- Messaging — типизированный NetworkMessageChannel;
- Architecture — NetworkArchitecture, ClientServerNetwork и P2PNetwork;
- Authority — FixedNetworkAuthority;
- Topology — client/server, full mesh, star и topology connector;
- Simulation — NetworkCommandChannel, NetworkStateHashChannel и сериализаторы.

Эти тесты подтверждают отдельные сценарии текущей реализации. Они не являются доказательством готовности production-интернет-соединений, безопасности против недоверенных клиентов, качества поведения при длительных потерях сети или масштабирования большого mesh.

## 10. Связанные документы

- [Serialization API](Serialization.md) — BinarySerializer и SerializationContext для типизированных сетевых сообщений.
- [Core API](Core.md) — Tick, Replay registry и deterministic state hash.
- [Networking Replication API](Networking-Replication.md) — сетевые идентификаторы ECS, карта сущностей, реплицируемые компоненты и Spawn/Update/Despawn.
- [ECS API](ECS/README.md) — ECS World и компоненты; сетевое отображение сущностей находится в отдельном Engine.Networking.Replication.
- [API README](README.md) — индекс практической API-документации.
