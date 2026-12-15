# Network Connection Lifecycle — архитектурное предложение

**Дата:** 2026-12-15  
**Статус:** целевой контракт предложен; публичный API не изменён.  
**Область:** Networking transport lifecycle перед подключением альтернативного backend.  
**Связанные документы:** [NETWORKING.md](NETWORKING.md), [NETWORK_TRANSPORT_EVALUATION.md](NETWORK_TRANSPORT_EVALUATION.md), [ROADMAP_NET.md](../ROADMAP_NET.md).

## 1. Назначение

Документ определяет, как VibeEngine2 представляет установление и завершение транспортного соединения независимо от конкретной реализации: собственного UDP, Loopback, LiteNetLib или будущего backend.

Цель — устранить предположение, что вызов Connect уже означает успешное подключение. Транспорт может устанавливать связь асинхронно, отклонять запрос или завершать попытку по timeout.

Здесь рассматривается только транспортный connection lifecycle. Handshake прикладного протокола, authentication/admission и вступление в Game Session являются отдельными слоями.

## 2. Текущее состояние

Проверены следующие актуальные файлы:
- Engine.Networking/Connections/NetworkConnection.cs;
- Engine.Networking/Connections/NetworkConnectionState.cs;
- Engine.Networking/Sessions/NetworkSession.cs;
- Engine.Networking/Transport/INetworkTransport.cs;
- Engine.Networking/Transport/UdpTransport.cs;
- Engine.Networking/Transport/LoopbackTransport.cs;
- Engine.Tests/Networking/NetworkSessionTests.cs;
- Engine.Tests/Networking/UdpTransportTests.cs.

Уже существует enum NetworkConnectionState со значениями Disconnected, Connecting, Connected и Disconnecting. Конструктор NetworkConnection изначально задаёт Connecting, но NetworkSession.Connect() немедленно заменяет его на Connected и вызывает ConnectionConnected.

Для входящего соединения NetworkSession.Update() получает TryAccept и сразу устанавливает Connected. Транспортного подтверждения исходящей попытки через INetworkTransport нет. TryReceiveDisconnect сообщает только о закрытии уже зарегистрированного соединения.

Текущий UdpTransport отправляет односторонний connect datagram. Сервер создаёт локальное соединение и ставит его в accept queue, но клиент не получает результат подтверждения установки соединения. Это подходит для локального probe, но не является достаточным общим контрактом асинхронного подключения.

LoopbackTransport создаёт соединение на обеих сторонах сразу, что удобно для тестов. Его поведение не должно заставлять общий API выглядеть синхронным: результат всё равно должен проходить через единый lifecycle и обрабатываться NetworkSession.Update().

## 3. Разделение трёх уровней

Connection lifecycle не должен смешивать три разных понятия.

### 3.1. Transport Connection

Отвечает только за то, что выбранный транспорт установил канал между двумя peers и может доставлять пакеты.

Владелец: Engine.Networking transport и NetworkSession.

### 3.2. Protocol Peer Lifecycle

Отвечает за совместимость протокола, версию игры/приложения, authentication и admission.

Предлагаемые состояния верхнего протокола:
- Negotiating;
- Authenticating;
- Admitted;
- Rejected;
- Closing;
- Closed.

Имена предварительные. Их не нужно помещать в NetworkConnectionState: подключённый transport peer может ещё не пройти проверку протокола или быть отклонён приложением.

До состояния Admitted допустимы только сообщения, необходимые для protocol handshake/admission. Игровые команды и replication не должны обрабатываться до admission.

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

## 5. Требования к публичным контрактам

Это семантические требования, а не утверждённый окончательный C# API.

### 5.1. INetworkTransport

Существующая форма может быть расширена минимально:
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

Для неуспешной попытки рекомендуется добавить отдельное терминальное состояние Failed, чтобы вызывающая сторона могла отличить отказ от нормального закрытия. Причина отказа должна быть отдельным типизированным результатом/данными, а не строкой внутри enum.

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

## 9. Решения, которые считаются рекомендуемыми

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

## 10. Предлагаемая форма API

Ниже — рекомендуемые имена и форма контракта для следующего этапа реализации. Это API design proposal, а не уже существующий код.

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

В INetworkTransport добавить:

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

Предлагаемые изменения:
- NetworkSession.Connect() возвращает NetworkConnection в Connecting;
- NetworkSession.Update() читает TryReceiveConnectResult и переводит состояние;
- NetworkConnectionState получает терминальное значение Failed;
- NetworkConnection хранит nullable FailureReason для неуспешной исходящей попытки;
- NetworkSession публикует ConnectionFailed(NetworkConnection, NetworkConnectionFailureReason);
- ConnectionConnected вызывается только для исходящего соединения после успешного результата;
- ConnectionAccepted вызывается для входящего соединения, которое TryAccept вернул после transport-level establishment.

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
- UdpTransport: требуется двустороннее подтверждение установления соединения и конечный timeout. TryAccept публикует inbound peer только после transport-level establishment. Формат wire-handshake определяется отдельно и не должен диктоваться LiteNetLib.
- ReliableNetworkTransport: передаёт connect results внутреннего транспорта наружу и не создаёт второй независимый handshake.
- LiteNetLib adapter: преобразует события library в те же ConnectResult/Accept/Disconnect контракты.

### 10.5. Минимальная целевая проверка

1. Connect возвращает Connecting.
2. До подтверждения Send возвращает false и ConnectionConnected не вызывается.
3. Connected result во время Update вызывает ConnectionConnected один раз и разрешает Send.
4. Failed result переводит объект в Failed, сохраняет причину и вызывает ConnectionFailed один раз.
5. Connecting можно отменить; поздний результат игнорируется.
6. Входящий TryAccept создаёт Connected connection, но не подразумевает protocol admission.
7. Remote disconnect и Stop корректно завершают соответствующие connections.

Это проверяет публичное наблюдаемое поведение без тестирования внутренних деталей очереди.

## 11. Следующий шаг

После принятия предложенной формы API:
1. реализовать connect-result contract в INetworkTransport, LoopbackTransport, UdpTransport и ReliableNetworkTransport;
2. обновить NetworkSession/NetworkConnection с Connecting/Connected/Failed и ConnectionFailed;
3. обновить точечные NetworkSession и transport tests;
4. проверить реальные UDP connect success/timeout semantics;
5. затем выполнить LiteNetLib adapter spike поверх готового контракта.

До завершения этого этапа не добавлять обязательную зависимость LiteNetLib и не менять Engine.Runtime или Game API.
