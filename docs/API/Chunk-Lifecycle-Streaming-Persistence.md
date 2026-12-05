# Chunk Lifecycle, Streaming и Persistence

Практическое руководство по состояниям чанков, их асинхронной загрузке, выгрузке и сохранению пространственного мира.

Базовые операции координат, чанков и пространственных сущностей описаны в [Worlds API](Worlds.md). Здесь рассматривается жизненный цикл зарегистрированного чанка и сохранение состояния всего World.

## 1. Модель состояний чанка

В Engine.Worlds состояние чанка разделено на три независимые характеристики. Они отвечают на разные вопросы и не должны интерпретироваться как единый флаг «активности».

| Измерение | Тип | Значения | Вопрос |
|---|---|---|---|
| Residency | `ChunkResidencyState` | `Unloaded`, `Loading`, `Loaded`, `Unloading` | Находятся ли данные чанка в памяти? |
| Simulation | `ChunkSimulationState` | `Simulating`, `Suspended` | Должен ли чанк участвовать в симуляции? |
| Presentation | `ChunkPresentationState` | `Relevant`, `Irrelevant` | Считается ли чанк актуальным для представления? |

Типы находятся в namespace `Engine.Worlds.Chunks`.

### Residency

`Residency` описывает доступность загруженного объекта `Chunk`:

- `Unloaded` — запись может существовать, но объект `Chunk` и его tile storage не подключены.
- `Loading` — выполняется переход к загруженному состоянию.
- `Loaded` — объект `Chunk` присоединён к записи и доступен.
- `Unloading` — выполняется отсоединение загруженных данных.

Основной успешный цикл:

~~~text
Unloaded -> Loading -> Loaded -> Unloading -> Unloaded
~~~

`ChunkLifecycle.BeginLoading()` допускает переход только из `Unloaded`. `CompleteLoading()` — только из `Loading`. `CancelLoading()` возвращает `Loading` в `Unloaded`. Выгрузка начинается через `BeginUnloading()` и завершается через `CompleteUnloading()`.

### Simulation

`Simulation` не является синонимом загрузки. Загруженный чанк может быть `Suspended`, не участвуя в симуляции, но оставаясь доступным в памяти. Это полезно, например, когда чанк находится в preload-области, но не должен обрабатываться игровой логикой.

Переключение выполняется через `ChunkLifecycle.SetSimulation()`. Включить `Simulating` можно только для загруженного чанка. Состояние `Suspended` используется как обязательная предпосылка для начала выгрузки.

### Presentation

`Presentation` — отдельная метка актуальности представления:

- `Relevant` — чанк находится в presentation-области.
- `Irrelevant` — чанк находится вне этой области.

Это состояние само по себе не загружает, не выгружает и не приостанавливает симуляцию. `ChunkStreamingService` обновляет метку для загруженных чанков на основании streaming request. Реальная отрисовка или скрытие содержимого этой меткой автоматически не выполняется.

При завершении выгрузки `ChunkLifecycle.CompleteUnloading()` устанавливает `Simulation = Suspended` и `Presentation = Irrelevant`.

## 2. ChunkRecord и ChunkRegistry

`ChunkRecord` связывает `ChunkLifecycle` с необязательным загруженным объектом `Chunk`:

- `Lifecycle` хранит координату и три независимых состояния.
- `Chunk` возвращает загруженный объект либо `null`, если он не присоединён.

`ChunkRegistry` управляет записями по `ChunkPosition`. Доступ к нему есть через `world.Chunks`.

| API | Назначение |
|---|---|
| `Count` | Все зарегистрированные записи |
| `LoadedCount` | Записи с загруженным объектом и состоянием `Loaded` |
| `Records` | Все записи, включая выгруженные |
| `LoadedChunks` | Только загруженные объекты `Chunk` |
| `TryGet(position, out record)` | Получить зарегистрированную запись |
| `TryGetLoaded(position, out chunk)` | Получить только загруженный объект |
| `Get(position)` | Получить запись или выбросить `KeyNotFoundException` |

`ChunkRegistry.Register(position, chunk)` создаёт запись и присоединяет чанк через переходы `Loading -> Loaded`. `RegisterUnloaded(position)` создаёт только запись в начальном состоянии `Unloaded`. Оба метода отклоняют дублирующую координату.

Непосредственный `ChunkRegistry.Remove(position)` допускает удаление только записи в состоянии `Unloaded`. В обычном игровом коде предпочитай операции `World`, которые дополнительно учитывают spatial index и persistence.

Не путай `world.ChunkCount` с `world.Chunks.Count`: первое считает загруженные чанки, второе — все записи, включая выгруженные.

## 3. Ручная выгрузка и удаление чанков

### UnloadChunk

`World.UnloadChunk(ChunkPosition)` освобождает загруженные tile data, сохраняя запись и данные в `IChunkPersistence`.

Метод:

1. Возвращает `false`, если запись отсутствует или чанк уже не загружен.
2. Запрещает выгрузку, пока spatial index содержит сущности в этом чанке.
3. Считывает данные чанка.
4. Сначала сохраняет состояние с residency `Unloaded` и simulation `Suspended`.
5. После успешного сохранения переводит симуляцию в `Suspended`, отсоединяет и освобождает объект `Chunk`.
6. Оставляет запись в реестре с residency `Unloaded`.

Сохранение выполняется до изменения состояния загруженного чанка. Если `IChunkPersistence.Save()` выбрасывает исключение, загруженный объект и исходное состояние сохраняются.

### RemoveChunk

`World.RemoveChunk(ChunkPosition)` удаляет запись из реестра, а также соответствующие сохранённые данные из `IChunkPersistence`.

Для загруженного чанка необходимы оба условия:

- в spatial index больше нет сущностей, зарегистрированных в этом чанке;
- simulation уже переведена в `Suspended`.

В отличие от `UnloadChunk`, метод не переводит симуляцию в suspended автоматически. Если persistence сообщает об ошибке удаления, запись и загруженный чанк остаются на месте.

Для уже выгруженной записи дополнительное отсоединение объекта `Chunk` не требуется. Отсутствующая запись даёт результат `false`.

**Различие:** `UnloadChunk` сохраняет состояние чанка и оставляет запись для последующей загрузки; `RemoveChunk` удаляет и запись, и сохранённое состояние.

## 4. Streaming policy

Streaming API находится в namespace `Engine.Worlds.Chunks`.

Основные типы:

- `ChunkStreamingInterest` — координата центрального чанка, вокруг которого рассчитывается интерес.
- `ChunkStreamingPolicy` — радиусы предварительной загрузки и представления.
- `ChunkStreamingRequest` — рассчитанные списки чанков для residency и presentation.
- `ChunkStreamingService` — применение request к World с асинхронной загрузкой.

### Два независимых радиуса

Политика создаётся через:

~~~csharp
var policy = new ChunkStreamingPolicy(
    preloadRadius: 2,
    presentationRadius: 1);
~~~

Оба радиуса должны быть неотрицательными. `presentationRadius` не может превышать `preloadRadius`.

`Evaluate(ChunkStreamingInterest)` строит две квадратные области с центром в интересующем чанке:

- `ResidentChunks` — квадрат `(2 * preloadRadius + 1)²`.
- `PresentationChunks` — квадрат `(2 * presentationRadius + 1)²`.

Presentation-область всегда содержится внутри residency-области. Это квадратная область, а не круг с евклидовым радиусом.

Например, при `preloadRadius = 2` и `presentationRadius = 1` request содержит 25 resident-позиций и 9 presentation-позиций.

~~~csharp
var interest = new ChunkStreamingInterest(
    new ChunkPosition(10, 20));

ChunkStreamingRequest request =
    policy.Evaluate(interest);

foreach (var position in request.ResidentChunks)
{
    // Данные этой области должны быть резидентны.
}

foreach (var position in request.PresentationChunks)
{
    // Эта область актуальна для представления.
}
~~~

Политика только вычисляет request. Она не читает камеру, не создаёт чанки и не управляет симуляцией.

## 5. ChunkStreamingService

Сервис принимает четыре зависимости:

~~~csharp
using Engine.Jobs.Scheduling;
using Engine.Worlds.Chunks;

using var scheduler = new JobScheduler();

var streaming = new ChunkStreamingService(
    world,
    policy,
    loader,
    scheduler);
~~~

`IChunkLoader` — контракт загрузчика данных:

~~~csharp
public interface IChunkLoader
{
    ChunkData Load(
        ChunkPosition position,
        ChunkSize size);
}
~~~

`Load` возвращает `ChunkData`, обычно созданный вокруг `TileStorage` нужного размера. Сам метод синхронный; `ChunkStreamingService` запускает его внутри job через `JobScheduler`. Вызывать тяжёлую загрузку на игровом потоке вручную не требуется.

Загрузчик вызывается на worker thread. Один `Update` может запланировать несколько чанков, поэтому вызовы `IChunkLoader.Load` могут выполняться параллельно. Реализация загрузчика должна быть потокобезопасной, не обращаться к `World` или ECS-миру из job и возвращать независимый `ChunkData`. После успешного присоединения владение данными переходит к `Chunk`; если результат загрузки не может быть присоединён, сервис освобождает полученные данные.

Внутри той же job вызывается `IChunkPersistence.TryLoad`. Поэтому пользовательский persistence provider также должен поддерживать параллельные чтения, а его `Save`/`Remove` могут вызываться отдельно из потока, управляющего World. Стандартный `MemoryChunkPersistence` защищает словарь блокировкой.

### Update

`Update(ChunkStreamingInterest)` выполняет последовательность действий:

1. Проверяет завершившиеся ранее jobs и присоединяет успешно загруженные чанки.
2. Рассчитывает новый request через `ChunkStreamingPolicy`.
3. Для каждой позиции из `ResidentChunks` проверяет наличие записи и запускает загрузку при необходимости.
4. Обновляет `Presentation` у загруженных чанков в соответствии с `PresentationChunks`.
5. Пытается выгрузить загруженные чанки за пределами residency-области.

Метод возвращает `ChunkStreamingRequest` и не ожидает завершения всех новых загрузок. Число текущих загрузок доступно через `PendingLoadCount`.

Если для resident-позиции нет записи, сервис регистрирует её как unloaded и переводит в loading. Если запись уже загружена, повторная загрузка не нужна. Запись в промежуточном состоянии, которое не допускает новую загрузку, приводит к `InvalidOperationException`.

### Отложенное завершение загрузок

Для ожидания и обработки всех текущих загрузок используй `FlushLoads()`:

~~~csharp
streaming.Update(interest);

// Можно продолжать другие действия игрового цикла.

streaming.FlushLoads();

// Завершившиеся результаты теперь присоединены к World.
~~~

`FlushLoads` ожидает все зарегистрированные pending jobs и завершает их обработку. Ошибка загрузчика передаётся вызывающему коду после обработки завершившихся jobs. Неуспешная загрузка очищает временные данные и переводит запись обратно в unloaded; запись, созданная только для этой неудачной загрузки, удаляется.

Если мир или запись были удалены до завершения job, результат не присоединяется и временные данные освобождаются.

### Источник данных при загрузке

При загрузке сервис сначала проверяет `IChunkPersistence.TryLoad()`. Если сохранённое состояние найдено, tile data восстанавливается из него, а сохранённые значения simulation и presentation применяются к записи.

Только если сохранённого состояния нет, вызывается `IChunkLoader.Load()`. Таким образом, пользовательский loader предоставляет исходные данные для ещё не сохранённых чанков; сохранённое состояние имеет приоритет.

**Следствие для Simulation:** `World.UnloadChunk()` сохраняет выгружаемый чанк с `Simulation = Suspended`. При следующей загрузке из persistence это значение применяется обратно: чанк становится `Loaded`, но остаётся `Suspended`. Сам streaming не возобновляет симуляцию ранее сохранённого чанка. Если игровой логике нужно продолжить его обновление, после загрузки она должна явно установить `record.Lifecycle.SetSimulation(ChunkSimulationState.Simulating)`. Для нового чанка без сохранённого состояния результат загрузчика по умолчанию остаётся `Simulating`.

### Выгрузка за пределами residency-области

При очередном обновлении сервис рассматривает загруженные записи за пределами `ResidentChunks`. Если spatial index содержит в чанке хотя бы одну сущность, автоматическая выгрузка пропускается.

Для чанка без индексированных сущностей вызывается `World.UnloadChunk()`. Этот метод сохраняет данные и переводит simulation в suspended перед отсоединением загруженного объекта.

Streaming service не предоставляет отдельного механизма уничтожения ECS-сущностей, эвакуации сущностей из чанка или их автоматического переноса в другой чанк. Пока сущности остаются индексированными в чанке, он не будет выгружен.

### Simulation и Presentation не следуют из residency автоматически

Streaming policy не определяет, какие игровые системы должны обновлять загруженный чанк. Новая загрузка без сохранённого состояния завершается в состоянии `Simulating`, а `Presentation` по умолчанию устанавливается как `Irrelevant` и затем корректируется на основании request при следующем применении presentation.

Поэтому:

- resident не означает обязательно simulating;
- resident не означает обязательно presentation relevant;
- presentation irrelevant не означает, что чанк выгружен;
- policy не управляет симуляцией игрового содержимого.

`ChunkStreamingService` не владеет переданным `JobScheduler` и не реализует `IDisposable`. Планировщик создаётся и освобождается вызывающим кодом; перед завершением владельца следует обработать необходимые pending jobs через `FlushLoads()`.

## 6. Chunk persistence

Контракт persistence находится в namespace `Engine.Worlds.Persistence`:

~~~csharp
public interface IChunkPersistence
{
    void Save(ChunkSaveState state);

    bool TryLoad(
        ChunkPosition position,
        out ChunkSaveState? state);

    void Remove(ChunkPosition position);
}
~~~

`ChunkSaveState` содержит координату, residency, simulation, presentation и массив тайлов. При создании состояния входной массив тайлов копируется.

Структура допускает только residency `Loaded` или `Unloaded`: промежуточные состояния `Loading` и `Unloading` сохранять нельзя.

### MemoryChunkPersistence

Если при создании `World` не передан собственный `IChunkPersistence`, используется `MemoryChunkPersistence`.

Он:
- хранит состояния в словаре в памяти;
- защищает доступ блокировкой;
- копирует tile array при сохранении и чтении;
- не записывает данные на диск и не обеспечивает сохранность между процессами.

Для файлового, сетевого или иного долговременного хранения реализуй `IChunkPersistence` либо используй механизм сохранения полного `WorldSaveState`.

### Время жизни сохранённых данных

- `World.UnloadChunk` записывает chunk state в persistence перед освобождением tile storage.
- `World.RemoveChunk` удаляет сохранённое состояние через persistence.
- `World.Dispose` освобождает загруженные данные чанков, но не вызывает `Remove` для записей persistence.

Таким образом, данные могут пережить конкретный экземпляр World, если внешний владелец сохраняет и повторно использует соответствующий persistence provider. Для стандартного in-memory provider это всё равно не является дисковым сохранением.

## 7. Сохранение и восстановление всего World

Для снимка всего пространственного мира предусмотрены:

- `WorldSaveState` — размер чанка, `EcsWorldState` и набор `ChunkSaveState`.
- `WorldPersistence.Capture(World)` — захват ECS-состояния и всех chunk records.
- `WorldPersistence.Restore(World, WorldSaveState)` — восстановление ECS и чанков.
- `WorldSaveStateSerializer` — бинарный сериализатор снимка World в `Engine.Serialization.SaveLoad.Worlds`.

`Capture` обходит записи чанков в порядке координат X, затем Y. Загруженные чанки сохраняются из текущего tile storage; для выгруженных берётся ранее сохранённое состояние из `IChunkPersistence`. Если unloaded-запись не имеет сохранённых данных, capture завершается ошибкой. Записи в loading/unloading состоянии тоже не могут быть захвачены.

### Бинарное сохранение в файл

`WorldSaveStateSerializer` использует `EcsWorldStateSerializer`, поэтому сначала настрой реестр сериализаторов ECS. Для встроенных типов вызывай `RegisterEngineComponents()`; пользовательские компоненты игры также должны иметь зарегистрированные serializers.

~~~csharp
using Engine.Serialization.Binary;
using Engine.Serialization.SaveLoad.Ecs;
using Engine.Serialization.SaveLoad.Worlds;
using Engine.Worlds.Persistence;

var registry = new EcsComponentSerializerRegistry();
registry.RegisterEngineComponents();

// Зарегистрируй здесь сериализаторы пользовательских компонентов.
var ecsSerializer = new EcsWorldStateSerializer(registry);
var worldSerializer = new WorldSaveStateSerializer(ecsSerializer);

WorldSaveState state = WorldPersistence.Capture(world);

BinaryFileSerializer.Save(
    savePath,
    state,
    worldSerializer);

WorldSaveState loaded = BinaryFileSerializer.Load(
    savePath,
    worldSerializer);

WorldPersistence.Restore(world, loaded);
~~~

### Проверки при восстановлении

До изменения текущего World метод `Restore` проверяет:

- совпадение `ChunkSize` текущего мира и снимка;
- отсутствие повторяющихся координат чанков;
- корректное количество тайлов на чанк;
- допустимые значения Residency, Simulation и Presentation;
- запрет состояния Simulating для выгруженного чанка;
- валидность ECS-состояния через `EcsWorld.ValidateState()`.

После проверки текущие пространственные связи и chunk records подготавливаются к замене, ECS-состояние восстанавливается, индекс пространственных сущностей строится заново на основе `WorldPositionComponent`, затем восстанавливаются chunk records и tile data.

При восстановлении выгруженный чанк остаётся зарегистрированным как unloaded, а его сохранённые данные записываются в используемый persistence provider. Загруженный чанк создаётся с tile storage и получает состояния из снимка.

`WorldSaveStateSerializer` дополнительно проверяет допустимость размера чанка, длины коллекций и enum значений при чтении бинарных данных. Проверки согласованности снимка с целевым World выполняются в `WorldPersistence.Restore`.

Эти проверки выполняются до основной замены ECS- и chunk-состояния и защищают от некорректной структуры снимка. Однако весь `Restore` не является транзакцией: исключение из внешнего `IChunkPersistence.Remove/Save` во время подготовки или восстановления может возникнуть после удаления части прежних записей либо после восстановления ECS-состояния. Для собственного persistence provider учитывай этот сценарий и обеспечивай надёжность операций или отдельную стратегию восстановления.

## 8. Детерминированное состояние

`Engine.Worlds.World` реализует `IDeterministicState`. Для хеширования записи чанков упорядочиваются по координатам X и Y; учитываются размер чанка, состояние симуляции и содержимое тайлов.

Состояния Residency и Presentation намеренно не входят в hash. Это разделяет состояние симуляции и детали загрузки/представления. При этом выгруженный чанк должен иметь корректные persisted tiles: если данные отсутствуют или не соответствуют позиции, вычисление hash завершится ошибкой.

Это не означает, что произвольное изменение содержимого тайлов безопасно вне игрового шага: правила изменения детерминированного состояния по-прежнему остаются ответственностью игры.

## 9. Практические правила

- Считай Residency, Simulation и Presentation независимыми характеристиками.
- Не удаляй запись чанка, если нужно сохранить возможность повторной загрузки.
- Для освобождения памяти с сохранением данных используй `World.UnloadChunk`; для окончательного удаления — `World.RemoveChunk`.
- Не выгружай чанки, пока в spatial index остаются сущности.
- Помни, что preload и presentation — квадратные области, вычисляемые независимо от симуляции.
- Перед завершением владельца streaming jobs заверши нужные загрузки через `FlushLoads()`.
- Для долговременной сохранности используй внешний persistence provider или сериализацию полного `WorldSaveState`; стандартное `MemoryChunkPersistence` хранит данные только в памяти.
- Регистрируй serializers всех пользовательских ECS-компонентов, которые должны входить в сохранение World.

Связанные документы: [Worlds API](Worlds.md), [ECS State and snapshots](ECS/State-and-Snapshots.md), [ECS Prefabs](ECS/Prefabs.md), [Jobs API](Jobs.md), [Transform API](ECS/Transforms.md).
