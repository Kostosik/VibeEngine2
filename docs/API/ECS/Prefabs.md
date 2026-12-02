# Prefabs

Prefab API охватывает описание повторно используемой ECS-группы, захват иерархии, переназначение ссылок, сохранение ресурса и создание runtime-экземпляра.

## Разделение API

API распределён по нескольким проектам:

| Типы/API | Пространство имён | Назначение |
|---|---|---|
| **PrefabAsset**, **PrefabEntity**, **PrefabComponent<T>**, **PrefabEntityId**, **IPrefabEntityReferenceRemappable** | **Engine.ECS.Prefabs** | Модель prefab и локальные ссылки |
| **PrefabAssetCapture** | **Engine.ECS.Prefabs** | Захват сущностей из **Engine.ECS.World** |
| **PrefabAssetSerializer**, **PrefabAssetSaveLoadService** | **Engine.Serialization.SaveLoad.Prefabs** | Бинарное сохранение и загрузка |
| **PrefabAssetContentLoader** | **Engine.Serialization.Content** | Загрузка .prefab через Content pipeline |
| **PrefabInstantiator**, **PrefabInstance** | **Engine.Worlds.Prefabs** | Создание runtime-сущностей в пространственном мире |

У **Engine.ECS.World** нет метода Instantiate. Инстанцирование выполняет **PrefabInstantiator** из **Engine.Worlds.Prefabs**, принимающий **Engine.Worlds.World**. Пространственный мир объединяет ECS и пространственные сервисы.

## Модель prefab

**PrefabAsset** содержит **Name**, **RootEntity** и **Entities**. Конструктор проверяет непустое имя, валидный root ID, непустой список сущностей, уникальность локальных ID и наличие root в списке. Дополнительно проверяются entity-ссылки компонентов, которые реализуют **IPrefabEntityReferenceRemappable**.

**PrefabEntity** содержит локальный **PrefabEntityId** и список **PrefabComponent**. В одной сущности не может быть двух компонентов одного CLR-типа. Списки сущностей и компонентов копируются при создании и предоставляются как read-only коллекции.

**PrefabComponent<T>** хранит значение компонента, где T : struct. Фабрика **PrefabComponent.Create(Type, object)** создаёт типизированную оболочку по точному CLR-типу. Enum не принимается.

### Локальные идентификаторы

**PrefabEntityId** — идентификатор сущности внутри ресурса, не runtime **EntityId**. Валидный локальный ID имеет Value != 0.

Ссылка на локальную prefab-сущность хранится внутри компонента как **EntityId(Index: prefabId.Value, Generation: 0)**. Generation 0 зарезервирован для prefab-ссылок; runtime EntityStore создаёт сущности с ненулевым поколением.

~~~csharp
var localReference = new EntityId(
    index: 2,
    generation: 0);
~~~

## Захват иерархии

**PrefabAssetCapture.Create(name, world, root)** принимает ECS World и существующий root:

~~~csharp
using Engine.ECS;
using Engine.ECS.Components;
using Engine.ECS.Entities;
using Engine.ECS.Prefabs;

EntityId root = world.CreateEntity();
EntityId child = world.CreateEntity();

world.Add(child, new TransformParent2D(root));

PrefabAsset prefab = PrefabAssetCapture.Create(
    "Crate",
    world,
    root);
~~~

Метод находит потомков по **TransformParent2D**, обходит root и доступную ему иерархию, сортирует соседей по EntityId, назначает локальные ID начиная с 1 и копирует все компоненты захваченных сущностей. Root получает ID 1. Сущности вне выбранной иерархии не попадают в asset.

**Ограничение:** автоматический обход иерархии сейчас основан только на **TransformParent2D**. **TransformParent3D** не используется для поиска потомков. Компонент **TransformParent3D** реализует remapping-семантику, но это не добавляет поддержку автоматического захвата 3D-дерева. Захват обнаруживает цикл, достижимый от root по 2D-связям. Ручной конструктор **PrefabAsset** проверяет ID и ссылки, но не выполняет общую проверку циклов transform-графа.

## Переназначение ссылок в компонентах

Prefab-система не может определить поля-ссылки в произвольной структуре. Компонент, содержащий ссылки на ECS-сущности, должен реализовать **IPrefabEntityReferenceRemappable**:

~~~csharp
using Engine.ECS.Entities;
using Engine.ECS.Prefabs;

public readonly record struct TargetLink(EntityId Target)
    : IPrefabEntityReferenceRemappable
{
    public object RemapPrefabEntityReferences(
        Func<EntityId, EntityId> remap)
    {
        ArgumentNullException.ThrowIfNull(remap);
        return new TargetLink(remap(Target));
    }
}
~~~

Метод должен возвращать копию того же типа компонента, заменяя все внутренние ссылки результатом remap.

При захвате ссылка на сущность внутри выбранного дерева превращается в локальный EntityId с generation 0. Ссылка на runtime-сущность вне дерева вызывает **InvalidDataException**. Невалидная ссылка передаётся как **EntityId.Invalid**; использовать её можно только там, где компонент допускает отсутствие такой связи. Например, **TransformParent2D** запрещает невалидного родителя.

Если компонент хранит EntityId, но не реализует интерфейс, ссылка не будет обнаружена и переназначена. Она может продолжить указывать на сущность исходного мира после инстанцирования. Реализуй интерфейс для всех компонентов с prefab-внутренними ссылками. Возвращаемый объект должен иметь тот же тип, иначе возникнет **InvalidOperationException**.

Для компонентов, реализующих remapping, **PrefabAsset** принимает только валидные локальные ссылки на ID, присутствующие в том же asset. Прямые ссылки на произвольные runtime-сущности сцены не поддерживаются.

## Инстанцирование

**PrefabInstantiator.Instantiate** принимает пространственный **Engine.Worlds.World**, **PrefabAsset** и необязательный **WorldPosition? rootPosition**:

~~~csharp
using Engine.Worlds;
using Engine.Worlds.Chunks;
using Engine.Worlds.Prefabs;
using Engine.Worlds.Spatial;

using var ecsWorld = new Engine.ECS.World();
using var world = new Engine.Worlds.World(
    new ChunkSize(16, 16),
    ecsWorld);

PrefabInstance instance = PrefabInstantiator.Instantiate(
    world,
    prefab,
    new WorldPosition(100, 200));
~~~

Создание выполняется в два прохода. Сначала создаются все runtime-сущности и строится карта локальных ID в runtime EntityId. Затем добавляются компоненты и переназначаются ссылки. Такой порядок поддерживает ссылки вперёд и в стороны внутри prefab.

При инстанцировании локальная ссылка с generation 0 разрешается через карту экземпляра. Невалидная ссылка остаётся **EntityId.Invalid**; ссылка с ненулевым generation считается runtime-ссылкой и отклоняется.

**PrefabInstance** предоставляет:

- **Root** — runtime ID корня;
- **EntityMap** — read-only отображение prefab ID в runtime ID;
- **GetEntity(PrefabEntityId)** — поиск runtime ID по локальному ID.

~~~csharp
EntityId runtimeRoot = instance.Root;
EntityId runtimeChild = instance.GetEntity(new PrefabEntityId(2));
~~~

**GetEntity** выбрасывает **KeyNotFoundException**, если ID не принадлежит экземпляру. Каждый вызов **Instantiate** создаёт собственные сущности и карту.

### Позиции и SpatialIndex

Без **rootPosition** значения **WorldPositionComponent** сохраняются как в prefab.

При заданном **rootPosition** вычисляется смещение от исходной позиции prefab root к новой точке, затем это же смещение применяется ко всем **WorldPositionComponent**. Если у root нет компонента позиции, его исходной позицией считается (0, 0), а root дополнительно размещается в указанной точке.

Для позиционированных сущностей вызывается **world.SpatialEntities.SetPosition()**, синхронизирующий ECS-позицию и spatial index. Сущности без **WorldPositionComponent** не становятся spatial entities автоматически. Переполнение при расчёте нового int-положения приводит к **OverflowException**.

Если инстанцирование падает, метод пытается уничтожить все уже созданные ECS-сущности в обратном порядке. Событие уничтожения используется spatial manager для удаления пространственных записей. Это покрывает в том числе ошибку при переносе позиций.

## Сохранение и Content pipeline

**PrefabAssetSerializer** использует **EcsComponentSerializerRegistry**. Для каждого типа компонента, попавшего в prefab, нужен зарегистрированный **IBinarySerializer<T>** и стабильный строковый ID:

~~~csharp
using Engine.Serialization.SaveLoad.Ecs;
using Engine.Serialization.SaveLoad.Prefabs;

var registry = new EcsComponentSerializerRegistry();
registry.RegisterEngineComponents();

// Пользовательские компоненты регистрируются отдельно:
// registry.Register("game.health", new HealthSerializer());

var saveLoad = new PrefabAssetSaveLoadService(registry);
saveLoad.Save("Assets/Prefabs/Crate.prefab", prefab);

PrefabAsset loaded = saveLoad.Load(
    "Assets/Prefabs/Crate.prefab");
~~~

**RegisterEngineComponents()** регистрирует ограниченный набор встроенных сериализаторов, а не все типы всех engine-проектов. Например, текущий набор содержит сериализатор **TransformParent2D**, но не предоставляет автоматическую регистрацию всех 3D-компонентов трансформации. Для таких типов нужна собственная регистрация и сериализатор.

**PrefabAssetSerializer** пишет формат версии 1: имя, локальный ID root, сущности, их локальные ID, ID сериализаторов и значения компонентов. Он сортирует компоненты по ID сериализатора. При чтении проверяет версию, длины коллекций и наличие зарегистрированных ID; конструктор **PrefabAsset** выполняет итоговую проверку ID и ссылок. Незарегистрированный тип приводит к ошибке чтения или записи.

Для загрузки через ContentManager зарегистрируй **PrefabAssetContentLoader(registry)**. Он обрабатывает расширение .prefab без учёта регистра и поддерживает синхронный и асинхронный Content pipeline.

~~~csharp
content.Register(new PrefabAssetContentLoader(registry));

PrefabAsset prefab = content.Load<PrefabAsset>(
    new AssetPath("Prefabs/Crate.prefab"));
~~~

Стабильные ID сериализаторов — часть контракта сохранённого ресурса. Не меняй их без миграции существующих файлов.

## Редактор prefab

Editor использует отдельный **Engine.Editor.Documents.PrefabDocument**: он открывает и изменяет **PrefabAsset**, а **EditorCommandHistory** обеспечивает Undo/Redo. Это редакторская модель документа, не runtime-экземпляр. После сохранения ресурс загружается и создаётся в пространственном мире через **PrefabInstantiator**.

## Проверенные сценарии

Существующие тесты покрывают захват root и потомков через **TransformParent2D**, отказ от внешних entity-ссылок, remapping внутренних ссылок, бинарный и файловый round-trip, загрузку через ContentManager (включая async), регистрацию spatial entities, смещение позиций, rollback при переполнении и полный цикл Capture → Save → Load → Instantiate.

Ключевые тесты: **Engine.Tests/ECS/Prefabs/**, **Engine.Tests/WorldTests/Prefabs/**, **Engine.Tests/Serialization/SaveLoad/PrefabAssetSerializerTests.cs**, **Engine.Tests/Content/PrefabAssetContentLoaderTests.cs** и **Engine.Tests/Integration/Prefabs/**.
