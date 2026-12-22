# Оценка транспортной основы VibeEngine2

**Дата исследования:** 2026-12-17  
**Дата актуализации документа:** 2026-12-22  
**Статус исследования на 2026-12-17:** WebSocket и WebTransport приняты к проектированию для Browser → Dedicated Server. Server-side WebTransport feasibility требует отдельного прототипа; общий native UDP/security stack не выбран.  
**Область:** этап 1.1 ROADMAP NET.  
**Связанные документы:** [Сетевая архитектура](NETWORKING.md), [ROADMAP NET](../roadmaps/NET.md).

Этот документ сохраняет исходное сравнение транспортов, контекст решений и требования к прототипам на дату исследования. Описания состояния реализации и незакрытых проверок ниже относятся к тому снимку, а не к актуальной master. Актуальные контракты и архитектурные решения ведутся в [Networking API](../API/Networking.md) и [сетевой архитектуре](NETWORKING.md), статусы задач и результаты проверок — в [ROADMAP NET](../roadmaps/NET.md) и [ROADMAP WEB](../roadmaps/WEB.md). Внешние источники и исходный код при данной документационной актуализации повторно не проверялись.

## 1. Вывод

Для нейтрального игрового UDP transport backend первым кандидатом для ограниченного интеграционного прототипа является **LiteNetLib**.

Это не означает, что библиотека уже выбрана как обязательная зависимость Engine.Networking. Рекомендуется проверить её через отдельный adapter project, не связывая базовый networking API с конкретной реализацией.

Отдельное решение требуется для защиты соединений. Надёжная доставка, контрольная сумма и пароль подключения сами по себе не заменяют криптографическую аутентификацию, целостность и конфиденциальность публичного сетевого канала. LiteNetLib рассматривается прежде всего как транспорт доставки, а не как законченный security stack.

**Предварительное направление:**
- сохранить INetworkTransport как границу между NetworkSession и конкретной транспортной реализацией;
- не расширять собственный UDP/reliable протокол до завершения сравнения и прототипа;
- проверить LiteNetLib в отдельном adapter project;
- не подключать LiteNetLib напрямую к Engine.Runtime или игровым правилам;
- отдельно оценить security adapter и Steam-specific transport;
- не считать результат прототипа production-готовым решением.

## 2. Точка интеграции VibeEngine2 на дату исследования

Проверены:
- Engine.Networking/Engine.Networking.csproj;
- Engine.Networking/Transport/INetworkTransport.cs;
- Engine.Networking/Transport/NetworkTransportCapabilities.cs;
- Engine.Networking/Transport/UdpTransport.cs;
- Engine.Networking/Transport/ReliableNetworkTransport.cs;
- Engine.Networking/Sessions/NetworkSession.cs.

Текущее состояние:
- Engine.Networking нацелен на net8.0;
- INetworkTransport предоставляет Start/Stop, Connect/Accept, Send/Receive и Disconnect;
- API транспорта синхронный и poll-based;
- NetworkTransportCapabilities различает только Reliable и Unreliable;
- NetworkSession.Update() опрашивает отключения, входящие подключения и пакеты;
- NetworkSession.Connect() создаёт NetworkConnection в состоянии Connecting; результат обрабатывается через TryReceiveConnectResult() во время NetworkSession.Update();
- UdpTransport использует IPv4 и собственный UDP control/data envelope;
- ReliableNetworkTransport самостоятельно реализует ACK, sequence, retransmit и reorder logic поверх unreliable transport.

### 2.1. Transport connection lifecycle

Общий асинхронный transport connection lifecycle уже реализован в текущем коде и описан в [NETWORK_CONNECTION_LIFECYCLE.md](NETWORK_CONNECTION_LIFECYCLE.md).

`NetworkSession.Connect()` создаёт соединение в состоянии `Connecting`; transport публикует результат через `TryReceiveConnectResult()`; `NetworkSession.Update()` переводит соединение в `Connected` или `Failed` и публикует соответствующее событие. Входящие соединения поступают через `TryAccept()` после transport-level establishment.

Для нового backend требуется сопоставить его native connect/accept/disconnect events с существующим контрактом. Повторно проектировать или реализовывать этот lifecycle ради LiteNetLib или WebSocket не нужно.

`NetworkEndpoint` и `NetworkListenEndpoint` теперь разделены: `Connect()` принимает удалённый `NetworkEndpoint`, а `Start(NetworkListenEndpoint?)` получает nullable локальный endpoint прослушивания. `NetworkConfiguration.LocalListenEndpoint` и overload фасадов позволяют задавать его независимо от `NetworkNode.Endpoint`. Подробности и ограничения static topology зафиксированы в [NETWORK_CONNECTION_LIFECYCLE.md](NETWORK_CONNECTION_LIFECYCLE.md).

### 2.2. Ограничение delivery API

Текущие capabilities выражают только Reliable и Unreliable. LiteNetLib предлагает более подробные delivery modes, включая reliable ordered/unordered/sequenced и unreliable sequenced. Для первого adapter достаточно сопоставить существующие два канала с подходящими режимами, но при этом нельзя терять понимание, что семантика доставки у библиотеки богаче текущего контракта.

Если появится реальный потребитель дополнительных режимов, следует расширить общий API осознанно. Не нужно заранее копировать все режимы конкретной библиотеки в Engine API.

### 2.3. Не дублировать надёжность

Если transport backend уже реализует reliable delivery, его нельзя дополнительно оборачивать текущим ReliableNetworkTransport для тех же пакетов. Иначе появятся два уровня sequence/ACK/retransmit, усложняя задержки, буферы и диагностику.

Adapter должен сам сопоставлять engine delivery channel с выбранным режимом конкретной библиотеки. Текущий custom reliable wrapper остаётся отдельной реализацией, пока не принято решение о его дальнейшем статусе.

## 3. Сравнение кандидатов

### 3.1. LiteNetLib — основной кандидат для прототипа

Источники: [NuGet LiteNetLib](https://www.nuget.org/packages/LiteNetLib/), [репозиторий и README](https://github.com/RevenantX/LiteNetLib).

Проверенные характеристики на дату документа:
- пакет 2.1.5, опубликован 26 октября 2026 года;
- MIT license;
- пакет имеет target frameworks net8.0 и netstandard2.1, без дополнительных package dependencies;
- поддерживает Windows, macOS и Linux, а также перечисленные в README игровые/.NET платформы;
- reliable ordered, reliable unordered, reliable sequenced, unreliable sequenced и обычную unreliable delivery;
- automatic fragmentation reliable packets, MTU detection, packet merge;
- IPv4/IPv6;
- packet-loss/latency simulation и connection statistics;
- API использует event listener и явный PollEvents(), что концептуально совместимо с polling-подходом VibeEngine2.

Преимущества:
- managed C# библиотека без отдельного native runtime package;
- минимальный риск зависимости от конкретного игрового Host;
- можно использовать в Player-Hosted и Dedicated Server через одну и ту же транспортную реализацию;
- функциональность закрывает несколько ограничений текущего UDP transport.

Ограничения:
- connection establishment асинхронен и требует корректного Connecting/Connected lifecycle в Engine;
- перечисленные transport features не решают protocol admission и игровые ownership checks;
- README перечисляет CRC32C checksums и connection key, но это нельзя считать полноценной криптографической защитой канала;
- NAT hole punching не равен relay-сервису и не гарантирует прохождение соединения через любой NAT/firewall;
- более богатые delivery modes потребуют аккуратного сопоставления с Engine API.

**Оценка:** необязательный кандидат для будущего native UDP adapter spike. Это не браузерный transport и не часть текущего MVP; использование как единственного публичного internet transport нельзя утверждать без отдельного решения по безопасности.

### 3.2. ENet-CSharp — технически подходящий, но с native deployment cost

Источник: [ENet-CSharp repository](https://github.com/nxrighthere/ENet-CSharp).

Проверенные характеристики:
- MIT license;
- sequencing, channels, reliability, fragmentation/reassembly, aggregation;
- dual-stack IPv4/IPv6;
- есть managed C# assembly, но package содержит native libraries;
- опубликованные бинарные пакеты README ограничивает традиционными платформами Windows, Linux и macOS x64;
- API обрабатывает сетевые события polling-вызовами (CheckEvents / Service).

Преимущества:
- UDP-oriented модель для игровых пакетов;
- доставка, фрагментация и каналы уже решаются на уровне библиотеки;
- может быть альтернативой для desktop/server сценария.

Ограничения:
- native dependencies повышают стоимость публикации Runtime и поддержки разных OS/CPU архитектур;
- отдельные mobile/console цели потребуют сборки и сопровождения соответствующих native binaries;
- security не следует считать решённым только за счёт ENet transport.

**Оценка:** разумный резервный кандидат, но LiteNetLib проще как первый managed backend.

### 3.3. Riptide — более высокий уровень, не только transport backend

Источник: [Riptide repository](https://github.com/RiptideNetworking/Riptide).

Проверенные характеристики:
- MIT license;
- позиционируется как C# networking solution для multiplayer games;
- заявлены UDP, TCP и Steam transports;
- репозиторий содержит отдельные PlayerHosted и DedicatedServer demos.

Преимущества:
- примеры охватывают оба интересующих способа размещения сервера;
- готовые игровые connection/message механизмы;
- несколько типов transport.

Ограничения:
- Riptide предоставляет собственную messaging/connection модель, поэтому его интеграция может затронуть больше, чем только реализацию INetworkTransport;
- не следует предполагать, что его типы и протокол можно напрямую встроить в текущие NetworkSession, packet и serializer contracts;
- наличие Steam transport не означает универсальную security-модель для других transport implementations.

**Оценка:** сравнивать как альтернативный более высокий networking stack, если будет принято решение заменять текущую модель целиком. Не основной кандидат на узкий transport adapter.

### 3.4. SteamNetworkingSockets — сильный опциональный backend для Steam-игр

Источники: [ISteamNetworkingSockets API](https://partner.steamgames.com/doc/api/ISteamNetworkingSockets), [Steam Datagram Relay](https://partner.steamgames.com/doc/features/multiplayer/steamdatagramrelay).

Проверенные возможности:
- message-oriented connection API;
- reliable и unreliable delivery;
- fragmentation/reassembly и retransmission;
- шифрование и аутентификация;
- direct UDP over IPv4/IPv6;
- relayed P2P connections;
- поддержка client-to-server и P2P схем, включая dedicated server сценарии.

Преимущества:
- закрывает transport security значительно полнее, чем обычная reliable UDP библиотека;
- relay помогает в сценариях, где прямое соединение между игроками затруднено;
- Steam API поддерживает как Player-Hosted/P2P, так и Dedicated Server.

Ограничения:
- интеграция с Steamworks и идентичностью Steam;
- Valve relay network доступна через Steamworks SDK/партнёрскую инфраструктуру; открытая версия networking API не равнозначна доступу к Valve relay;
- не может быть обязательной основой универсального движка с разными магазинами и платформенными сервисами.

**Оценка:** отдельный optional backend/provider для игр, которые выбрали Steamworks. Не делать обязательной зависимостью Engine Networking.

### 3.5. System.Net.Quic — не подходит как немедленная замена UDP backend

Источник: [Microsoft Learn — QUIC support in .NET](https://learn.microsoft.com/en-us/dotnet/fundamentals/networking/quic/quic-overview).

Проверенные характеристики:
- QUIC использует UDP и требует TLS 1.3;
- поддерживает независимые multiplexed streams;
- .NET 8 публикует System.Net.Quic API как Preview; стабильный API начинается с .NET 9;
- реализация зависит от MsQuic;
- Windows: поддержка Windows 11 / Windows Server 2022 и новее;
- Linux: требуется установленный libmsquic;
- для других платформ Microsoft не заявляет ту же testing matrix.

Преимущества:
- стандартизованный transport с TLS 1.3;
- независимые reliable streams помогают разделять потоки с разной важностью/очерёдностью;
- меньше причин писать собственный reliable ordered stream.

Ограничения:
- текущий Engine.Networking target — net8.0, где API ещё Preview;
- публичный .NET API, описанный Microsoft, основан на QUIC connections и streams; это не прямой аналог текущей packet-based Unreliable delivery;
- асинхронный stream API потребует адаптации текущего synchronous polling contract;
- платформенные зависимости важны для пользовательских Dedicated Server deployment.

**Оценка:** не смешивать прямой .NET `System.Net.Quic` API с браузерным WebTransport API. Для браузерного сценария WebTransport входит в текущее проектирование; `System.Net.Quic` может быть частью server-side implementation, но его пригодность, runtime requirements и datagram support нужно подтвердить отдельно. Не менять целевую версию .NET только ради предварительного эксперимента.

## 4. Сравнительная матрица

| Кандидат | Чистый managed backend | Reliable / unreliable game delivery | IPv6 / MTU / fragmentation | Защита канала из коробки | Совместимость с текущим API |
|---|---|---|---|---|---|
| Custom UDP + current wrapper | Да | Базовые два режима | Сейчас IPv4; MTU/fragmentation не оформлены | Нет | Уже встроен, но lifecycle слабый |
| LiteNetLib | Да | Богатый набор режимов | IPv4/IPv6, MTU detection, fragmentation | Не заявлена как готовый secure channel | Высокая после уточнения connect lifecycle |
| ENet-CSharp | Нет, есть native runtime | Reliable/unreliable, channels | IPv4/IPv6, fragmentation | Не заявлена как готовый secure channel | Средняя; event polling, native deployment |
| Riptide | C# package, transport-specific | Зависит от встроенного transport | Различается по transport | Не считать подтверждённой универсальной security гарантией | Ниже: собственная messaging/connection модель |
| SteamNetworkingSockets | Native Steamworks integration | Reliable/unreliable messages | Есть fragmentation/reassembly; IPv4/IPv6 | Да, в Steam identity/network model | Средняя/низкая без отдельного adapter |
| System.Net.Quic | .NET API + MsQuic | Reliable streams | QUIC manages packetization; no current packet-Unreliable match | TLS 1.3 | Низкая без асинхронного transport adapter |

Матрица сравнивает заявленные возможности, а не benchmark/performance. Производительность и корректность интеграции не предполагаются из документации — их требуется проверить на целевой конфигурации.

## 5. Архитектурная рекомендация

### 5.1. Не заменять универсальный Engine API библиотечными типами

Ни LiteNetLib.NetPeer, ни ENet.Peer, ни Steam handle, ни QUIC stream не должны выходить в общие Game/Runtime contracts.

Если LiteNetLib подтвердится, предпочтительный контур:

Game / Hosting composition → NetworkSession → INetworkTransport → LiteNetLib adapter → LiteNetLib package

Для сохранения optional dependency адаптер целесообразно держать вне базового Engine.Networking, например в отдельном Engine.Networking.LiteNetLib project. Это пример границы, а не утверждение о принятом имени проекта.

### 5.2. Использовать реализованный lifecycle, не дублировать его в adapters

Базовый connect-result lifecycle уже реализован в `INetworkTransport`, `NetworkSession`, `LoopbackTransport`, `UdpTransport` и `ReliableNetworkTransport`; детали зафиксированы в [NETWORK_CONNECTION_LIFECYCLE.md](NETWORK_CONNECTION_LIFECYCLE.md).

WebSocket и WebTransport adapters должны отображать собственные connect/accept/disconnect results на существующую семантику:
- исходящий connect сначала представлен как Connecting;
- Connected публикуется только после готовности transport session;
- Failed и Disconnect обрабатываются через polling boundary `NetworkSession.Update()`;
- входящий peer публикуется после transport-level establishment;
- provider-specific socket/session/stream handles остаются внутри адаптера.

Не следует использовать `NetworkConnectionState.Connected` как синоним «сервер разрешил клиенту играть». Transport connected и protocol admitted — разные стадии.

### 5.3. Не смешивать transport и protocol security

Даже если выбранный транспорт обеспечивает delivery, Engine всё равно должен определить:
- подтверждение версии и совместимости;
- идентичность peer;
- admission/rejection;
- серверную проверку полномочий и ownership;
- лимиты, rate limiting и валидацию входных сообщений.

Для публичного multiplayer необходимы подтверждённые механизмы аутентификации, целостности и конфиденциальности. Не разрабатывать собственную криптографию.

## 6. Возможный будущий шаг для нативного UDP backend

LiteNetLib можно отдельно проверить через adapter spike, когда появится задача улучшать нативный UDP-сценарий. Этот прототип не является текущим следующим шагом и не должен блокировать проектирование или реализацию Browser → Dedicated Server через WebSocket/WebTransport.

При возвращении к этой оценке проверить:

1. Adapter запускает server endpoint и client endpoint через текущую композицию.
2. Подключение клиента сначала отражается как pending/connecting, затем как confirmed connected.
3. Сервер корректно получает inbound peer после принятия connection request.
4. Existing Reliable и Unreliable contracts сопоставляются с delivery modes без второго reliable wrapper.
5. Потеря/задержка/переупорядочивание пакетов не ломают receive loop.
6. IPv4 и IPv6 endpoints работают на целевых Desktop/Server платформах.
7. MTU/fragmentation поведение и лимиты сообщений понятны и проверяемы.
8. Disconnect, timeout, reconnect attempt и disposal очищают peer state.
9. Один и тот же adapter работает в Player-Hosted и Dedicated Server composition.
10. Измерены allocations, CPU и throughput на простом локальном профиле.

Не расширять прототип до matchmaking, NAT relay, account system, rollback, prediction или масштабирования.

**Критерий решения:** на основании прототипа выбрать один из вариантов:
- принять LiteNetLib adapter как нейтральный UDP backend;
- оставить custom UDP, если прототип выявит несовместимость или неприемлемые ограничения;
- выбрать другой stack, если security/platform requirements требуют его возможностей.

До этого момента LiteNetLib — рекомендуемый кандидат, но не утверждённая инфраструктурная зависимость.


## 7. Connection lifecycle как реализованная интеграционная основа

Отдельный transport connection lifecycle уже реализован в исходном коде и описан в [NETWORK_CONNECTION_LIFECYCLE.md](NETWORK_CONNECTION_LIFECYCLE.md).

Текущая реализация предоставляет:
- исходящий `Connect()` с локальным `ConnectionId` и начальным состоянием `Connecting`;
- асинхронный результат `Connected/Failed` через `TryReceiveConnectResult()`;
- публикацию входящего peer через `TryAccept()` после transport-level establishment;
- обработку lifecycle transitions и событий через `NetworkSession.Update()`;
- отдельное состояние `Failed` и типизированную `FailureReason`;
- отделение transport connection от protocol admission и Game Session membership.

Новый backend должен реализовать эту семантику, не раскрывая provider-specific handles и не меняя общий lifecycle без необходимости.

Разделение локального и удалённого endpoint реализовано: `INetworkTransport.Start(NetworkListenEndpoint?)` запускает транспорт с локальным listener или без него, а `Connect(NetworkEndpoint)` задаёт удалённое назначение. Это позволяет браузерному клиенту запускать transport без локального listener. Следующие незакрытые вопросы — server accept boundary для WebSocket, resource lifecycle и серверный provider для WebTransport datagrams.

## 8. Browser transport decision

**Дата решения:** 2026-12-17.  
**Целевой сценарий:** Browser Client → Dedicated Server.

Для браузерного сценария проектируются два независимых backend: WebSocket и WebTransport.

### 8.1. WebSocket

WebSocket — базовый совместимый вариант для двусторонней reliable ordered передачи.

- Для публичного deployment используется WSS.
- Backend объявляет `NetworkTransportCapabilities.Reliable`.
- `Unreliable` не имитируется и не переводится молча в Reliable.
- Одно бинарное WebSocket message предварительно отображается в один `NetworkPacket`.
- WebSocket I/O асинхронен; адаптер согласует его с polling-моделью `NetworkSession` через ограниченные очереди.
- Server integration через Kestrel должна быть отделена от базового `Engine.Networking`.

### 8.2. WebTransport

WebTransport — отдельный browser backend поверх HTTP/3 / QUIC.

- Reliable delivery отображается на WebTransport streams.
- Unreliable delivery отображается на WebTransport datagrams.
- Reliable streams требуют прикладного framing для восстановления границ `NetworkPacket`.
- Datagrams не гарантируют доставку и порядок; размер и время жизни ограничиваются transport capabilities/configuration.
- Один WebTransport session соответствует одному engine-level connection; streams/datagrams являются его внутренними каналами доставки.
- Browser-side API использует secure context и HTTPS endpoint. Поддержка отдельных членов API может отличаться между браузерами; требуется проверять datagrams, а не только наличие `WebTransport` interface.

### 8.3. Server-side feasibility

По состоянию на дату проверки MDN относит WebTransport API и datagrams к Baseline 2026 для актуальных браузеров, одновременно отмечая возможные различия поддержки отдельных частей API: [WebTransport API](https://developer.mozilla.org/en-US/docs/Web/API/WebTransport_API), [WebTransport datagrams](https://developer.mozilla.org/en-US/docs/Web/API/WebTransport/datagrams).

Текущая документация Kestrel указывает, что его WebTransport реализация поддерживает большую часть draft-02, кроме datagrams; feature остаётся preview и включается экспериментальным runtime switch: [Kestrel WebTransport documentation](https://github.com/dotnet/aspnetcore/blob/main/docs/WebTransport.md). В документации Kestrel отдельно отмечено, что экспериментальные WebTransport/HTTP3 datagram features могут иметь нерешённые security implications и не рекомендуются для production: [Kestrel security considerations](https://github.com/dotnet/AspNetCore.Docs/blob/main/aspnetcore/fundamentals/servers/kestrel/security-considerations.md).

Следствие: нельзя заранее считать, что текущий Kestrel hosting adapter обеспечит весь WebTransport contract, особенно Unreliable datagrams. До выбора серверной технологии нужен прототип reliable streams + datagrams. Возможен отдельный server provider; решение остаётся открытым.

### 8.4. Общие требования к обоим backend

- Базовый `Engine.Networking` не зависит от ASP.NET Core или конкретного browser interop/provider.
- Оба backend реализуют общий transport lifecycle и публикуют события через `NetworkSession.Update()`.
- Client backend может запускаться с `Start(null)`; server backend использует собственный hosting/accept boundary, не смешивая его с remote `NetworkEndpoint`.
- Разделение `NetworkEndpoint` и `NetworkListenEndpoint` уже присутствует в общем API; это не отдельная незавершённая задача.
- Async I/O согласуется с poll-based API через ограниченные очереди.
- WebSocket и WebTransport являются альтернативами для одной `NetworkSession`; они не объединяются в composite transport.
- Для первого вертикального этапа не требуется одновременно поднимать оба backend на одном Dedicated Server процессе.
- UDP и `ReliableNetworkTransport` сохраняются; LiteNetLib не является обязательной зависимостью и может оцениваться отдельно для native clients.

Окончательные project names, server provider, framing, payload limits, queue policy и browser interop mechanism фиксируются после технического прототипа.

## 9. WebSocket baseline implementation status

**Дата исходной записи:** 2026-12-17. Ниже сохранён статус до выполнения последующих проверок.

WebSocket is now implemented as the first browser transport baseline:

- `Engine.Networking.Transport.WebSocketTransport` is the BCL-only client/connection adapter and advertises `Reliable` only.
- `Engine.Hosting.Server.WebSockets` is an optional ASP.NET Core/Kestrel accept adapter. `Engine.Networking` and the existing `Engine.Hosting.Server` project do not acquire an ASP.NET Core dependency.
- Client connection uses `ws` or `wss` URI endpoints; production deployments should use WSS.
- The binary message contract is `[PacketId: UInt16 little-endian][Payload]`; one complete binary WebSocket message maps to one `NetworkPacket`.
- Per-connection queues and a maximum message size are configurable. Outbound queue saturation returns `false`; inbound backpressure is applied by pausing socket reads rather than dropping reliable packets.
- The transport uses the existing `NetworkSession` connection lifecycle and polling boundary. No protocol admission, Game Session, authentication, replication or game-specific logic is included.

A Kestrel integration test has been added for a real local WebSocket handshake and bidirectional packet exchange. At the time of this initial implementation record, build/test execution and a browser WebAssembly smoke test remained verification gates; this implementation status must not be interpreted as production readiness. Origin allow-listing is not authentication, and WSS does not replace application-level client identity/admission.

WebTransport remains a separate feasibility task. The implementation and verification of WebSocket do not select Kestrel as the future WebTransport datagram provider.

### 9.1. Последующие документированные проверки

- 17.12.2026: ручной Browser WASM → Kestrel echo smoke test подтверждён в [сетевой архитектуре, §14.10](NETWORKING.md#1410-подтверждённый-browser-webassembly-localhost-smoke-test-17122026).
- 18.12.2026: ROADMAP NET фиксирует реальную интеграцию BomberMan с Browser WASM, WebSocket, Kestrel и DedicatedServerHost.
- 21.12.2026: ROADMAP NET фиксирует регрессию NET-02 (185/185), включая localhost UDP/reliable и WebSocket/Kestrel. Browser WASM с новой реализацией NET-02 отдельно не проверялся.

Эти результаты не подтверждают production security, универсальный multiplayer workflow или WebTransport datagrams. WebTransport остаётся отдельной feasibility-задачей при наличии потребности в Unreliable browser delivery. Подробные условия, ревизии и ограничения проверок см. в [ROADMAP NET](../roadmaps/NET.md). Здесь они не воспроизводились.
