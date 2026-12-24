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

## Ограничения

Нет встроенных аккаунтов, authentication, persistence, matchmaking, command ingress, shared ownership или migration. Initial sync не подтверждает применение snapshot клиентом. Локальные тесты подтверждены разработчиком, независимое ревью — READY WITH LIMITATIONS; реальные платформенные E2E и измерения масштабирования остаются отдельными проверками.
