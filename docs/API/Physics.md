# Engine.Physics — Physics API

Практическое руководство по текущей физической подсистеме VibeEngine2: 2D-симуляции, коллайдерам, контактам, запросам, joints и имеющимся 3D-компонентам.

## 1. Текущее состояние подсистемы

В проекте `Engine.Physics` есть существенно разные по зрелости 2D- и 3D-части.

| Часть | Текущее состояние |
|---|---|
| 2D | Интегрированная fixed-point симуляция через `PhysicsSystem2D`, ECS-компоненты, коллизии, разрешение контактов, triggers, joints и пространственные запросы |
| 3D | Компоненты тел и коллайдеров, формы, настройки и низкоуровневый `CollisionDetector3D`; полноценной runtime-симуляции нет |

`EngineRuntime` автоматически создаёт и регистрирует `PhysicsSystem2D` в фазе `FixedUpdate`. Отдельной `PhysicsSystem3D` в текущем API нет. Не следует воспринимать 3D-компоненты как уже подключённую физическую симуляцию.

## 2. 2D: сущности и обязательные компоненты

Основные namespace:

| Namespace | Содержимое |
|---|---|
| `Engine.Physics` | `PhysicsSystem2D`, `PhysicsSettings2D`, `PhysicsColliderScale2D` |
| `Engine.Physics.Components` | `PhysicsBody2D`, `PhysicsBodyType`, `Collider2D` |
| `Engine.Physics.Shapes` | `AabbShape2D`, `CircleShape2D`, `PolygonShape2D`, `PhysicsShape2D` |
| `Engine.Physics.Materials` | `PhysicsMaterial2D` |
| `Engine.Physics.Collision` | Контакты, manifolds, collision pairs, события и resolver |
| `Engine.Physics.Joints` | `DistanceJoint2D`, solver |
| `Engine.Physics.Queries` | `PhysicsQuery2D`, `PhysicsRaycastHit2D` |
| `Engine.Physics.BroadPhase` | Контракт и реализации broad phase |

Для физического тела используется компонент `PhysicsBody2D`. Для вычисления его движения необходима `WorldTransform2D`. Если объект должен участвовать в обнаружении столкновений, ему дополнительно требуется `Collider2D`.

**Точный состав для основной симуляции:** `PhysicsSystem2D` собирает коллайдеры только среди сущностей с `PhysicsBody2D`, затем требует у них включённый `Collider2D` и `WorldTransform2D`. Следовательно, для участия в collision/trigger detection нужны все три компонента. Статический коллайдер также должен иметь `WorldTransform2D`. `Collider2D` вместе с `WorldTransform2D`, но без `PhysicsBody2D`, не участвует в основной симуляции, хотя может обнаруживаться через отдельный `PhysicsQuery2D`.

Физика читает и изменяет мировую трансформацию. Она не рассчитывает локальную иерархию самостоятельно — за неё отвечает `TransformHierarchySystem`.

### Создание динамического тела и статического пола

~~~csharp
using Engine.Core.Math;
using Engine.ECS.Components;
using Engine.Physics.Components;
using Engine.Physics.Shapes;

var world = runtime.EcsWorld;

// Динамический объект.
var ball = world.CreateEntity();

world.Add(
    ball,
    new WorldTransform2D(
        new FixedVector2(
            Fixed32.Zero,
            Fixed32.FromInt(5))));

world.Add(
    ball,
    PhysicsBody2D.Dynamic(Fixed32.One));

world.Add(
    ball,
    new Collider2D(
        new CircleShape2D(Fixed32.One)));

// Неподвижный пол.
var floor = world.CreateEntity();

world.Add(
    floor,
    new WorldTransform2D(
        new FixedVector2(
            Fixed32.Zero,
            Fixed32.Zero)));

world.Add(
    floor,
    PhysicsBody2D.Static());

world.Add(
    floor,
    new Collider2D(
        new AabbShape2D(
            new FixedVector2(
                Fixed32.FromInt(20),
                Fixed32.One))));
~~~

Для динамического тела масса должна быть больше нуля. В примере коллайдер круглой формы имеет радиус 1, а AABB пола задаёт полный размер прямоугольника. Коллайдер и графический sprite — независимые компоненты: форма столкновения не выводится из изображения.

### Типы тел

`PhysicsBodyType` содержит три значения:

| Тип | Поведение |
|---|---|
| `Static` | Не интегрируется по скорости; имеет нулевую обратную массу и служит неподвижной частью окружения |
| `Dynamic` | На тело действуют гравитация, силы и torque; интегрируются линейная и угловая скорости |
| `Kinematic` | Перемещается по заданным скоростям, но не получает автоматическое ускорение от гравитации и сил |

Только `Dynamic` получает гравитацию, накопленные силы и torque, damping и управление sleep-состоянием. `Kinematic` интегрирует заданные `Velocity` и `AngularVelocity`, но сила и torque не создают для него ускорение. `Static` не интегрируется. Система очищает накопленные Force/Torque в конце каждого fixed-step для всех тел. Тело без `WorldTransform2D` временно исключается из интеграции, контактов, damping и обновления sleep-state; после добавления обязательных компонентов оно снова участвует в физике. Отсутствие компонента по-прежнему диагностируется валидатором. Наличие `Collider2D` не обязательно для интеграции тела с transform.

Удобные фабрики: `PhysicsBody2D.Dynamic(mass)`, `PhysicsBody2D.Dynamic(mass, inertia)`, `PhysicsBody2D.Static()`, `PhysicsBody2D.Kinematic()`.

`Mass` и `Inertia` должны быть положительными. Обратная масса и обратная инерция используются только для динамических тел; для статических и кинематических тел они равны нулю. Значения инерции не вычисляются автоматически по геометрии коллайдера — при необходимости их следует задать явно.

Основные данные `PhysicsBody2D`:

- `Velocity` — линейная скорость.
- `AngularVelocity` — угловая скорость.
- `Force` и `Torque` — накопленные воздействия; доступны для чтения, добавляются через методы.
- `Mass`, `Inertia` — масса и момент инерции.
- `GravityScale` — множитель гравитации для конкретного тела.
- `LinearDamping`, `AngularDamping` — демпфирование.
- `IsSleeping`, `SleepTimer` — состояние сна.

`Sleep()` переводит динамическое тело в спящее состояние и сбрасывает его скорости. Вызов для нединамического тела не переводит его в сон. `WakeUp()` сбрасывает sleep timer. Ненулевая сила или torque пробуждают тело. Спящее динамическое тело также пробуждается при потере существующего физического контакта (например, удаление опоры, отключение коллайдера, изменение маски или переход в trigger), новом solid-контакте после установления истории контактов или изменении фактической геометрии статической опоры. Неизменный статический контакт и trigger сами по себе не пробуждают тело. Пробуждение контактом не отменяется повторным засыпанием в том же fixed-step; движение продолжается на следующих подшагах или следующем fixed-step. При восстановлении/reset первый шаг устанавливает новую историю: уже покоящееся тело не пробуждается только из-за начального Enter, но проникновение выше slop требует реакции.

## 3. Силы и управление движением

Изменять скорость напрямую можно через `Velocity` и `AngularVelocity`. Для физического воздействия используй `AddForce()` и `AddTorque()`.

~~~csharp
using Engine.Core.Math;
using Engine.Physics.Components;

ref var body = ref runtime.EcsWorld.Get<PhysicsBody2D>(ball);

body.WakeUp();

body.Velocity = new FixedVector2(
    Fixed32.FromInt(2),
    Fixed32.Zero);

body.AddForce(
    new FixedVector2(
        Fixed32.FromInt(10),
        Fixed32.Zero));

body.AddTorque(Fixed32.FromInt(2));
~~~

Силы и torque накапливаются до физического шага и очищаются системой после завершения fixed-step. Поэтому постоянное воздействие — тягу, управление движением или ветер — нужно добавлять на каждом фиксированном шаге. Не добавляй постоянную силу из кадрового `Update`, иначе её итоговая частота будет зависеть от кадровой частоты.

Для этого создай собственную систему `IFixedUpdateSystem` и поставь её перед `PhysicsSystem2D`:

~~~csharp
runtime.Scheduler
    .Add(
        new PlayerForceSystem(runtime.EcsWorld),
        SystemPhase.FixedUpdate)
    .Before<PhysicsSystem2D>();
~~~

`PlayerForceSystem` здесь — игровая система, которую реализует проект игры. `Before<PhysicsSystem2D>()` гарантирует, что сила попадёт в текущий физический шаг. Если система зарегистрирована после физики, добавленная ею сила будет обработана на следующем fixed-step.

## 4. 2D: формы коллайдеров

`Collider2D` принимает один из трёх поддерживаемых видов геометрии:

| Форма | Конструктор | Ограничения |
|---|---|---|
| AABB | `AabbShape2D(FixedVector2 size)` | Обе стороны должны быть больше нуля |
| Circle | `CircleShape2D(Fixed32 radius)` | Радиус должен быть больше нуля |
| Polygon | `PolygonShape2D(IReadOnlyList<FixedVector2> vertices)` | Не менее трёх вершин, строго выпуклый многоугольник против часовой стрелки |

AABB задаётся полным размером, а не половинами extents. Polygon копирует переданный список вершин. Проверяются дублирующие соседние вершины, выпуклость, направление обхода и пересечения рёбер.

Пример полигона:

~~~csharp
var polygon = new PolygonShape2D(
    new[]
    {
        new FixedVector2(Fixed32.FromInt(-1), Fixed32.FromInt(-1)),
        new FixedVector2(Fixed32.One, Fixed32.FromInt(-1)),
        new FixedVector2(Fixed32.One, Fixed32.One),
        new FixedVector2(Fixed32.FromInt(-1), Fixed32.One)
    });

var collider = new Collider2D(polygon);
~~~

`PhysicsShape2D` — объединяющее значение для AABB, Circle и Polygon. Оно создаётся через `FromAabb`, `FromCircle` и `FromPolygon`. Свойства `Aabb`, `Circle` и `Polygon` доступны только для совпадающего `Type`; запрос другого типа вызывает `InvalidOperationException`.

### Настройки Collider2D

| Свойство | Назначение |
|---|---|
| `Shape` | Геометрия коллайдера |
| `Offset` | Смещение относительно позиции тела |
| `Material` | Трение и упругость |
| `IsTrigger` | Пересечение без разрешения физического столкновения |
| `Enabled` | Включает или исключает коллайдер |
| `CollisionLayer` | Битовая маска слоя коллайдера |
| `CollisionMask` | Битовая маска слоёв, с которыми разрешено взаимодействие |

По умолчанию коллайдер включён, не является trigger, имеет `CollisionLayer = 1u`, `CollisionMask = uint.MaxValue` и `PhysicsMaterial2D.Default`.

Фильтр симметричный: оба коллайдера должны разрешать взаимодействие друг с другом. Условие проверяется как пересечение `first.CollisionMask` со слоем второго и `second.CollisionMask` со слоем первого.

`Collider2D.GetWorldPosition` учитывает поворот тела при применении offset. Перед обнаружением коллизий `PhysicsSystem2D` строит временную копию коллайдера с учётом `WorldTransform2D.Scale`: AABB и Polygon масштабируются по осям, Circle использует наибольший модуль масштаба по осям. Масштаб с нулём по любой оси, а также ненулевой масштаб, при котором геометрия вырождается из-за точности Fixed32, исключают коллайдер из физического обнаружения до восстановления корректной геометрии. Исходный компонент ECS при этом не заменяется масштабированной формой.

AABB остаётся осевой прямоугольной формой; для ориентированной геометрии используй Polygon.

## 5. Материалы и разрешение контактов

`PhysicsMaterial2D` содержит:

- `Friction` — неотрицательный коэффициент трения.
- `Restitution` — коэффициент упругости в диапазоне от 0 до 1.

Материал по умолчанию: трение 0.5, упругость 0.

При столкновении двух коллайдеров итоговые коэффициенты рассчитываются так:

- трение — геометрическое среднее двух значений: `sqrt(frictionA * frictionB)`;
- упругость — меньшее из двух значений restitution.

Трение ограничивает касательный импульс, упругость влияет на нормальный импульс и отскок. Эти параметры не задают исходную скорость тела.

## 6. 2D: PhysicsSettings2D

Настройки доступны через `runtime.PhysicsSettings`. Их также можно задать при создании `EngineRuntimeOptions` через свойство `Physics`.

| Параметр | Значение по умолчанию | Назначение и ограничения |
|---|---:|---|
| `Gravity` | `(0, 0)` | Вектор гравитации |
| `Substeps` | `4` | Число физических подшагов; строго больше нуля |
| `VelocityIterations` | `4` | Итерации разрешения скоростей; неотрицательное |
| `PositionIterations` | `2` | Итерации коррекции проникновения; неотрицательное |
| `PenetrationSlop` | `1 / 65536` | Допуск проникновения; неотрицательное |
| `PositionCorrectionPercent` | `1` | Доля коррекции, диапазон [0, 1] |
| `SleepLinearVelocityThreshold` | `0.05` | Порог линейной скорости для сна; неотрицательное |
| `SleepAngularVelocityThreshold` | `0.05` | Порог угловой скорости для сна; неотрицательное |
| `SleepTime` | `0.5` | Время ниже порогов для засыпания; строго больше нуля |

Пример настройки:

~~~csharp
using Engine.Core.Math;

runtime.PhysicsSettings.Gravity =
    new FixedVector2(
        Fixed32.Zero,
        Fixed32.FromFloat(-9.81f));

runtime.PhysicsSettings.Substeps = 4;
runtime.PhysicsSettings.VelocityIterations = 6;
runtime.PhysicsSettings.PositionIterations = 3;
~~~

Система делит delta фиксированного шага на количество `Substeps`, интегрирует движение и многократно выполняет обнаружение/разрешение контактов. Затем применяет damping, решает velocity constraints joints, публикует контактные события, обновляет засыпание и очищает накопленные силы.

Увеличение подшагов и итераций повышает вычислительную нагрузку. Подбор значений зависит от масштабов объектов, скоростей, геометрии и требований к стабильности; увеличение параметров само по себе не гарантирует устранения tunneling или всех нестабильных контактов.

`PhysicsSettings2D` реализует `IDeterministicState`: её настройки входят в детерминированный hash симуляции. Для согласованной детерминированной симуляции одинаковые значения должны использоваться всеми участниками.

## 7. Runtime-порядок и Transform integration

`EngineRuntime` предоставляет:

- `runtime.Physics` — зарегистрированный экземпляр `PhysicsSystem2D`;
- `runtime.PhysicsSettings` — используемые им настройки;
- `runtime.EcsWorld` — ECS-мир с физическими компонентами;
- `runtime.Events` — шину событий физики.

Система уже зарегистрирована в `FixedUpdate`; повторно добавлять её не нужно. Стандартный порядок зависимостей:

1. `TransformHierarchySystem` — вычисляет 2D мировые трансформации.
2. `PhysicsSystem2D` — интегрирует тела и разрешает контакты.
3. `PhysicsTransformSyncSystem` — переносит результат физики обратно в локальную трансформацию корневых динамических/кинематических тел.
4. `SpatialSyncSystem` — обновляет пространственные позиции из `WorldTransform2D`.

Физическая система изменяет `WorldTransform2D`, а не `LocalTransform2D`. Для динамических и кинематических корневых тел `PhysicsTransformSyncSystem` копирует Position, Rotation и Scale обратно в LocalTransform2D после физики. Сущности с `TransformParent2D` эта система пропускает: в текущей интеграции динамические и кинематические тела должны быть корневыми. Не рассчитывай на автоматическую поддержку иерархического движения физического тела.

Если собственная fixed-система прикладывает силы, регистрируй её до `PhysicsSystem2D`. Если она должна читать конечный результат физики за текущий шаг, размещай её после физики и связанных систем синхронизации, используя явные зависимости scheduler.

## 8. События столкновений и триггеров

Публичный тип события — `PhysicsContactEvent` в namespace `Engine.Physics.Collision`.

Событие содержит:

- `Type`: `Collision` или `Trigger`;
- `Phase`: `Enter`, `Stay` или `Exit`;
- `Manifold`: пара сущностей и данные контакта.

`CollisionManifold` содержит `Pair` и `Contact`. `CollisionPair.First/Second` — EntityId участников. `ContactPoint` содержит позицию, нормаль и величину проникновения.

Для подписки используй EventBus runtime:

~~~csharp
using Engine.Physics.Collision;

var contactSubscription =
    runtime.Events.Subscribe<PhysicsContactEvent>(contact =>
    {
        if (contact.Type != PhysicsContactType.Trigger ||
            contact.Phase != PhysicsContactPhase.Enter)
        {
            return;
        }

        var first = contact.Manifold.Pair.First;
        var second = contact.Manifold.Pair.Second;

        // Игровая логика при входе сущности в trigger.
    });
~~~

Храни subscription, пока обработчик нужен, и освобождай через `Dispose()` при завершении его жизненного цикла.

Фазы отражают переход пары контакта между фиксированными шагами:

- `Enter` — пара появилась;
- `Stay` — пара сохраняется;
- `Exit` — пара исчезла.

Если тип пары изменился с Collision на Trigger или обратно, система публикует Exit старого типа и Enter нового. Пары идентифицируются по полному `EntityId` (index и generation); при удалении сущности Exit содержит её прежний идентификатор и последний manifold, который может ссылаться на уже не существующую сущность. Повторно использованный индекс с новой generation не становится Stay старой пары. Перед вызовом API World в обработчике Exit проверяй существование сущности и необходимых компонентов.

События отражают контакты на границе fixed-step, а не каждое промежуточное обнаружение. Контакт, который появился и исчез внутри подшагов, не обязан создавать события; это не continuous collision detection (CCD).

### Trigger

Если хотя бы один коллайдер пары имеет `IsTrigger = true`, пара классифицируется как `Trigger`. Она создаёт контактное событие, но не попадает в список solver manifolds и не разрешается как физическое столкновение.

### Коллекции для диагностики

`runtime.Physics` предоставляет:

- `Contacts` — manifolds физических столкновений; trigger-пары в список не входят;
- `ContactEvents` — события, сформированные на последнем fixed-шаге, включая triggers.

`ContactEvents` очищается на следующем физическом обновлении. Для игровой логики обычно используй EventBus, а коллекции — для кратковременной диагностики и наблюдения.

События формируются внутри fixed-системы и ставятся в очередь EventBus. В стандартной Simulation ожидающая очередь событий диспетчеризуется после выполнения fixed-систем.

### Сброс и восстановление мира

`PhysicsSystem2D.ResetContactState()` очищает текущие manifolds, события последнего шага, историю и временные данные контактов. Следующий шаг формирует новую историю (Enter, а не Stay/Exit от предыдущего состояния). Восстановление `World.RestoreState()` или `World.RestoreSnapshot()` автоматически инвалидирует историю перед следующим fixed-step или обращением к `Contacts`/`ContactEvents`; физические query indexes также перестраиваются перед следующим запросом, даже если версии component storage совпали. При Shutdown/Dispose Runtime контактное состояние очищается.

Сброс не изменяет сохранённые значения компонентов, не очищает очередь EventBus и не воспроизводит прошлые события. Вызывай restore/reset на безопасной границе симуляции после диспетчеризации событий (или с отдельным сбросом очереди владельцем симуляции). Коллекции физики — кратковременные представления, их нельзя сохранять как snapshot. Это контракт инвалидирования производного состояния, а не полноценный rollback/replay solver.

## 9. DistanceJoint2D

`DistanceJoint2D` — ECS-компонент в namespace `Engine.Physics.Joints`. Он задаёт постоянную дистанцию между двумя сущностями:

- `First` и `Second` — два разных валидных EntityId;
- `Length` — целевое расстояние, строго больше нуля;
- `Enabled` — включает или отключает ограничение.

Компонент можно хранить на отдельной сущности-связи. Для обоих концов solver ожидает `PhysicsBody2D` и `WorldTransform2D`; если сущность или обязательный компонент отсутствуют, solver пропускает ограничение.

~~~csharp
using Engine.Core.Math;
using Engine.Physics.Joints;

var jointEntity = runtime.EcsWorld.CreateEntity();

runtime.EcsWorld.Add(
    jointEntity,
    new DistanceJoint2D(
        firstEntity,
        secondEntity,
        Fixed32.FromInt(3)));
~~~

Joint участвует в position и velocity итерациях `PhysicsSystem2D`. Позиционный solver корректирует расстояние с учётом обратных масс, velocity solver ограничивает относительную скорость вдоль направления между телами. `Enabled = false` исключает joint из решения. Joint пробуждает спящее динамическое тело, когда соединённое тело активно.

В текущем API это distance constraint между мировыми позициями сущностей; отдельные локальные anchor points в компоненте не задаются.

## 10. PhysicsQuery2D

`PhysicsQuery2D` — отдельный сервис запросов в namespace `Engine.Physics.Queries`. Он не предоставляется как свойство `EngineRuntime`: создавай экземпляр с ECS-миром:

~~~csharp
using Engine.Core.Math;
using Engine.Physics.Queries;

var queries = new PhysicsQuery2D(runtime.EcsWorld);
~~~

Запросы строят собственный внутренний пространственный индекс по включённым `Collider2D` с `WorldTransform2D`. Наличие `PhysicsBody2D` для запросов не требуется. Поэтому запрос может находить collider, который не участвует в интегрированной симуляции `PhysicsSystem2D`.

Поддерживаются:

| Метод | Назначение |
|---|---|
| `Raycast(origin, direction, maxDistance, out hit, layerMask, includeTriggers)` | Ближайшее пересечение луча |
| `OverlapPoint(point, results, layerMask, includeTriggers)` | Коллайдеры, содержащие точку |
| `OverlapBounds(bounds, results, layerMask, includeTriggers)` | Коллайдеры, пересекающие bounds |
| `ShapeCast(collider, start, displacement, out hit, layerMask, includeTriggers, excludeEntity)` | Первый контакт при непрерывном переносе формы |

`Raycast` нормализует ненулевое направление. `maxDistance` должен быть больше нуля, направление не должно быть нулевым. По умолчанию триггеры исключаются, а `layerMask` равен `uint.MaxValue`.

`PhysicsRaycastHit2D` содержит:

- `Entity` — сущность коллайдера;
- `Point` — точка попадания;
- `Normal` — нормаль поверхности;
- `Distance` — расстояние от начала луча.

`OverlapPoint` и `OverlapBounds` очищают переданный список перед заполнением. Они также принимают фильтр слоя и флаг включения trigger-коллайдеров. Для запросов используй reusable `List<EntityId>`, если нужно избежать повторного создания списка.

Индекс запросов обновляется, когда меняются write-access versions компонентов `Collider2D` или `WorldTransform2D`. Это версии доступа на запись ECS, а не сравнение фактического содержимого: доступ через изменяемый `Get<T>()` также приводит к изменению версии.

Запросы и основная физическая симуляция используют общую подготовку геометрии коллайдера: позиция, поворот, `WorldTransform2D.Scale` и `Offset`. AABB и Polygon масштабируются по осям, Circle использует наибольший модуль масштаба. Offset сначала масштабируется, затем поворачивается. Масштаб с нулём по любой оси или вырождение формы из-за точности Fixed32 исключают коллайдер из запросов до восстановления корректной геометрии, не прерывая запросы к другим коллайдерам. Исходные ECS-компоненты при этом не изменяются.

Для всех запросов применяется односторонняя фильтрация: `(collider.CollisionLayer & layerMask) != 0`, с учётом `Enabled` и `includeTriggers`. `CollisionMask` найденного коллайдера не ограничивает пространственный запрос. Взаимная проверка `CollisionLayer` и `CollisionMask` сохраняется для физических столкновений.

`OverlapPoint` и `OverlapBounds` сортируют найденные EntityId по индексу сущности. Не используй этот порядок как игровой приоритет — это только стабильный порядок результатов.

### ShapeCast: непрерывное кинематическое перемещение

`ShapeCast` проверяет поступательный перенос исходного `Collider2D` из заданного `WorldTransform2D` на весь вектор `displacement`. Поддерживаются все девять направленных сочетаний AABB, Circle и выпуклого Polygon. Форма, масштаб и угол фиксированы на протяжении запроса. AABB остаётся осевым. Цели рассматриваются в их текущих мировых позициях как неподвижные.

~~~csharp
var transform = world.GetReadOnly<WorldTransform2D>(entity);
var collider = world.GetReadOnly<Collider2D>(entity);
var motion = new FixedVector2(Fixed32.FromInt(3), Fixed32.Zero);

var translation = queries.ShapeCast(
    collider, transform, motion, out var hit, excludeEntity: entity)
    ? hit.SafeTranslation
    : motion;
~~~

Метод ничего не перемещает, не изменяет ECS-компоненты и не создаёт контактов. Применение возвращённого переноса — ответственность вызывающей системы с учётом правил Transform/Runtime. При отсутствии попадания возвращает `false` и `default` результата. Используй `excludeEntity` для исключения собственной сущности (индекс и поколение), `layerMask` и `includeTriggers` — для выбора целей. Включённые триггеры также считаются попаданиями.

`PhysicsShapeCastHit2D`:

- `Entity` — первая найденная цель.
- `Normal` — нормаль от цели к движущейся форме; при начальном проникновении равна нулю.
- `Fraction` — момент первого контакта в диапазоне [0, 1], округлённый вверх до точности Fixed32.
- `SafeFraction` — консервативная доля переноса, не превышающая момент контакта.
- `SafeTranslation` — фактический безопасный Fixed32-перенос; проверяется повторным sweep с учётом округления компонентов. При невозможности гарантировать безопасность возвращается нулевой перенос.
- `StartedOverlapping` — строгое начальное пересечение; в этом случае обе доли равны нулю.

Начальное касание блокирует только движение внутрь препятствия. Движение наружу или вдоль поверхности не блокируется начальным касанием. Последующее касание, в том числе касательное попадание или контакт в конце переноса, считается попаданием. При нулевом переносе сообщается только о начальном проникновении. Начальное проникновение имеет приоритет над касанием; при совпадении времени контакта с внутренней точностью Q48 выбирается меньший индекс сущности, затем поколение.

Для выпуклых форм применяется непрерывный SAT; для кругов — аналитические пересечения, включая округлённые вершины многоугольников. Геометрические предикаты используют raw Fixed32 и расширенную целочисленную арифметику, без float/double. Дробный момент контакта ограничивается снизу и сверху целыми Q48-значениями. Для редких сравнений за пределами Int128 используется BigInteger. Пространственный индекс ограничивает число ячеек на запрос и коллайдер; большие области используют проход по списку proxy с проверкой bounds.

Некорректная исходная форма, выключенный источник или вырожденный исходный масштаб приводят к исключению. Непредставимые позиции/bounds также приводят к исключению; вырожденные после округления мировой геометрии polygon, попавшие в узкую фазу ShapeCast, отклоняются с ошибкой. Как и другие запросы, сервис использует `StateRestoreVersion` и версии компонентов для обновления индекса; экземпляр не предназначен для одновременного вызова из нескольких потоков.

Этот механизм не реализует sliding, depenetration, step-up, Character Controller, угловой sweep или динамический CCD. Он не меняет дискретную физическую симуляцию и не гарантирует безопасность движения относительно целей, которые успели переместиться после запроса.

### PhysicsMotion2D: управляемое движение с остановкой и скольжением

`Engine.Physics.Motion.PhysicsMotion2D.Resolve` — read-only операция поверх `PhysicsQuery2D.ShapeCast`. Поддерживает те же формы, масштаб, смещение и ориентацию источника. Не требует отдельного Character ECS-компонента, PhysicsBody2D, Input, Graphics или Networking. Скорость, fixed-step delta и правила движения задаёт вызывающая система.

~~~csharp
using Engine.Physics.Motion;
using Engine.Physics.Queries;

// queries и contacts можно переиспользовать в пределах одного мира/потока.
// contacts = new List<PhysicsShapeCastHit2D>(4);
var transform = world.GetReadOnly<WorldTransform2D>(entity);
var collider = world.GetReadOnly<Collider2D>(entity);
var result = PhysicsMotion2D.Resolve(
    queries, collider, transform, desiredTranslation,
    slide: true, excludeEntity: entity, contacts: contacts);
~~~

- `desiredTranslation` — мировой вектор за текущий fixed step, не скорость.
- `slide: false` — использовать только безопасный перенос до первого контакта. По умолчанию остаток перемещения проецируется на допустимые касательные направления.
- `maxIterations` — максимум вызовов ShapeCast, от 1 до 16 (по умолчанию 4). Нулевой вектор тоже выполняет один запрос для проверки начального проникновения.
- `layerMask` по умолчанию равен `collider.CollisionMask`; явное значение (включая 0) заменяет его. Это односторонний фильтр по слою цели, не взаимная проверка физического solver. Триггеры и выключенные цели не блокируют движение. Собственную сущность необходимо исключить по полному EntityId.
- `contacts` — необязательный переиспользуемый список попаданий, очищаемый перед разрешением движения после проверки аргументов `queries` и `maxIterations`. Включает попадания в порядке cast, в том числе повторные попадания в одну цель. Без списка доступны количество и последний hit.
- Ошибки источника или непредставимых координат наследуются от ShapeCast и проверяемой арифметики Fixed32. Если операция прервана исключением, список может содержать частичные результаты; ECS при этом не меняется.

`PhysicsMotionResult2D` содержит `Position` (абсолютная мировая позиция), `Translation` (фактический суммарный перенос), `HitCount`, `LastHit` (default при отсутствии попаданий) и `StopReason`:

| StopReason | Значение |
|---|---|
| `Completed` | Весь допустимый остаток обработан, включая успешное скольжение; не обязательно весь исходный вектор. |
| `Blocked` | Остановка на первом препятствии или отсутствие допустимого остатка при скольжении. |
| `StartedOverlapping` | Обнаружено строгое пересечение в начале cast; автоматической депенетрации нет. |
| `NoProgress` | Безопасный перенос нулевой, а проекция остатка не изменилась. |
| `IterationLimit` | Исчерпан бюджет cast, остался непроверенный остаток; он не применяется. |

Для каждого попадания применяется только `SafeTranslation`. Остаток проецируется с учётом всех накопленных нормалей в рамках одного вызова, чтобы не возобновлять движение внутрь предыдущей поверхности в углу. При округлении выбирается допустимый Fixed32-вектор, не длиннее остатка; все дальнейшие перемещения снова проверяются ShapeCast. Расчёт проекции использует raw Fixed32 и Int128; порядок выбора при равенстве стабилен. Это консервативное разрешение движения, а не поиск оптимального пути: точное касательное попадание в середине траектории, очень узкий угол или квантование могут ограничить перенос вплоть до `NoProgress`/`IterationLimit`. Нормали не сохраняются между вызовами.

#### Применение в фиксированной симуляции

Само разрешение движения не изменяет World, не создаёт контакты solver/EventBus и не двигает другие тела. Вызывающая система выбирает один способ применения результата:

- Для корневого кинематического PhysicsBody2D после расчёта иерархии, но до физического шага: применить `result.Position` через write access к WorldTransform2D. Если движение уже разрешено этим API, не задавать ту же скорость для повторной интеграции PhysicsSystem2D; линейная и угловая скорость такого тела должны быть нулевые. После шага штатный PhysicsTransformSyncSystem копирует WorldTransform2D в LocalTransform2D корневого тела.
- Для объекта без PhysicsBody2D: применить результат согласованно к LocalTransform2D/WorldTransform2D в соответствии с иерархией и порядком трансформ-систем. Не назначать мировую позицию напрямую дочернему локальному трансформу.

Цели рассматриваются в их текущих позициях; запрос не резервирует пространство и не гарантирует безопасность при последующем перемещении целей. Экземпляр query не используется одновременно несколькими потоками. Write access к WorldTransform2D инвалидирует существующий пространственный индекс; следующий запрос перестраивает индекс целиком. При последовательном перемещении многих сущностей стоимость этого перестроения учитывается отдельно от стоимости прогретого Resolve. Нельзя считать независимые read-only запросы эквивалентом последовательной симуляции персонажей: после пакетного применения перемещений они могут пересекаться. Механизм не вводит второй индекс или историю контактов, сохраняет контракт StateRestoreVersion. Он не реализует grounded/floor, прыжок, step-up, автоматическую депенетрацию, moving-platform logic, динамический CCD или Navigation.

## 11. Broad phase и низкоуровневые API

`PhysicsSystem2D` принимает необязательную реализацию `IPhysicsBroadPhase`. Если она не передана, используется `SpatialHashBroadPhase` с размером ячейки 1.

`IPhysicsBroadPhase.FindPairs` получает список `PhysicsColliderProxy` и заполняет список потенциальных `CollisionPair`. Broad phase сокращает набор пар для узкого теста; фактическое столкновение проверяет `CollisionDetector2D`.

Кроме стандартного `SpatialHashBroadPhase`, доступен `BruteForceBroadPhase`, который проверяет пары коллайдеров без пространственного разбиения. Собственную стратегию можно передать четвёртым аргументом конструктора `PhysicsSystem2D`.

Внутри подсистемы также доступны отдельные типы detector/resolver. Для обычной игровой логики предпочитай ECS-компоненты, `PhysicsSystem2D`, contact events и `PhysicsQuery2D`, а не самостоятельное управление промежуточными proxy и manifolds.

## 12. 3D: доступные типы и ограничения

3D-типы находятся в отдельных пространствах имён:

| Namespace | Типы |
|---|---|
| `Engine.Physics.ThreeD.Components` | `PhysicsBody3D`, `PhysicsBodyType3D`, `Collider3D` |
| `Engine.Physics.ThreeD.Shapes` | `SphereShape3D`, `BoxShape3D`, `CapsuleShape3D`, `PlaneShape3D`, `PhysicsShape3D` |
| `Engine.Physics.ThreeD.Materials` | `PhysicsMaterial3D` |
| `Engine.Physics.ThreeD` | `PhysicsSettings3D` |
| `Engine.Physics.ThreeD.Collision` | `CollisionDetector3D`, manifold, pair и contact point |

Компоненты используют fixed-point векторы и quaternion. `PhysicsBody3D` хранит линейную/угловую скорость, силы, torque, массу, диагональную инерцию, damping, gravity scale и sleep state. `Collider3D` хранит shape, offset, локальный quaternion rotation, material, trigger, enabled и collision masks.

Доступные 3D-формы:

- Sphere — радиус больше нуля.
- Box — положительные half-extents по X/Y/Z.
- Capsule — положительный радиус и неотрицательная half-height.
- Plane — ненулевая нормаль; конструктор нормализует нормаль и distance.

`PhysicsShape3D` объединяет их через `FromSphere`, `FromBox`, `FromCapsule`, `FromPlane`.

### Текущая граница 3D

Наличие структур данных и `CollisionDetector3D` не означает, что 3D-тела уже симулируются. В текущем проекте отсутствуют `PhysicsSystem3D`, 3D solver, runtime-регистрация 3D-физической системы, 3D contact event pipeline и 3D query service.

У `CollisionDetector3D` узкий dispatch поддерживает только следующие пары форм (включая обратный порядок там, где он указан):

- Sphere – Sphere;
- Sphere – Box;
- Sphere – Plane;
- Box – Plane;
- Capsule – Plane.

Остальные сочетания форм возвращают отсутствие столкновения в текущем detector. Не используй эти типы как обещание полноценной 3D-симуляции.

`PhysicsSettings3D` предоставляет данные настроек (включая гравитацию по умолчанию `(0, -10, 0)`, подшаги, итерации и параметры сна), но в текущем API нет 3D-системы, которая применяет эти настройки к ECS-объектам.

## 13. Сериализация и Prefab

Встроенный `EcsComponentSerializerRegistry.RegisterEngineComponents()` регистрирует 2D-компоненты:

- `PhysicsBody2D`;
- `Collider2D`;
- `DistanceJoint2D`.

Встроенной регистрации сериализаторов для `PhysicsBody3D` и `Collider3D` сейчас нет. Для собственных схем сохранения регистрируй сериализаторы компонентов отдельно и используй устойчивые serializer ID.

`DistanceJoint2D` реализует `IPrefabEntityReferenceRemappable`, поэтому его ссылки на две сущности remap-ятся при захвате и создании Prefab в пределах поддерживаемой prefab-иерархии. Само наличие ссылки не отменяет проверку корректности endpoint сущностей на стороне физического solver.

## 14. Практические рекомендации

- Для текущей игровой физики используй 2D API и `PhysicsSystem2D`, уже включённую в runtime.
- Добавляй `WorldTransform2D` каждому движущемуся телу; для столкновений добавляй ещё `Collider2D`.
- Вызывай `AddForce` и `AddTorque` на fixed-шаге до физической системы.
- Для постоянной тяги добавляй силу каждый fixed-step, потому что после шага силы очищаются.
- Используй trigger для обнаружения областей, где не требуется физическое разрешение проникновения.
- Настраивай collision layer и mask с обеих сторон.
- Для raycast и overlap используй `PhysicsQuery2D`, не смешивая его с broad phase основной симуляции.
- Динамические и кинематические 2D тела в текущем runtime должны быть корневыми, без `TransformParent2D`.
- Не считай 3D-компоненты завершённой системой физической симуляции.

## 15. Проверки реализации

Основные тесты находятся в `Engine.Tests/Physics`:

- `PhysicsSystem2DTests` — интеграция движения, столкновения, collision masks, масштабирование коллайдеров, импульсы, сон и фазы contact events. В наборе есть отдельный сценарий прохождения быстрого тела через тонкую поверхность; он не гарантирует отсутствие tunneling для произвольной геометрии и скорости.
- `PhysicsQuery2DTests` и `PhysicsQueryOverlap2DTests` — Raycast, ближайшее попадание, фильтрация слоёв и trigger-коллайдеров, overlap-запросы и обновление внутреннего индекса.
- `PhysicsShapeCast2DTests` — непрерывный перенос всех пар форм, тонкие препятствия, касания, фильтрация, детерминированность, безопасный перенос и восстановление индекса.
- `PhysicsMotion2DTests` — остановка/скольжение, углы, фильтрация, бюджет cast, граничные значения, повторяемость и fixed-step применение.
- `DistanceJoint2DTests` — коррекция длины, ограничение относительной скорости, пробуждение тела и валидация endpoint.
- `SpatialHashBroadPhaseTests`, тесты форм, коллайдеров и `PhysicsSettings2D` — вспомогательные контракты.

Связанные документы: [ECS World и компоненты](ECS/World-and-Components.md), [Transforms](ECS/Transforms.md), [Core API: SystemScheduler](Core.md#4-системы-и-планировщик), [Worlds API](Worlds.md), [Chunk Lifecycle и Persistence](Chunk-Lifecycle-Streaming-Persistence.md).
