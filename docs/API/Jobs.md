# Engine.Jobs — API Reference

`Engine.Jobs` предоставляет планировщик фоновых задач, зависимости между задачами, параллельную обработку диапазонов и интеграцию с системным планировщиком `Engine.Core`. Для ECS предусмотрена связка через `JobScope`, позволяющая автоматически дождаться параллельных операций мира, созданных во время выполнения системы.

Документ описывает текущий публичный API проекта `Engine.Jobs`. ECS-методы `World.ScheduleParallel*` принадлежат `Engine.ECS`; здесь рассматривается их взаимодействие с планировщиком задач.

## Проект и пространства имён

Проект: `Engine.Jobs/Engine.Jobs.csproj`.

Целевая платформа — `.NET 8`. Проект ссылается на `Engine.Core`.

| Пространство имён | Типы | Назначение |
|---|---|---|
| `Engine.Jobs.Jobs` | `IJob`, `IJobParallelFor`, `JobHandle`, `JobScope` | Контракт задачи, дескриптор результата и группировка дочерних задач |
| `Engine.Jobs.Scheduling` | `JobScheduler` | Планирование, выполнение, зависимости и ожидание |
| `Engine.Jobs.Integration` | `JobSystemExecutionStrategy` | Выполнение batch систем `Engine.Core` на worker-потоках |

## Основные понятия

- **Job** — единица работы, реализующая `IJob` или `IJobParallelFor`.
- **JobScheduler** — владелец worker-потоков и графа запланированных задач.
- **JobHandle** — дескриптор конкретной задачи или группы зависимостей. Он не содержит публичных методов ожидания; операции выполняются через `JobScheduler`.
- **Dependency** — задача, которая должна успешно завершиться до запуска зависимой задачи.
- **ParallelFor** — обработка диапазона индексов несколькими worker-задачами с разбиением на batch.
- **JobScope** — группа дочерних задач, которые нужно дождаться перед завершением текущей операции.

Порядок запуска независимых задач и порядок индексов в `ParallelFor` не гарантируются. Код задачи должен учитывать возможность параллельного и недетерминированного по порядку выполнения.

## IJob

`IJob` представляет обычную задачу, исполняемую один раз:

```csharp
using Engine.Jobs.Jobs;

public sealed class RebuildIndexJob : IJob
{
    public void Execute()
    {
        // Выполнить одну операцию.
    }
}
```

Планировщик вызывает `Execute()` на одном из своих worker-потоков. Исключения из `Execute()` сохраняются в результате задачи и повторно выбрасываются при `JobScheduler.Wait(handle)`.

## IJobParallelFor

`IJobParallelFor` представляет работу над диапазоном целочисленных индексов:

```csharp
using Engine.Jobs.Jobs;

public sealed class TransformValuesJob : IJobParallelFor
{
    private readonly float[] _values;

    public TransformValuesJob(float[] values)
    {
        _values = values;
    }

    public void Execute(int index)
    {
        _values[index] *= 2.0f;
    }
}
```

Один экземпляр job передаётся нескольким worker-задачам и может вызываться одновременно из разных потоков. Поэтому поля и общие данные job должны быть безопасны для конкурентного доступа. В примере каждая итерация изменяет отдельный индекс массива.

## JobScheduler

`JobScheduler` управляет выделенными фоновыми worker-потоками и графом задач.

### Создание

```csharp
using Engine.Jobs.Scheduling;

using var jobs = new JobScheduler(workerCount: 4);
```

Конструктор:

- `JobScheduler(int workerCount = 0)` — создаёт планировщик.
- Отрицательное значение вызывает `ArgumentOutOfRangeException`.
- Значение `0` выбирает `Math.Max(1, Environment.ProcessorCount - 1)` worker-потоков.
- Положительное значение задаёт точное количество worker-потоков.

Потоки создаются сразу при создании планировщика, являются фоновыми и получают имена `Engine Job Worker N`.

### Свойства

- `WorkerCount` — количество созданных worker-потоков.
- `PendingJobCount` — количество элементов, которые в данный момент находятся в очереди. Выполняемые задачи и задачи, ожидающие зависимости, в это число не входят.

### Schedule

```csharp
var handle = jobs.Schedule(new RebuildIndexJob());
jobs.Wait(handle);
```

`Schedule(IJob job, params JobHandle[] dependencies)`:

- проверяет задачу и массив зависимостей на `null`;
- создаёт дескриптор и регистрирует зависимости;
- ставит задачу в очередь, когда все зависимости успешно завершены;
- возвращает `JobHandle`, по которому можно проверить завершение или дождаться результата.

Каждый handle зависимости должен быть действительным и принадлежать тому же `JobScheduler`. Передача `default(JobHandle)` в массив зависимостей приводит к `ArgumentException`; handle другого планировщика — к `InvalidOperationException`. Повторяющиеся зависимости учитываются один раз.

Если одна из зависимостей завершилась с ошибкой, зависимая задача не запускается, а её handle также завершается с ошибкой.

### ParallelFor

```csharp
var job = new TransformValuesJob(values);

JobHandle handle = jobs.ParallelFor(
    job,
    length: values.Length,
    batchSize: 128);

jobs.Wait(handle);
```

Сигнатура:

`ParallelFor(IJobParallelFor job, int length, int batchSize = 64, params JobHandle[] dependencies)`.

Поведение:

1. `length` должен быть неотрицательным.
2. `batchSize` должен быть положительным.
3. Диапазон `[0, length)` разбивается на batch размером не более `batchSize`.
4. Планировщик создаёт не более `min(WorkerCount, BatchCount)` worker-задач.
5. Worker-задачи совместно забирают batch из общего счётчика; каждый индекс нормального успешного прохода обрабатывается один раз.
6. Возвращаемый handle завершается после всех worker-задач.

Порядок обработки индексов не гарантируется. Если `Execute(index)` выбросит исключение, соответствующая worker-задача завершится с ошибкой; оставшиеся worker-задачи продолжают выполнение доступных им batch. Планировщик не выполняет автоматический повтор неуспешной итерации.

**Особенность нулевой длины:** при `length == 0` метод немедленно возвращает завершённый handle, созданный через пустой `CombineDependencies()`. Переданные в `dependencies` зависимости при этом не связываются с возвращаемым handle и не ожидаются. Не используйте нулевой `ParallelFor` как барьер для уже переданных зависимостей.

### CombineDependencies

```csharp
JobHandle load = jobs.Schedule(new LoadDataJob());
JobHandle prepare = jobs.Schedule(new PrepareJob());

JobHandle bothReady = jobs.CombineDependencies(load, prepare);
JobHandle render = jobs.Schedule(new RenderJob(), bothReady);

jobs.Wait(render);
```

`CombineDependencies(params JobHandle[] dependencies)` создаёт handle-группу, которая завершается после всех уникальных зависимостей. Самостоятельная исполняемая job для этого не создаётся. Если одна из зависимостей завершилась неуспешно, ошибка передаётся группе и последующим зависимым задачам.

Вызов `CombineDependencies()` без аргументов возвращает действительный handle, который завершается сразу.

### Ожидание и проверка

- `Wait(JobHandle handle)` — ожидает завершения. Для действительного handle другого планировщика выбрасывается `InvalidOperationException`.
- `IsCompleted(JobHandle handle)` — возвращает состояние завершения; неуспешное завершение также считается завершённым.
- Для `default(JobHandle)` оба метода в активном планировщике трактуют handle как уже завершённый/no-op.
- `Wait` повторно выбрасывает исключение исходной задачи, если задача завершилась с ошибкой.

Стратегия ожидания зависит от потока-вызова:

- внешний поток блокируется до завершения нужного handle и не забирает из очереди посторонние задачи;
- worker-поток того же планировщика, ожидая задачу, может выполнять другие элементы его очереди. Это позволяет worker-потокам продвигать зависимые задачи вместо простого взаимного блокирования.

### Освобождение

`Dispose()` запрещает новые операции планирования, дожидается завершения всех уже учтённых задач, закрывает очередь и присоединяет worker-потоки. Задачи не отменяются.

Вызов `Dispose()` из job, выполняемой worker-потоком этого же планировщика, приводит к `InvalidOperationException`. Планировщик следует освобождать с внешнего управляющего потока и не вызывать `Dispose()`, пока работающая задача ещё должна создавать новые задачи: после начала освобождения новые вызовы планирования уже запрещены.

## JobHandle

`JobHandle` — `readonly struct`, идентифицирующий узел графа задач.

- `IsValid` — `true`, если handle создан планировщиком.
- `==` и `!=` — сравнивают идентичность узла.
- `Equals` и `GetHashCode` — основаны на идентичности узла.
- `ToString()` — возвращает `JobHandle(id)` или `JobHandle(Invalid)`.

Публичного доступа к внутреннему узлу, исключению или состоянию выполнения у handle нет. Используйте `JobScheduler.IsCompleted()` и `JobScheduler.Wait()`.

## JobScope

`JobScope` собирает handles задач, которые должны завершиться до выхода из текущей операции.

Основные члены:

- `JobScope.Current` — scope, активный на текущем потоке, либо `null`.
- `JobScheduler.CreateScope()` — создаёт scope, принадлежащий этому планировщику.
- `Enter()` — активирует scope на текущем потоке и возвращает `IDisposable`-токен для восстановления предыдущего scope.
- `Track(JobHandle handle)` — добавляет действительный handle в список ожидания. Недействительные handles игнорируются; handle другого планировщика вызывает `InvalidOperationException`.
- `Wait()` — ожидает все зарегистрированные handles, очищает список и после завершения всех задач повторно выбрасывает первую встретившуюся ошибку.

Пример ручного управления scope:

```csharp
using Engine.Jobs.Jobs;
using Engine.Jobs.Scheduling;

using var jobs = new JobScheduler();
JobScope scope = jobs.CreateScope();

using (scope.Enter())
{
    JobHandle first = jobs.Schedule(new RebuildIndexJob());
    scope.Track(first);

    JobHandle second = jobs.Schedule(new RebuildIndexJob());
    scope.Track(second);
}

scope.Wait();
```

`Current` реализован через `[ThreadStatic]`: он относится к текущему потоку и не является контекстом, автоматически переносимым между потоками или асинхронными продолжениями. Сам `JobScope` не является потокобезопасной коллекцией handles; добавляйте и ожидайте handles в согласованном контексте.

## Интеграция с Engine.Core.SystemScheduler

`JobSystemExecutionStrategy` реализует `Engine.Core.Systems.ISystemExecutionStrategy` и передаёт выполнение систем в `JobScheduler`.

```csharp
using Engine.Core.Systems;
using Engine.Jobs.Integration;
using Engine.Jobs.Scheduling;

using var jobs = new JobScheduler();
using var systems = new SystemScheduler(
    new JobSystemExecutionStrategy(jobs));

systems.Add(new MovementSystem(), SystemPhase.FixedUpdate);
systems.Build();

// Вызовите systems.FixedUpdate(...) из своего игрового цикла.
```

Для каждого system batch:

- системы внутри одного batch планируются параллельно;
- следующий batch зависит от завершения всех систем предыдущего batch;
- выполнение стратегии ожидает завершения последнего batch до возврата вызывающему коду.

Каждый системный job создаёт `JobScope`, активирует его на worker-потоке, вызывает систему и затем ждёт зарегистрированные дочерние задачи. Если сама система и дочерняя задача завершились с ошибками, исходная ошибка системы имеет приоритет.

### Связка с ECS

`Engine.ECS.World` предоставляет `ScheduleParallel<T>`, `ScheduleParallel<T1, T2>`, `ScheduleParallelReadOnly<T>` и `ScheduleParallelReadOnly<T1, T2>`. Эти методы используют `JobScheduler.ParallelFor`.

Если у мира есть все необходимые component storage и метод действительно планирует параллельную обработку, при вызове внутри системы, исполняемой через `JobSystemExecutionStrategy`, `World` обнаруживает `JobScope.Current` и автоматически регистрирует возвращённый handle. В результате системный job ждёт завершения запланированной ECS-задачи до своего завершения. Если одно из хранилищ отсутствует, метод не создаёт parallel job и возвращает результат `CombineDependencies(dependencies)`; такой handle не регистрируется в текущем scope самим `World`.

Кроме того, `World` отслеживает собственные активные handles и запрещает структурный доступ к миру, пока связанные параллельные jobs не завершены. Попытка создавать/удалять сущности или читать/изменять компоненты через обычный API во время активной параллельной обработки приводит к `InvalidOperationException`.

Подробные сигнатуры и контракты `World.ScheduleParallel*` должны описываться в документе `ECS.md`, поскольку они принадлежат API `Engine.ECS`, а не `Engine.Jobs`.

## Ограничения и рекомендации

- Планировщик использует собственные выделенные worker-потоки; не следует создавать отдельный `JobScheduler` на каждую задачу. Обычно планировщик создаётся на время жизни подсистемы или приложения.
- Нет API отмены, приоритизации или автоматического повтора задачи.
- Порядок выполнения независимых задач и индексов `ParallelFor` не гарантируется.
- Один экземпляр `IJobParallelFor` может одновременно вызываться несколькими потоками. Не используйте в нём небезопасное общее изменяемое состояние.
- Исключение из задачи распространяется через `Wait`; зависимые от неё jobs не запускаются.
- `PendingJobCount` не равен количеству всех незавершённых jobs: он показывает только текущую очередь.
- Вызов `Dispose()` блокируется до завершения уже запланированной работы и запрещает планировать новые jobs.
- Нулевая длина `ParallelFor` не ожидает переданные зависимости; для барьера используйте `CombineDependencies`.
- `JobScope.Current` действует только на текущем потоке. Обычный `JobScheduler.Schedule` сам по себе не добавляет handle в текущий scope; регистрацию выполняет вызывающий код или интеграция, например `World.ScheduleParallel*`.

## Проверка реализации

Основные тесты планировщика находятся в `Engine.Tests/Jobs/JobSchedulerTests.cs`. Интеграционные тесты ECS находятся в `Engine.Tests/ECS/Jobs/` и проверяют параллельное чтение/изменение компонентов, защиту `World` от одновременного структурного доступа и ожидание ECS-задач при выполнении систем через `JobSystemExecutionStrategy`.

При изменении публичного API, правил зависимостей или времени жизни worker-пула необходимо актуализировать этот документ и соответствующие тесты.