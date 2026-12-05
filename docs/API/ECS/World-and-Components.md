# Engine.ECS — World и компоненты

Документ описывает публичный API World, EntityId, пользовательские компоненты, инспекцию и tracking изменений.

Пространства имён:

- Engine.ECS — класс World;
- Engine.ECS.Entities — EntityId;
- Engine.ECS.Components — встроенные ECS-компоненты, включая EntityName;
- Engine.ECS.Inspection — интерфейс IWorldInspector.

## 1. Создание и время жизни World

World — самостоятельный контейнер ECS-состояния. Его следует освобождать через Dispose() или using.

~~~csharp
using Engine.ECS;

using var world = new World();

Console.WriteLine(world.EntityCount);
~~~

Основные публичные члены:

| API | Назначение |
|---|---|
| World() | Создать пустой ECS-мир |
| EntityCount | Получить число активных сущностей |
| Commands | Получить отложенный command buffer |
| Inspector | Получить интерфейс инспекции мира |
| EntityDestroyed | Событие после уничтожения сущности и удаления её компонентов |
| Dispose() | Освободить ресурсы мира |

После Dispose() обращаться к данным мира нельзя. Повторный вызов Dispose() безопасен.

World реализует IDisposable и Engine.Core.Determinism.IDeterministicState. Экспорт состояния и детерминированное хеширование описаны в отдельном документе ECS.

## 2. Сущности и EntityId

Сущность — идентификатор записи в конкретном ECS-мире. Она не является объектом с собственным поведением и не хранит данные напрямую: данные размещаются в компонентах.

Публичный тип:

~~~csharp
namespace Engine.ECS.Entities;

public readonly record struct EntityId(
    uint Index,
    uint Generation)
{
    public bool IsValid { get; }
    public static EntityId Invalid { get; }
}
~~~

Идентификатор содержит два значения:

- Index — индекс сущности;
- Generation — поколение индекса, позволяющее отличить прежнюю сущность от новой, созданной позднее с повторно использованным индексом.

`EntityId.IsValid` проверяет только `Index != 0`. Это не подтверждает, что сущность существует в конкретном мире, и не проверяет актуальность `Generation`. Для проверки активной runtime-сущности используй `World.Exists(entity)`, который сравнивает полный идентификатор с текущей записью мира. Не сохраняй только `Index` и не считай старый `EntityId` действительным после уничтожения сущности.

### Создание сущности

~~~csharp
using Engine.ECS;
using Engine.ECS.Entities;

using var world = new World();

EntityId entity = world.CreateEntity();

if (world.Exists(entity))
{
    // Entity активна в этом World.
}
~~~

CreateEntity() сразу создаёт активную сущность и возвращает её EntityId.

### Проверка существования

~~~csharp
bool exists = world.Exists(entity);
~~~

Метод возвращает false, если идентификатор недействителен, индекс неизвестен, поколение не совпадает или сущность уже уничтожена.

### Уничтожение

~~~csharp
bool destroyed = world.DestroyEntity(entity);
~~~

DestroyEntity() возвращает true, если активная сущность была уничтожена, и false, если такой сущности уже нет в мире.

При успешном уничтожении мир удаляет все компоненты сущности, а затем вызывает событие EntityDestroyed.

~~~csharp
world.EntityDestroyed += destroyedEntity =>
{
    Console.WriteLine($"Destroyed: {destroyedEntity}");
};
~~~

Обработчик получает идентификатор уничтоженной сущности. К моменту вызова события сама сущность и её компоненты уже удалены.

## 3. Пользовательские компоненты

Компонент — структура данных, прикреплённая к сущности. Игровые компоненты объявляются в проекте игры, а не добавляются в движок.

~~~csharp
public struct Health
{
    public int Current;
    public int Maximum;
}

public struct MovementSpeed
{
    public float Value;
}
~~~

Для хранения в ECS тип компонента должен удовлетворять ограничению where T : struct. Компоненты разных типов хранятся отдельно. Одна сущность может иметь не более одного значения каждого типа компонента.

### Добавление и замена компонента

~~~csharp
world.Add(
    entity,
    new Health
    {
        Current = 100,
        Maximum = 100
    });

world.Add(
    entity,
    new MovementSpeed
    {
        Value = 4.5f
    });
~~~

Если компонент указанного типа у сущности отсутствует, Add<T>() добавляет его. Если компонент этого типа уже существует, Add<T>() заменяет его значение. Метод не создаёт вторую копию компонента того же типа.

Перед добавлением сущность должна существовать. Несуществующий или уже уничтоженный EntityId приводит к InvalidOperationException.

### Проверка наличия

~~~csharp
if (world.Has<Health>(entity))
{
    // У сущности есть Health.
}
~~~

Has<T>() возвращает false, если сущность не существует или компонент отсутствует.

### Получение компонента для изменения

~~~csharp
ref var health = ref world.Get<Health>(entity);
health.Current = Math.Max(0, health.Current - 10);
~~~

Get<T>() возвращает компонент по ссылке ref. Изменение значения через эту ссылку меняет значение в ECS-хранилище; повторно вызывать Add<T>() для записи изменений не нужно.

Метод выбрасывает KeyNotFoundException, если сущность не содержит такой компонент. Если требуется обработать необязательный компонент, перед вызовом можно использовать Has<T>().

**Важно:** сам вызов Get<T>() считается доступом на запись и помечает компонент как dirty, даже если вызывающий код фактически не изменил ни одного поля. Если запись не нужна, используй GetReadOnly<T>().

### Получение только для чтения

~~~csharp
ref readonly var health = ref world.GetReadOnly<Health>(entity);

Console.WriteLine($"{health.Current}/{health.Maximum}");
~~~

GetReadOnly<T>() возвращает ref readonly T. Такой доступ не помечает компонент как изменённый и не увеличивает его change version.

Метод выбрасывает KeyNotFoundException, если компонент отсутствует у сущности.

### Удаление компонента

~~~csharp
bool removed = world.Remove<MovementSpeed>(entity);
~~~

Метод возвращает true, если компонент был удалён. Если сущность отсутствует или компонента нет, возвращается false. Удаление компонента не уничтожает сущность и не затрагивает остальные её компоненты.

Удалённый компонент попадает в список removed entities соответствующего типа до следующего ClearDirty<T>().

## 4. Встроенный EntityName

EntityName — публичный value type из Engine.ECS.Components, который можно использовать как обычный компонент для хранения отображаемого имени сущности.

~~~csharp
using Engine.ECS.Components;

world.Add(
    entity,
    new EntityName("Player"));

string name = world.GetReadOnly<EntityName>(entity).Value;
~~~

Конструктор EntityName(string value) отклоняет null, пустую строку и строку из пробелов, а сохранённое значение обрезает по краям. Свойство Value возвращает строку, IsValid указывает, что значение непустое, а ToString() возвращает Value.

Наличие EntityName не создаёт отдельную систему имён или глобальный поиск по имени: это компонент, который нужно читать через обычный ECS API.

## 5. Инспекция мира

Для инструментов редактора и отладки World предоставляет Inspector типа IWorldInspector.

Публичный контракт:

~~~csharp
namespace Engine.ECS.Inspection;

public interface IWorldInspector
{
    IReadOnlyList<EntityId> GetEntities();

    IReadOnlyList<Type> GetComponentTypes(EntityId entity);

    bool TryGetComponent(
        EntityId entity,
        Type componentType,
        out object? component);
}
~~~

Пример:

~~~csharp
var inspector = world.Inspector;

foreach (var inspectedEntity in inspector.GetEntities())
{
    var componentTypes =
        inspector.GetComponentTypes(inspectedEntity);

    Console.WriteLine(
        $"{inspectedEntity}: {string.Join(", ", componentTypes.Select(t => t.Name))}");
}

if (inspector.TryGetComponent(
        entity,
        typeof(Health),
        out var boxedHealth))
{
    var health = (Health)boxedHealth!;
    Console.WriteLine(health.Current);
}
~~~

Особенности:

- GetEntities() возвращает список активных сущностей;
- GetComponentTypes(entity) возвращает типы компонентов конкретной сущности;
- TryGetComponent() возвращает boxed-копию значения компонента через object?, а не изменяемую ссылку на компонент;
- инспекция не помечает компоненты как dirty.

Для обычной игровой логики используй типизированный API World.Get<T>(), GetReadOnly<T>() и Queries. Инспекция предназначена для сценариев, где тип компонента заранее известен только во время выполнения, например для отображения данных в инспекторе.

## 6. Dirty tracking и версии компонентов

World хранит для каждого типа компонента сведения об изменённых и удалённых сущностях. Эти данные могут использоваться подсистемами, которым нужно понять, какие компоненты следует обработать повторно.

### Получение изменённых сущностей

~~~csharp
ReadOnlySpan<EntityId> dirty =
    world.GetDirtyEntities<Health>();

foreach (EntityId changedEntity in dirty)
{
    // Обработать компонент Health для этой сущности.
}
~~~

Компонент становится dirty при добавлении, замене, изменении через mutable-доступ или другом поддерживаемом изменяющем действии.

### Получение удалённых сущностей

~~~csharp
ReadOnlySpan<EntityId> removed =
    world.GetRemovedEntities<Health>();
~~~

Этот список содержит сущности, у которых компонент данного типа был удалён. Он позволяет обработчику заметить удаление компонента, а не только добавление или изменение.

### Версии

~~~csharp
ulong changeVersion =
    world.GetChangeVersion<Health>();

ulong writeAccessVersion =
    world.GetWriteAccessVersion<Health>();
~~~

| Версия | Значение |
|---|---|
| ChangeVersion | Увеличивается, когда состояние компонента регистрируется как изменённое |
| WriteAccessVersion | Увеличивается при получении mutable-доступа и других операциях записи, включая повторные обращения |

ChangeVersion не обязан увеличиваться на каждый вызов Get<T>(): в пределах текущего dirty-периода сущность учитывается в dirty-списке один раз. WriteAccessVersion, напротив, позволяет заметить повторные mutable-доступы, даже если компонент уже отмечен dirty.

Если хранилища компонента ещё нет, методы версий возвращают 0, а методы списков — пустой ReadOnlySpan<EntityId>.

### Сброс tracking

~~~csharp
world.ClearDirty<Health>();
~~~

Сброс очищает dirty-список, список удалённых сущностей и внутренние флаги для данного типа компонента. Числовые версии не обнуляются: они продолжают использоваться как монотонные счётчики доступа и изменений.

В типичном цикле потребителя сначала считывают dirty/removed списки, выполняют необходимую обработку и затем вызывают ClearDirty<T>().

GetDirtyEntities<T>() и GetRemovedEntities<T>() возвращают ReadOnlySpan<EntityId>, а не независимую копию массива. Используй данные сразу и не сохраняй span как долговременный снимок состояния.

## 7. Доступ к World во время параллельной обработки

ECS parallel API планирует задачи через Engine.Jobs.JobScheduler. Пока такие задачи обращаются к хранилищам мира, обычные операции чтения/изменения, запросы, инспекция и операции состояния должны быть отложены до их завершения. Защищённые операции выбрасывают InvalidOperationException, если параллельные ECS-задачи ещё активны.

Ожидай возвращённый JobHandle:

~~~csharp
using Engine.Jobs.Scheduling;

var handle = world.ScheduleParallel(
    jobScheduler,
    (EntityId id, ref Health health) =>
    {
        health.Current = Math.Max(0, health.Current - 1);
    });

jobScheduler.Wait(handle);

// После завершения можно снова выполнять обычные операции с World.
~~~

Это краткий пример ожидания ECS-задачи. Полный контракт четырёх вариантов обхода, парных компонентов, зависимостей, `batchSize`, dirty tracking и интеграции с `JobScope` описан в [руководстве по параллельной обработке](Parallel-Processing.md). Базовые контракты планировщика см. в [Engine.Jobs](../Jobs.md).

## 8. Что не является публичным API

Следующие типы присутствуют в проекте как детали реализации и не предназначены для непосредственного использования игровыми проектами:

- EntityStore;
- ComponentStorage<T>;
- IComponentStorage;
- SparseIndex;
- внутренние типы параллельных ECS-job wrappers.

Для работы с ECS используй публичные методы World и типы из Engine.ECS.Entities, Engine.ECS.Components, Engine.ECS.Queries, Engine.ECS.Commands, Engine.ECS.Prefabs и Engine.ECS.Persistence.

## 9. Связанные документы

- [Обзор Engine.ECS](README.md)
- [Core API](../Core.md) — системный планировщик, временные контексты и детерминизм.
- [Jobs API](../Jobs.md) — фоновые задачи и зависимости.
- [Индекс API](../README.md) — остальные подсистемы движка.
