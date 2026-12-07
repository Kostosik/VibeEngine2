# Engine.Serialization — Serialization API

Практическое руководство по бинарному формату, сериализации ECS-компонентов, сохранению World и игровых данных, prefab-ресурсам и сериализованным Content/UI-ассетам.

## 1. Назначение и границы

Engine.Serialization предоставляет явные сериализаторы и файловые сервисы. Это не универсальный reflection-сериализатор: структура данных и порядок полей задаются реализацией **IBinarySerializer<T>**. Для ECS-компонентов и пользовательского состояния игры дополнительно требуется явная регистрация стабильных идентификаторов.

Основные пространства имён:

| Namespace | Назначение |
|---|---|
| **Engine.Serialization.Binary** | Бинарный reader/writer, контейнер, контекст, сериализация в память и файл |
| **Engine.Serialization.Types** | Сериализаторы базовых engine value types и встроенных ECS-компонентов |
| **Engine.Serialization.SaveLoad.Ecs** | Registry сериализаторов ECS и EcsWorldStateSerializer |
| **Engine.Serialization.SaveLoad.Worlds** | Сохранение и загрузка пространственного Engine.Worlds.World |
| **Engine.Serialization.SaveLoad.Game** | Полное игровое сохранение, пользовательское persistent state и миграции |
| **Engine.Serialization.SaveLoad.Prefabs** | Бинарная сериализация PrefabAsset |
| **Engine.Serialization.Content** | Binary Content loader и JSON-сериализаторы ресурсов |
| **Engine.Serialization.UI** | Сериализация UiAsset |

Сериализаторы работают с моделями данных соответствующих подсистем. Например, Engine.ECS предоставляет EcsWorldState, а файловый формат и registry его компонентов находятся в Engine.Serialization. UI runtime model и layout описаны в [Engine.UI API](UI.md); этот документ охватывает только бинарный формат UiAsset.

## 2. Базовый бинарный контракт

### IBinarySerializer<T>

Пользовательский сериализатор реализует два метода:

- Serialize(ref SerializationWriter writer, T value) — записывает поля в согласованном порядке;
- Deserialize(ref SerializationReader reader) — читает поля строго в том же порядке.

Минимальный пример:

~~~csharp
using Engine.Serialization.Binary;

public readonly record struct Health(int Value);

public sealed class HealthSerializer : IBinarySerializer<Health>
{
    public void Serialize(
        ref SerializationWriter writer,
        Health value)
    {
        writer.WriteInt32(value.Value);
    }

    public Health Deserialize(
        ref SerializationReader reader)
    {
        return new Health(reader.ReadInt32());
    }
}
~~~

Формат каждого типа является частью контракта приложения. При изменении порядка, типа или смысла полей необходимо учитывать совместимость уже сохранённых данных.

### SerializationWriter и SerializationReader

Текущие примитивные операции:

| Тип | Запись | Чтение |
|---|---|---|
| byte | WriteByte | ReadByte |
| bool | WriteBoolean | ReadBoolean |
| int / uint | WriteInt32 / WriteUInt32 | ReadInt32 / ReadUInt32 |
| long / ulong | WriteInt64 / WriteUInt64 | ReadInt64 / ReadUInt64 |
| float / double | WriteSingle / WriteDouble | ReadSingle / ReadDouble |
| Guid | WriteGuid | ReadGuid |
| string? | WriteString | ReadString |
| byte[] / bytes | WriteBytes | ReadBytes |

Числовые значения записываются в little-endian. Строки кодируются UTF-8 с length prefix в байтах; -1 обозначает null, 0 — пустую строку. Boolean принимает только байты 0 и 1. Массив байтов также записывается с предварительной длиной.

SerializationReader — ref struct, а SerializationWriter передаётся по ref, чтобы сериализатор работал с текущей позицией/буфером. Не сохраняй reader или writer за пределами операции сериализации.

### BinarySerializer и BinaryContainer

BinarySerializer предоставляет два уровня:

| API | Результат |
|---|---|
| Serialize(value, serializer) | Только payload без файлового заголовка |
| Deserialize(data, serializer) | Чтение payload |
| SerializeContainer(value, serializer, context) | Payload в контейнере VBS1 |
| DeserializeContainer(data, serializer, context) | Проверка контейнера и чтение payload |

Deserialize требует, чтобы сериализатор прочитал весь payload. Неиспользованные байты в конце приводят к InvalidDataException.

Контейнер BinaryContainer содержит 12-байтовый заголовок:

1. magic value VBS1;
2. версия формата контейнера;
3. длина payload в байтах.

При чтении проверяются magic, версия, заявленная длина, лимит payload и точное совпадение длины контейнера. Контейнер не преобразует данные другой версии.

### SerializationContext

SerializationContext задаёт версию контейнера и ограничения ресурсов:

| Параметр | Значение по умолчанию |
|---|---:|
| FormatVersion | 1 |
| MaxStringBytes | 1_048_576 (1 MiB) |
| MaxCollectionLength | 1_048_576 элементов/байтов |
| MaxPayloadBytes | 16_777_216 (16 MiB) |

Используй SerializationContext.Default для стандартной конфигурации либо передавай собственный контекст одинаково при записи и чтении:

~~~csharp
var context = new SerializationContext(
    formatVersion: 1,
    maxStringBytes: 512 * 1024,
    maxCollectionLength: 250_000,
    maxPayloadBytes: 8 * 1024 * 1024);

byte[] data = BinarySerializer.SerializeContainer(
    value,
    serializer,
    context);

var restored = BinarySerializer.DeserializeContainer(
    data,
    serializer,
    context);
~~~

Writer/reader автоматически применяют `MaxPayloadBytes` ко всему payload, `MaxStringBytes` к строкам и `MaxCollectionLength` к byte arrays. Для других коллекций этот лимит нужно явно проверять в конкретном сериализаторе до чтения/записи элементов: writer/reader не знают структуру пользовательских коллекций. Уменьшение лимитов может отвергнуть ранее допустимый файл; увеличение лимитов не обеспечивает совместимость разных схем данных.

### BinaryFileSerializer

Для файлового round-trip используй BinaryFileSerializer:

~~~csharp
BinaryFileSerializer.Save(
    "Saves/health.vbe",
    new Health(100),
    new HealthSerializer());

Health restored = BinaryFileSerializer.Load(
    "Saves/health.vbe",
    new HealthSerializer());
~~~

Save записывает контейнер во временный файл рядом с целевым, сбрасывает данные на диск и затем заменяет целевой файл. При неудачной замене временный файл удаляется. Load читает файл целиком в память и до десериализации проверяет максимальный размер файла.

BinaryFileSerializer не создаёт родительский каталог автоматически. Сервис, вызывающий его напрямую, должен обеспечить существование каталога.

## 3. Сериализаторы базовых типов

В Engine.Serialization.Types находятся отдельные serializers для:

- TickSerializer — Engine.Core.Time.Tick;
- DurationSerializer — Engine.Core.Time.Duration;
- EntityIdSerializer — Engine.ECS.Entities.EntityId.

Их можно использовать напрямую с BinarySerializer или внутри собственного сериализатора. Эти классы не регистрируются автоматически в EcsComponentSerializerRegistry: registry предназначен для component serializers и имеет отдельный механизм регистрации.

## 4. Сохранение ECS

### EcsComponentSerializerRegistry

EcsComponentSerializerRegistry связывает тип компонента со стабильным строковым ID и IBinarySerializer<T>. Компоненты должны быть структурами (where T : struct).

~~~csharp
var registry = new EcsComponentSerializerRegistry();

registry.RegisterEngineComponents();
registry.Register(
    "game.health",
    new HealthSerializer());

var serializer = new EcsWorldStateSerializer(registry);
~~~

Ограничения регистрации:

- один ID может принадлежать только одному serializer;
- для одного CLR-типа допускается только одна регистрация;
- повторная регистрация приводит к InvalidOperationException;
- неизвестный тип при записи приводит к ошибке отсутствующего serializer;
- неизвестный ID при чтении приводит к InvalidDataException.

ID входит в сохранённые данные. Сохраняй его стабильным между версиями игры: переименование CLR-типа само по себе не требует менять ID. Переименование ID без миграции нарушает чтение старых сохранений.

### Встроенная регистрация

RegisterEngineComponents() регистрирует следующий набор:

| Stable ID | Тип компонента |
|---|---|
| engine.world.transform2d | WorldTransform2D |
| engine.physics.body2d | PhysicsBody2D |
| engine.graphics.sprite.material2d | SpriteMaterialComponent |
| engine.physics.collider2d | Collider2D |
| engine.graphics.tilemap2d | TilemapComponent |
| engine.physics.joint.distance2d | DistanceJoint2D |
| engine.graphics.sprite2d | SpriteComponent |
| engine.world.position | WorldPositionComponent |
| engine.scripting.assignments | ScriptAssignmentsComponent |
| engine.local.transform2d | LocalTransform2D |
| engine.entity.name | EntityName |
| engine.audio.source | AudioSourceComponent |
| engine.audio.listener | AudioListenerComponent |
| engine.particles.effect | ParticleEffectComponent |
| engine.transform.parent2d | TransformParent2D |

Этот список является фактическим составом RegisterEngineComponents(), а не автоматической регистрацией всех типов движка. Пользовательские компоненты игры регистрируются явно. Подробности о назначении и восстановлении скриптов см. в [Engine.Scripting API](Scripting.md): сериализуется ScriptAssignmentsComponent, но не внутреннее состояние экземпляра IEntityScript.

### EcsWorldStateSerializer

EcsWorldStateSerializer реализует IBinarySerializer<EcsWorldState>. Он записывает:

- состояние EntityStore: NextIndex, поколения, активные и свободные индексы;
- component storages и их типизированные значения;
- EntityId вместе с каждым сохранённым компонентом.

Хранилища записываются в порядке стабильных serializer ID. Это делает порядок самих storage независимым от порядка их создания. Все component storage, присутствующие в EcsWorldState, должны иметь регистрацию.

Сериализатор работает с моделью EcsWorldState; захват и восстановление выполняются API Engine.ECS.World:

~~~csharp
ecsWorld.ApplyCommands();

var state = ecsWorld.CaptureState();
BinaryFileSerializer.Save(path, state, serializer);

var loadedState =
    BinaryFileSerializer.Load(path, serializer);

ecsWorld.ValidateState(loadedState);
ecsWorld.RestoreState(loadedState);
~~~

Применяй ожидающие ECS-команды через `ecsWorld.ApplyCommands()` перед `CaptureState()`: command buffer не входит в состояние и не сериализуется. Для пространственного `Engine.Worlds.World` соответствующий объект доступен через `world.EcsWorld`. Подробности валидации, владения массивами и различий с WorldSnapshot приведены в [ECS State and Snapshots](ECS/State-and-Snapshots.md).

## 5. Сохранение пространственного World

### WorldSaveStateSerializer и WorldSaveLoadService

WorldSaveStateSerializer сериализует WorldSaveState и использует EcsWorldStateSerializer для ECS-части. Состояние World включает:

- размер чанка;
- ECS entity/component state;
- зарегистрированные chunk records;
- координаты чанков, их residency/simulation/presentation states;
- содержимое tile storage каждого чанка.

Сами lifecycle и capture/restore принадлежат Engine.Worlds.Persistence.WorldPersistence. WorldSaveLoadService объединяет этот механизм с бинарным файловым API:

~~~csharp
var registry = new EcsComponentSerializerRegistry();
registry.RegisterEngineComponents();
registry.Register("game.health", new HealthSerializer());

var saveLoad = new WorldSaveLoadService(registry);

world.EcsWorld.ApplyCommands();
saveLoad.Save("Saves/world.vbe", world);
saveLoad.Load("Saves/world.vbe", world);
~~~

Для загрузки в существующий World его ChunkSize должен совпадать с сохранённым размером. LoadWorld(path) читает размер из сохранения и создаёт новый World с новым Engine.ECS.World:

~~~csharp
using var loadedWorld = saveLoad.LoadWorld("Saves/world.vbe");
~~~

До сохранения все ECS component types, присутствующие в мире, должны быть зарегистрированы. `WorldSaveLoadService.Save` и `GameSaveLoadService.Save` не применяют отложенные команды ECS: `WorldPersistence.Capture` получает только текущее состояние `world.EcsWorld`. Поэтому перед сохранением вызови `world.EcsWorld.ApplyCommands()`, если command buffer не должен остаться за пределами снимка. WorldPersistence.Capture также не может сохранить chunk record в промежуточном lifecycle state. Для unloaded chunk должны существовать данные в используемом IChunkPersistence; иначе capture завершается ошибкой.

Восстановление проверяет совпадение размера чанка, структуру ECS и согласованность chunk states до замены текущего содержимого World. Подробности chunk lifecycle, streaming и WorldPersistence см. в [Chunk Lifecycle, Streaming и Persistence](Chunk-Lifecycle-Streaming-Persistence.md).

## 6. Полное игровое сохранение

### PersistentStateRegistry

ECS и чанки не представляют всё игровое состояние. Для собственных данных игры используется PersistentStateRegistry. Каждый участник регистрируется с уникальным ID, функцией захвата, функцией восстановления и бинарным serializer:

~~~csharp
var persistentStates = new PersistentStateRegistry();

persistentStates.Register(
    "game.progress",
    capture: () => progress.Capture(),
    restore: state => progress.Restore(state),
    serializer: new ProgressSerializer());
~~~

Регистрируй здесь данные, принадлежащие игровым сервисам и системам, которые не представлены компонентами ECS или chunk state. ID persistent state также является частью формата сохранения и должен оставаться стабильным.

Registry захватывает значения в порядке ID. При чтении и восстановлении он проверяет отсутствие повторяющихся ID и наличие обработчика для каждого ID в сохранении. Все необходимые handlers должны быть зарегистрированы до Load/Restore.

### GameSaveLoadService

GameSaveState объединяет версию игрового сохранения, WorldSaveState и зарегистрированные persistent states. GameSaveLoadService принимает ECS registry, persistent-state registry и необязательный migration registry:

~~~csharp
var saveLoad = new GameSaveLoadService(
    registry,
    persistentStates,
    migrations);

world.EcsWorld.ApplyCommands();
saveLoad.Save("Saves/slot-01.vbe", world);
saveLoad.Load("Saves/slot-01.vbe", world);
~~~

Load восстанавливает данные в уже существующий пространственный World, поэтому размер его чанка должен совпадать с сохранением. Для создания нового World используй WorldSaveLoadService.LoadWorld и отдельно восстанавливай остальные игровые данные по архитектуре приложения.

### Миграции Game Save

GameSaveStateSerializer.CurrentVersion сейчас равен 1. Для перехода между версиями реализуй IGameSaveMigration с FromVersion, ToVersion и Migrate(GameSaveState), затем зарегистрируй её в GameSaveMigrationRegistry.

Registry строит последовательную цепочку миграций по исходной версии. Миграция должна продвинуть версию вперёд; отсутствующая цепочка, неверная версия результата или переход за целевую версию приводят к ошибке. Автоматического преобразования произвольной схемы нет.

Миграция выполняется только после чтения контейнера и десериализации `GameSaveState`. Поэтому вложенные ECS- и persistent-state данные должны быть распознаны текущими registry и serializers ещё до вызова `IGameSaveMigration`. Migration registry преобразует уже прочитанную модель; он не исправляет неизвестные component/persistent-state IDs, несовместимый порядок бинарных полей или несовпадающую версию внешнего контейнера. Для таких изменений требуется сохранить совместимый путь чтения старых данных.

## 7. Prefab serialization

PrefabAssetSerializer реализует IBinarySerializer<PrefabAsset>. Он записывает версию prefab-формата, имя, root ID, локальные entity IDs, serializer IDs компонентов и значения этих компонентов.

PrefabAssetSaveLoadService предоставляет файловые Save/Load:

~~~csharp
var prefabSaveLoad =
    new PrefabAssetSaveLoadService(registry);

prefabSaveLoad.Save(
    "Assets/Prefabs/Crate.prefab",
    prefab);

PrefabAsset loadedPrefab =
    prefabSaveLoad.Load(
        "Assets/Prefabs/Crate.prefab");
~~~

Формат prefab сейчас версии 1. Компоненты сортируются по serializer ID. Каждый тип, входящий в prefab, должен быть зарегистрирован в EcsComponentSerializerRegistry; стабильные ID сохраняются в самом файле. Ссылки и локальные entity IDs дополнительно проверяются моделью PrefabAsset.

PrefabAssetSaveLoadService.Save создаёт родительский каталог при необходимости. Для загрузки через Content pipeline используй PrefabAssetContentLoader(registry) и зарегистрируй его явно. Подробности захвата, remapping и runtime-инстанцирования приведены в [ECS Prefabs](ECS/Prefabs.md).

## 8. Content serialization

### BinaryContentLoader<T>

BinaryContentImporter<T> и BinaryContentLoader<T> связывают IBinarySerializer<T> с Engine.Content. `CanLoad` loader делегирует проверку `CanImport` importer; `ContentLoaderRegistry` использует `CanLoad` при выборе подходящего loader. После выбора loader читает байты через `IContentLoadContext` и вызывает `BinarySerializer.DeserializeContainer`. Доступны синхронный и асинхронный пути; асинхронный использует `ReadBytesAsync` и переданный `CancellationToken`.

Обобщённый loader не регистрируется автоматически: приложение создаёт его для нужного типа и добавляет в ContentLoaderRegistry.

### Специализированные форматы ресурсов

В Engine.Serialization.Content также находятся JSON loaders/serializers:

| Ресурс | Суффикс | Тип результата |
|---|---|---|
| Particle effect | .particle.json | ParticleEffectDefinition |
| Script definition | .script.json | ScriptDefinition |
| TileSet | .tileset.json | TileSetDefinition |
| Tilemap | .tilemap.json | TilemapDefinition |
| Prefab | .prefab | PrefabAsset |

Для Particle effect, TileSet и Tilemap имеются соответствующие JSON definition serializers с операциями Serialize/Deserialize. Текстовые JSON loaders используют strict UTF-8 decoding и преобразуют некорректный UTF-8/JSON или некорректные настройки в InvalidDataException.

Стандартный DesktopGameHost сейчас регистрирует JSON loaders для particle effects, TileSet и Tilemap. JsonScriptDefinitionContentLoader, PrefabAssetContentLoader и generic BinaryContentLoader<T> должны быть зарегистрированы приложением через DesktopGameHostOptions.ConfigureContentLoaders или собственную конфигурацию Content. Наличие loader-класса в сборке не означает автоматическую регистрацию.

Для общей модели asset source, loader registry, content cache и пользовательской регистрации см. [Engine.Content API](Content.md).

## 9. UI asset serialization

Подробности runtime-дерева виджетов, UiAssetLoader, UiActionRuntime и интеграции с игровым циклом приведены в [Engine.UI API](UI.md).

UiAssetSerializer реализует IBinarySerializer<UiAsset>. Он сохраняет имя ассета, размер canvas, иерархию элементов, layout и свойства элементов UI.

Текущая версия структуры UiAsset.CurrentVersion равна 9. Serializer записывает текущую версию и читает версии от 1 до текущей, применяя defaults для полей, добавленных в последующих версиях. Неизвестная или более новая версия отвергается.

UiAssetFileSerializer предоставляет готовые файловые методы:

~~~csharp
UiAssetFileSerializer.Save(
    "Assets/UI/MainMenu.ui",
    uiAsset);

UiAsset loaded = UiAssetFileSerializer.Load(
    "Assets/UI/MainMenu.ui");
~~~

Файловый UI helper создаёт родительский каталог и использует BinaryFileSerializer с контекстом по умолчанию. Внутренняя версия UI asset и версия внешнего бинарного контейнера — разные уровни формата.

## 10. Совместимость и ограничения

Не смешивай следующие уровни версионирования:

| Уровень | Где задаётся | Текущее поведение |
|---|---|---|
| Binary container | SerializationContext.FormatVersion | Строгое совпадение версии при чтении; автоматической миграции нет |
| Game Save payload | GameSaveState.Version | Миграции через GameSaveMigrationRegistry |
| Prefab payload | PrefabAssetSerializer | Формат версии 1 |
| UI Asset payload | UiAsset.CurrentVersion | Чтение версий 1–9, запись текущей версии |
| JSON definitions | formatVersion конкретного ресурса | Проверка формата выполняется соответствующим loader/serializer |

Практические ограничения:

- Сериализация выполняется явными типизированными serializers; произвольные объекты и поля по reflection не обходятся.
- ECS-компонент должен быть зарегистрирован до сохранения и загрузки, если он присутствует в сериализуемом ECS state или prefab.
- Стабильные component/persistent-state IDs являются частью формата данных.
- SerializationContext ограничивает длину строк, коллекций и payload; при необходимости настрой лимиты явно.
- BinaryFileSerializer.Load загружает весь файл в память; потоковой десериализации в этом API нет.
- BinaryContainer не мигрирует файлы другой версии. GameSaveMigrationRegistry решает отдельную задачу миграции версии Game Save payload.
- WorldSaveLoadService.Load(path, world) и GameSaveLoadService.Load(path, world) восстанавливают данные в переданный World; для World требуется совпадающий размер чанка.
- BinaryFileSerializer.Save не создаёт родительский каталог. PrefabAssetSaveLoadService и UiAssetFileSerializer создают его самостоятельно.

## 11. Проверенные области

Основные автоматические тесты подсистемы находятся в:

- Engine.Tests/Serialization/BinaryContainerTests.cs;
- Engine.Tests/Serialization/BinaryFileSerializerTests.cs;
- Engine.Tests/Serialization/BinarySerializationTests.cs;
- Engine.Tests/Serialization/CoreTypeSerializationTests.cs;
- Engine.Tests/Serialization/SaveLoad/EcsWorldSaveLoadTests.cs;
- Engine.Tests/Serialization/SaveLoad/GameSaveLoadServiceTests.cs;
- Engine.Tests/Serialization/SaveLoad/GameSaveMigrationTests.cs;
- Engine.Tests/Serialization/SaveLoad/WorldSaveLoadServiceTests.cs;
- Engine.Tests/Serialization/SaveLoad/WorldSaveStateSerializerTests.cs;
- Engine.Tests/Serialization/SaveLoad/PrefabAssetSerializerTests.cs;
- Engine.Tests/Serialization/UI/UiAssetSerializerTests.cs и UiAssetFileSerializerTests.cs;
- Engine.Tests/Content/ParticleEffectContentLoaderTests.cs, ParticleEffectDefinitionJsonSerializerTests.cs, PrefabAssetContentLoaderTests.cs, ScriptDefinitionContentLoaderTests.cs, TileSetContentLoaderTests.cs, TilemapContentLoaderTests.cs и TilemapDefinitionJsonSerializerTests.cs.

Тесты охватывают бинарный round-trip, неверные версии/длины, превышение лимитов, trailing bytes, файловую замену, ECS component registration, Game Save и миграции, World/chunk round-trip, prefab и UI asset serialization. Этот перечень описывает расположение существующих проверок, а не утверждение о покрытии всех возможных форматов и пользовательских схем.

Связанные документы: [Engine.UI API](UI.md), [Content API](Content.md), [ECS State and Snapshots](ECS/State-and-Snapshots.md), [ECS Prefabs](ECS/Prefabs.md), [Worlds API](Worlds.md), [Chunk Lifecycle, Streaming и Persistence](Chunk-Lifecycle-Streaming-Persistence.md).
