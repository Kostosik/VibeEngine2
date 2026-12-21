# Transform API

Практическое руководство по математическим типам трансформаций из `Engine.Transform` и их использованию в ECS через `Engine.ECS`.

Трансформация описывает положение, поворот и масштаб. В движке есть обычные варианты на `float` и fixed-point варианты. ECS использует разные наборы компонентов и системы для 2D, обычного 3D и детерминированного 3D. Эти наборы не взаимозаменяемы.

## 1. Математические типы

Все перечисленные типы находятся в namespace `Engine.Transform`. Векторы, кватернионы и fixed-point числа находятся в `Engine.Core.Math`.

| Тип | Положение | Поворот | Масштаб | Назначение |
|---|---|---|---|---|
| `Transform2D` | `Vector2` | `float` | `Vector2` | Обычная 2D-математика |
| `FixedTransform2D` | `FixedVector2` | `Fixed32` | `FixedVector2` | Детерминированная 2D-математика |
| `Transform3D` | `Vector3` | `Quaternion` | `Vector3` | Обычная 3D-математика |
| `FixedTransform3D` | `FixedVector3` | `FixedQuaternion` | `FixedVector3` | Детерминированная 3D-математика |

Каждый тип предоставляет статическое свойство `Identity`: нулевое положение, единичный поворот и масштаб `1` по всем осям. У `Transform2D` и `Transform3D` также есть `IsFinite`, позволяющее проверить, что все компоненты содержат конечные значения. Эта проверка не выполняется автоматически системами иерархии.

У 2D-трансформаций поворот задаётся углом в радианах. В 3D используется quaternion. Fixed-point варианты реализуют `IDeterministicState` и могут включаться в детерминированное состояние; варианты на `float` этот контракт не реализуют.

**Важно для ECS:** `Transform2D` — самостоятельный математический тип. ECS-компоненты 2D используют именно `FixedTransform2D`, а не `Transform2D`. Для обычного 3D ECS использует `Transform3D`, для fixed 3D — `FixedTransform3D`.

## 2. Операции над трансформациями

Операции также находятся в `Engine.Transform`.

| Класс | Методы |
|---|---|
| `TransformOperations2D` | `Combine(parent, local)`, `TransformPoint(transform, point)` |
| `FixedTransformOperations2D` | `Create`, `Translate`, `Rotate`, `Scale`, `Combine`, `TransformPoint` |
| `TransformOperations3D` | `Create`, `Translate`, `Rotate`, `ScaleBy`, `Combine`, `TransformPoint`, `TransformDirection` |
| `FixedTransformOperations3D` | Те же операции для fixed-point типов |

### Объединение родительской и локальной трансформаций

`Combine(parent, local)` вычисляет мировую трансформацию дочернего объекта:

1. Локальное положение масштабируется по компонентам масштаба родителя.
2. Результат поворачивается поворотом родителя.
3. К нему прибавляется положение родителя.
4. Поворот и масштаб объединяются с локальными значениями.

В 2D повороты складываются, а в 3D перемножаются quaternion с последующей нормализацией. Масштаб объединяется покомпонентно. Это TRS-модель; отдельная матрица трансформации или операция для представления shear в этом API не предоставляется.

### Преобразование точки и направления

- `TransformPoint` учитывает масштаб, поворот и положение трансформации.
- `TransformDirection` в 3D учитывает только поворот. Положение и масштаб не применяются.

### 2D: обычные и fixed-point операции

`TransformOperations2D` предоставляет только `Combine` и `TransformPoint`: для простого `Transform2D` позицию, угол и масштаб изменяй через свойства структуры. Конструктор принимает позицию, а угол и масштаб инициализируются нулём и единицей соответственно.

`FixedTransformOperations2D` дополнительно предоставляет операции, возвращающие новое значение трансформации:

- `Translate(transform, offset)` прибавляет смещение к позиции;
- `Rotate(transform, angle)` прибавляет угол к текущему углу;
- `Scale(transform, scale)` покомпонентно умножает текущий масштаб;
- `Create(position, rotation, scale)` создаёт значение с заданными тремя составляющими.

Эти методы не изменяют входную структуру: результат нужно присвоить обратно или сохранить в отдельную переменную. Для fixed-point углов также используются радианы.

~~~csharp
using Engine.Core.Math;
using Engine.Transform;

var transform = new Transform2D(new Vector2(10, 20))
{
    Rotation = MathF.PI / 2f,
    Scale = new Vector2(2, 2)
};

var point = TransformOperations2D.TransformPoint(
    transform,
    new Vector2(1, 0));

// Fixed-point вариант: каждую операцию присваиваем обратно.
var fixedTransform = FixedTransform2D.Identity;

fixedTransform = FixedTransformOperations2D.Translate(
    fixedTransform,
    new FixedVector2(Fixed32.FromInt(10), Fixed32.FromInt(20)));

fixedTransform = FixedTransformOperations2D.Rotate(
    fixedTransform,
    Fixed32.HalfPi);

fixedTransform = FixedTransformOperations2D.Scale(
    fixedTransform,
    new FixedVector2(Fixed32.FromInt(2), Fixed32.FromInt(2)));

var fixedPoint = FixedTransformOperations2D.TransformPoint(
    fixedTransform,
    new FixedVector2(Fixed32.One, Fixed32.Zero));
~~~

Пример обычной 3D-математики:

~~~csharp
using Engine.Core.Math;
using Engine.Transform;

var parent = Transform3D.Identity;
parent.Position = new Vector3(10, 0, 0);
parent.Rotation = Quaternion.CreateFromAxisAngle(
    Vector3.UnitY,
    MathF.PI / 2f);

var local = new Transform3D(new Vector3(0, 0, 2));

var world = TransformOperations3D.Combine(parent, local);

Vector3 worldPoint = TransformOperations3D.TransformPoint(
    world,
    Vector3.UnitX);
~~~

Для fixed-point математики используй соответствующие типы и `FixedTransformOperations2D` / `FixedTransformOperations3D`. Не преобразуй значения в `float` посреди детерминированного вычисления.

## 3. ECS-компоненты

Компоненты находятся в namespace `Engine.ECS.Components`. Для каждой иерархии используются три роли:

- `LocalTransform...` — положение относительно родителя.
- `WorldTransform...` — рассчитанное положение в мировом пространстве.
- `TransformParent...` — ссылка на родительскую сущность через `EntityId`.

| Модель | Локальная трансформация | Мировая трансформация | Родитель |
|---|---|---|---|
| 2D fixed | `LocalTransform2D` | `WorldTransform2D` | `TransformParent2D` |
| 3D float | `LocalTransform3D` | `WorldTransform3D` | `TransformParent3D` |
| 3D fixed | `FixedLocalTransform3D` | `FixedWorldTransform3D` | `FixedTransformParent3D` |

### Значения по умолчанию и доступ к данным

Компоненты локальной и мировой трансформации инициализируются значениями Identity. Все они предоставляют свойства `Position`, `Rotation` и `Scale` для доступа к соответствующим частям трансформации.

`LocalTransform2D` и 3D local-компоненты также предоставляют свойство `Value` с полной структурой трансформации. `WorldTransform3D`, `FixedLocalTransform3D` и `FixedWorldTransform3D` тоже предоставляют `Value`. У `WorldTransform2D` отдельного свойства `Value` нет — используй его свойства `Position`, `Rotation` и `Scale`.

Создание компонента не добавляет остальные компоненты автоматически. Сущности с локальной трансформацией нужна соответствующая мировая трансформация. Если у сущности есть компонент родителя, ей также необходим локальный компонент.

### Родительская ссылка

Компоненты `TransformParent2D`, `TransformParent3D` и `FixedTransformParent3D` принимают валидный `EntityId`. Передача невалидного идентификатора через конструктор или setter вызывает `ArgumentException`.

Родитель и потомок должны принадлежать одному `Engine.ECS.World`. Компонент родителя хранит только ссылку; вычислением мирового положения занимается система иерархии.

Допустим и родитель-якорь: сущность с соответствующим `WorldTransform...`, но без `LocalTransform...` и без собственного компонента родителя. Её мировая трансформация используется как готовая. Сущность, у которой есть компонент родителя, но нет локальной трансформации, считается некорректной конфигурацией.

## 4. Системы иерархии

Системы находятся в namespace `Engine.ECS.Systems`.

| Система | Контракт | Фаза | Обрабатываемые компоненты |
|---|---|---|---|
| `TransformHierarchySystem` | `IFixedUpdateSystem` | `FixedUpdate` | 2D fixed |
| `TransformHierarchy3DSystem` | `IUpdateSystem` | `Update` | 3D float |
| `FixedTransformHierarchy3DSystem` | `IFixedUpdateSystem` | `FixedUpdate` | 3D fixed |

Каждая система создаётся с экземпляром `Engine.ECS.World`. Во время обновления она читает локальные данные и родительские ссылки, разрешает родителей до потомков и записывает вычисленный результат в соответствующий `WorldTransform...`.

Корневая сущность без родителя получает мировую трансформацию, равную локальной. Для дочерней сущности применяется `Combine(parentWorld, local)`. Результат пересчитывается при выполнении системы, а не синхронно в момент изменения локального компонента.

Система выбрасывает `InvalidOperationException`, если обнаруживает одну из следующих ситуаций:

- локальная трансформация есть, а соответствующей мировой трансформации нет;
- компонент родителя есть, а локальной трансформации нет;
- ссылка указывает на несуществующую сущность;
- у родителя нет требуемой мировой трансформации;
- иерархия содержит цикл.

Порядок создания сущностей не определяет порядок вычисления: система разрешает цепочку родителей рекурсивно. Циклические ссылки не приводят к бесконечной рекурсии — система обнаруживает повторное посещение сущности.

### Пример 3D ECS

~~~csharp
using Engine.Core.Math;
using Engine.ECS;
using Engine.ECS.Components;
using Engine.ECS.Systems;
using Engine.Transform;

using var world = new World();

var parent = world.CreateEntity();
var child = world.CreateEntity();

world.Add(parent, new LocalTransform3D(
    new Transform3D(new Vector3(10, 0, 0))));
world.Add(parent, new WorldTransform3D());

world.Add(child, new LocalTransform3D(
    new Transform3D(new Vector3(0, 2, 0))));
world.Add(child, new WorldTransform3D());
world.Add(child, new TransformParent3D(parent));

var hierarchy = new TransformHierarchy3DSystem(world);
hierarchy.Update(default);

var childWorldPosition =
    world.GetReadOnly<WorldTransform3D>(child).Position;
~~~

Для standalone ECS-миров систему можно вызывать самостоятельно в соответствующей фазе. При использовании `SystemScheduler` регистрируй систему в фазе, соответствующей её контракту:

~~~csharp
using Engine.Core.Systems;
using Engine.ECS.Systems;

// Обычная 3D-иерархия:
scheduler.Add(
    new TransformHierarchy3DSystem(ecsWorld),
    SystemPhase.Update);

// Либо fixed-point 3D-иерархия:
scheduler.Add(
    new FixedTransformHierarchy3DSystem(ecsWorld),
    SystemPhase.FixedUpdate);
~~~

Выбирай модель по требованиям игры. Не используй разные семейства компонентов как взаимозаменяемые представления одной и той же иерархии.

## 5. Интеграция с EngineRuntime

Текущий `EngineRuntime` автоматически создаёт и регистрирует только `TransformHierarchySystem` для 2D в фазе `FixedUpdate`. Повторно регистрировать её не нужно.

`TransformHierarchy3DSystem` и `FixedTransformHierarchy3DSystem` в стандартный runtime-план не включены. Их нужно добавить в `runtime.Scheduler` до вызова `runtime.Initialize()`: при инициализации `Simulation` строит планировщик.

~~~csharp
using Engine.Core.Systems;
using Engine.ECS.Systems;
using Engine.Runtime;

var runtime = new EngineRuntime(options);

// Выбери одну из систем для используемой 3D-модели.
runtime.Scheduler.Add(
    new TransformHierarchy3DSystem(runtime.EcsWorld),
    SystemPhase.Update);

// Для fixed-point варианта вместо предыдущей регистрации:
// runtime.Scheduler.Add(
//     new FixedTransformHierarchy3DSystem(runtime.EcsWorld),
//     SystemPhase.FixedUpdate);

runtime.Initialize();
~~~

### Связь 2D-трансформаций с физикой и пространственным миром

В стандартном Runtime мировые 2D-трансформации вычисляются до физического обновления, а результат физики синхронизируется с локальными трансформациями и пространственным индексом после него. Общий порядок fixed-систем описан в [Runtime API](../Runtime.md#4-системы-по-умолчанию).

Динамические и кинематические тела должны быть корневыми сущностями: `PhysicsTransformSyncSystem` пропускает сущности с `TransformParent2D`. Иерархическое движение таких физических тел этим runtime-процессом не синхронизируется. Подробности переноса Position, Rotation и Scale из мировой в локальную трансформацию см. в [Physics API](../Physics.md#7-runtime-порядок-и-transform-integration), преобразования пространственной позиции — в [Worlds API](../Worlds.md#7-синхронизация-transform-и-пространственной-позиции-в-runtime).

## 6. Сериализация и Prefab

Встроенный `EcsComponentSerializerRegistry.RegisterEngineComponents()` регистрирует сериализаторы для `LocalTransform2D`, `WorldTransform2D` и `TransformParent2D`. Для 3D float и 3D fixed-компонентов встроенной регистрации сейчас нет. Для их сохранения нужно реализовать соответствующие `IBinarySerializer<T>` и зарегистрировать их в `EcsComponentSerializerRegistry` с устойчивыми ID.

Для Prefab есть отдельное ограничение: захват иерархии через `PrefabAssetCapture` использует `TransformParent2D`; компоненты 3D-иерархий не выступают ребром обхода Prefab. Подробности см. в [руководстве по Prefabs](Prefabs.md).

## 7. Практические рекомендации

- Используй одну согласованную модель для всей конкретной иерархии: 2D fixed, 3D float или 3D fixed.
- Не изменяй `WorldTransform...` как основной источник игрового положения, если эту же сущность рассчитывает система иерархии. Изменяй локальную трансформацию или родительскую связь.
- Добавляй соответствующий `WorldTransform...` явно вместе с локальной трансформацией.
- Не создавай циклические связи и проверяй, что родитель существует в том же ECS-мире.
- Для детерминированной симуляции используй fixed-point варианты и выполняй их в `FixedUpdate`.
- Учитывай фазу пересчёта: чтение мировой трансформации до выполнения соответствующей системы может вернуть результат предыдущего шага.

Связанные документы: [World и компоненты](World-and-Components.md), [Queries](Queries.md), [Prefabs](Prefabs.md), [Core API: планировщик систем](../Core.md#4-системы-и-планировщик).
