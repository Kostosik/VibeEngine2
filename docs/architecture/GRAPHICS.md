# Graphics System — VibeEngine2

**Состояние документа:** 27 ноября 2026 года  
**Проверенная версия исходников перед обновлением документа:** `master`, commit `c56263d`  
**Назначение:** зафиксировать текущие возможности графической системы, её архитектуру и области, требующие дополнительной проверки.

---

## 1. Общая архитектура

Графическая система VibeEngine2 разделена на несколько проектов:

| Проект | Ответственность |
|---|---|
| `Engine.Graphics` | Общие графические контракты, команды, ресурсы и Render Pipeline |
| `Engine.Graphics.2D` | 2D-отрисовка, спрайты, тайловые карты и частицы |
| `Engine.Graphics.OpenGL` | Реализация графического backend через OpenGL |
| `Engine.Graphics3D` | 3D-графические команды, ресурсы и освещение |
| `Engine.Camera` | Камера и координатные преобразования |

Основной принцип: общие графические контракты не должны зависеть от конкретной реализации графического API.

Текущая стандартная реализация desktop-графики — OpenGL через Silk.NET.

## 2. Graphics API

Общие контракты `Engine.Graphics` образуют границу между приложением и графическим backend. Приложение отправляет команды графическому устройству, а не выполняет OpenGL-операции непосредственно. Устройство связывает жизненный цикл кадра, очередь команд, pipeline и менеджеры ресурсов.

Публичные типы, получение устройства, операции кадра и ограничения backend описаны в [Graphics API, разделы 1–3](../API/Graphics.md#1-границы-графической-подсистемы).

## 3. Render Queue

`RenderQueue` отделяет формирование команд от их исполнения. Очередь накапливает команды кадра и очищается между кадрами. Стабильный порядок по слоям и порядку отправки позволяет сохранить ожидаемую последовательность отрисовки независимо от источника команд.

Контракт сортировки, стандартные слои и отправка world texture data описаны в [Graphics API, разделы 3–4](../API/Graphics.md#3-жизненный-цикл-графического-кадра). Поддержка прямой отправки world texture data зависит от backend.

## 4. Render Pipeline

Render Pipeline задаёт конфигурацию графических проходов: маршрутизацию команд, цели вывода, состояние проходов и источник постобработки. Это уровень описания кадра, отделённый от механизма его исполнения.

Для стандартной 2D-конфигурации предусмотрены:

- World;
- UI;
- Debug;
- Present.

World Pass является источником изображения для Post Processing.

Параметры проходов, диапазоны слоёв, независимая очистка color/depth, Context Data и правила конфигурации описаны в [Graphics API — RenderPipeline и RenderPass](../API/Graphics.md#5-renderpipeline-и-renderpass).

## 5. Render Graph

В описанном OpenGL backend выполнение кадров организовано через Render Graph. Ответственность разделена между тремя этапами:

| Компонент | Ответственность |
|---|---|
| `RenderPipelineGraphBuilder` | Преобразует конфигурацию Render Pipeline в граф выполнения |
| `RenderGraphCompiler` | Проверяет структуру и зависимости ресурсов, строит топологический порядок и оптимизированный план с учётом проходов, влияющих на результат |
| `RenderGraphExecutor` | Исполняет скомпилированный граф и управляет временем жизни временных ресурсов |

Граф связывает проходы через зависимости чтения и записи ресурсов. Временные цели переиспользуются через пул executor; импортированные цели и backbuffer не передают графу владение внешними ресурсами. Transient outputs могут переживать отдельное исполнение графа в составе результата, но не жизненный цикл executor.

Расширения подключаются через `IRenderGraphExtensionRegistry`, позволяя дополнять граф без непосредственного изменения backend приложением.

Декларация ресурсов, ограничение одного цветового выхода, правила компиляции, точные контракты владения и освобождения `RenderGraphExecutionResult` / `RenderGraphExecutor`, а также регистрация расширений описаны в [Graphics API — RenderGraph и расширения графа](../API/Graphics.md#6-rendergraph-и-расширения-графа).

## 6. Post Processing

Для постобработки предусмотрена `PostProcessChain`.

Поддерживаются:

- подключение графических эффектов;
- включение и отключение эффектов;
- выполнение fullscreen passes;
- использование пользовательских шейдеров;
- последовательная обработка результата;
- Ping-Pong Render Targets.

Результат World Pass передаётся на обработку, после чего выполняется презентация изображения.

## 7. Графические ресурсы

Менеджеры ресурсов отделяют публичные handles и описания от объектов конкретного backend. Правила создания, использования и освобождения ресурсов описаны в [Graphics API](../API/Graphics.md#13-владение-ресурсами-и-практические-правила).

### Textures

Загрузка изображений относится к Content Pipeline, а создание GPU-текстур — к графическому менеджеру. В исходном описании загрузчика зафиксированы PNG, JPG / JPEG, BMP и TGA с преобразованием данных в RGBA8. Это не перечень всех форматов GPU-текстур.

Публичные форматы, color space, фильтрация и адресация описаны в [Graphics API — Текстуры](../API/Graphics.md#7-текстуры).

### Render Targets

Render Target Manager управляет связанными Framebuffer, текстурами и Depth Buffer. Цветовая текстура является частью ресурса render target, а не самостоятельным ресурсом приложения.

Операции и правила владения описаны в [Graphics API — Render Targets](../API/Graphics.md#10-render-targets).

### Shaders

Менеджер backend отвечает за компиляцию и связывание shader programs, их жизненный цикл и разрешение handles. Общие описания шейдеров не гарантируют поддержку всех языков и стадий конкретным backend.

Контракты и ограничения OpenGL Shader Manager описаны в [Graphics API — Шейдеры](../API/Graphics.md#9-шейдеры).

### Buffers

Graphics Buffer Manager управляет GPU-хранилищем vertex и index buffers. Публичные операции и жизненный цикл описаны в [Graphics API — Графические буферы](../API/Graphics.md#8-графические-буферы).

### Meshes

В `Engine.Graphics3D` и OpenGL backend предусмотрены:

- Mesh Data;
- Mesh Handles;
- создание Mesh;
- Vertex Layout;
- Vertex Array Objects;
- индексированная отрисовка.

## 8. 2D Rendering

2D renderer-ы используют общий Graphics API и очередь команд, не создавая отдельный графический pipeline. SpriteRenderer, TilemapRenderer и renderer частиц отвечают за визуализацию, а ECS, World Transform, Content и Runtime предоставляют данные и организуют их использование.

SpriteRenderSystem связывает SpriteComponent и SpriteMaterialComponent с WorldTransform2D и ресурсами текстур. Позиция WorldTransform2D задаёт центр спрайта; при формировании команды она преобразуется в верхний левый угол. Это отличается от непосредственного вызова SpriteRenderer.DrawWorld, принимающего верхний левый угол.

Подробные контракты спрайтов, размеров, вращения, отражения UV, слоёв и camera culling описаны в [Graphics2D API — Sprite и SpriteRenderer](../API/Graphics2D.md#2-sprite-и-spriterenderer) и [ECS SpriteRenderSystem и Runtime](../API/Graphics2D.md#5-ecs-spriterendersystem-и-runtime). Порядок взаимодействия renderer-ов описан в [порядке Runtime-отрисовки](../API/Graphics2D.md#10-порядок-runtime-отрисовки).

## 9. Normal Mapping и Lighting

Материалы спрайтов передают графическим командам albedo и дополнительные каналы normal/emission. SpriteRenderSystem разрешает пути ресурсов и формирует команды с данными материала. Публичные параметры и требования к текстурам описаны в [Graphics2D API — SpriteMaterial](../API/Graphics2D.md#3-spritematerial-albedo-normal-и-emission).

В OpenGL backend `OpenGLNormalBufferRenderer2D` отвечает за отрисовку normal maps в отдельном Normal Buffer Pass. При этом учитываются Normal Transform, сила Normal Mapping, преобразования камеры, вращение и отражения.

Модель вкладов освещения отделена от GPU-исполнения: providers собирают данные, LightingCore2D группирует вклады по каналам, а LightingRenderGraphExtension2D интегрирует normal buffer, lighting channels и composite pass после World Pass. Composite output становится источником последующей постобработки.

Контракты providers, подключение расширения, владение шейдерами и ограничения встроенных renderer-ов описаны в [Graphics2D API — 2D Lighting](../API/Graphics2D.md#4-2d-lighting). Наличие канала в модели освещения не означает поддержку его вкладов встроенным renderer.

## 10. 3D Graphics

В `Engine.Graphics3D` реализованы графические механизмы для 3D:

- Mesh;
- Mesh Rendering;
- Model, View и Projection matrices;
- Material3D;
- Point Lights;
- Directional Lights;
- 3D Render Pass.

В OpenGL backend существует `OpenGLMeshRenderer`.

В `Game.Sandbox` имеется отдельный 3D Preview workflow, используемый для проверки взаимодействия графических компонентов.

Наличие этих механизмов не означает подтверждённую готовность универсального 3D-рендера для всех игровых сценариев.

## 11. Render State

`RenderState` описывает состояние прохода независимо от backend: blending, depth test/write/function, culling, polygon mode/offset и scissor test.

`OpenGLRenderState` хранит текущее состояние и применяет только необходимые изменения, когда его кэш актуален. Также предусмотрена инвалидация кэша состояния.

Публичная конфигурация описана в [Graphics API — RenderState](../API/Graphics.md#renderstate).

## 12. OpenGL Rendering

В OpenGL backend реализованы специализированные компоненты:

- `OpenGLTextureRenderer`;
- `OpenGLDebugRenderer`;
- `OpenGLFontRenderer`;
- `OpenGLNormalBufferRenderer2D`;
- `OpenGLMeshRenderer`;
- `OpenGLRenderCommandDispatcher`;
- `OpenGLRenderPassExecutor`;
- `OpenGLFullscreenRenderer`.

`OpenGLRenderCommandDispatcher` выбирает соответствующий renderer и управляет его переключением.

`OpenGLRenderPassExecutor` отвечает за Framebuffer, Viewport, Render State и исполнение проходов.

### 12.1. Цветовое пространство финального вывода

В стандартном OpenGL pipeline промежуточный presentation target имеет формат RGBA8 с `ColorSpace = Srgb`. При включённом `GL_FRAMEBUFFER_SRGB` запись в sRGB attachment кодирует линейный RGB, а выборка sRGB-текстуры декодирует RGB обратно в linear. Alpha не подвергается sRGB-преобразованию.

Финальный `PresentFragmentShader` самостоятельно преобразует Linear RGB в sRGB. Поэтому `OpenGLRenderPassExecutor.ExecutePresent()` временно отключает `GL_FRAMEBUFFER_SRGB` при выводе в backbuffer окна и восстанавливает исходное состояние в `finally`. Это предотвращает повторное кодирование независимо от цветовой кодировки framebuffer окна. Промежуточные проходы сохраняют прежнее поведение; публичный Graphics API и палитра UI не меняются.

**Проверка 21 декабря 2026 года:** пользователь подтвердил устранение выцветшей палитры и нормальное отображение после окончательного исправления на Windows 10 / GeForce RTX 4070 SUPER. Проверка актуальной сборки на Intel отложена; отдельные GPU-тесты и автоматические регрессионные проверки в рамках этого исправления не запускались.

## 13. Производительность

Текущие механизмы оптимизации:

- сортировка Render Queue;
- Texture Batching;
- повторное использование временных Render Targets;
- кэширование OpenGL Render State;
- Camera Culling;
- предварительно выделенные массивы вершин в Texture Renderer.

В `OpenGLTextureRenderer` предусмотрены следующие размеры пакета:

| Параметр | Значение |
|---|---:|
| Максимальное количество спрайтов | 1024 |
| Максимальное количество текстур | 16 |

Texture Renderer объединяет несколько команд в пакет и отправляет их на GPU при необходимости Flush.

Существующие CPU-бенчмарки позволяют оценивать формирование команд и некоторые расходы managed memory.

Они не заменяют измерения реальной производительности GPU.

## 14. Тестирование

Существуют автоматические тесты следующих областей:

| Тесты | Проверяемая область |
|---|---|
| `CameraTests` | Camera, Viewport, Zoom и координатные преобразования |
| `SpriteRenderSystemTests` | ECS-спрайты, материалы, вращение и масштабирование |
| `RenderQueueTests` | Порядок выполнения команд |
| `RenderPipelineTests` | Проходы, слои, порядок и Post Processing |
| `RenderGraphCompilerTests` | Проверка структуры графа, зависимостей и допустимости операций с ресурсами |
| `RenderGraphExecutorTests` | Выполнение проходов, разрешение ресурсов и жизненный цикл transient targets |
| `RenderPipelineGraphBuilderTests` | Преобразование Render Pipeline в Render Graph |
| `SceneRenderingIntegrationTests` | Восстановление сцены и отрисовка спрайтов |

Также существуют тесты Content Pipeline для загрузки TileSet и Tilemap.

`Engine.Benchmarks` содержит отдельный бенчмарк Tilemap Rendering.

Текущий `TilemapRenderingBenchmark` измеряет формирование команд и managed allocations без использования GPU.

Наличие теста подтверждает только покрытые им сценарии.

## 15. Области дополнительной проверки

Следующие области требуют отдельной системной проверки.

### 15.1. Координатные пространства и размеры

- Logical Window Size;
- Framebuffer Size;
- Viewport;
- разные размеры Render Targets;
- DPI Scaling;
- изменение размеров окна;
- изменение размеров Render Target;
- Camera Zoom и Camera Movement.

### 15.2. Взаимодействие Render Passes

- последовательность World, UI и Debug;
- Post Processing;
- Render Graph Extensions;
- переключение Render Targets;
- сохранение графического состояния;
- взаимодействие 2D и 3D проходов.

### 15.3. 2D Lighting

- Normal Buffer;
- Sprite Materials;
- Normal Transform;
- взаимодействие Camera и Normal Buffer;
- разные размеры Render Targets;
- сочетание Normal Mapping и других графических проходов.

### 15.4. Управление ресурсами

- жизненный цикл текстур;
- жизненный цикл Render Targets;
- Resize;
- освобождение временных ресурсов;
- повторное использование ресурсов;
- управление Mesh и Buffer;
- освобождение ресурсов при ошибках выполнения.

### 15.5. OpenGL State

- Blending;
- Depth Test;
- Depth Write;
- Scissor;
- Culling;
- переключение состояний;
- восстановление состояния после fullscreen passes;
- инвалидация кэша.

### 15.6. Производительность

- фактическое количество Draw Calls;
- количество Flush;
- переключение текстур;
- переключение Shader Programs;
- количество переключений Render State;
- CPU-время выполнения Render Graph;
- GPU-время выполнения кадра;
- managed allocations;
- поведение при большом количестве спрайтов и Render Passes.

---

### 15.7. Результаты пройденных этапов аудита Render Graph

В рамках аудита Render Graph отдельно проверены следующие сценарии.

| Область | Проверка | Статус |
|---|---|---|
| Transient resource и Load | Запрещено загружать transient resource через `Load` до появления содержимого. Проверка уже присутствует в `RenderGraphBuilder.ValidateDeclarations()`; локально выровнено ожидание теста с фактическим сообщением об ошибке | Проверено, тест зелёный |
| Независимая очистка Color и Depth | `ClearDepth` отделён от `ClearColor` и передаётся через Render Pipeline и Render Graph независимо. Значение по умолчанию сохраняет прежнее поведение: `ClearDepth = ClearColor` | Локально реализовано и проверено |
| Наличие Depth Attachment | Компилятор отклоняет проход, который объявляет Depth Attachment для ресурса без depth buffer в descriptor | Локально реализовано и проверено |
| Содержимое Depth после DontCare | Для импортированного ресурса запрещена последующая загрузка depth-содержимого после `StoreAction.DontCare` | Локально реализовано и проверено |
| Pass без Color Output | Side-effect pass может выполнить callback без открытия Render Pass; для прохода с Color Output вызов `End()` гарантирован после успешного `Begin()`, в том числе при исключении во время выполнения | Проверено тестами |
| Владение transient outputs | Результат удерживает output target как lease в пуле исполнителя. `RenderGraphExecutionResult.Dispose()` возвращает lease в пул; `RenderGraphExecutor.Dispose()` уничтожает все targets пула, включая ещё удерживаемые результатами | Подтверждено существующими тестами |

Все соответствующие проверки, выполненные в локальной рабочей версии, прошли успешно.

**Важно о состоянии Git:** на момент этой сверки опубликованный `master` находился на `c56263d`. Проверки независимой очистки Color/Depth, наличия Depth Attachment и перехода depth-содержимого через `DontCare` были выполнены в локальной рабочей версии и ещё не представлены в этом коммите. Эта запись фиксирует результаты аудита и локального тестирования, а не утверждает, что все перечисленные изменения уже опубликованы в `master`.

---

## 16. Критерии завершения аудита

Аудит графической системы считается завершённым после:

1. Проверки архитектурных границ между Graphics, Graphics2D и OpenGL.
2. Проверки взаимодействия Render Pipeline и Render Graph.
3. Проверки управления ресурсами.
4. Проверки основных графических проходов.
5. Проверки взаимодействия 2D Rendering и Lighting.
6. Проверки графических состояний.
7. Оценки производительности на основании измерений.
8. Фиксации оставшихся ограничений и непроверенных сценариев.

## 17. Принцип развития

Развитие системы должно основываться на реальных требованиях и выявленных проблемах.

Не следует добавлять архитектурные слои или усложнять существующие механизмы исключительно ради абстракций.

Существующие графические возможности необходимо сохранять и проверять при изменениях.

**Этот документ описывает текущее состояние графической системы VibeEngine2 и границы проведённого аудита. Он не является заявлением о полной поддержке всех возможностей графического API.**
