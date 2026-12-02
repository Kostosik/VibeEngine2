# ECS Parallel Processing

Документ описывает параллельную обработку компонентов через публичные методы `Engine.ECS.World`. Базовые понятия `JobScheduler`, `JobHandle`, `ParallelFor` и `JobScope` подробно рассматриваются в [Engine.Jobs API](../Jobs.md).

## Назначение

Для массовой обработки компонентов в нескольких worker-потоках `World` предоставляет четыре метода:

| Метод | Callback | Доступ |
|---|---|---|
| `ScheduleParallel<T>()` | `ComponentJob<T>` | Один компонент, чтение и изменение через `ref` |
| `ScheduleParallelReadOnly<T>()` | `ReadOnlyComponentJob<T>` | Один компонент, только чтение через `in` |
| `ScheduleParallel<T1, T2>()` | `ComponentPairJob<T1, T2>` | Два компонента одной сущности, изменение через `ref` |
| `ScheduleParallelReadOnly<T1, T2>()` | `ReadOnlyComponentPairJob<T1, T2>` | Два компонента одной сущности, чтение через `in` |

Все методы возвращают `JobHandle`. Они требуют `JobScheduler` из `Engine.Jobs.Scheduling`, а callback-типы объявлены в `Engine.ECS.Queries`.

## Обработка одного компонента

### Изменение данных

Используй `ScheduleParallel<T>()`, если обработка должна менять компонент:

```csharp
using Engine.ECS;
using Engine.ECS.Entities;
using Engine.Jobs.Scheduling;

public struct Velocity
{
    public float X;
    public float Y;
}

var handle = world.ScheduleParallel(
    jobs,
    (EntityId entity, ref Velocity velocity) =>
    {
        velocity.X *= 0.99f;
        velocity.Y *= 0.99f;
    },
    batchSize: 64);

jobs.Wait(handle);
```

Callback получает идентификатор сущности и изменяемую ссылку на компонент. Разные элементы хранилища обрабатываются параллельно; один callback-вызов относится к одному компоненту одной сущности.

Само получение изменяемой ссылки регистрирует компонент как изменённый. Поэтому dirty tracking отмечает обработанные компоненты даже тогда, когда callback фактически не изменил их значения.

### Только чтение

Для анализа без изменения ECS-состояния используй `ScheduleParallelReadOnly<T>()`:

```csharp
using System.Threading;

long totalHealth = 0;

var handle = world.ScheduleParallelReadOnly(
    jobs,
    (EntityId entity, in Health health) =>
    {
        Interlocked.Add(
            ref totalHealth,
            health.Value);
    },
    batchSize: 64);

jobs.Wait(handle);
```

Callback получает компонент как `in T`. Такое чтение не помечает компонент изменённым и не увеличивает его change version. Это поведение проверяется тестами `WorldParallelJobTests`.

В примере используется `Interlocked`, потому что несколько worker-потоков обновляют общую переменную. Обычный `totalHealth += health.Value` здесь привёл бы к гонке данных.

## Обработка двух компонентов

Двухкомпонентный вариант вызывает callback только для сущностей, у которых присутствуют оба компонента.

```csharp
var handle = world.ScheduleParallel<Health, Regeneration>(
    jobs,
    (
        EntityId entity,
        ref Health health,
        ref Regeneration regeneration) =>
    {
        health.Value += regeneration.AmountPerTick;
    });

jobs.Wait(handle);
```

Для read-only обработки используй пару `in`-параметров:

```csharp
var handle = world.ScheduleParallelReadOnly<Health, Regeneration>(
    jobs,
    (
        EntityId entity,
        in Health health,
        in Regeneration regeneration) =>
    {
        // Совместный анализ двух компонентов.
    });

jobs.Wait(handle);
```

Компоненты в паре относятся к одной сущности. Порядок типов в generic-параметрах определяет порядок callback-аргументов. Запрос не вызывает callback для сущностей, где отсутствует хотя бы один тип.

## Batch size

У всех четырёх методов параметр `batchSize` имеет значение по умолчанию `64` и должен быть больше нуля. Он передаётся в `JobScheduler.ParallelFor` и определяет, сколько индексов worker получает за одну порцию работы.

Подбор размера batch зависит от стоимости callback и размера хранилища. Большой batch уменьшает накладные расходы планирования, но может ухудшить балансировку при неодинаковой стоимости обработки элементов. Начинай со значения по умолчанию и меняй его только после измерения на реальной нагрузке.

Порядок вызовов callback не гарантируется. Не связывай корректность результата с тем, какая сущность будет обработана первой.

## Зависимости и ожидание

Методы принимают `params JobHandle[] dependencies`. ECS-задача начнёт работу после успешного завершения всех переданных зависимостей.

```csharp
JobHandle prepare = jobs.Schedule(new PrepareDataJob());

JobHandle update = world.ScheduleParallel(
    jobs,
    (EntityId entity, ref Velocity velocity) =>
    {
        velocity.X += 1.0f;
    },
    batchSize: 64,
    dependencies: new[] { prepare });

jobs.Wait(update);
```

Все handles зависимостей должны принадлежать тому же `JobScheduler`, который передан в ECS-метод. Передача handle другого планировщика или некорректной зависимости завершается ошибкой в `JobScheduler`.

Если несколько ECS-задач изменяют одни и те же компоненты или читают данные, которые параллельно меняются, свяжи их через dependencies. Например, вторая запись в тот же компонент должна зависеть от первой:

```csharp
JobHandle firstPass = world.ScheduleParallel(
    jobs,
    (EntityId entity, ref Velocity velocity) =>
    {
        velocity.X += 1.0f;
    });

JobHandle secondPass = world.ScheduleParallel(
    jobs,
    (EntityId entity, ref Velocity velocity) =>
    {
        velocity.X *= 2.0f;
    },
    dependencies: new[] { firstPass });

jobs.Wait(secondPass);
```

`World` не анализирует, какие компоненты использует пользовательский callback, и не строит зависимости автоматически. Без явно переданной зависимости два параллельных обхода одного хранилища могут одновременно изменять одни данные.

### Пустые и отсутствующие хранилища

Если хранилища одного из запрошенных типов не существует, ECS не создаёт параллельный обход, а возвращает результат `JobScheduler.CombineDependencies(dependencies)`. В этом случае callback не вызывается, но переданные зависимости сохраняются в результирующем handle.

Отдельный случай — хранилище существует, но не содержит компонентов. ECS передаёт длину `0` в `JobScheduler.ParallelFor`. Текущая реализация `ParallelFor` возвращает завершённый handle через пустой `CombineDependencies()` и **не включает переданные зависимости**. Поэтому не используй результат пустого обхода как барьер для dependencies. Когда требуется дождаться зависимостей независимо от наличия элементов, вызови `jobs.CombineDependencies(...)` напрямую.

Для двухкомпонентного обхода длина диапазона определяется меньшим из двух хранилищ, а callback дополнительно проверяет наличие второго компонента. Если оба хранилища существуют, но пересечения нет, callback не будет вызван.

## Ограничения доступа к World

Параллельные методы работают непосредственно с хранилищами компонентов. Пока хотя бы одна отслеживаемая ECS-задача ещё выполняется, обычные операции, затрагивающие ECS-мир или component storage, запрещены. Попытки создать/уничтожить сущность, добавить/удалить компонент, получить компонент, создать Query, прочитать dirty tracking или выполнить инспекцию приводят к `InvalidOperationException`.

Поэтому callback не должен обращаться к тому же `World` через обычные методы. Все данные, необходимые для обработки, следует передавать через callback-компоненты или заранее подготовленные потокобезопасные внешние структуры.

Это ограничение действует и для read-only задач: read-only означает отсутствие записи в переданные компоненты, а не разрешение одновременно выполнять обычные операции с `World`.

При этом вызов другого `ScheduleParallel*()` сам по себе допускается во время работы ранее запущенного ECS job. Это позволяет строить граф параллельных операций, но не создаёт автоматического порядка между ними. Для конфликтующего доступа обязательно передавай `JobHandle` зависимость.

Ожидай завершения результата перед синхронной работой с миром:

```csharp
JobHandle handle = world.ScheduleParallel(/* ... */);

jobs.Wait(handle);

// Теперь обычный доступ к компонентам World снова разрешён.
foreach (var item in world.Query<Velocity>())
{
    // ...
}
```

`World.Dispose()` также запрещён, пока отслеживаемые ECS-задачи не завершены. Сначала дождись их handles. Сам `JobScheduler.Dispose()` дожидается всех запланированных работ, однако не следует освобождать `World` до завершения задач, использующих его хранилища.

## Dirty tracking

Поведение зависит от варианта обработки:

- `ScheduleParallel<T>()` помечает каждый обработанный компонент как изменённый при получении `ref`.
- `ScheduleParallel<T1, T2>()` помечает оба компонента подходящих сущностей как изменённые.
- Read-only варианты используют `in`, не добавляют сущности в dirty list и не увеличивают change version.

Для параллельной записи ECS использует потокобезопасное добавление dirty-сущностей и защиту флагов изменений. Это не делает потокобезопасными пользовательские данные вне ECS или произвольные общие поля callback.

Подробнее о `GetDirtyEntities<T>()`, `GetChangeVersion<T>()` и `ClearDirty<T>()` см. [World и компоненты](World-and-Components.md).

## Интеграция с JobScope и SystemScheduler

При выполнении системы через `JobSystemExecutionStrategy` у системы создаётся `JobScope`. Если из этой системы вызвать `World.ScheduleParallel*()` с тем же `JobScheduler`, ECS автоматически добавит возвращённый handle в текущий scope. Стратегия дождётся дочерних ECS-задач до завершения системной задачи.

Это позволяет системе планировать ECS-обработку без отдельного `jobs.Wait(handle)` внутри метода системы:

```csharp
using Engine.Core.Systems;
using Engine.ECS;
using Engine.ECS.Entities;
using Engine.Jobs.Integration;
using Engine.Jobs.Scheduling;

public sealed class VelocitySystem : IFixedUpdateSystem
{
    private readonly World _world;
    private readonly JobScheduler _jobs;

    public VelocitySystem(World world, JobScheduler jobs)
    {
        _world = world;
        _jobs = jobs;
    }

    public void FixedUpdate(FixedSystemContext context)
    {
        _world.ScheduleParallel(
            _jobs,
            (EntityId entity, ref Velocity velocity) =>
            {
                velocity.X += 1.0f;
            });
    }
}

using var jobs = new JobScheduler();
var systems = new SystemScheduler(
    new JobSystemExecutionStrategy(jobs));

systems.Add(
    new VelocitySystem(world, jobs),
    SystemPhase.FixedUpdate);

systems.Build();
systems.FixedUpdate(default);
```

Автоматическая регистрация работает только когда `JobScope.Current` активен на потоке вызова и относится к тому же планировщику. При обычном вызове из игрового кода вне такой системной job необходимо самостоятельно дождаться результата через `jobs.Wait(handle)`.

Если ECS-метод не находит одно из component storage, он возвращает объединённый handle зависимостей до регистрации отслеживаемой ECS-задачи. В этом раннем пути handle не добавляется автоматически в текущий `JobScope`; вызывающий код должен учитывать это при передаче зависимостей.

## Ошибки и практические рекомендации

- `scheduler`, callback и массив dependencies не должны быть `null`.
- `batchSize` должен быть положительным.
- Все dependency handles должны принадлежать переданному планировщику.
- Не обращайся к `World` из callback через обычные методы.
- Не изменяй одни и те же компоненты из нескольких jobs без зависимости между ними.
- Используй `in`-варианты для чтения — они сохраняют dirty tracking чистым.
- После завершения вызывай `JobScheduler.Wait(handle)`, если handle не управляется текущим `JobScope`.
- Не считай результат пустого обхода с существующим, но пустым хранилищем барьером для dependencies.

Интеграционные тесты в `Engine.Tests/ECS/Jobs/` проверяют параллельную запись и чтение, обработку пар компонентов, dirty tracking, блокировку обычного доступа во время выполнения задач и автоматическое ожидание ECS jobs системным планировщиком.
