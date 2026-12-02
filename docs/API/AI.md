# Engine.AI — AI API

Практическое руководство по ECS-агентам, Behavior Trees, Utility AI, восприятию, памяти и планированию обновлений.

## 1. Модель и границы подсистемы

`Engine.AI` предоставляет общие механизмы принятия решений и выполнения поведения для ECS-сущностей. Игровые правила — обнаружение конкретных типов угроз, перемещение, атака, патрулирование, выбор целей и выполнение действий — остаются в игровом проекте и передаются подсистеме через интерфейсы и делегаты.

| Область | Основные типы |
|---|---|
| Агент и контекст | `AIComponent`, `AIContext`, `AIAgentState` |
| Поведение | `IAIBehavior`, `IAIBehaviorLifecycle`, `AISystem` |
| Behavior Trees | `BehaviorTree`, узлы, декораторы, `BehaviorStatus` |
| Utility AI | `UtilityAIBehavior`, `UtilityAction`, `UtilityConsideration`, utility curves |
| Perception | `PerceptionSystem`, sensors, `PerceptionState` |
| Память | `AIMemory`, `AIMemoryKey<T>`, `AILastKnownTargetMemory` |
| Планирование | `AIScheduler`, `AISchedulerOptions`, `AIUpdateSettings` |
| Диагностика | `AIDiagnostics`, `AIAgentDebugSnapshot` |

Прямые зависимости проекта — `Engine.Core` и `Engine.ECS`. `Engine.AI` не зависит напрямую от физики, навигации, графики или desktop-host. Сенсоры получают доступ к ECS и пользовательским данным через контекст и callbacks; игровые действия реализуются игрой.

Основные пространства имён:

- `Engine.AI.Components` — компоненты AI-агента и расписания обновлений;
- `Engine.AI.Core` — `AIContext` и состояние агента;
- `Engine.AI.Behaviors` — контракты поведения и жизненного цикла;
- `Engine.AI.Systems` — `AISystem`;
- `Engine.AI.BehaviorTrees`, `Engine.AI.BehaviorTrees.Nodes`, `Engine.AI.BehaviorTrees.Decorators` — дерево, узлы и декораторы;
- `Engine.AI.DecisionMaking.Utility` — Utility AI;
- `Engine.AI.Perception`, `Engine.AI.Perception.Core`, `Engine.AI.Perception.Sensors` — сенсоры и результаты восприятия;
- `Engine.AI.Memory` — память агентов;
- `Engine.AI.Scheduling` — планирование;
- `Engine.AI.Diagnostics` — отладочный снимок состояния.

## 2. Подключение AISystem к EngineRuntime

`AISystem` реализует `IUpdateSystem`, но не создаётся и не регистрируется самим `EngineRuntime`. Его нужно создать на том же ECS-мире, который использует Runtime, и добавить в системный планировщик.

~~~csharp
using Engine.AI.Systems;
using Engine.Core.Systems;
using Engine.Runtime;

public sealed class MyGame : EngineGame
{
    private AISystem? _ai;

    public MyGame(EngineRuntime runtime)
        : base(runtime)
    {
    }

    protected override void ConfigureRuntime()
    {
        var ai = new AISystem(Runtime.EcsWorld);

        Runtime.Scheduler.Add(
            ai,
            SystemPhase.Update);

        _ai = ai;
    }

    protected override void OnShutdown()
    {
        _ai?.Dispose();
        _ai = null;
    }
}
~~~

Создавать отдельный ECS `World` для AI не нужно. Если требуется определить порядок относительно других update-систем, используй `Before<TSystem>()` и `After<TSystem>()` у результата `Runtime.Scheduler.Add(...)`.

При создании `AISystem` можно передать `AISchedulerOptions`, чтобы настроить бюджет и частоту обновления агентов. Сам `AISystem` владеет своей `PerceptionSystem`; не создавай второй экземпляр восприятия для того же AI-потока без отдельной причины.

## 3. Создание и жизненный цикл агента

Чтобы сущность стала AI-агентом, добавь к ней `AIComponent` и назначь поведение:

~~~csharp
using Engine.AI.Components;
using Engine.AI.Systems;
using Engine.ECS.Entities;

EntityId agent = Runtime.EcsWorld.CreateEntity();

Runtime.EcsWorld.Add(
    agent,
    new AIComponent());

_ai!.SetBehavior(agent, behavior);
~~~

`AIComponent.Enabled` включён по умолчанию. Отключение компонента приостанавливает обновления поведения и сенсоров агента, сохраняя его runtime-состояние. Повторное включение продолжает работу с сохранённого состояния.

На одной сущности может быть только одно назначенное `IAIBehavior`. `AISystem.SetBehavior(entity, behavior)` проверяет существование сущности и наличие `AIComponent`. При замене поведения у старого экземпляра вызывается `IAIBehaviorLifecycle.OnDetached`, если он реализует этот интерфейс.

`AISystem.RemoveBehavior(entity)` снимает назначенное поведение и исключает агента из расписания. Уничтожение ECS-сущности или удаление с неё `AIComponent` приводит к очистке связанного поведения и runtime-состояния. При уничтожении сущности система также удаляет её как цель из памяти остальных агентов.

### Контракты поведения

~~~csharp
public interface IAIBehavior
{
    void Update(in AIContext context);
}

public interface IAIBehaviorLifecycle
{
    void OnDetached(AIAgentState agentState);
}
~~~

`AIContext` передаётся при каждом обновлении и предоставляет:

- `World`, `Entity` — ECS-мир и сущность агента;
- `Time`, `Now` — снимок времени и прошедшее время;
- `AgentState` — runtime-состояние конкретного агента;
- `Perception` — текущее состояние восприятия, если сенсоры зарегистрированы;
- `Memory` — типизированную память агента;
- `LastKnownTargets` — специализированную память последних известных позиций.

Не храни изменяемое состояние конкретной сущности в полях поведения, если один экземпляр поведения назначается нескольким агентам. Используй `AIContext.AgentState` или `AIContext.Memory`.

## 4. Behavior Trees

Behavior Tree реализует `IAIBehavior`. Дерево собирается из узлов, которые возвращают один из трёх статусов:

| Статус | Значение |
|---|---|
| `Success` | Узел завершился успешно |
| `Failure` | Узел не смог выполнить задачу |
| `Running` | Узел продолжает выполнение и будет обновлён позднее |

### Основные узлы

- `SequenceNode` — выполняет дочерние узлы по порядку. При `Failure` завершает последовательность неудачей; при `Running` продолжает с текущего дочернего узла на следующем обновлении.
- `SelectorNode` — проверяет ветви по порядку. Возвращает первый `Success` или `Running`; при каждом обновлении снова начинает с самой приоритетной ветви, поэтому более приоритетная ветвь может прервать выполняющуюся нижнюю ветвь.
- `ConditionNode` — вызывает условие и возвращает `Success` или `Failure`.
- `ActionNode` — выполняет пользовательский обработчик, который возвращает `BehaviorStatus`.
- `WaitNode` — ожидает заданную `Duration`, сохраняя время начала в состоянии агента.

Пустой `SequenceNode` возвращает `Success`, пустой `SelectorNode` — `Failure`.

### Пример дерева

~~~csharp
using Engine.AI.BehaviorTrees;
using Engine.AI.BehaviorTrees.Core;
using Engine.AI.BehaviorTrees.Nodes;

var tree = new BehaviorTree(
    "Guard",
    new SelectorNode(
        new SequenceNode(
            new ConditionNode(
                "ThreatDetected",
                (in BehaviorTreeContext context) =>
                    IsThreatDetected(context.Entity)),
            new ActionNode(
                "Attack",
                (in BehaviorTreeContext context) =>
                {
                    StartAttack(context.Entity);
                    return BehaviorStatus.Running;
                },
                abort: (in BehaviorTreeContext context) =>
                {
                    StopAttack(context.Entity);
                })),
        new ActionNode(
            "Patrol",
            (in BehaviorTreeContext context) =>
            {
                UpdatePatrol(context.Entity);
                return BehaviorStatus.Running;
            })));

_ai!.SetBehavior(agent, tree);
~~~

`IsThreatDetected`, `StartAttack`, `StopAttack` и `UpdatePatrol` — методы игрового проекта, а не API движка.

### ActionNode и прерывание

Обработчик `ActionNode` возвращает `Success`, `Failure` или `Running`. Для продолжительной операции возвращай `Running`. Необязательный `abort` вызывается при сбросе узла, только если его последнее выполнение оставило узел в состоянии `Running`. Используй его, чтобы отменять движение, останавливать атаку или освобождать принадлежащую действию операцию.

Узлы имеют метод `Reset(in BehaviorTreeContext)`. Родительские узлы вызывают сброс завершённых/прерванных ветвей и очищают собственное состояние.

### Декораторы

- `InverterNode` меняет местами `Success` и `Failure`, сохраняя `Running`.
- `RepeaterNode` повторяет дочерний узел и завершает работу только при достижении `RepeatUntil.Success` или `RepeatUntil.Failure`.
- `CooldownNode` после успешного выполнения блокирует повторный запуск дочернего узла на заданную `Duration`. Состояние cooldown сохраняется при сбросе ветви.

### Состояние дерева и переиспользование

`BehaviorTree` хранит состояние узлов отдельно для каждого агента через `AIAgentState`. Поэтому один экземпляр дерева можно назначить нескольким сущностям; состояние выполнения не смешивается.

Конструктор проверяет структуру: циклы и повторное использование одного экземпляра узла более чем в одном месте дерева запрещены.

`RestartOnCompletion` по умолчанию равен `true`: после терминального результата дерево сбрасывает узлы и может начаться заново на следующем обновлении. При `false` завершённое дерево остаётся завершённым для этого агента до сброса/замены.

Дополнительные методы:

- `GetLastStatus(agentState)` — последний статус дерева для агента;
- `Abort(agentState)` — сброс дерева и удаление его состояния агента;
- `OnDetached(agentState)` — вызывает тот же путь отмены при снятии поведения с агента.

## 5. Utility AI

Utility AI оценивает набор действий и выбирает наиболее подходящее. Действие задаётся через `UtilityAction`, а его оценка — набором `UtilityConsideration`.

~~~csharp
using Engine.AI.Core;
using Engine.AI.DecisionMaking.Utility;

var behavior = new UtilityAIBehavior
{
    MinimumSwitchScoreDelta = 0.05f
};

var attack = new UtilityAction(
    "Attack",
    (in AIContext context) =>
    {
        StartAttack(context.Entity);
    });

attack.AddConsideration(
    "TargetAvailable",
    new DelegateUtilityConsideration(
        "TargetAvailable",
        (in AIContext context) =>
            HasAvailableTarget(context.Entity)));

var patrol = new UtilityAction(
    "Patrol",
    (in AIContext context) =>
    {
        UpdatePatrol(context.Entity);
    });

patrol.AddConsideration(
    "SafeToPatrol",
    new DelegateUtilityConsideration(
        "SafeToPatrol",
        (in AIContext context) =>
            IsSafe(context.Entity)));

behavior.AddAction(attack);
behavior.AddAction(patrol);

_ai!.SetBehavior(agent, behavior);
~~~

`StartAttack`, `HasAvailableTarget`, `UpdatePatrol` и `IsSafe` определяются игрой.

### Considerations и итоговая оценка

`IUtilityConsideration.Evaluate(in AIContext)` возвращает исходную оценку. `DelegateUtilityConsideration` позволяет передать её через делегат.

Каждая запись `UtilityConsideration` содержит имя, evaluator, вес и кривую:

- результат evaluator нормализуется в диапазон `0..1`; NaN/Infinity превращаются в ноль;
- к нормализованному результату применяется `IUtilityCurve`;
- вклад рассчитывается как `curvedScore ^ weight`;
- итоговая оценка действия — произведение вкладов всех consideration.

Вес должен быть конечным и неотрицательным. Нулевой вес исключает consideration из вычисления оценки. Если у действия нет consideration или все веса равны нулю, его оценка равна нулю и оно не выбирается.

Доступные кривые через `UtilityCurves`:

| Кривая | Назначение |
|---|---|
| `Linear` | Не меняет нормализованное значение |
| `SmoothStep` | Плавная S-образная кривая |
| `Inverse` | Инвертирует значение |
| `Power(exponent)` | Возводит значение в положительную степень |

Также можно реализовать `IUtilityCurve` или создать `DelegateUtilityCurve`.

### Жизненный цикл и переключение действий

`UtilityAction` поддерживает:

- `OnEnter(handler)` — вызывается, когда действие становится выбранным;
- `OnExit(handler)` — вызывается при переключении с действия;
- `Cooldown` — задержка повторного вызова обработчика после выполнения;
- `MinimumScore` — минимальная оценка, по умолчанию `0.01`.

`UtilityAIBehavior.MinimumSwitchScoreDelta` задаёт необходимую разницу между оценкой нового и текущего действия для переключения; по умолчанию `0.05`. Это предотвращает частое переключение между близкими оценками. Значение должно находиться в диапазоне `0..1`.

Состояние выбранного действия, cooldown и оценки хранятся отдельно для каждого агента. Изменение текущего действия вызывает `OnExit` старого и `OnEnter` нового.

### Behavior Tree как Utility Action

Для включения целого дерева в список Utility AI есть адаптер:

~~~csharp
var combatAction = UtilityAction.FromBehaviorTree(
    "Combat",
    combatTree);

behavior.AddAction(combatAction);
~~~

При выходе из выбранного utility-действия адаптер вызывает `BehaviorTree.Abort()`. Ненулевой cooldown у такого действия задерживает повторный вызов обработчика дерева: пока cooldown активен, дерево не получает очередной `Update`. Для непрерывного выполнения дерева оставляй `Cooldown = Duration.Zero` (значение по умолчанию).

### Отладочная информация

Для подробных оценок включи:

~~~csharp
behavior.EnableDebugInformation = true;
~~~

После обновления агента `GetDebugInfo(...)` возвращает `UtilityDecisionDebugInfo`: выбранное действие, общую оценку, оценки действий и вклад каждого consideration. При выключенной диагностике подробный снимок не собирается.

## 6. Perception

Восприятие выполняется сенсорами, зарегистрированными для агента через `AISystem.Perception`. У каждой сущности-наблюдателя должен быть `AIComponent`.

### Регистрация радиусного сенсора

Сенсор работает с пользовательским ECS-компонентом позиции:

~~~csharp
using Engine.AI.Perception.Core;
using Engine.AI.Perception.Sensors;
using Engine.Core.Math;

public struct PositionComponent
{
    public Vector2 Position { get; set; }
}

_ai!.Perception.RegisterSensor(
    agent,
    new RadiusSensor<PositionComponent>(
        "Vision",
        50f,
        static (in PerceptionContext context) =>
            context.World
                .GetReadOnly<PositionComponent>(context.Observer)
                .Position,
        static (_, component) => component.Position));
~~~

Observer и цели должны иметь `PositionComponent`. Сам сенсор не задаёт универсальный способ получения координат: observer position и target position передаются делегатами.

### Встроенные сенсоры

- `RadiusSensor<TComponent>` — выбирает сущности с компонентом `TComponent` в заданном радиусе.
- `FieldOfViewSensor<TComponent>` — дополнительно ограничивает область обнаружения направлением наблюдателя и углом обзора.

Оба сенсора позволяют передать фильтр целей и проверку видимости. Visibility callback может выполнять raycast или другую пользовательскую проверку препятствий; Engine.AI не реализует физический raycast самостоятельно.

Сенсоры не обрабатывают сущность-наблюдателя как собственную цель. Для найденных целей формируются наблюдения с ID, именем сенсора, confidence, квадратом расстояния и, если сенсор её передал, позицией цели.

### Собственный сенсор

Собственный сенсор реализует `IPerceptionSensor`:

~~~csharp
public interface IPerceptionSensor
{
    string Name { get; }

    void Sense(
        in PerceptionContext context,
        PerceptionBuffer results);
}
~~~

`PerceptionContext` предоставляет ECS `World`, сущность `Observer` и `TimeSnapshot`. Через `PerceptionBuffer.Add(...)` сенсор передаёт цель, confidence, distanceSquared и необязательную `TargetPosition`.

Confidence должен быть конечным числом в диапазоне `0..1`; квадрат расстояния — конечным неотрицательным числом. Target ID должен быть валидным. Если передана позиция, обе её координаты должны быть конечными.

### Частота и бюджет сенсоров

Для регистрации можно передать `PerceptionSensorSettings`:

~~~csharp
using Engine.AI.Perception;
using Engine.Core.Time;

_ai!.Perception.RegisterSensor(
    agent,
    sensor,
    new PerceptionSensorSettings(
        updateInterval: Duration.FromMilliseconds(100),
        priority: 10));
~~~

- `UpdateInterval = Duration.Zero` — сенсор становится доступен для обновления на каждом вызове PerceptionSystem;
- больший `Priority` даёт более высокий приоритет;
- при равном приоритете используется порядок обслуживания, чтобы не отдавать постоянное преимущество одним сенсорам.

`PerceptionSystem.Options` позволяет изменять общий бюджет:

| Настройка | Значение по умолчанию |
|---|---:|
| `MaxSensorUpdatesPerUpdate` | 128 |
| `PriorityAgingInterval` | 100 мс |

За один вызов системы обновляется не более заданного числа сенсоров. При ожидании приоритет сенсора постепенно увеличивается через priority aging. Сенсоры, которые не выбраны в текущем обновлении, сохраняют свои предыдущие наблюдения, пока остаются зарегистрированными.

Сенсор можно удалить через `RemoveSensor(observer, sensor)`, агента восприятия — через `RemoveAgent(observer)`. Изменять список сенсоров во время `PerceptionSystem.Update` нельзя.

### PerceptionState

`PerceptionSystem.TryGetState(observer, out state)` возвращает состояние наблюдений агента. В нём доступны:

- `Observations` — последний зафиксированный набор наблюдений;
- `Version` — версия состояния;
- `LastUpdatedAt` и `HasUpdated` — время и факт обновления;
- `TryGetBestObservation(target, out observation)`;
- `CountObservations(target)`.

Результаты обновляются пакетно: сенсоры пишут во временный буфер, после успешного выполнения набора выбранных сенсоров данные фиксируются. При исключении текущий пакет отклоняется, прежнее состояние остаётся доступным.

Внутри `AISystem.Update` восприятие обновляется раньше памяти последних известных целей и поведения агента. Поэтому `AIContext.Perception` и `AIContext.LastKnownTargets` соответствуют результатам этого шага обновления с учётом бюджетов и интервалов сенсоров.

## 7. Память агента

### AIMemory

`AIContext.Memory` предоставляет типизированное хранилище для данных, которые нужны поведению между обновлениями:

~~~csharp
using Engine.AI.Memory;

public sealed class PatrolMemory
{
    public int CurrentWaypoint { get; set; }
}

public static class GameAIMemoryKeys
{
    public static readonly AIMemoryKey<PatrolMemory> Patrol =
        new("Patrol");
}

// Внутри IAIBehavior.Update(in AIContext context):
var patrol = context.Memory.GetOrCreate(
    GameAIMemoryKeys.Patrol,
    static () => new PatrolMemory());

patrol.CurrentWaypoint++;
~~~

`AIMemoryKey<T>` использует ссылочную идентичность, а не имя строки. Создавай ключи как `static readonly` объекты и переиспользуй тот же экземпляр при чтении и записи.

Основные методы:

- `Set(key, value, now, timeToLive)` — сохранить значение с необязательным TTL;
- `TryGet(key, now, out value)` — получить значение, предварительно проверив срок действия;
- `GetOrCreate(key, factory)` — создать постоянное ссылочное значение;
- `Remove(key)`, `PruneExpired(now)`, `Clear()`.

Отсутствующий TTL означает, что запись не истекает. Нулевой TTL означает истечение в переданный момент времени. `GetOrCreate` принимает reference type и предназначен для постоянных записей; использовать его для уже сохранённой записи с TTL нельзя.

### Последние известные цели

`AIContext.LastKnownTargets` — специализированное хранилище `AILastKnownTargetMemory`. Его пополняют наблюдения, содержащие `TargetPosition`.

~~~csharp
if (context.LastKnownTargets.TryGet(
        target,
        context.Now,
        out var remembered))
{
    NavigateTo(remembered.Position);
}
~~~

`AILastKnownTarget` содержит ID цели, позицию на момент наблюдения, confidence, имя сенсора и время последнего наблюдения. По умолчанию срок хранения — 30 секунд; он настраивается через `Retention`.

При уничтожении ECS-сущности информация о ней удаляется из памяти остальных агентов. Если сенсор больше не передаёт наблюдение, сохранённая позиция может использоваться до истечения retention.

## 8. Планирование обновлений агентов

В системе есть два независимых уровня планирования:

1. `SystemScheduler` определяет, когда вызывается сам `AISystem` в игровом цикле.
2. `AIScheduler` внутри `AISystem` решает, какие агенты получат обновление при данном вызове.

Частота отдельного агента задаётся компонентом `AIUpdateSettings`:

~~~csharp
using Engine.AI.Components;
using Engine.AI.Scheduling;
using Engine.Core.Time;

Runtime.EcsWorld.Add(
    agent,
    new AIUpdateSettings(
        group: AIUpdateGroup.Background,
        priority: 0,
        updateInterval: Duration.FromSeconds(1)));
~~~

Группы и интервалы по умолчанию:

| Группа | Интервал |
|---|---:|
| `EveryUpdate` | Каждый вызов AISystem |
| `Critical` | 50 мс |
| `High` | 100 мс |
| `Normal` | 250 мс |
| `Low` | 500 мс |
| `Background` | 1000 мс |

Нулевой `UpdateInterval` означает использование интервала группы. Если `AIUpdateSettings` отсутствует, используется значение по умолчанию — `EveryUpdate`.

### Бюджет, приоритеты и fairness

`AISchedulerOptions` настраивает:

| Настройка | По умолчанию |
|---|---:|
| `MaxAgentsPerUpdate` | 64 |
| `PriorityAgingInterval` | 100 мс |
| `CriticalInterval` | 50 мс |
| `HighInterval` | 100 мс |
| `NormalInterval` | 250 мс |
| `LowInterval` | 500 мс |
| `BackgroundInterval` | 1000 мс |
| `StaggerInitialUpdates` | false |

`Priority` из `AIUpdateSettings` — пользовательский приоритет агента; большее число означает более высокий приоритет. Если бюджет превышен, система сначала обслуживает агентов с более высоким эффективным приоритетом. Ожидание повышает приоритет через aging, а порядок последнего обслуживания помогает распределять обновления между агентами с одинаковым приоритетом.

`StaggerInitialUpdates` распределяет первые обновления по интервалу группы на основе стабильного хеша EntityId, чтобы не запускать обновление большой группы сущностей в один момент.

Настройки задаются при создании `AISystem`:

~~~csharp
var ai = new AISystem(
    Runtime.EcsWorld,
    new AISchedulerOptions
    {
        MaxAgentsPerUpdate = 96,
        NormalInterval = Duration.FromMilliseconds(200),
        BackgroundInterval = Duration.FromSeconds(2),
        StaggerInitialUpdates = true
    });
~~~

Агент считается обслуженным только после успешного выполнения `IAIBehavior.Update`. Если поведение выбрасывает исключение, система не переносит время следующего обновления как после успешной обработки.

## 9. Состояние и очистка

Экземпляры `BehaviorTree` и `UtilityAIBehavior` можно назначать нескольким агентам: runtime-состояние хранится в `AIAgentState` отдельно для каждой ECS-сущности.

При реализации собственного `IAIBehavior`, которому нужно хранить данные между вызовами, используй:

~~~csharp
var state = context.AgentState.GetOrCreate(
    this,
    static () => new MyAgentState());
~~~

При замене поведения вызывается `OnDetached` старого экземпляра; память агента при этом сохраняется. `RemoveBehavior()` вызывает `OnDetached` и очищает память агента. При удалении `AIComponent` система обнаруживает это при следующем обновлении и очищает runtime-состояние; уничтожение ECS-сущности обрабатывается через событие уничтожения.

Отключение `AIComponent.Enabled` — не удаление поведения: оно приостанавливает обновления, не вызывая `OnDetached` и не сбрасывая runtime-состояние.

## 10. Диагностика AI

`AIDiagnostics.TryCapture` создаёт снимок для агента, у которого назначено поведение:

~~~csharp
using Engine.AI.Diagnostics;

if (AIDiagnostics.TryCapture(
        _ai!,
        agent,
        out var snapshot))
{
    // snapshot содержит данные для debug UI или логирования.
}
~~~

`AIAgentDebugSnapshot` содержит тип поведения, следующее время обновления, версию/время Perception, наблюдения, выбранное Utility AI-действие и его оценку, отладочное решение Utility AI и последний статус Behavior Tree.

Подробные оценки consideration в `UtilityDecisionDebugInfo` доступны, только когда у `UtilityAIBehavior` включён `EnableDebugInformation`.

## 11. Текущие границы API

- AI не реализует конкретную игровую навигацию, поиск пути, raycast физики или игровые действия. Их предоставляет игра через callbacks и собственные системы.
- `AISystem` не регистрируется в `EngineRuntime` автоматически.
- Generic AI runtime-state и память принадлежат экземпляру `AISystem`; сами по себе они не являются ECS-компонентами игрового сохранения.
- Perception выполняется в пределах отдельного бюджета сенсоров, а обновления поведения — в пределах бюджета агентов. Наличие due-обновления не гарантирует, что каждый агент или сенсор будет обработан в тот же кадр при превышении бюджета.
- `PerceptionSystem` использует компоненты и делегаты игры; встроенные сенсоры не предполагают универсальную модель позиции или видимости.
- Отключённый агент сохраняет состояние; удаление компонента и уничтожение сущности запускают очистку.
- `UtilityAIBehavior` не выполняет действие, у которого отсутствуют consideration с положительным весом и ненулевой оценкой.

## 12. Связанные документы

- [ECS API](ECS/README.md) — мир, сущности, компоненты и queries.
- [Core API](Core.md) — системный планировщик, фазы обновления и время.
- [Physics API](Physics.md) — физическая система; проверки препятствий могут использоваться в пользовательских visibility callbacks.
- [Navigation API](Navigation.md) — поиск пути; AI может использовать его в игровых поведениях, но готовой интеграции между подсистемами нет.
- [Индекс проектов](../PROJECT_INDEX.md) — расположение `Engine.AI` и прямых зависимостей.
