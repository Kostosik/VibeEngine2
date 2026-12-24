# Graphics System — VibeEngine2

**Дата актуализации документа:** 22 декабря 2026 года  
**Ревизия исходной исторической сверки (27 ноября 2026 года):** `master`, commit `c56263d`  
**Назначение:** описать архитектуру графической системы и границы ответственности; актуализация документации не подтверждает реализацию на новой ревизии.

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

Исторический результат ручной проверки и её ограничения: [отчёт Graphics](../reports/GRAPHICS_VERIFICATION_HISTORY.md#цветовое-пространство-финального-вывода).

## 13. Производительность

Текущие механизмы оптимизации:

- сортировка Render Queue;
- Texture Batching;
- повторное использование временных Render Targets;
- кэширование OpenGL Render State;
- Camera Culling;
- предварительно выделенные массивы вершин в Texture Renderer.

В исходном архитектурном описании `OpenGLTextureRenderer` зафиксированы следующие размеры пакета (не перепроверены при реорганизации документации):

| Параметр | Значение |
|---|---:|
| Максимальное количество спрайтов | 1024 |
| Максимальное количество текстур | 16 |

Texture Renderer объединяет несколько команд в пакет и отправляет их на GPU при необходимости Flush.

Существующие CPU-бенчмарки позволяют оценивать формирование команд и некоторые расходы managed memory.

Они не заменяют измерения реальной производительности GPU.

## 14. Проверки и ограничения

Результаты локального аудита Render Graph и ручной проверки sRGB сохранены в [отчёте Graphics](../reports/GRAPHICS_VERIFICATION_HISTORY.md). Для публичных контрактов см. [Graphics API](../API/Graphics.md), для подтверждённых сценариев — [матрицу поддержки](../SUPPORT_MATRIX.md).

### Оставшиеся области проверки

Перечень перенесён из исторического аудита от 27.11.2026. Это вопросы для целевой проверки при изменениях, а не подтверждённые дефекты или новые обязательные задачи ROADMAP. Их актуальность на текущей ревизии отдельно не проверялась.

- Координатные пространства: logical window size, framebuffer, viewport, DPI, размеры и resize окна и render targets, zoom и движение камеры.
- Взаимодействие проходов: World/UI/Debug, post processing, расширения Render Graph, переключение targets, сохранение состояния, сочетание 2D/3D.
- 2D Lighting: normal buffer, sprite materials, normal transform, камера, разные размеры targets и сочетание normal mapping с другими проходами.
- Ресурсы: текстуры, targets, resize, transient resources, повторное использование, mesh/buffer и освобождение при ошибках.
- OpenGL state: blending, depth test/write, scissor, culling, переключение и восстановление после fullscreen passes, инвалидация кэша.
- Производительность: draw calls, flush, переключения текстур, программ и состояний, CPU/GPU time, managed allocations, масштабирование количества спрайтов и проходов. Исторический TilemapRenderingBenchmark измерял формирование команд и managed allocations без GPU.

Плановые направления: [общий ROADMAP](../roadmaps/README.md) (2D rendering, diagnostics и profiling), [WEB](../roadmaps/WEB.md) (браузерные capabilities и resize/DPI), [CONTENT](../roadmaps/CONTENT.md) (владение и зависимости ресурсов). Браузерные проверки не заменяют проверку Desktop Graphics.

## 17. Принцип развития

Развитие системы должно основываться на реальных требованиях и выявленных проблемах.

Не следует добавлять архитектурные слои или усложнять существующие механизмы исключительно ради абстракций.

Существующие графические возможности необходимо сохранять и проверять при изменениях.

**Этот документ описывает архитектуру графической системы VibeEngine2. Он не является заявлением о полной поддержке всех возможностей графического API.**


## Общая подсистема шрифтов

`Engine.Graphics.Fonts` — отдельный проект реализации FontManager, зависящий от Engine.Graphics и Engine.Core; StbTrueTypeSharp изолирован в нём. OpenGL и WebGL используют общий менеджер через ITextureManager, сохраняя собственный GPU rendering. IFontManager, TextGlyphLayout и PositionedGlyph находятся в Engine.Graphics. UI зависит от общих контрактов, а не от растеризатора. Менеджер владеет атласами и font info, но не самим ITextureManager; освобождается до texture manager. Ограничения и проверенный сценарий: [WEB-UI-02](../roadmaps/WEB.md).
