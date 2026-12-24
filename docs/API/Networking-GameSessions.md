# Engine.Networking.GameSessions

NET-04: [PR #31](https://github.com/Kostosik/VibeEngine2/pull/31), проверенная ревизия `53a375af976ae1c98fce0efd1d96caec37cd97ac`.

## Границы

Проект зависит от Engine.ECS и Engine.Networking. GameSession не владеет World; приложение управляет lifecycle на одном потоке. ParticipantId — идентификатор участника внутри сессии, не аккаунт и не NetworkClientId. Local participant не требует сетевого соединения.

## Membership и ownership

`GameSession(World)`; `AddLocalParticipant()`, `AddRemoteParticipant(clientId)`, `TryGetParticipant`, `TryGetParticipantByClient`, `DisconnectParticipant`, `TryResumeParticipant`, `RemoveParticipant`, `Dispose`. Resume требует внешней авторизации; отключение отзывает сетевую привязку, но может сохранять участника и ownership. BindingVersion меняется при новой привязке.

`GrantOwnership`, `RevokeOwnership`, `TransferOwnership`, `IsOwner`, `TryGetOwner`, `GetOwnedEntityCount`, `CopyOwnedEntities` работают с EntityId. Уничтожение Entity очищает ownership, восстановление World инвалидирует ownership при следующей операции. Удаление участника отзывает его ownership. Проверка ownership не заменяет проверку активного membership, authority и игровых правил.

## Интеграция

Создайте `PeerMembershipAdapter(network, game, approve, resolveResume, retain)` до запуска серверной NetworkSession. После `NetworkSession.Update()` вызывайте `ProcessPendingAdmissions()`. Политики принадлежат Game: approve разрешает допуск, resolveResume возвращает авторизованный ParticipantId или Invalid для нового участника, retain определяет сохранение отключённого участника. Ошибки допуска закрывают подключение; частичная привязка отзывается. `TryGetParticipant(connection, out participant)` проверяет текущую привязку. Dispose adapter при завершении композиции до Dispose GameSession.

Для репликации используйте [manual initial sync](Networking-Replication.md#81-явный-допуск-к-репликации-net-04) с текущей BindingVersion и gate membership. Не передавайте команды непосредственно в World из сетевого callback.

## Server Command Ingress (NET-05)

`ServerCommandIngress(gameSession, membership, commandQueue, authorize, initialTick, options)` принимает локальные команды через SubmitLocal(ParticipantId, envelope), удалённые через SubmitRemote(ConnectionId, envelope). Accepted означает постановку в очередь, не исполнение. Sequence ненулевой, строго возрастающий в рамках binding; пропуски допустимы, отклонённый batch не продвигает sequence. Новый binding сбрасывает sequence. Tick принимается от NextTick до NextTick + MaxFutureTicks включительно.

ServerCommandIngressOptions задаёт лимиты batch (32), будущих Tick (8), pending на участника/сессию (128/8192), команд на участника/сессию за Tick (32/1024). ProcessTick(tick) вызывается ровно один раз для очередного Tick перед Simulation.FixedUpdate; очередь Runtime.Commands должна быть обработана в том же fixed step. Отсутствие ввода не задерживает симуляцию.

CommandAuthorizationPolicy получает доверенный CommandContext и ICommand непосредственно перед handler; Game проверяет тип, ownership, существование цели и игровые правила. Policy должна быть без побочных эффектов. Binding и StateRestoreVersion проверяются повторно; disconnect освобождает pending capacity, restore инвалидирует старые команды, но сохраняет sequence. Команды должны быть неизменяемыми после подачи.

NetworkCommandReceiver подписывается на серверную NetworkSession, проверяет membership и rate limits перед декодированием, передаёт envelope в ingress. NetworkCommandRateLimits по умолчанию: 120 пакетов и 128 КиБ/с на соединение, 8192 пакета и 8 МиБ/с глобально; token bucket с секундным burst. Отказы индивидуального бюджета не расходуют глобальный бюджет. Receiver освобождается до ingress, затем membership/session согласно владению композиции. Все операции выполняются на одном application thread. См. [Networking](Networking.md) и [Core](Core.md).

## Ограничения

Нет встроенных аккаунтов, authentication, persistence, matchmaking, command ingress, shared ownership или migration. Initial sync не подтверждает применение snapshot клиентом. Локальные тесты подтверждены разработчиком, независимое ревью — READY WITH LIMITATIONS; реальные платформенные E2E и измерения масштабирования остаются отдельными проверками.

NET-05: интеграционный прототип, не готовый публичный ServerComposition. Нет client tick sync, fairness, полного E2E или production security proof. World restore не отличает ещё не полученные пакеты старого мира. Game отвечает за безопасную десериализацию разрешённых типов.
