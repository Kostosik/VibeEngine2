# Engine.Worlds — World и Spatial API

Практическое руководство по пространственному миру, координатам, размещению сущностей, чанкам и тайловому хранилищу.

## 1. Два связанных мира: ECS и пространственный World

VibeEngine2 разделяет хранение игровых данных и пространственную инфраструктуру:

- `Engine.ECS.World` создаёт сущности, хранит их компоненты и предоставляет ECS-запросы.
- `Engine.Worlds.World` управляет чанками, координатной сеткой, тайловыми данными и пространственным индексом сущностей.

Пространственный `World` получает ссылку на конкретный ECS-мир. Он не создаёт независимый набор сущностей: `World.EcsWorld` указывает на тот же экземпляр, который передан в конструктор.

В runtime оба мира доступны отдельно:

~~~csharp
var ecsWorld = runtime.EcsWorld;
var spatialWorld = runtime.World;
~~~

Используй `EcsWorld` для добавления и чтения игровых компонентов. Используй `World` для координат, чанков и пространственного поиска. ECS-запрос по компоненту и пространственный запрос по чанку — разные операции.

### Создание World вручную

~~~csharp
using Engine.Worlds;
using Engine.Worlds.Spatial;

using var ecsWorld = new Engine.ECS.World();

using var world = new Engine.Worlds.World(
    new ChunkSize(32, 32),
    ecsWorld);
~~~

Конструктор принимает обязательные `ChunkSize` и `Engine.ECS.World`, а также необязательный `IChunkPersistence`. Если persistence не передан, используется `MemoryChunkPersistence`.

`World.Dispose()` освобождает собственные пространственные и chunk-ресурсы, но не вызывает `Dispose()` у переданного ECS-мирa. При самостоятельном создании обоих объектов освобождай их отдельно. В `EngineRuntime` жизненным циклом обоих миров управляет сам runtime.

### Основные свойства

| Свойство | Назначение |
|---|---|
| `EcsWorld` | ECS-мир, связанный с пространственным миром |
| `ChunkSize` | Размер каждого чанка в координатной сетке |
| `ChunkCount` | Число загруженных чанков |
| `Chunks` | Реестр всех записей чанков, включая выгруженные |
| `SpatialIndex` | Низкоуровневый индекс сущностей по чанкам |
| `SpatialEntities` | Предпочтительный API создания и размещения пространственных сущностей |
| `ChunkPersistence` | Используемое хранилище данных чанков |

В `EngineRuntimeOptions` размер чанка по умолчанию равен `32 × 32`. При прямом создании `World` размер задаётся вызывающим кодом.

## 2. Система координат

Типы находятся в namespace `Engine.Worlds.Spatial`.

| Тип | Смысл |
|---|---|
| `WorldPosition(int X, int Y)` | Целочисленная позиция в пространственной сетке мира |
| `ChunkPosition(int X, int Y)` | Координата чанка в сетке чанков |
| `LocalPosition(int X, int Y)` | Целочисленная позиция внутри одного чанка |
| `ChunkSize(int Width, int Height)` | Размер чанка в ячейках |

`ChunkSize` отклоняет нулевую и отрицательную ширину или высоту через `ArgumentOutOfRangeException`.

Эти координаты задают дискретную сетку, а не произвольное вещественное положение объекта. Для движения, поворота и масштаба используй Transform API. В runtime 2D-мировая трансформация может синхронизироваться в `WorldPosition`; детали описаны в разделе об интеграции ниже и в [Transform API](ECS/Transforms.md).

### Преобразование координат

`World` предоставляет три метода:

- `GetChunkPosition(WorldPosition)` — вычисляет координату чанка.
- `GetLocalPosition(WorldPosition)` — вычисляет локальную позицию внутри чанка.
- `ToWorldPosition(ChunkPosition, LocalPosition)` — восстанавливает мировую позицию.

~~~csharp
using Engine.Worlds.Spatial;

var position = new WorldPosition(70, 35);

var chunkPosition = world.GetChunkPosition(position);
var localPosition = world.GetLocalPosition(position);

var restored = world.ToWorldPosition(
    chunkPosition,
    localPosition);
~~~

При размере чанка `32 × 32` позиция `(70, 35)` соответствует чанку `(2, 1)` и локальной позиции `(6, 3)`.

### Отрицательные координаты

Для определения чанка используется деление с округлением вниз, а локальные координаты нормализуются в диапазон от нуля до размера чанка.

При размере `32 × 32`:

| Мировая позиция | ChunkPosition | LocalPosition |
|---|---|---|
| `(-1, 0)` | `(-1, 0)` | `(31, 0)` |
| `(-33, -1)` | `(-2, -1)` | `(31, 31)` |

Не используй обычное целочисленное деление C# для самостоятельного вычисления координат чанков при отрицательных значениях: оно округляет к нулю, а не вниз.

`ToWorldPosition` проверяет, что локальная позиция лежит в пределах чанка. Неверные координаты приводят к `ArgumentOutOfRangeException`; переполнение при вычислении результата — к `OverflowException`.

## 3. Создание и получение чанков

`Chunk` находится в namespace `Engine.Worlds`, а его координаты — в `Engine.Worlds.Spatial`. Публичный конструктор чанка отсутствует: жизненным циклом экземпляров управляет `World`.

### Создание

~~~csharp
using Engine.Worlds.Spatial;

var position = new ChunkPosition(0, 0);
var chunk = world.CreateChunk(position);
~~~

`CreateChunk` создаёт чанк с `world.ChunkSize`, регистрирует его и возвращает загруженный объект. Повторная регистрация той же координаты приводит к `InvalidOperationException`, в том числе если существующая запись сейчас выгружена.

Для получения доступного загруженного чанка используй `TryGetChunk`:

~~~csharp
if (world.TryGetChunk(position, out var chunk))
{
    // chunk загружен и доступен
}
~~~

`TryGetChunk` возвращает `false`, если записи нет или она зарегистрирована, но не загружена.

`GetOrCreateChunk` возвращает существующий загруженный чанк либо создаёт отсутствующий. Если запись существует в выгруженном состоянии, метод выбрасывает `InvalidOperationException`: автоматическую загрузку сохранённых данных он не выполняет.

### Загруженные чанки и записи реестра

Не смешивай следующие значения:

- `World.ChunkCount` — количество загруженных чанков.
- `World.GetChunks()` — перечисление загруженных экземпляров `Chunk`.
- `World.GetChunkRecords()` и `World.Chunks` — записи реестра, в том числе выгруженные.

Запись чанка существует отдельно от загруженного объекта `Chunk`. Подробности состояний residency/simulation/presentation, асинхронной загрузки и persistence см. в [Chunk Lifecycle, Streaming и Persistence](Chunk-Lifecycle-Streaming-Persistence.md).

### Выгрузка и удаление

`UnloadChunk(position)` сохраняет данные чанка через `IChunkPersistence`, затем отсоединяет и освобождает его загруженные данные. Запись остаётся в реестре в состоянии `Unloaded`. Метод возвращает `false`, если чанк отсутствует или уже не загружен.

Выгрузка запрещена, пока пространственный индекс содержит сущности в координате этого чанка. Данные сначала сохраняются; при ошибке persistence загруженное состояние чанка сохраняется.

`RemoveChunk(position)` удаляет запись чанка и сохранённые данные. Для загруженного чанка требуется приостановить симуляцию и убрать из индекса все сущности, находящиеся в нём. Выгруженную запись можно удалить напрямую. Для отсутствующей записи метод возвращает `false`.

## 4. Тайловые данные чанка

Каждый загруженный `Chunk` предоставляет:

- `Position` — координату чанка;
- `Tiles` — его `TileStorage`.

`Tile` — неизменяемая структура с одним значением `uint Value`. `Tile.Empty` равен значению по умолчанию.

`TileStorage` хранит прямоугольный массив размера `Width × Height`. Индекс вычисляется построчно: `Y * Width + X`.

~~~csharp
using Engine.Worlds.Spatial;
using Engine.Worlds.Tiles;

var chunk = world.GetOrCreateChunk(new ChunkPosition(0, 0));

chunk.Tiles.Set(
    new LocalPosition(2, 1),
    new Tile(123));

Tile tile = chunk.Tiles.Get(new LocalPosition(2, 1));
~~~

Основные операции:

| API | Поведение |
|---|---|
| `Get(LocalPosition)` | Читает тайл |
| `Set(LocalPosition, Tile)` | Записывает тайл |
| `Fill(Tile)` | Заполняет всё хранилище |
| `AsSpan()` | Возвращает изменяемый span |
| `AsReadOnlySpan()` | Возвращает read-only span тайлов |
| `AsValueReadOnlySpan()` | Возвращает представление значений как `uint` |

Координаты для `Get` и `Set` должны находиться в диапазонах `0 <= X < Width` и `0 <= Y < Height`. Выход за границы приводит к `ArgumentOutOfRangeException`.

Хранилище использует пул памяти. Не сохраняй полученные span за пределами времени жизни соответствующего `TileStorage`; после выгрузки чанка его хранилище освобождается. Самостоятельно создавать `TileStorage` можно, но его необходимо освобождать через `Dispose()`.

## 5. Пространственное размещение сущностей

`World.SpatialEntities` — основной API для связи ECS-сущности с координатами пространственного мира.

Для размещения новой сущности используй:

~~~csharp
using Engine.Worlds.Spatial;

var entity = world.SpatialEntities.CreateEntity(
    new WorldPosition(10, 20));
~~~

Метод создаёт сущность в связанном ECS-мире, добавляет `WorldPositionComponent` и регистрирует сущность в `SpatialIndex`.

Для существующей сущности:

~~~csharp
world.SpatialEntities.SetPosition(
    entity,
    new WorldPosition(15, 20));

WorldPosition position =
    world.SpatialEntities.GetPosition(entity);
~~~

Доступные операции:

| Метод | Назначение |
|---|---|
| `CreateEntity(WorldPosition)` | Создать ECS-сущность с пространственной позицией |
| `DestroyEntity(EntityId)` | Удалить сущность и её spatial-регистрацию |
| `Contains(EntityId)` | Проверить наличие `WorldPositionComponent` |
| `GetPosition(EntityId)` | Прочитать мировую позицию |
| `SetPosition(EntityId, WorldPosition)` | Добавить или изменить позицию и обновить индекс |
| `RemovePosition(EntityId)` | Удалить позиционный компонент и индексную регистрацию |

`SetPosition` автоматически добавляет `WorldPositionComponent`, если его ещё нет. При перемещении в другой чанк индексная запись переносится. Повторный вызов для той же позиции также восстанавливает отсутствующую запись индекса.

**Dirty tracking:** `GetPosition` читает компонент без mark dirty; `SetPosition` записывает позицию только при изменении значения и восстанавливает единственную индексную запись.

`Contains` проверяет наличие компонента позиции в ECS, а не напрямую наличие записи в индексе. `GetPosition` выбрасывает `InvalidOperationException` для несуществующей ECS-сущности и `KeyNotFoundException`, если у сущности нет `WorldPositionComponent`.

Сущность можно уничтожить напрямую через ECS-мир: `SpatialEntityManager` подписан на событие уничтожения сущности и удаляет её индексные записи. Тем не менее для пространственных операций предпочтительно использовать `SpatialEntities.DestroyEntity`.

**Индексирование не создаёт чанк.** `SetPosition` и `CreateEntity` вычисляют координату чанка и обновляют пространственный индекс независимо от того, зарегистрирован или загружен ли объект `Chunk` по этой координате. При этом `UnloadChunk` и `RemoveChunk` не разрешают операцию, пока индекс содержит сущности в чанке.

## 6. Пространственный индекс и запросы

`SpatialIndex` хранит связь между `EntityId` и `ChunkPosition`. Он предоставляет низкоуровневые операции `Add`, `Remove`, `RemoveEntity`, `Contains`, `GetEntities`, `GetChunks`, `Move` и `Clear`.

Предпочитай `SpatialEntities.SetPosition` для перемещения: прямая модификация `World.SpatialIndex` не обновляет `WorldPositionComponent`. При следующей актуализации через World или `SpatialEntities.SynchronizeIndex()` ручные изменения будут заменены актуальными ECS-позициями. Самостоятельно созданный `new SpatialIndex()` остаётся обычным низкоуровневым индексом, которым управляет вызывающий код.

Для получения ECS-сущностей по чанку используй `World.Query<T>(ChunkPosition)`:

~~~csharp
foreach (var item in world.Query<Health>(
             new ChunkPosition(0, 0)))
{
    var entity = item.Entity;
    ref var health = ref item.Component;
    health.Value -= 1;
}
~~~

Пространственный запрос:

1. Берёт сущности, зарегистрированные в индексе указанного чанка.
2. Пропускает идентификаторы, которых больше нет в ECS-мире.
3. Пропускает сущности без запрошенного компонента.
4. Возвращает `EntityId` и изменяемую ссылку `ref T Component`.

Получение `item.Component` в изменяемом запросе `World.Query<T>` использует `EcsWorld.Get<T>` и регистрирует компонент как изменяемый доступ. Для чтения без dirty tracking используй `World.QueryReadOnly<T>`.

Пространственный запрос не проверяет наличие загруженного чанка и не читает тайлы. Он использует только индекс и ECS-мир. Для индекса, принадлежащего World, ручные добавления, перемещения и удаления обнаруживаются при следующей актуализации; индекс перестраивается из ECS. `SpatialEntities.SetPosition` поддерживает одну индексную запись для сущности, `RebuildIndex()` — принудительно восстанавливает весь индекс.

Порядок элементов пространственного запроса не является контрактом API и не должен использоваться как порядок игрового обновления.

### Read-only и пространственные области

`World.QueryReadOnly<T>(chunk)` возвращает read-only компоненты. `World.QueryArea(minimum, maximum)` и `World.QueryRadius(center, radius)` возвращают независимые массивы EntityId, фильтруя точечные целочисленные WorldPosition (не collider bounds). Границы включительны, радиус неотрицателен, порядок не гарантирован. Чанк не обязан быть загружен.

Authoritative для индекса — ECS WorldPositionComponent. Доступ через свойство World.SpatialIndex или World.Query/QueryReadOnly/QueryArea/QueryRadius сверяет версии ECS, восстановления состояния и изменений самого индекса; при расхождении индекс перестраивается из ECS. Проверки UnloadChunk и RemoveChunk также используют актуализированный индекс, поэтому ручное удаление индексной записи не разрешает выгрузку населённого чанка. SpatialSyncSystem также актуализирует индекс перед синхронизацией Transform2D. Прямые изменения WorldTransform2D отражаются после соответствующей fixed-фазы. SpatialEntityManager.SynchronizeIndex() — явная точка актуализации; RebuildIndex() принудительно восстанавливает индекс. Ранее полученную низкоуровневую ссылку на SpatialIndex нельзя считать автоматически актуализируемой после ECS-изменений или ручных изменений индекса: заново получи свойство или явно синхронизируй. Не сохраняй изменяемые ссылки на компоненты между точками актуализации и не меняй структуру ECS/индекса во время обхода spatial query. Dirty tracking других потребителей не очищается.

## 7. Синхронизация Transform и пространственной позиции в Runtime

В стандартном `EngineRuntime` зарегистрирована система `SpatialSyncSystem` для фазы `FixedUpdate`. Она читает все `WorldTransform2D`, преобразует fixed-point X/Y в целочисленную `WorldPosition` через округление вниз (`FloorToInt`) и вызывает `SpatialEntities.SetPosition`.

Синхронизирующее обновление не отмечает `WorldPositionComponent` как dirty, если целочисленная позиция не изменилась.

В текущем порядке fixed-систем эта синхронизация выполняется после 2D Transform hierarchy, Physics и `PhysicsTransformSyncSystem`. Поэтому после шага Runtime позиция в пространственном индексе соответствует рассчитанной 2D мировой трансформации.

Это связывает два разных представления:

- `WorldTransform2D` — fixed-point трансформация, подходящая для движения и других вычислений;
- `WorldPositionComponent` — целочисленная позиция для chunk mapping и пространственных запросов.

Дробная часть позиции теряется при преобразовании в `WorldPosition`; используется именно округление вниз. Например, значение `-0.2` преобразуется в `-1`, а не в `0`.

Подробности математики и иерархии см. в [Transform API](ECS/Transforms.md).

## 8. Области интереса и streaming

WORLD-02 предоставляет multi-interest, объединение областей, residency-only pinning и hysteresis через `ChunkStreamingPolicy` и `ChunkStreamingService` в `Engine.Worlds.Chunks`. Игровой код задаёт полный набор источников интереса и закреплений; пространственный World не зависит от камер, игроков или сетевых peers.

Residency, Simulation и Presentation — отдельные lifecycle-характеристики. Метка Suspended пока не исключает сущности из ECS-систем, а Irrelevant не скрывает содержимое автоматически. Населённые чанки защищены от выгрузки. Сетевой interest принадлежит Networking/Replication.

Контракты, примеры и ограничения: [Chunk Lifecycle, Streaming и Persistence](Chunk-Lifecycle-Streaming-Persistence.md).

## 9. Практические правила

- Используй `Engine.ECS.World` для ECS-данных и `Engine.Worlds.World` для пространственной структуры.
- Размещай сущности через `SpatialEntities`, чтобы позиционный компонент и индекс оставались согласованными.
- Не предполагай, что индексированная позиция означает существование или загрузку чанка.
- Отличай число загруженных чанков (`ChunkCount`) от числа зарегистрированных записей (`Chunks.Count`).
- При работе с отрицательными координатами используй методы `World`, а не собственное деление на размер чанка.
- Не сохраняй span тайлов или индекса после изменения/освобождения владельца.
- Не считай порядок пространственного запроса стабильным.

Связанные документы: [ECS overview](ECS/README.md), [ECS World и компоненты](ECS/World-and-Components.md), [Transform API](ECS/Transforms.md), [Core API](Core.md), [Navigation API](Navigation.md) (навигационные чанки и их жизненный цикл не управляются `Engine.Worlds`).
