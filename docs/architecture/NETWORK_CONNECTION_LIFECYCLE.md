# Network Connection Lifecycle — архитектурный контракт

**Дата:** 2026-12-17  
**Статус:** transport connection lifecycle, endpoint separation и WebSocket server accept boundary реализованы; NET-01 добавляет отдельный опциональный peer lifecycle. WebTransport provider остаётся будущим этапом.  
**Область:** текущий transport connection lifecycle и требования к его использованию новыми backend.  
**Связанные документы:** [NETWORKING.md](NETWORKING.md), [NETWORK_TRANSPORT_EVALUATION.md](NETWORK_TRANSPORT_EVALUATION.md), [../roadmaps/NET.md](../roadmaps/NET.md).

## 1. Назначение

Документ определяет, как VibeEngine2 представляет установление и завершение транспортного соединения независимо от конкретной реализации: собственного UDP, Loopback, LiteNetLib или будущего backend.

Цель — зафиксировать общую семантику асинхронного Connect/Accept/Disconnect, уже реализованную в Engine.Networking, и определить требования к новым backend. Транспорт может устанавливать связь асинхронно, отклонять запрос или завершать попытку по timeout.

Здесь рассматривается только транспортный connection lifecycle. Handshake прикладного протокола, authentication/admission и вступление в Game Session являются отдельными слоями.

## 2. Текущее состояние реализации

Проверены актуальные исходники:
- `Engine.Networking/Connections/NetworkConnection.cs`;
- `Engine.Networking/Connections/NetworkConnectionState.cs`;
- `Engine.Networking/Sessions/NetworkSession.cs`;
- `Engine.Networking/Transport/INetworkTransport.cs`;
- `Engine.Networking/Transport/UdpTransport.cs`;
- `Engine.Networking/Transport/LoopbackTransport.cs`;
- `Engine.Networking/Transport/ReliableNetworkTransport.cs`.

Базовый lifecycle уже реализован:

- `NetworkConnectionState` содержит `Disconnected`, `Connecting`, `Connected`, `Disconnecting` и `Failed`.
- `NetworkSession.Connect()` вызывает transport `Connect()`, создаёт `NetworkConnection` в состоянии `Connecting` и возвращает её вызывающему коду.
- `INetworkTransport.TryReceiveConnectResult()` выдаёт асинхронный результат исходящей попытки.
- `NetworkSession.Update()` обрабатывает результат: успешная попытка переводится в `Connected` и вызывает `ConnectionConnected`; отказ переводится в `Failed`, вызывает `ConnectionFailed` и удаляет запись из активной коллекции.
- Входящий peer поступает через `TryAccept()`; `NetworkSession.Update()` создаёт для него входящий `NetworkConnection` в состоянии `Connected` и вызывает `ConnectionAccepted`.
- Удалённое завершение обрабатывается через `TryReceiveDisconnect()` в `NetworkSession.Update()`.
- `ReliableNetworkTransport` проксирует lifecycle своего внутреннего транспорта.

`LoopbackTransport` может установить пару локальных соединений немедленно, но результат исходящего подключения помещает в очередь. Внешняя `NetworkSession` всё равно наблюдает переход из `Connecting` в `Connected` через свой `Update()`.

`UdpTransport` выполняет handshake между peers и публикует результат исходящей попытки после подтверждения установления соединения. Входящий peer публикуется после transport-level handshake.

**Endpoint/listener separation реализовано:** `NetworkEndpoint` используется для исходящего remote `Connect()` и адреса удалённого peer, а `NetworkListenEndpoint` задаёт локальное прослушивание. `INetworkTransport.Start(NetworkListenEndpoint?)` допускает `null`, чтобы клиентский backend мог запуститься без listener. Существующие `UdpTransport` и `LoopbackTransport` по-прежнему требуют ненулевой listen endpoint.

`NetworkConfiguration` хранит `LocalListenEndpoint` отдельно от `LocalNode.Endpoint`; старый конструктор сохраняет совместимое поведение для host/port endpoint, а новый принимает listen endpoint явно. Фасады ClientServer/P2P также предоставляют overload с явным listen endpoint.

Это изменение разделяет локальный bind и удалённое назначение, но само по себе не реализует advertised endpoint mapping, NAT traversal или динамическое peer discovery. `NetworkTopologyConnector` по-прежнему использует статические `NetworkNode.Endpoint` и точное сопоставление endpoint для известных peers. Server accept boundary для WebSocket остаётся отдельной задачей интеграции.

## 3. Разделение трёх уровней

Connection lifecycle не должен смешивать три разных понятия.

### 3.1. Transport Connection

Отвечает только за то, что выбранный транспорт установил канал между двумя peers и может доставлять пакеты.

Владелец: Engine.Networking transport и NetworkSession.

### 3.2. Protocol Peer Lifecycle

Отвечает за совместимость протокола, версию приложения, admission и protocol disconnect. NET-01 реализует отдельный `NetworkPeerState`: Negotiating, AwaitingConfirmation, Admitted, Closing, Closed. Это не расширение NetworkConnectionState: подключённый transport peer может ещё не пройти проверку или быть отклонён.

В protocol mode до Admitted и после начала Closing NetworkSession блокирует прикладные сообщения; управляющий пакет остаётся внутренним. Результаты допуска, NetworkClientId и причины завершения доступны через `NetworkSession.Protocol`. `ApplicationConnectionReady` отделяет доступность игрового обмена от `ConnectionConnected` / `ConnectionAccepted`. Для установленного protocol peer `NetworkSession.Disconnect` инициирует graceful close; контракт `INetworkTransport.Disconnect` не изменён. Подробнее — [Networking API](../API/Networking.md#опциональный-режим-peer-protocol-net-01).

Допуск не является встроенной криптографической аутентификацией и не означает присоединения к Game Session. Raw-режим сохраняет прежний транспортный контракт.

### 3.3. Game Session Membership

Отвечает за присоединение допущенного NetworkClient к конкретной логической игровой сессии и связывание с игровым Player/participant.

Владелец: Game или серверная композиция приложения по согласованному контракту. NetworkSession не должна превращаться в Game Session.

## 4. Целевой transport lifecycle

### 4.1. Исходящее подключение

1. Приложение вызывает NetworkSession.Connect(endpoint).
2. Транспорт начинает попытку и сразу возвращает локальный ConnectionId. Сам факт возврата ID не означает, что peer доступен.
3. NetworkSession создаёт NetworkConnection в состоянии Connecting и возвращает её вызывающей стороне.
4. Транспорт выполняет свой connection handshake в соответствии со своей реализацией.
5. Результат подключения попадает в polling/event queue транспорта.
6. Во время NetworkSession.Update() успешный результат переводит connection в Connected и вызывает ConnectionConnected.
7. Отказ, timeout или ошибка переводят попытку в терминальное состояние Failed, вызывают ConnectionFailed и удаляют её из активного набора Connections.

Синхронные исключения допустимы для локальных ошибок начала операции: transport не запущен, некорректный endpoint, невозможность создать локальный socket/peer. Удалённый отказ и timeout являются асинхронным результатом попытки.

### 4.2. Входящее подключение

1. Транспорт обнаруживает запрос от удалённого peer.
2. Реализация transport завершает собственный handshake и выполняет необходимые транспортные шаги принятия соединения.
3. Только после подтверждённого transport-level establishment транспорт публикует входящее соединение через TryAccept.
4. NetworkSession создаёт NetworkConnection в состоянии Connected и вызывает ConnectionAccepted.

ConnectionAccepted означает, что транспортное соединение установлено и принято transport backend. Это не означает, что клиент прошёл protocol admission или вступил в Game Session.

Если библиотека предоставляет отдельный request/accept API, adapter использует его на transport-level boundary. Решение о допуске к игре остаётся на protocol/application boundary.

### 4.3. Завершение соединения

- Локальный Disconnect закрывает активное соединение или отменяет попытку в состоянии Connecting.
- Удалённое закрытие активного соединения поступает через disconnect event/queue и обрабатывается в NetworkSession.Update().
- Timeout или удалённый отказ во время Connecting являются результатом connect attempt, а не обычным disconnect после Connected.
- Поздние connect-result events после отмены/удаления попытки игнорируются.
- Stop/Dispose должны завершить все pending и connected connections без двойных terminal events.

## 5. Текущее контрактное поведение и требования к новым backend

Connect-result lifecycle и endpoint/listener separation уже реализованы в текущем C# API. Перечисленные ниже семантические требования обязательны для новых transport backend; WebSocket acceptor API и WebTransport server provider ещё не утверждены.

### 5.1. INetworkTransport

Текущий `INetworkTransport` уже реализует следующий контракт:
- Connect(endpoint) начинает исходящую попытку и возвращает локальный ConnectionId;
- transport публикует асинхронный результат исходящей попытки: Connected или Failed;
- TryAccept возвращает входящего peer только после transport-level establishment;
- TryReceiveDisconnect сообщает о разрыве ранее установленного соединения;
- Disconnect(ConnectionId) также должен уметь отменять pending outbound attempt;
- polling не блокирует игровой поток и не вызывает игровые callbacks на внутренних сетевых потоках.

Предпочтительно представлять результат исходящей попытки типизированным значением с ConnectionId, статусом и безопасной диагностикой/причиной ошибки. Не раскрывать типы исключений и peer handles конкретной библиотеки.

Точное имя метода/типа и необходимость унификации всех transport events будут определены при согласовании публичного API. Не следует проектировать контракт под LiteNetLib, пока его можно выразить общими терминами.

### 5.2. NetworkSession

- Connect возвращает NetworkConnection в Connecting.
- ConnectionConnected вызывается только после подтверждённого результата транспорта.
- ConnectionAccepted вызывается для входящего соединения, уже установленного transport backend.
- Ввести событие ошибки исходящей попытки, например ConnectionFailed, с типизированной причиной.
- Send разрешён только для connection в Connected.
- PacketReceived не должен приходить для pending, failed или disconnected connection.
- Все lifecycle transitions и пользовательские события обрабатываются через NetworkSession.Update() в вызывающем потоке, а не из произвольного transport callback.
- Connections представляет только активные/pending connections; failed и завершённые соединения удаляются из коллекции после terminal event. Внешняя ссылка на NetworkConnection может сохранить terminal state и результат.

### 5.3. NetworkConnectionState

Существующие состояния полезны и должны сохранить смысл:
- Connecting — исходящая попытка выполняется;
- Connected — transport connection подтверждён;
- Disconnecting — локальное завершение начато;
- Disconnected — установленное соединение закрыто или pending попытка отменена.

Для неуспешной попытки используется отдельное терминальное состояние Failed. Причина отказа хранится отдельно в типизированном FailureReason, а не кодируется строкой внутри enum.

Значение Connected строго означает transport-established. Оно не означает protocol-admitted, authenticated или joined-to-game.

## 6. Рекомендуемая схема состояний

### Исходящая попытка

```text
Connect()
   |
Connecting
   |--------------------|
   |                    |
Transport connected   Refused / timeout / error
   |                    |
Connected              Failed
   |
Disconnect()
   |
Disconnecting
   |
Disconnected
```

### Входящий peer

```text
Remote transport handshake
          |
Transport accepts peer
          |
TryAccept
          |
Connected
          |
Protocol negotiation / admission
          |
Admitted or Rejected
```

Последний блок — уже другой lifecycle, принадлежащий protocol layer. При Rejected транспортное соединение закрывается, но NetworkConnectionState не должен превращать Rejected в отдельное игровое состояние.

## 7. Обязательная независимость от provider

Общий API не должен раскрывать:
- LiteNetLib NetPeer/ConnectionRequest/DisconnectInfo;
- ENet peer/host handles;
- SteamNetworkingSockets handles;
- QUIC connection/stream objects.

Каждый backend переводит собственные события и коды ошибок в engine-level результаты. Движок может предоставлять дополнительную диагностическую информацию, но она не должна быть обязательной для принятия решений игровым кодом.

Loopback, собственный UDP и сторонние адаптеры реализуют одинаковую семантику. Это позволяет менять реализацию без переписывания NetworkSession, protocol lifecycle и Game.

## 8. Целевые проверки

Нужны только тесты, подтверждающие ключевые переходы и отказные сценарии:
1. Connect возвращает состояние Connecting, а не Connected.
2. Успешный transport result во время Update переводит outbound connection в Connected и вызывает событие один раз.
3. Refused/timeout завершает попытку в Failed, вызывает ошибочное событие и удаляет её из активного набора.
4. Send до Connected отклоняется.
5. Inbound TryAccept создаёт Connected transport connection, но не подразумевает protocol admission.
6. Disconnect во время Connecting отменяет попытку; поздний success result не восстанавливает connection.
7. Remote disconnect закрывает только соответствующее установленное соединение.
8. Stop/Dispose завершает pending/connected connections без повторных terminal events.
9. Loopback и реальный UDP/backend проверяют одну и ту же семантику, хотя время establishment у них может различаться.

Не добавлять отдельные тесты на все возможные внутренние очереди и приватные реализации. Интеграционные проверки должны подтверждать observable contract.

## 9. Зафиксированная семантика lifecycle

| Область | Рекомендация |
|---|---|
| Значение Connect() | Начать попытку; не утверждать Connected |
| Outbound success/failure | Отдельный асинхронный transport result |
| Inbound accept | Только после transport-level establishment |
| NetworkConnectionState | Только transport lifecycle |
| Protocol admission | Отдельная подсистема поверх transport |
| Game Session membership | Ответственность Game/application |
| Event execution | Через NetworkSession.Update(), без callbacks с сетевого потока |
| Provider-specific API | Только внутри адаптера |
| Loopback | Та же observable lifecycle semantics, даже если результат доступен сразу |

Эти решения могут уточняться при проектировании API, но их смысл должен сохраниться. Публичные имена и сигнатуры пока не утверждены.

## 10. Текущая форма реализованного API

Ниже приведены ключевые элементы API, сверенные с текущими исходниками. Connect-result lifecycle и разделение локального listen endpoint / удалённого endpoint уже реализованы; конкретный WebSocket acceptor API и серверная реализация WebTransport остаются открытыми.

### 10.1. Результат исходящей попытки

В пространстве имён Engine.Networking.Transport:

```csharp
public enum NetworkTransportConnectStatus : byte
{
    Connected = 0,
    Failed = 1
}

public readonly record struct NetworkTransportConnectResult(
    ConnectionId Connection,
    NetworkTransportConnectStatus Status,
    NetworkConnectionFailureReason? FailureReason = null);
```

В Engine.Networking.Connections:

```csharp
public enum NetworkConnectionFailureReason : byte
{
    Refused = 0,
    TimedOut = 1,
    TransportError = 2,
    Unknown = 255
}
```

В `INetworkTransport` уже присутствует:

```csharp
bool TryReceiveConnectResult(
    out NetworkTransportConnectResult result);
```

Контракт:
- Connect() возвращает ID сразу после начала локальной попытки;
- Connected result публикуется только после подтверждения transport connection;
- Failed result обязан содержать нормализованную FailureReason;
- provider-specific enum/exception/peer objects не покидают adapter;
- синхронные локальные ошибки начала попытки остаются исключениями;
- попытки и результаты обрабатываются polling-вызовами, без блокирования вызывающего потока.

### 10.2. NetworkSession и NetworkConnection

Реализованное поведение:
- `NetworkSession.Connect()` возвращает `NetworkConnection` в состоянии `Connecting`;
- `NetworkSession.Update()` читает `TryReceiveConnectResult()` и переводит состояние;
- `NetworkConnectionState` содержит терминальное значение `Failed`;
- `NetworkConnection` хранит nullable `FailureReason` для неуспешной исходящей попытки;
- `NetworkSession` публикует `ConnectionFailed(NetworkConnection, NetworkConnectionFailureReason)`;
- `ConnectionConnected` вызывается только для исходящего соединения после успешного результата;
- `ConnectionAccepted` вызывается для входящего соединения, которое `TryAccept()` вернул после transport-level establishment.

Failed connection удаляется из активной коллекции Connections после terminal event, но ссылка, ранее возвращённая из Connect(), сохраняет состояние Failed и FailureReason.

### 10.3. Локальная отмена и порядок обработки

Disconnect() для Connecting отменяет pending attempt и переводит объект в Disconnected; это не ошибка подключения. Если после отмены транспорт всё же выдаст поздний Connected/Failed result, NetworkSession игнорирует его, поскольку ConnectionId больше не зарегистрирован как pending.

В NetworkSession.Update() события должны обрабатываться в порядке, который сохраняет наблюдаемую последовательность:
1. outbound connect results;
2. inbound accepted connections;
3. remote disconnects;
4. packets.

Packets разрешено публиковать только для зарегистрированных Connected connections. Все callbacks остаются в потоке вызывающего NetworkSession.Update().

### 10.4. Реализация по существующим transport implementations

- LoopbackTransport: Connect() может завершить внутреннее связывание сразу, но должен положить результат Connected в очередь. Клиентская NetworkSession увидит Connected при следующем Update().
- `UdpTransport`: реализует двусторонний handshake request/challenge/confirm/established. Исходящая попытка завершается после подтверждения со стороны peer; pending-подключение ограничено timeout и повторными отправками. `TryAccept()` публикует входящий peer после transport-level establishment. Это собственный UDP control handshake, не связанный с LiteNetLib.
- ReliableNetworkTransport: передаёт connect results внутреннего транспорта наружу и не создаёт второй независимый handshake.
- LiteNetLib adapter: преобразует события library в те же ConnectResult/Accept/Disconnect контракты.

### 10.5. Контрактные проверки

1. Connect возвращает Connecting.
2. До подтверждения Send возвращает false и ConnectionConnected не вызывается.
3. Connected result во время Update вызывает ConnectionConnected один раз и разрешает Send.
4. Failed result переводит объект в Failed, сохраняет причину и вызывает ConnectionFailed один раз.
5. Connecting можно отменить; поздний результат игнорируется.
6. Входящий TryAccept создаёт Connected connection, но не подразумевает protocol admission.
7. Remote disconnect и Stop корректно завершают соответствующие connections.

Этот список определяет observable contract, который должен сохраняться при изменениях и новых backend; он не предписывает дублировать тесты на каждый внутренний метод.

## 11. WebSocket baseline и дальнейшее развитие

Endpoint/listener separation и общий connect-result lifecycle уже реализованы. Не требуется повторно реализовывать эти механизмы, переписывать `NetworkSession` или менять UDP handshake ради браузерных backend.

Исторический WebSocket baseline (реализован):

1. определить клиентский adapter на базе `ClientWebSocket`, который реализует существующий `INetworkTransport` и подключается через `NetworkEndpoint` URI;
2. определить server accept boundary в отдельном hosting adapter (например, через Kestrel), не добавляя ASP.NET Core зависимости в базовый `Engine.Networking`;
3. закрепить lifecycle принятого WebSocket, владение сокетом, отмену I/O и порядок Disconnect/Stop/Dispose;
4. использовать бинарные WebSocket messages с предварительной моделью «одно сообщение — один `NetworkPacket`»;
5. объявить только `Reliable` capability; отправка `Unreliable` через WebSocket должна отклоняться, а не скрыто преобразовываться;
6. согласовать bounded send/receive queues, backpressure и перевод асинхронных I/O событий в polling boundary `NetworkSession.Update()`.

Локальный Browser WebSocket transport baseline подтверждён отдельно. NET-01 затем проверил надтранспортный admission через реальные Reliable UDP и WebSocket/Kestrel; это не повторная проверка Browser WASM с новым protocol mode. Вернуться к WebTransport provider и Reliable streams + Unreliable datagrams следует при соответствующем требовании.

WebSocket и WebTransport остаются альтернативными реализациями общего `INetworkTransport`, а не composite transport. Одна `NetworkSession` использует одну транспортную реализацию; мультипротокольная серверная композиция не входит в этот этап.

LiteNetLib остаётся необязательным кандидатом для будущего нативного UDP backend и не является текущим следующим шагом.
