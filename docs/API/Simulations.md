# Simulation API

Практическое руководство по `Engine.Simulations`: выполнению игровых систем, детерминированному состоянию, lockstep и ограниченному rollback через ECS snapshots.

Базовые понятия времени, `Tick`, `SimulationRate`, `SimulationTime`, `SystemScheduler`, команд и событий описаны в [Core API](Core.md). Здесь рассматривается их композиция в работающую симуляцию. Сериализация и воспроизведение команд через Replay остаются в [Core API: Replay](Core.md#9-replay), а сетевые каналы — в [Networking API](Networking.md#7-каналы-синхронизации-симуляции).

## 1. Границы подсистемы

`Engine.Simulations` зависит от Core, ECS, Networking и Worlds. Главные публичные типы:

| Namespace | Типы | Назначение |
|---|---|---|
| `Engine.Simulations` | `Simulation` | Выполнение Update/FixedUpdate, диспетчеризация команд и событий, хеш зарегистрированного состояния |
| `Engine.Simulations` | `SimulationTransform`, `SimulationVelocity` | Небольшие fixed-point 2D value records с поддержкой deterministic hashing |
| `Engine.Simulations.Lockstep` | `LockstepCoordinator` | Сбор команд всех участников и выполнение последовательных тиков в стабильном порядке |
| `Engine.Simulations.Lockstep` | `NetworkLockstep` | Интеграция coordinator с NetworkSession, обмен командами и сверка хешей |
| `Engine.Simulations.Rollback` | `RollbackBuffer` | Хранение и восстановление ограниченного набора ECS World snapshots |

Важно различать три уровня:

- `Simulation` запускает зарегистрированные системы и обрабатывает команды/события. Она сама не создаёт игровой цикл и не измеряет время.
- `LockstepCoordinator` определяет, когда можно выполнить следующий фиксированный тик, ожидая команды всех участников.
- `NetworkLockstep` соединяет coordinator с сетевыми каналами. Он не заменяет транспорт, сериализацию команд, политику отключения участников или восстановление рассинхронизации.

`Engine.Simulations` не диктует игровую модель. Команды, ECS-компоненты, системы и состояние предметной области определяются игрой.

## 2. Simulation и жизненный цикл

`Simulation` создаётся из уже подготовленных `SystemScheduler`, `CommandQueue` и `EventBus`.

~~~csharp
using Engine.Core.Commands;
using Engine.Core.Events;
using Engine.Core.Systems;
using Engine.Simulations;

var scheduler = new SystemScheduler();
var commands = new CommandQueue();
var events = new EventBus();

scheduler.Add(
    new MyMovementSystem(),
    SystemPhase.FixedUpdate);

using var simulation = new Simulation(
    scheduler,
    commands,
    events);

// Настрой обработчики команд и зарегистрируй deterministic state.
// Состояние обязательно регистрируется до Initialize().
simulation.Initialize();
~~~

Основные свойства:

| Свойство | Назначение |
|---|---|
| `Systems` | Переданный `SystemScheduler` |
| `Commands` | Очередь `ICommand` |
| `Events` | Переданный `EventBus` |
| `CommandDispatcher` | Диспетчер обработчиков команд |
| `IsInitialized` | Выполнена ли инициализация |
| `IsShutdown` | Выполнен ли Shutdown или Dispose |

`Initialize()` строит план `SystemScheduler`. Добавить системы и настроить зависимости нужно до инициализации. Повторная инициализация и использование после Shutdown запрещены.

### 2.1. Порядок обновления

`Simulation.Update(SystemContext)` выполняет:

1. Системы фазы `Update`.
2. `EventBus.DispatchPending()`.

`Simulation.FixedUpdate(FixedSystemContext)` выполняет:

1. `CommandDispatcher.DispatchPending()` — обработку команд из очереди.
2. Системы фазы `FixedUpdate`.
3. `EventBus.DispatchPending()`.

Следствия:

- Команды, поставленные в очередь до фиксированного шага, обрабатываются до fixed-систем этого шага.
- События, опубликованные системами, диспетчеризуются после завершения всех систем соответствующего вызова Simulation.
- `Update` сам по себе не обрабатывает очередь команд.
- Ошибка обработчика команды прерывает текущий вызов; Simulation не предоставляет транзакционного отката уже выполненных обработчиков.

`Submit(ICommand)` добавляет команду в очередь и доступен после `Initialize()`. Также можно использовать `Commands.Enqueue(...)` напрямую. Обработчики регистрируются через `CommandDispatcher.Register<TCommand>(...)`; для каждого типа команды допускается один зарегистрированный обработчик.

### 2.2. Время и fixed tick

Simulation получает время снаружи через контексты:

- `SystemContext` для обычного Update;
- `FixedSystemContext` для фиксированного обновления.

Она не содержит собственного accumulator, не решает, сколько fixed-шагов выполнить за кадр, и не ограничивает частоту обновления. Это ответственность игрового цикла или приложения, которое вызывает Simulation.

`SimulationRate` задаёт частоту fixed tick, а `SimulationTime` передаёт фиксированный delta и номер тика. Не подменяй fixed delta переменной длительностью кадра в логике, которая должна быть детерминированной.

## 3. Детерминированное состояние и хеширование

`RegisterDeterministicState(IDeterministicState)` добавляет объект в список состояний, учитываемых при вычислении хеша.

~~~csharp
using Engine.ECS;
using Engine.Simulations;

using var world = new World();

var simulation = new Simulation(
    scheduler,
    commands,
    events);

simulation.RegisterDeterministicState(world);
simulation.RegisterDeterministicState(gameState);

simulation.Initialize();

var hash = simulation.GetStateHash();
~~~

Регистрация состояния имеет следующие правила:

- Выполняется до `Initialize()`; после инициализации добавить состояние нельзя.
- Каждый зарегистрированный объект должен стабильно реализовывать `IDeterministicState.AddToHash`.
- Объекты хешируются в порядке регистрации.
- Simulation не обнаруживает и не регистрирует игровые объекты автоматически.
- Внешние системы, таймеры, генераторы случайных чисел и другие источники состояния должны быть включены в hash явно, если они влияют на результат симуляции.

Все участники lockstep должны регистрировать эквивалентное состояние в одинаковом порядке и выполнять одинаковую последовательность команд. Сам факт одинакового `SimulationRate` этого не гарантирует.

### 3.1. EngineRuntime

`EngineRuntime` создаёт `Simulation` самостоятельно и регистрирует в ней:

- `EcsWorld`;
- пространственный `World`;
- `PhysicsSettings`.

Пользовательские deterministic state можно добавить через `runtime.Simulation.RegisterDeterministicState(...)` до `runtime.Initialize()`. Не регистрируй повторно состояние, уже добавленное самим Runtime: Simulation не удаляет дубликаты из списка.

Порядок регистрации пользовательских систем и жизненный цикл Runtime описаны в [Runtime API](Runtime.md).

### 3.2. Вспомогательные value records

`SimulationTransform` хранит fixed-point 2D `Position`, а `SimulationVelocity` — fixed-point 2D `Value`. Обе структуры реализуют `IDeterministicState`.

Это данные, а не готовая система движения: они не добавляются в ECS автоматически и не обновляются Simulation. Игровая логика сама определяет, где хранить эти значения и как применять скорость.

## 4. LockstepCoordinator

`LockstepCoordinator` управляет последовательным выполнением fixed tick на основе команд участников.

~~~csharp
using Engine.Core.Commands;
using Engine.Core.Math;
using Engine.Core.Systems;
using Engine.Core.Time;
using Engine.Simulations.Lockstep;

var coordinator = new LockstepCoordinator(
    simulation,
    participantCount: 2);

var tick = new Tick(1);

coordinator.Submit(
    tick,
    participant: 0,
    new ICommand[] { playerZeroCommand });

coordinator.Submit(
    tick,
    participant: 1,
    new ICommand[] { playerOneCommand });

var context = new FixedSystemContext(
    new SimulationTime(
        Fixed32.FromRatio(1, 60),
        tick));

if (coordinator.TryExecute(tick, context))
{
    // Тик выполнен всеми локальными системами.
}
~~~

Правила coordinator:

- `participantCount` должен быть положительным.
- Индексы участников начинаются с нуля и находятся в диапазоне от `0` до `ParticipantCount - 1`.
- Для каждого тика каждый участник должен отправить ровно один batch команд. Пустой список означает, что участник осознанно не отправил команд в этом тике.
- `IsReady(tick)` возвращает `true`, только когда batch получен от каждого участника.
- `TryExecute` принимает только следующий последовательный тик; новый coordinator ожидает тик 1. Tick в `FixedSystemContext` должен совпадать с аргументом метода.
- После готовности команды ставятся в очередь Simulation и обрабатываются до fixed-систем.
- Порядок детерминирован: сначала участники по возрастанию индекса, затем команды внутри каждого batch в порядке их передачи.
- `LastExecutedTick` показывает последний выполненный тик.
- `Clear()` очищает ожидающие batch, но не сбрасывает `LastExecutedTick`.

Coordinator не получает команды из сети самостоятельно и не обеспечивает динамическое изменение состава участников. Он также не проверяет, что содержимое команд семантически одинаково на разных клиентах: за это отвечают протокол и сама игра.

## 5. NetworkLockstep

`NetworkLockstep` связывает `LockstepCoordinator` с существующими `NetworkSession`, `NetworkCommandChannel` и `NetworkStateHashChannel`.

~~~csharp
using Engine.Core.Replays;
using Engine.Networking.Simulation;
using Engine.Simulations.Lockstep;

var registry = new ReplayCommandRegistry();
registry.Register<MoveCommand>("game.move");

using var commandChannel = new NetworkCommandChannel(
    session,
    registry);

using var hashChannel = new NetworkStateHashChannel(session);

using var networkLockstep = new NetworkLockstep(
    coordinator,
    session,
    commandChannel,
    hashChannel,
    localParticipant: 0);

networkLockstep.AddConnection(
    participant: 1,
    connection: remoteConnectionId);

// Для каждого тика локальный участник отправляет batch.
// Пустой batch также должен быть отправлен, если команд нет.
networkLockstep.SubmitLocal(tick, localCommands);

var executed = networkLockstep.TryExecute(tick, context);
~~~

Перед использованием:

- Simulation должна быть инициализирована.
- Для команд, передаваемых по сети, типы должны быть зарегистрированы в `ReplayCommandRegistry`; этот реестр используется сериализатором сетевых batch.
- Локальный participant задаётся в конструкторе. Для остальных участников добавляются уже подключённые соединения через `AddConnection`.
- Одно соединение может быть назначено только одному участнику; локальному участнику сетевое соединение не назначается.

Основные операции:

| API | Поведение |
|---|---|
| `AddConnection(participant, connection)` | Назначает подключённое соединение участнику |
| `RemoveConnection(participant)` | Удаляет привязку соединения |
| `TryGetConnection(...)` | Получает привязку участника |
| `SubmitLocal(tick, commands)` | Передаёт локальный batch coordinator и отправляет его подключённым peer |
| `TryPrepareTick(tick)` | Переносит полученные сетевые batch в coordinator |
| `TryExecute(tick, context)` | Обновляет session, проверяет хеши, готовит batch и пытается выполнить тик |
| `UpdateNetwork()` | Вызывает `NetworkSession.Update()` |
| `DesyncDetected` | Сообщает о несовпадении локального и удалённого хешей |
| `ConnectionDisconnected` | Сообщает об отключении назначенного соединения |

### 5.1. Сверка состояния и ограничения

После успешного выполнения тика `NetworkLockstep` вычисляет локальный `Simulation.GetStateHash()` и отправляет его peer. Для сверки используется история локальных хешей ограниченного размера — 32 тика.

Сетевой канал хешей ненадёжный. Отсутствие удалённого хеша не считается рассинхронизацией. При несовпадении вызывается событие `DesyncDetected`, но автоматического rollback, передачи полного состояния, повторной синхронизации или исправления данных нет. Реакцию должна определить игра.

Отключение peer удаляет его привязку к соединению, но не уменьшает `LockstepCoordinator.ParticipantCount`. Поэтому соответствующий участник перестаёт отправлять команды, а готовность следующих тиков может остановиться. Политику выхода участника, замены его AI-командами или пересоздания coordinator должна реализовать игра.

`NetworkLockstep` не владеет переданными ему session и channels и не освобождает их при Dispose. Освобождай каналы и сетевую сессию согласно их собственному lifecycle.

Низкоуровневые гарантии доставки, форматы сообщений и ограничения каналов описаны в [Networking API](Networking.md#7-каналы-синхронизации-симуляции).

## 6. RollbackBuffer

`RollbackBuffer` хранит ограниченное количество snapshots одного экземпляра `Engine.ECS.World`.

~~~csharp
using Engine.Core.Time;
using Engine.Simulations.Rollback;

var rollback = new RollbackBuffer(
    ecsWorld,
    capacity: 120);

// Вызывай в согласованной точке после завершения тика.
rollback.Capture(tick);

// При необходимости верни ECS World к сохранённому состоянию.
if (!rollback.Restore(targetTick))
{
    // Snapshot этого тика уже отсутствует или не был создан.
}
~~~

Контракт:

- `capacity` должен быть больше нуля.
- `Capture(tick)` создаёт snapshot ECS World. Повторный Capture того же тика заменяет ранее сохранённый snapshot.
- При превышении capacity удаляется наиболее давно добавленная запись.
- `Restore(tick)` возвращает `true`, если snapshot найден и применён; иначе возвращает `false`.
- `Clear()` удаляет все сохранённые записи.

**Это не полноценный rollback всей Simulation.** Buffer сохраняет только ECS World. Он не сохраняет внешние объекты, зарегистрированные через `RegisterDeterministicState`, очередь команд, EventBus, внутреннее состояние систем, счётчик тиков coordinator, сетевые каналы или ввод. Он также не повторно выполняет команды после восстановления.

Для полного rollback-процесса игра должна самостоятельно согласовать точку снимка, сохранить необходимые внешние данные и историю команд, восстановить состояние и заново выполнить нужные тики. Для воспроизведения команд можно использовать Core Replay, но Replay и RollbackBuffer не связаны автоматически.

## 7. Выбор механизма

| Требование | Используй |
|---|---|
| Обычный игровой цикл с Update и fixed Update | `Simulation` или `EngineRuntime` |
| Упорядоченное выполнение фиксированных тиков по командам всех участников | `LockstepCoordinator` |
| Передача lockstep-команд между подключёнными peer и сверка хешей | `NetworkLockstep` |
| Сохранение истории ECS World для ручного восстановления | `RollbackBuffer` |
| Запись и воспроизведение обработанных команд | [Core Replay](Core.md#9-replay) |

Не считай эти механизмы взаимозаменяемыми. В частности, сетевой lockstep не является rollback netcode, а ECS snapshot не является полным снимком состояния игрового приложения.

## 8. Проверки реализации

В `Engine.Tests/Simulations` проверяются жизненный цикл Simulation, fixed update, deterministic state hash, порядок участников lockstep и сетевые сценарии. `Engine.Tests/Replays/RollbackTests.cs` проверяет восстановление ECS snapshot с последующим повторным выполнением Replay-команд.

Тесты подтверждают отдельные механизмы, но не означают наличие готового production-протокола сетевого rollback, автоматической синхронизации peer или политики восстановления после отключения участника.
