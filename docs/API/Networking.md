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
| Protocol (optional) | NetworkPeerProtocol, NetworkProtocolOptions, NetworkPeer, NetworkClientId | Handshake, admission, временная идентичность, фильтр игрового обмена и peer lifecycle |
| Messaging | NetworkMessage<T>, NetworkMessageChannel | Типизированная сериализация сообщений и обработчики |
| Topology | INetworkTopology, NetworkTopologyPlan, NetworkTopologyConnector | Предписанный граф соединений между заранее известными узлами |
| Architecture / Authority | NetworkArchitecture, ClientServerNetwork, P2PNetwork, INetworkAuthority | Композиция сессии, топологии и выбранного узла authority |
| Simulation channels | NetworkCommandChannel, NetworkStateHashChannel, NetworkDesyncDetector | Передача команд по tick и сравнение детерминированных хешей |

Engine.Networking непосредственно зависит от Engine.Core и Engine.Serialization. Проект не зависит от Engine.ECS.

**Репликация ECS — отдельная подсистема.** Она находится в проекте Engine.Networking.Replication и непосредственно зависит от Engine.ECS, Engine.Networking и Engine.Serialization. Базовая NetworkSession сама не обнаруживает ECS-компоненты и не реплицирует состояние сущностей. Описание транспортного API здесь не следует трактовать как описание [ServerReplicationChannel, ClientReplicationChannel и ReplicatedComponentRegistry](Networking-Replication.md).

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

### LoopbackTransport

`LoopbackTransportOptions` задаёт локальные ограничения: `MaximumConnections = 64`, `MaximumPayloadSizeBytes = 64 KiB`, `ReceiveQueueCapacity = 256` пакетов на соединение, `MaximumReceiveQueueBytes = 1 MiB` на соединение и `MaximumTotalReceiveQueueBytes = 16 MiB` на транспорт. При переполнении очереди получателя `Send` возвращает `false` без сохранения пакета. При переполнении connection capacity `Connect` выбрасывает `InvalidOperationException`. Очереди очищаются при disconnect; локальный тестовый транспорт не имитирует потери и задержки сам по себе.

### UdpTransport

UdpTransport использует IPv4 и UDP datagrams. Он поддерживает только NetworkChannel.Unreliable. Попытка отправить Reliable packet через сам UdpTransport возвращает false.

`UdpTransportOptions`:

| Свойство | По умолчанию | Назначение |
|---|---:|---|
| `MaximumDatagramSizeBytes` | 1200 байт | Полный UDP payload, включая engine header; допустимая настройка 20–65507 байт |
| `MaximumConnections` | 128 | Лимит установленных соединений, pending handshakes и ещё не полученных disconnect-событий; очередь connect results также ограничена |
| `MaximumDatagramsPerPoll` | 256 | Максимум входящих datagrams за session update или самостоятельный poll, включая некорректные |
| `ReceiveQueueCapacity` | 64 | Максимум готовых пакетов на соединение |
| `MaximumReceiveQueueBytes` | 128 KiB | Бюджет payload на соединение |
| `MaximumTotalReceiveQueueBytes` | 8 MiB | Общий бюджет payload очереди |

При лимите 1200 байт обычный UDP packet может содержать до **1181 байта** прикладного payload (19 байт собственного header). При ReliableNetworkTransport поверх UDP дополнительный 21-байтовый data header уменьшает предел Reliable payload до **1160 байт**; Unreliable по-прежнему до 1181 байта. При других настройках используй меньший предел wrapper и внутреннего транспорта. Это верхние пределы, принятие отправки также зависит от доступного окна и byte budgets. 1200 — консервативный default, не гарантия отсутствия IP fragmentation на любом сетевом пути; engine fragmentation/reassembly не реализованы. Большие сообщения приложение должно разбивать на прикладные блоки либо использовать другой transport.

При превышении размера или отказе сокета `Send` возвращает `false`. Некорректные, слишком большие и не помещающиеся во входящую очередь datagrams отбрасываются. UDP не обеспечивает backpressure получателя или автоматический idle timeout установленного raw peer. Проверки magic/version, типа, длины, endpoint и connection IDs не являются криптографической аутентификацией.

UDP Connect начинает асинхронный handshake request/challenge/confirm/established и сразу возвращает локальный `ConnectionId`. Исходящая попытка остаётся в состоянии `Connecting`; после подтверждения transport handshake `UdpTransport` публикует результат `Connected` через `TryReceiveConnectResult()`. Неудачная попытка завершается результатом `Failed` (например, по timeout). Входящий peer публикуется через `TryAccept()` после transport-level establishment. Это подтверждает транспортное соединение, но не protocol admission и не вступление в Game Session. При исчерпании capacity новая исходящая попытка отклоняется исключением, новая входящая — игнорируется.

### ReliableNetworkTransport

ReliableNetworkTransport принимает внутренний INetworkTransport, который обязан поддерживать Unreliable. Unreliable пакеты передаются через него без reliable framing, но также проверяются по размеру и зарезервированным ID. Для Reliable-пакетов wrapper:

1. Добавляет собственный magic/version header, sequence number, исходный PacketId, канал и длину payload.
2. Проверяет send window и byte budgets; передаёт обёрнутый пакет через внутренний Unreliable transport. Если отправка не принята, возвращает false без создания pending send.
3. Хранит успешно принятую отправку до ACK, повторяет её с ограниченным exponential backoff.
4. На приёмной стороне проверяет framing и sequence, хранит пакеты в ready/reorder buffers. ACK отправляется только после сохранения пакета или распознавания уже принятой последовательности; отклонённые из-за лимитов новые пакеты не подтверждаются.
5. Выдаёт Reliable-данные по sequence number, без повторной выдачи при дубликатах. ACK более позднего пакета не продвигает send window за самый ранний неподтверждённый sequence.

На одном соединении последовательности отправки и приёма ведутся независимо. Ready queue имеет отдельный бюджет от reorder buffer; при освобождении места из reorder buffer перемещаются следующие по порядку пакеты. Зарезервированные wrapper PacketId 65534 и 65535 (ACK/Data) нельзя использовать для прикладных пакетов на обоих каналах. Sequence number — UInt64, допустимые значения 1 … UInt64.MaxValue - 1; оборачивание счётчика не поддерживается.

`ReliableNetworkTransportOptions`:

| Свойство | По умолчанию |
|---|---:|
| `MaximumConnections` | 64 |
| `SendWindowSize` | 64 последовательности |
| `ReorderWindowSize` | 64 пакета / расстояние от ожидаемой последовательности |
| `ReceiveQueueCapacity` | 64 готовых пакета (оба канала) на соединение |
| `MaximumFramesPerPoll` | 256 |
| `MaximumPayloadSizeBytes` | 64 KiB (внутренний transport может иметь меньший предел) |
| `MaximumPendingSendBytes` / `MaximumTotalPendingSendBytes` | 256 KiB / 8 MiB |
| `MaximumReorderBufferBytes` / `MaximumTotalReorderBufferBytes` | 256 KiB / 8 MiB |
| `MaximumReceiveQueueBytes` | 256 KiB на соединение |
| `RetransmitInterval` / `MaximumRetransmitInterval` | 100 мс / 1 с |
| `MaximumRetransmitAttempts` | 8 повторов после первой принятой отправки |
| `ReliableDeliveryTimeout` | 10 с с первой принятой отправки |

Pending byte budgets включают 21-байтовый data header; reorder/ready budgets считают payload data. Общий предел ready payload wrapper определяется числом connection slots и per-connection budget; это не полный лимит heap процесса (объекты, временные буферы и внутренний транспорт учитываются отдельно). Лимит connection slots включает ещё не полученные timeout disconnect notifications. При заполнении окно не расширяется, `Send` возвращает `false`; вызывающий код обязан обработать отказ. При заполнении reorder/ready buffer новые Reliable packets не подтверждаются, а новые Unreliable могут быть отброшены.

Повторная отправка выполняется не чаще индивидуального retry deadline: задержка удваивается до заданного максимума. Неуспешный повтор также расходует попытку. Когда истекает абсолютный timeout любого неподтверждённого пакета или исчерпаны повторы и наступил следующий retry deadline, wrapper закрывает всё соединение (пропуск участка ordered stream недопустим), освобождает буферы и публикует локальный disconnect ровно один раз. Удалённый peer может заметить его позднее; автоматического reconnect нет.

Обработка ACK и retransmit выполняется при polling, а не в фоновом потоке. В обычном receive poll сначала обрабатываются доступные в пределах бюджета ACK, затем проверяются deadlines. Если lifecycle backlog отложил packet phase в `NetworkSession.Update()`, доставка всё равно проверяется в конце poll без преждевременного потребления входящих пакетов. Приложение должно регулярно опрашивать сессию; deadline не гарантирует событие в точный момент при остановленном или перегруженном pump.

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

Текстовые сообщения, нулевой `PacketId`, сообщение без заголовка, превышение размера или допустимого числа receive segments закрывают соединение. По умолчанию `MaximumMessageSizeBytes` равен 64 KiB и включает двухбайтовый заголовок (до 65534 байт прикладного payload).

`WebSocketTransportOptions` позволяет настраивать:

| Свойство | По умолчанию | Назначение |
|---|---:|---|
| `MaximumConnections` | 64 | Входящие и исходящие sockets, включая closing и завершённые соединения с ещё не полученными lifecycle events |
| `SendQueueCapacity` | 8 | Максимум ожидающих исходящих сообщений на соединение |
| `ReceiveQueueCapacity` | 8 | Максимум ожидающих входящих пакетов на соединение |
| `MaximumMessageSizeBytes` | 64 KiB | Максимальный размер полного бинарного сообщения вместе с заголовком |
| `MaximumReceiveSegmentsPerMessage` | 256 | Число receive operations для сообщения, включая частичные чтения и пустые segments |
| `ConnectTimeout` | 15 секунд | Тайм-аут исходящего WebSocket handshake |
| `CloseTimeout` | 2 секунды | Время на штатное закрытие до abort |

`Send()` копирует payload в собственный буфер и возвращает `false`, если соединение не готово, пакет не относится к Reliable, превышает размер или исходящая очередь заполнена. При переполнении входящей очереди приём приостанавливается до освобождения места: пакет не отбрасывается, а TCP backpressure распространяется на отправителя. Пакеты читаются только после публикации establishment, с round-robin между доступными peers и FIFO внутри каждого соединения. Закрытие или завершённое соединение с неполученными событиями продолжает занимать connection slot до освобождения соответствующего ресурса; лимит очереди не включает одно обрабатываемое сообщение и временные I/O buffers.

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
- Protocol — опциональный контроллер Peer Protocol; null в raw-режиме;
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
- ApplicationConnectionReady — соединение готово к обмену прикладными пакетами (после admission в protocol mode, после transport establishment в raw mode);
- PacketReceived — получен разрешённый прикладной пакет для известного соединения.

### Polling и состояние соединения

NetworkSession не создаёт фонового сетевого потока. Приложение отвечает за вызов Update() из своего игрового цикла или сетевого pump.

`NetworkSession.PollOptions` настраивается через initializer:
~~~csharp
using var session = new NetworkSession(new ReliableNetworkTransport(new UdpTransport()))
{
    PollOptions = new NetworkSessionPollOptions
    {
        MaximumLifecycleEventsPerKind = 256,
        MaximumPacketsPerUpdate = 256
    }
};
~~~

Оба значения по умолчанию равны 256 и должны быть положительными. Эти лимиты действуют на один Update: отдельный бюджет для connect results, accepts и disconnects (включая устаревшие события), отдельный — для полученных пакетов. UDP и reliable wrapper дополнительно ограничивают собственные входные batches в рамках Update; standalone transport polls имеют свои лимиты. Если исчерпан lifecycle budget, session откладывает packet phase, чтобы не потерять события/пакеты ещё не зарегистрированных соединений. Protocol deadlines не откладываются; reliable delivery также обслуживается при пропущенной packet phase. Это количественные бюджеты, не гарантия времени выполнения Update и не per-peer rate limiter. Сторонние INetworkTransport implementations отвечают за свои внутренние очереди и стоимость polling. При длительной перегрузке возможны задержки и disconnect по timeout.

Update выполняет последовательность:

1. Забирает результаты исходящих попыток через `TryReceiveConnectResult()`: переводит connection в `Connected` или `Failed` и вызывает соответствующее событие.
2. Забирает входящие соединения через `TryAccept()` и добавляет их в `Connections` в состоянии `Connected`.
3. Обрабатывает удалённые отключения через `TryReceiveDisconnect()` и удаляет завершённые соединения.
4. Проверяет deadlines опционального Peer Protocol.
5. Забирает доступные пакеты для зарегистрированных Connected connections. В protocol mode обрабатывает control packets и фильтрует прикладные сообщения до admission; разрешённые пакеты передаёт в `PacketReceived`.

`Connect(endpoint)` регистрирует исходящее соединение в состоянии `Connecting`. Сам возврат `ConnectionId` не означает, что peer уже подключён. Переход в `Connected` или `Failed` происходит при последующем `NetworkSession.Update()` после получения транспортного результата.

`Disconnect()` отменяет pending попытку либо завершает установленное raw-соединение. Для установленного protocol peer он инициирует graceful close; его допуск отзывается немедленно, а transport закрывается после CloseAck или тайм-аута. `Stop()` принудительно завершает и очищает известные соединения, останавливает transport и публикует `ConnectionDisconnected` для соединений, которые к моменту остановки были установлены.

NetworkSession.Dispose() вызывает Stop() и Dispose() переданного INetworkTransport. Сессия тем самым владеет переданным объектом транспорта; не освобождай тот же транспорт отдельно до завершения сессии.

### Опциональный режим Peer Protocol (NET-01)

Существующий конструктор `NetworkSession(INetworkTransport)` сохраняет raw-режим: `Protocol == null`, дополнительного handshake нет. Для server-authoritative client/server используй `NetworkSession(INetworkTransport, NetworkProtocolOptions)`. Обе стороны соединения должны включить этот режим и иметь совместимые identity. Включение только с одной стороны не предоставляет совместимость со старым raw-протоколом.

Протокол требует capability `Reliable` с упорядоченной доставкой. Подходят `LoopbackTransport`, `ReliableNetworkTransport(new UdpTransport())` и `WebSocketTransport`. Прямой `UdpTransport` не подходит. Серверная роль принимает входящие соединения, клиентская открывает не более одного соединения с сервером. P2P и произвольные topology/lockstep сценарии остаются в raw-режиме, если приложение не выбирает эту client/server-модель явно.

Пример настройки server/client поверх Reliable UDP (один процесс только для иллюстрации):

~~~csharp
using Engine.Networking.Connections;
using Engine.Networking.Protocol;
using Engine.Networking.Sessions;
using Engine.Networking.Transport;

var identity = new NetworkProtocolIdentity(
    NetworkProtocolIdentity.CurrentProtocolVersion,
    new Guid("12345678-1234-5678-9abc-123456789abc"), // Заменить стабильным ID игры.
    1); // Версия прикладного сетевого протокола.

using var server = new NetworkSession(
    new ReliableNetworkTransport(new UdpTransport()),
    new NetworkProtocolOptions(NetworkProtocolRole.Server, identity)
    {
        // Только пример локального допуска; не аутентификация.
        AdmissionPolicy = request => NetworkAdmissionResult.Accept()
    });

using var client = new NetworkSession(
    new ReliableNetworkTransport(new UdpTransport()),
    new NetworkProtocolOptions(NetworkProtocolRole.Client, identity));

server.Protocol!.PeerAdmitted += peer =>
{
    // Зарегистрировать допущенного клиента для будущей Game Session.
    Console.WriteLine($"Admitted: {peer.ClientId.Value}");
};

server.Protocol.PeerLeft += (peer, formerId) =>
{
    // Удалить привязки игрока/ownership по formerId.
};

client.Protocol!.PeerRejected += (peer, reason) =>
    Console.WriteLine($"Rejected: {reason}");

server.Start(new NetworkListenEndpoint("127.0.0.1", 7777));
client.Start(new NetworkListenEndpoint("127.0.0.1", 7778));
var connection = client.Connect(new NetworkEndpoint("127.0.0.1", 7777));

// Регулярно вызывать на каждой стороне её собственный Update:
// server.Update();
// client.Update();
// Игровой обмен начинается после ApplicationConnectionReady.
~~~

Для WebSocket передаются те же options, но на стороне сервера используется уже существующий hosting adapter, а обе сессии стартуют без listen endpoint. Dedicated и Listen Server используют один серверный протокол; Host и Runtime его не создают автоматически.

#### Handshake и идентичность

`NetworkProtocolIdentity` содержит ненулевые `ProtocolVersion`, `ApplicationProtocolVersion` и непустой стабильный `ApplicationId` (Guid). Текущая версия протокола — 2. Identity дополнительно содержит SimulationVersion (uint, по умолчанию 0). Все четыре значения должны совпасть точно; negotiation диапазона версий не реализована. При изменении несовместимой игровой схемы приложение должно обновлять свою protocol version. Для детерминированной сессии передавай (uint)DeterministicSimulationVersion.Current как четвёртый аргумент identity. Ноль означает отсутствие требования конкретной версии симуляции, но не является wildcard. Формат identity v1 не содержит этого поля и допускает только ноль; совместимость v1 и v2 не гарантируется.

Состояния `NetworkPeerState` независимы от `NetworkConnectionState`:

| Состояние peer | Значение |
|---|---|
| Negotiating | Transport уже Connected, handshake ещё не завершён |
| AwaitingConfirmation | ID зарезервирован, ожидается подтверждение/отправка подтверждения |
| Admitted | Локальный протокол принял peer, игровой обмен разрешён |
| Closing | Допуск отозван, может продолжаться обмен управляющими сообщениями завершения |
| Closed | Peer удалён из активных отображений |

1. Клиент отправляет `ClientHello` с identity и необязательным `AdmissionData`.
2. Сервер проверяет совместимость, capacity и синхронную `AdmissionPolicy`. При успехе резервирует ID и отправляет `AdmissionAccepted`.
3. Клиент проверяет ответ, отправляет `AdmissionAck` с полученным ID и локально становится Admitted, если отправка Ack принята транспортом.
4. Сервер становится Admitted только после получения соответствующего Ack. Повторные корректные Hello/Ack не выдают второй ID и не вызывают новый допуск. Первые reliable игровые сообщения клиента доставляются после Ack; unreliable пакет, пришедший раньше server-side admission, будет отброшен.

`NetworkClientId` — отдельный readonly record struct с ненулевым `ulong Value`; 0 — Invalid. Сервер выдаёт ID из монотонного счётчика своего экземпляра `NetworkSession` / `NetworkPeerProtocol`, включая повторные Start/Stop; пропуски возможны из-за незавершённых резервирований. ID не является глобальным между серверами, постоянным аккаунтом, PlayerId, NetworkNodeId или локальным ConnectionId. При reconnect создаётся новый ID; восстановление игрового участника — отдельная политика Game Session.

`NetworkPeer.ClientId` и методы `TryGetClientId(ConnectionId, out NetworkClientId)` / `TryGetConnectionId(NetworkClientId, out ConnectionId)` предоставляют только действующие admitted ID. Резервированный ID до admission не доступен через эти отображения. `TryGetPeer` и `Peers` позволяют наблюдать также negotiating и closing peers.

#### Admission и ограничения

`NetworkAdmissionRequest` предоставляет локальное соединение, identity и непрозрачные данные клиента (максимум 256 байт). `NetworkAdmissionResult.Accept()` разрешает допуск; `Reject(reason)` или default result отклоняет. Если policy не задана, совместимый клиент в пределах capacity принимается. Callback выполняется синхронно в session pump: не блокируй его длительным I/O. Исключение policy преобразуется в `InternalError` без передачи текста исключения клиенту.

`NetworkAdmissionReason`: `None` (успех), `ProtocolVersionMismatch`, `ApplicationMismatch`, `ApplicationVersionMismatch`, `ServerFull`, `AdmissionDenied`, `InvalidHandshake`, `ProtocolViolation`, `InternalError`, `SimulationVersionMismatch`. При отказе сервер отправляет `AdmissionRejected`, клиент подтверждает его `CloseAck`; причина доступна в `PeerRejected` и `NetworkPeer.AdmissionReason`. При переполнении pending limit, неверном направлении либо обрыве транспорта структурированная причина на удалённой стороне не гарантируется.

| Свойство NetworkProtocolOptions | По умолчанию | Смысл |
|---|---:|---|
| HandshakeTimeout | 10 с | От установления transport до завершения локального admission |
| HeartbeatInterval | 2 с | Интервал попытки Ping при отсутствии ожидающего Pong |
| HeartbeatTimeout | 10 с | От admission или последнего соответствующего Pong до принудительного закрытия |
| GracefulCloseTimeout | 2 с | Максимальное ожидание завершения protocol close |
| MaxPendingPeers | 128 | Лимит серверных не-admitted peers, включая closing |
| MaxAdmittedPeers | 64 | Лимит admitted peers и незавершённых резервирований ID |

Все интервалы и лимиты положительные; HeartbeatTimeout должен быть больше HeartbeatInterval. Данные admission копируются при создании контроллера. Размер управляющего payload ограничен 512 байтами; управление использует зарезервированный `PacketId(65533)` на Reliable. Не используй этот ID в игровых сообщениях protocol session.

#### Граница игрового обмена и события

- `ConnectionConnected` / `ConnectionAccepted` описывают только transport; не регистрируй по ним игрока в protocol mode.
- `PeerAdmitted(NetworkPeer)` публикует допущенный peer. `ApplicationConnectionReady(NetworkConnection)` вызывается после него, если соединение всё ещё допущено. В raw-режиме Ready следует за transport establishment.
- `NetworkSession.Send` возвращает false до admission и после отзыва допуска, а также для зарезервированного control ID. Входящие игровые пакеты до admission отбрасываются; control packets обрабатываются внутри Engine и не вызывают `PacketReceived`. Typed messaging, command/hash channels и replication используют этот же фильтр.
- В protocol mode `TryReceive` недоступен (InvalidOperationException); используй Update + PacketReceived. Не обходи фильтр через прямую работу с переданным transport.
- `PeerLeft(NetworkPeer, NetworkClientId)` публикуется при отзыве допуска (до физического закрытия при orderly close; при неожиданном transport disconnect — во время его обработки) и передаёт прежний ID явно: `peer.ClientId` уже Invalid. `PeerClosed(NetworkPeer, NetworkPeerCloseReason)` сообщает об окончательной очистке. `PeerRejected` не заменяет `PeerClosed`.
- `PeerClosed` — также уведомление о закрытии незавершённого handshake. Сбой исходящего transport connect до создания peer по-прежнему сообщается через `ConnectionFailed`.
- Все session/protocol операции и callbacks выполняются в контексте владельца сессии: сетевые события приходят при Update, локальные Disconnect/Stop могут вызвать callbacks синхронно. Не вызывай Update реентрантно и не меняй сессию из нескольких потоков.

#### Heartbeat и завершение

Сессия проверяет monotonic deadlines в Update до обработки входящих пакетов. Heartbeat обновляется только по соответствующему текущему Ping ответу Pong; обычный игровой трафик, дубликаты и неподходящие Pong не продлевают срок. При отказе отправки Pong сохраняется не более одного ожидающего ответа на peer, повторяемого при последующих Update до закрытия peer или успешной отправки. Это не продлевает deadline. Неудачные handshake sends по-прежнему завершают admission отказом/закрытием. Если приложение перестало вызывать Update, протокол не обслуживает handshake/heartbeat/deadlines. Для нормальной работы нужен регулярный polling на обеих сторонах.

`Disconnect` для существующего protocol peer инициирует асинхронный обмен Close/CloseAck, сразу отзывая допуск. Инициатор закрывает transport после подтверждения либо по deadline. Причины закрытия: `LocalDisconnect`, `RemoteDisconnect`, `TransportDisconnected`, `AdmissionRejected`, `HandshakeTimeout`, `HeartbeatTimeout`, `ProtocolViolation`, `SessionStopped`, `InternalError`. `RemoteCloseReason` — сообщённая другой стороной причина, но она информационная и не является доказательством события. Timeout и неожиданный disconnect приводят к локальной очистке; удалённая сторона может получить только транспортное отключение или собственный timeout. `Stop` / `Dispose` закрывают соединения принудительно, без ожидания CloseAck.

Protocol admission не создаёт Game Session, игрока или права ownership; он только разрешает обмен прикладными сообщениями. Game Session должна использовать PeerAdmitted/PeerLeft и ID mapping, а серверный command ingress дополнительно проверять принадлежность участника, ownership и игровые правила. Для надёжного начального обмена используй Reliable. AdmissionData и heartbeat не обеспечивают криптографическую аутентификацию, шифрование, защиту от replay или DoS.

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

NetworkMessageChannel подключается к событиям NetworkSession.PacketReceived. На одной NetworkSession идентификаторы пакетов являются частью общего прикладного протокола: не переиспользуй PacketId 1 и 2, если работают встроенные NetworkCommandChannel или NetworkStateHashChannel, PacketId 4 при использовании NetworkCommandSender/Receiver и PacketId 5 при использовании [NET-06 replication channels](Networking-Replication.md). PacketId 3 относится к удалённому legacy replication protocol и не используется новой репликацией.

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

### Совместимость lockstep

NetworkLockstep при наличии Peer Protocol требует текущую версию детерминированной симуляции и допускает регистрацию только admitted соединений. Raw NetworkSession сохраняет прежний режим без автоматической проверки версии и допуска. Приложение отвечает за совместимость игровых правил и начального состояния.

### Общее обновление session

NetworkCommandChannel.Update() и NetworkStateHashChannel.Update() делегируют вызов NetworkSession.Update(). Если несколько channels используют одну session, не рассматривай их как независимые transport loops: централизуй polling общей NetworkSession и используй каналы для отправки/получения своих сообщений.

### Authoritative command envelopes (NET-05)

NetworkCommandEnvelope содержит Sequence (ulong, ненулевой), TargetTick и IReadOnlyList<ICommand>. NetworkCommandSender.Send(connection, envelope) отправляет Reliable packet ID 4 (зарезервировать отдельно от lockstep IDs 1/2 и replication ID 3). NetworkCommandEnvelopeSerializer использует явный ReplayCommandRegistry; для сети нужен отдельный registry разрешённых игровых типов. NetworkCommandLimits по умолчанию: 16 КиБ payload и 32 команды на batch. Ограничения проверяются до декодирования списка; сериализация JSON не является подтверждением авторизации.

Серверный receiver и bounded ingress находятся в [GameSessions](Networking-GameSessions.md). NetworkCommandChannel остаётся самостоятельным lockstep механизмом. Не изменять World из сетевого callback. Зарегистрированные типы и их конвертеры должны безопасно обрабатывать недоверенные данные; произвольные исключения пользовательского кода не изолируются.

## 8. Безопасность и границы текущей реализации

Текущая подсистема предоставляет транспорт, адресацию, простые топологии, фиксированную authority и сериализацию сообщений. В ней не следует предполагать наличие функций, которые кодом не реализованы:

1. Опциональный protocol handshake проверяет совместимость и admission, но встроенной криптографической аутентификации, шифрования уровня Engine, защиты от подмены peer или управления ключами нет.
2. Встроенного discovery, matchmaking, relay, NAT traversal и автоматического восстановления session после разрыва нет.
3. UdpTransport работает только с IPv4 и не реализует надёжность самостоятельно.
4. Transport connect и protocol admission — отдельные процедуры; в raw-режиме admission не выполняется. Handshake сам по себе не означает вступления в Game Session.
5. NET-02 ограничивает transport memory/queues, окна, polling и повторы. При постоянной перегрузке возможны отказ Send, задержка или отключение; adaptive congestion control, RTT-based pacing, per-peer rate limiting и защита от DDoS не реализованы. WebSocket использует TCP flow/congestion control, а собственный UDP wrapper не является его эквивалентом.
6. Встроенный FixedNetworkAuthority не выполняет выбор нового authority или migration.
7. Топологии строятся по переданному приложением списку узлов, а не по автоматически найденному составу сети.
8. NetworkCommandChannel и NetworkStateHashChannel передают данные, но не запускают tick, не применяют команды и не выполняют rollback.
9. ECS replication находится в отдельном Engine.Networking.Replication и требует собственной настройки компонентов, registries и channel.
10. Transport валидирует envelope, но не гарантирует безопасность/стоимость прикладного распаковывания данных. Для admission policy, serializers и command ingress нужны соответствующие ограничения и проверка authority/ownership; подбирай `SerializationContext` под размеры сообщений, а не полагайся только на transport packet limit. Для публичного deployment нужны отдельная проверка сериализаторов, authentication, secure transport и host-level resource/rate limits.

Не считай успешный возврат Send подтверждением того, что удалённая игра обработала сообщение. Для прикладных операций, которым нужно подтверждение бизнес-смысла (например, принятие покупки, сохранение результата матча или подтверждение команды), определяй отдельный ответный протокол.

## 9. Проверки реализации

В Engine.Tests/Networking есть проверки для:

- LoopbackTransport — соединение, принятие, отправка, capability, capacity и byte budgets;
- UdpTransport — обмен через реальный локальный UDP socket, capability, datagram/queue limits и один bounded receive batch за Update;
- WebSocketTransport — lifecycle, reliable-only capability, capacity до завершения close/consumption событий, segment limit, fairness и обмен с ASP.NET Core/Kestrel hosting adapter через реальное WebSocket-соединение;
- ReliableNetworkTransport — ordered delivery, ACK только после сохранения, send/reorder/ready budgets, loss/duplicate/reorder, backoff и timeout, освобождение capacity и ограниченный polling (ReliableNetworkTransportWindowTests);
- NetworkSession — соединения, события PacketReceived и обнаружение disconnect, lifecycle/packet budgets и сохранение порядка establishment;
- Protocol — сериализация bounded control messages, compatibility/admission, ёмкость, дубликаты, отзыв ID, фильтрация игрового обмена, тайм-ауты, heartbeat и close; `NetworkPeerRealTransportTests` проверяет допуск, отказ, reconnect и heartbeat через реальные Reliable UDP и WebSocket/Kestrel в локальном Linux-окружении;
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
