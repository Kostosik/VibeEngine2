# История аудитов матрицы поддержки VibeEngine2

Исторические сведения перенесены из [SUPPORT_MATRIX.md](../SUPPORT_MATRIX.md) (ревизия `ca6cf2e16c9cfd08ddf1f6af489409b0d5e73991`). Таблицы отражают ранее зафиксированные наблюдения, а не повторную проверку текущей master. Даты и формулировки сохранены; отдельные строки могли уточняться после первоначального аудита.

## Результаты аудита Editor (2026-11-27)

Статический аудит Editor зафиксирован в [docs/audits/01-EDITOR.md](../audits/01-EDITOR.md). В рамках аудита были просмотрены исходники Engine.Editor, Engine.Editor.UI, Editor.Sandbox и тестовые файлы Engine.Tests/Editor. Сборка и тесты не запускались.

| Область | Подтверждённое состояние | Ограничение / граница |
|---|---|---|
| Документы | Общий IEditorDocument; открытие и сохранение World, Prefab, UI, Tilemap, TileSet, Sprite Animation, Animation Clip, Particle Effect и Script Definition; dirty-close workflow обрабатывает AllDocuments | Сессия Editor, сохраняемая через EditorContext.CaptureSessionState, включает только World documents |
| Undo / Redo | История команд подключена к World, UI Document, Tilemap и Prefab | В стандартном MainShell Undo/Redo не подключён к Sprite Animation, Animation Clip, TileSet, Particle Effect и Script Definition |
| Hierarchy | ECS-иерархия использует EntityName и TransformParent2D; доступны Create/Rename/Delete и расширяемые hierarchy actions | Проверенный UI selection path выбирает одну сущность; Inspector также требует ровно одну выбранную сущность |
| Inspector | Компоненты и property editors регистрируются; изменение поддерживаемого свойства World-компонента проходит через undoable command | Добавление компонента требует явной регистрации и factory; ECS reflection provider перечисляет public instance properties, а не произвольные поля |
| Viewport | Подтверждён 2D workflow: pan/zoom, hit test, Move/Rotate/Scale gizmos | 3D Scene View в проверенном Editor UI не обнаружен |
| Workspace/session | Workspace и Editor Session подключены к стандартному запуску; при штатном закрытии и повторном запуске восстанавливаются сохранённые документы и активная вкладка | Untitled-документы без `FilePath` не сохраняются. Отдельно остаётся сценарий Discard для изменённого World при закрытии всего приложения: текущая ветка закрывает документ до захвата сессии |

### Последующая проверка Editor Session (2026-12-14)

Статический аудит от 2026-11-27 выше отражает состояние на дату его проведения. Последующая проверка на master `0cf96fb` подтверждает подключение session persistence к стандартному запуску `Editor.Sandbox`. Сохранение выполняется до shutdown; прежний вызов сохранения после `window.Run`, когда `Editor.Session.CloseAll` уже очищает документы, удалён. При восстановлении используется общий `IEditorDocumentOpenService`, а `EditorApplication` подписывает восстановленные документы на изменения.

Разработчик вручную подтвердил восстановление сохранённых вкладок и активного документа после штатного закрытия и повторного запуска. Проверка не распространяется на все возможные типы ресурсов по отдельности. Документы без `FilePath` не сохраняются в Editor Session. Сценарий закрытия приложения с выбором Discard для изменённого World остаётся известным ограничением и требует отдельного исправления/проверки.

## Результаты аудита Content Pipeline (2026-11-27)

Статический аудит зафиксирован в [docs/audits/02-CONTENT-PIPELINE.md](../audits/02-CONTENT-PIPELINE.md). Проверены Editor Asset Browser, AssetPath, файловый источник, ContentCatalog, загрузчики, кэш и ownership, асинхронная загрузка, Hot Reload, TextureResourceManager, AudioResourceManager и доставка Assets в output/publish. Сборка и тесты не запускались.

| Область | Подтверждённое состояние | Ограничение / граница |
|---|---|---|
| Asset Browser | Навигация, поиск, фильтры, сортировка, создание ресурсов и image preview | Это filesystem view, не ContentCatalog; категории шире runtime loader support; preview использует отдельное чтение и GPU texture |
| FileAssetSource | Sync/async чтение, защита от выхода за корень и symbolic links/reparse points | AssetPath сам по себе не валидирует traversal; безопасность зависит от IAssetSource |
| FileContentCatalog | Рекурсивный snapshot с extension, size и last-write metadata; неудачный Refresh сохраняет прошлый snapshot | Нет stable GUID, import settings, importer version, content hash или derived artifact database; Refresh вызывается явно |
| ContentManager | Кэш по Type + AssetPath, external/dependency references, cycle detection, sync/async load, ownership-aware Unload и ограниченный Reload | Reload требует одной внешней ссылки и отсутствия dependencies; ClearCache — принудительная очистка всего кэша |
| Default loaders | Desktop Host регистрирует TextureData, ParticleEffectDefinition, TileSetDefinition и TilemapDefinition; game template дополнительно регистрирует UiAsset | Prefab и Script Definition loaders существуют, но не регистрируются по умолчанию; custom loaders подключаются через ConfigureContentLoaders |
| Resource lifetime | TextureResourceManager использует ContentManager для TextureData и отдельно владеет GPU handles | Content Reload не обновляет уже созданную GPU texture автоматически; AudioResourceManager работает через отдельный AudioLoader/cache |
| Hot Reload | ContentHotReloadService обнаруживает новые/изменённые файлы по metadata и позволяет явно вызвать Reload<T> | Не подключён к стандартному Host, не возвращает отдельные deletion events и не обновляет автоматически зависимости/GPU resources |
| Project output | Assets/**/* копируется в output и publish; стандартный Host читает Assets рядом с исполняемым приложением | Это доставка исходных файлов, а не import/asset compilation pipeline |

## Результаты аудита Scene и World (2026-11-27)

Статический аудит зафиксирован в [docs/audits/03-SCENE-AND-WORLD.md](../audits/03-SCENE-AND-WORLD.md). Проверены ECS World, пространственный World и чанки, 2D/3D Transform, world/game save, Prefab, runtime SceneManager и связка startup scene с Play. Просмотрены исходники и тесты; сборка и тесты в рамках этого аудита не запускались.

| Область | Подтверждённое состояние | Ограничение / граница |
|---|---|---|
| ECS World | Generational EntityId, component storage, state capture/restore и валидация состояния | EntityId не является постоянным глобальным ID; custom component data требует явного serializer registration |
| Пространственный World | Составляет ECS World, ChunkRegistry, SpatialIndex, WorldPosition и chunk lifecycle | World не владеет временем жизни ECS World; default chunk persistence — MemoryChunkPersistence |
| 2D Transform | EngineRuntime автоматически запускает TransformHierarchySystem перед Physics, затем синхронизирует physics transform и spatial position | Для самостоятельного SystemScheduler порядок/регистрация остаются обязанностью приложения; отсутствующие родители и циклы отклоняются исключением |
| 3D Transform | Базовые 3D-компоненты и TransformHierarchy3DSystem присутствуют | Стандартный EngineRuntime не регистрирует 3D hierarchy system; RegisterEngineComponents не включает 3D transform serializers; полного 3D scene workflow это не подтверждает |
| .world persistence | WorldSaveLoadService сериализует ECS state и chunk/tile state; Editor использует его для World documents | Это формат состояния World, а не runtime IScene и не механизм scene transitions; custom components требуют serializer registration |
| Game save | GameSaveLoadService комбинирует World state с PersistentStateRegistry; есть GameSaveMigrationRegistry | Runtime не вызывает сервис автоматически; игра сама регистрирует persistent state и определяет момент сохранения/восстановления |
| Prefab | Есть capture, бинарная сериализация, Content loader и instantiate с ремаппингом prefab-local entity IDs | Capture строит иерархию по TransformParent2D; произвольные entity links ремапятся только компонентами IPrefabEntityReferenceRemappable |
| Chunk streaming | ChunkStreamingPolicy/Service, IChunkLoader, JobScheduler и IChunkPersistence реализованы | ChunkStreamingService не подключён стандартным EngineRuntime; стандартный persistence backend — память процесса |
| Runtime SceneManager | Lifecycle API управляет активной и ожидающей IScene, инициализацией, переходом и Dispose | SceneManager не загружает .world и не интегрирован в EngineRuntime/EngineGame; отдельный SceneManager test suite не обнаружен |
| Startup scene | Editor сохраняет относительный startupScene в .vibeproject и ограничивает путь каталогом проекта | Стандартный Editor Play не передаёт этот путь; generated GameMain не загружает сцену. Открытие manifest не проверяет существование ранее записанного startupScene |

## Результаты аудита Runtime (2026-11-27)

Статический аудит зафиксирован в [docs/audits/04-RUNTIME.md](../audits/04-RUNTIME.md). Проверены EngineGame, EngineRuntime, GameLoop, SystemScheduler, Simulation, commands/events, diagnostics, ресурсное владение и Desktop Host. Также изучен тест отдельного опубликованного пользовательского проекта. Сборка, тесты и графический запуск Host в рамках аудита не выполнялись.

| Область | Подтверждённое состояние | Ограничение / граница |
|---|---|---|
| EngineGame lifecycle | ConfigureRuntime → Runtime.Initialize → OnInitialize; Update, FixedUpdate, Render и Shutdown имеют определённые точки расширения | Повторная инициализация запрещена; пользовательские подписки/ресурсы должны освобождаться игровым кодом |
| GameLoop | Fixed timestep, clamp delta, лимит fixed steps, interpolation, pause/resume и step | Стандартно 250 мс max frame delta и 8 fixed steps; остаток накопленного времени после лимита сбрасывается. Desktop Host использует эти значения по умолчанию |
| SystemScheduler | Отдельные Update/FixedUpdate планы; Before/After, проверка типов фаз, циклов и отсутствующих зависимостей | После Build регистрации блокируются; один экземпляр каждого конкретного типа системы; стандартная strategy последовательная |
| Параллельное исполнение | JobSystemExecutionStrategy умеет исполнять независимые batch через JobScheduler | EngineRuntime создаёт SystemScheduler с default sequential strategy и не предоставляет настройки стратегии через RuntimeOptions/Services |
| User components/systems | Подтверждены ConfigureRuntime registration и исполнение системы из внешней игровой сборки | Для сохранения custom ECS-компонентов требуется отдельная регистрация serializer; это не требуется для обычного ECS в памяти |
| Commands/Events | Команды обрабатываются перед fixed systems; события — после Update/FixedUpdate систем | Нет общей изоляции исключений handlers; пользователь владеет сроком жизни EventSubscription |
| Ошибки | ScriptRuntime отключает ошибочный экземпляр скрипта и репортит fault; FatalError отправляет Critical diagnostic и выбрасывает exception | Исключения обычных систем и command handlers проходят наружу и прерывают текущий проход |
| Runtime resources | Runtime освобождает собственные systems/caches и не уничтожает injected Audio/Content/Graphics services | Внешними сервисами владеет Host; игровым кодом — его собственные ресурсы и подписки |
| Desktop Host | Создаёт window, backend, input, Audio, Content, Runtime и управляет GameLoop lifecycle | В просмотренном Engine.Tests нет отдельного полного графического Host integration suite; audio backend стандартного Host напрямую связан с OpenAL |
| Независимый проект | Отдельный проект публикуется и запускается вне репозитория, использует custom dependency, Assets, custom component/system и вручную загружает .world | Тест не использует графический Desktop Host и не подтверждает автоматическую загрузку startup scene из manifest |

## Результаты аудита 2D Engine (2026-11-27)

Статический аудит исходников и тестовых файлов; сборка и тесты в этом проходе не запускались. Полный отчёт: [05-2D-ENGINE.md](../audits/05-2D-ENGINE.md).

| Область | Фактическое состояние | Ограничения / границы |
|---|---|---|
| Sprite и Sprite Materials | EngineGame автоматически вызывает SpriteRenderSystem; renderer использует WorldTransform2D, Camera2D, texture resource manager и поддерживает Albedo/Normal/Emission каналы. | Для настройки всех параметров SpriteMaterialComponent отдельный специализированный Editor workflow в исходниках не найден; проверенные сценарии назначения albedo texture не доказывают полноту authoring материалов. |
| TileSet / Tilemap | Есть версии JSON форматов, стандартные Content loaders, Editor documents/panels/preview, runtime rendering и ECS serializers. | Tilemap asset не интегрирован автоматически с chunk tile storage/streaming из Engine.World. Размер тайла стандартного runtime renderer сейчас фиксирован на 1.0 world unit. |
| Camera2D | Стандартный Host передаёт Camera2D в Runtime; спрайты, Tilemap и Particles используют её. Реализованы zoom, bounds/culling, coordinate transforms, follow/dead zone, limits и shake. | Базовая runtime конфигурация использует одну общую host camera; это не ECS-система выбора активной камеры. |
| Animation | AnimationClip, AnimationPlayer, SpriteAnimation, serializers/file service и Editor documents/panels существуют. | В стандартном EngineRuntime не обнаружена ECS animation system; игровые объекты и bindings должны обновляться пользовательским кодом. Стандартные content loaders для .animation.json и .sprite-animation.json не зарегистрированы. |
| Lighting / Normal Mapping | Sprite material передаёт Normal/Emission и NormalTransform в графические команды; 2D lighting и normal-buffer код присутствует. | Внутренности Lighting/RenderGraph не проверялись повторно в 0.6; использовать результаты отдельного графического аудита и не выводить готовность только по наличию типов. |
| Physics 2D | PhysicsSystem2D включён в FixedUpdate; существуют shapes, colliders, materials, joints, contact events, queries, serializers, validation и debug visualization. | Статический аудит не подтверждает каждый возможный стрессовый сценарий и все игровые масштабы. |
| Particles | ParticleEffectComponent автоматически синхронизируется с ParticleRuntime; стандартный EngineGame обновляет и рендерит эффекты. Есть ручной emitter API, loader, serializer и Editor workflow. | Ограничения формата и доступных модификаторов остаются в таблице Particle effects ниже. |
| UI | Есть retained UI, widgets/layout/input/focus/screens, бинарный UiAsset и мост Editor → UiAsset → runtime widgets/actions. | EngineGame/EngineRuntime/стандартный Desktop Host не создают и не обновляют UiSystem автоматически; интеграция выполняется игровым кодом. |
| Audio | AudioEcsSystem автоматически обслуживает AudioSourceComponent/AudioListenerComponent в Runtime.Update; стандартный Desktop Host использует OpenAL. | Один активный listener; форматные ограничения WAV PCM перечислены ниже. |
| Navigation / AI | Существуют grid/chunk maps, path queries и jobs, AISystem, scheduler, perception, memory, Behavior Trees и Utility AI. | Отсутствует стандартная связь с Tilemap/World и автоматическая регистрация AI в EngineRuntime. Текущий AStarPathfinder задаёт приоритет очереди как накопленную стоимость пути (Dijkstra-style), без heuristic term. |
| Зависимости Engine.Runtime | Runtime исходники используют типы Engine.Graphics.2D и Engine.Particles. | В текущем Engine.Runtime.csproj явные ProjectReference на эти проекты не обнаружены. Это статическое несоответствие требует отдельной проверки сборкой; в рамках аудита build не запускался и build failure не объявляется подтверждённым. |

Наличие тестовых файлов по перечисленным областям не означает, что весь набор был запущен в рамках этого аудита. Детальные пути к исходникам и тестам, а также оставшиеся сквозные вопросы приведены в отчёте 05-2D-ENGINE.md.


## Результаты аудита 3D Engine (2026-11-27)

Статический аудит исходников, project references, полного дерева файлов и тестовых файлов; сборка, тесты и ручной запуск 3D preview в этом проходе не выполнялись. Полный отчёт: [06-3D-ENGINE.md](../audits/06-3D-ENGINE.md).

| Область | Фактическое состояние | Ограничения / границы |
|---|---|---|
| Mesh и 3D rendering | `MeshData`, базовые примитивы, `MeshRenderer3D`, `MeshRenderSystem3D`, `DrawMeshCommand`, OpenGL mesh manager/renderer и dispatch path присутствуют. `Game.Sandbox` вручную собирает 3D preview. | Нет model asset importer/loader; 3D renderer не подключён к стандартному EngineRuntime и вручную запускается в Sandbox. |
| Material и lighting | `Material3D` передаёт BaseColor и ambient/diffuse strength; `SceneLighting3D` поддерживает directional light и до четырёх point lights. | Не обнаружены PBR параметры, material texture maps и shadow map workflow. |
| Camera3D | Backend-independent `Camera3D` и `Camera3DController` реализованы и имеют unit tests. | `EngineRuntimeServices` предоставляет только `Camera2D`; стандартная runtime camera integration отсутствует. |
| Transform 3D | Float/fixed components, parent links и обе hierarchy systems существуют; отдельные тесты покрывают иерархию и преобразования. | Standard Runtime запускает 2D hierarchy; 3D системы вызываются вручную. Built-in 3D transform serializers не обнаружены. |
| Physics 3D | Есть bodies, colliders, Sphere/Box/Capsule/Plane shapes, bounds/proxy, settings и pairwise `CollisionDetector3D`. | Нет PhysicsSystem3D/solver/response, broad-phase implementation, queries, joints и Runtime FixedUpdate integration. Detector обрабатывает лишь часть shape pairs. |
| Animation 3D | Generic AnimationClip/track/player/binding поддерживает применение типизированных значений через callback. | Нет skeleton/bones, skinning, inverse bind matrices и готового ECS binding workflow для skeletal animation. |
| Model import и Content | В mesh API есть CPU geometry и GPU handles. | В текущем tree не обнаружены model formats/importer или model content loader; произвольная модель не проходит готовый Content workflow. |
| Serialization | Стандартная сериализация содержит 2D-компоненты и 2D physics serializers. | Built-in serializers для 3D transforms, mesh renderer и PhysicsBody3D/Collider3D не обнаружены; scene round-trip 3D не обеспечен стандартным набором. |
| Editor | Стандартный Editor имеет 2D viewport/authoring workflow. | Нет 3D Scene View, mesh/model/material authoring, 3D gizmos и прямой зависимости Editor проектов от Graphics3D. |

Тестовые исходники найдены для Camera3D/controller, mesh data/primitives/resources, material, render pass, 3D Transform hierarchy, PhysicsBody3D и PhysicsShape3D. В просмотренном наборе не обнаружены интеграционные тесты полного OpenGL draw path, MeshRenderSystem3D, model import, 3D serialization, 3D Editor, Physics3D solver или CollisionDetector3D. Наличие файлов не означает запуск тестов в рамках этого аудита.


## Результаты аудита Developer Tools (2026-11-27)

Статический аудит исходников, связей Runtime/Host/Editor, benchmark CLI и тестовых файлов; сборка, тесты и benchmark-сценарии в этом проходе не запускались. Полный отчёт: [07-DEVELOPER-TOOLS.md](../audits/07-DEVELOPER-TOOLS.md).

| Область | Фактическое состояние | Ограничения / границы |
|---|---|---|
| Diagnostics / Console | Structured diagnostics, console sinks, runtime commands, message history и Editor Console с фильтрами/поиском. Desktop Host подключает pause/resume/step. | Runtime overlay создаётся приложением вручную; DebugConsole держит до 5000 сообщений по умолчанию, DiagnosticCollector — обычный список без лимита. |
| ECS Inspection | Есть ECS WorldInspector, runtime-команды `entities`/`inspect` и Editor Inspector. | Runtime-команды выводят текстовое описание, не предоставляют live watch или интерактивное редактирование значений. |
| Validation | Standard Runtime регистрирует WorldValidator и PhysicsValidator; `validate` запускает ValidationService. | Команда выводит только итог/число проблем, не перечисляя issue details. ContentValidator существует, но не регистрируется стандартным Runtime; PhysicsValidator проверяет 2D. |
| CPU Profiling | SchedulerProfiler измеряет ECS systems; FrameTimingProfiler собирает до 1024 samples, фазы Update/FixedUpdate/Render/EndFrame и статистику Avg/Min/Max/P95/P99. Команда `profile` управляет capture и отчётом. | EndFrame измеряет CPU-время вызова graphics device; GPU timestamp profiling не обнаружен. |
| Debug Visualization | Есть 2D DebugDrawList/renderer и PhysicsDebugVisualizer для 2D bodies/colliders/velocity. | RenderDebugVisualization не вызывается базовым EngineGame автоматически; нет 3D physics visualization. |
| Frame Debugger | — | Отдельный пользовательский per-frame capture/inspection инструмент не обнаружен. |
| Benchmarks | Standalone CLI покрывает ECS/Runtime, 2D Physics, Graphics Window, Tilemap и Transform workloads; измеряет timing, allocations, GC и managed memory delta. | Нет встроенного baseline/regression workflow, Editor integration или найденных benchmark tests; отдельный 3D mesh benchmark не обнаружен. |

Найденные тестовые исходники покрывают diagnostics/metrics, Profiler/FrameTimingProfiler, ValidationService/WorldValidator/PhysicsValidator, Runtime profiling lifecycle и Editor diagnostics/exception formatting. В просмотренном дереве не обнаружены отдельные тесты для DebugConsole/Overlay, DebugVisualization, ContentValidator или benchmark regression. Наличие файлов не означает запуск тестов в рамках этого аудита.

## Результаты аудита Build и Platforms (2026-11-27)

Статический аудит создания проектов, Runtime Builder, Editor process workflow, project files, CI и distribution workflow. Сборка, тесты и запуск приложений в рамках аудита не выполнялись. Полный отчёт: [08-BUILD-AND-PLATFORMS.md](../audits/08-BUILD-AND-PLATFORMS.md).

| Область | Фактическое состояние | Ограничения / границы |
|---|---|---|
| Создание проекта | `ProjectCreationService` создаёт обычный .NET 8 C# проект с локальными ссылками на Engine DLL, каталогом Engine, Assets, manifest, Program.cs и GameMain.cs. | Поддерживается только шаблон `empty`. Генерируемый проект задаёт `PlatformTarget=x64`; Engine DLL копируются в проект и не имеют отдельного Engine version field в manifest. |
| Runtime Builder | Публикует фиксированный набор исходных проектов под `win-x64`, собирает DLL в staging-каталог и устанавливает его с backup/rollback. | Списки исходных проектов и обязательных DLL заданы вручную. `runtime verify` проверяет присутствие DLL, но не целостность, ABI или версии. Штатный pipeline framework-dependent. |
| Play / Stop / Restart | Editor запускает игру отдельным процессом через `dotnet run`; Hot Reload использует `dotnet watch`. Тесты покрывают сборку, исправление ошибки компиляции, повторный запуск и остановку дерева процессов. | Для Play/Hot Reload нужен .NET 8 SDK. Одна лишь среда .NET Desktop Runtime позволяет запустить Editor, но не собрать игровой проект через эти команды. |
| Assets и native files | Генерируемый .csproj копирует `Assets/**/*`, manifest и native DLL из Engine в output и publish. | Наличие MSBuild правил не заменяет проверку реального запуска и загрузки ресурсов из распакованной опубликованной игры. |
| Startup Scene | Manifest и GameProject поддерживают относительный путь startupScene и проверку пути. | Helper создания пустой сцены в ProjectCreationService не вызывается; Editor Play и generated Program не загружают указанную сцену. Подробности — аудит 03. |
| Distribution | Ручной GitHub Actions workflow публикует Editor, Runtime и Game.Sandbox под Windows x64, проверяет ZIP и обязательные файлы. Успешный запуск 2026-11-27 подтверждён на commit `1041f68`. | Проверка архива не запускает приложения и не выполняет create/build/run пользовательского проекта. Этот workflow запускался не на текущем commit аудита. |
| CI | Workflow build/test выполняется на `windows-latest` с .NET 8 SDK. | Нет матрицы Linux/macOS/ARM64. Последний найденный успешный master run build/test — 2026-10-29, commit `3491040`; текущий master им не покрыт. |

### Матрица платформ и поставки

| Конфигурация | Статус |
|---|---|
| Windows x64 + .NET 8 framework-dependent Editor/Runtime/Game.Sandbox | Основная целевая конфигурация; подтверждается существующими workflow, но актуальность последнего успешного прогона относительно master ограничена |
| Linux x64 | Требует отдельной реализации/проверки host, native dependencies, Editor и packaging |
| macOS | Требует отдельной реализации/проверки host, native dependencies, Editor и packaging |
| ARM64 | Не проверено |
| Self-contained game/editor distribution | Не является текущим штатным pipeline; отдельная проверка не найдена |

Успешные workflow runs не следует автоматически переносить на текущий master: последний найденный distribution run использовал commit `1041f68`, а текущая точка аудита `c177111` находится на 37 коммитов впереди. Между состояниями менялись исходники и тесты, включая OpenGL rendering.

