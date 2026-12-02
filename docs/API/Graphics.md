# Engine.Graphics — Graphics API

Практическое руководство по общим графическим контрактам, управлению ресурсами, командам отрисовки и render pipeline.

## 1. Границы графической подсистемы

Базовые графические контракты находятся в проекте `Engine.Graphics`. Они предоставляют общий API для графического устройства и его ресурсов, не требуя использовать напрямую конкретный backend.

| Область | Основные типы |
|---|---|
| Графическое устройство | `IGraphicsDevice` |
| Высокоуровневая оболочка | `Engine.Graphics.IGraphics`, `Engine.Graphics.IGraphicsApplication` |
| Команды | `IRenderCommand` |
| Render pipeline | `RenderPipeline`, `RenderPass`, `RenderQueue`, `RenderState` |
| Текстуры | `ITextureManager`, `TextureData`, `TextureDescription`, `TextureHandle` |
| Буферы | `IGraphicsBufferManager`, `GraphicsBufferDescription`, `GraphicsBufferHandle` |
| Шейдеры | `IShaderManager`, `ShaderDescription`, `ShaderVariant`, `ShaderStageSource` |
| Render targets | `IRenderTargetManager`, `RenderTargetDescription`, `RenderTargetHandle` |
| Шрифты | `IFontManager`, `FontHandle`, `FontTextMetrics` |

### Пространства имён

Основные пространства имён:

- `Engine.Graphics` — `IGraphics` и `IGraphicsApplication`.
- глобальное пространство имён — текущий публичный интерфейс `IGraphicsDevice`.
- `Engine.Graphics.Commands` — `IRenderCommand` и графические команды.
- `Engine.Graphics.Rendering` — pipeline, passes, очередь, render state и render targets.
- `Engine.Graphics.Resources` — дескрипторы и менеджеры текстур, буферов, шейдеров и render targets.
- `Engine.Graphics.Fonts` — интерфейс шрифтов и метрики текста.

**Особенность текущего API:** `IGraphicsDevice` объявлен без namespace, хотя остальные основные контракты используют `Engine.Graphics` или вложенные пространства имён. Поэтому для его типа не существует `using Engine.Graphics`; это фактическое состояние исходника, а не рекомендуемый шаблон для новых типов.

## 2. Получение графического устройства

В стандартном desktop-приложении устройство предоставляется через `DesktopGameHostContext.Graphics`. Runtime также предоставляет тот же сервис через `EngineRuntimeServices.Graphics`.

~~~csharp
// context — DesktopGameHostContext.
IGraphicsDevice graphics = context.Graphics;
~~~

Само графическое устройство — интерфейс `IDisposable`. Оно объединяет менеджеры ресурсов, render pipeline и методы управления графическим кадром.

Основные свойства:

| Свойство | Назначение |
|---|---|
| `Textures` | Создание, проверка и уничтожение текстур |
| `Fonts` | Создание и использование шрифтов |
| `Buffers` | Управление vertex/index buffers |
| `Shaders` | Создание и управление shader resources |
| `RenderTargets` | Управление off-screen render targets |
| `Pipeline` | Последовательность render passes и post-processing |
| `RenderGraphExtensions` | Реестр расширений Render Graph |

Игровая логика должна использовать эти контракты и менеджеры. Конкретный backend выбирается конфигурацией host или приложения.

## 3. Жизненный цикл графического кадра

`IGraphicsDevice` предоставляет:

- `BeginFrame()` — начать накопление команд кадра;
- `Submit(IRenderCommand)` — передать команду отрисовки;
- `EndFrame()` — выполнить графический конвейер и завершить кадр.

Команды ставятся в очередь, а не исполняются непосредственно в момент вызова `Submit`.

При стандартном `DesktopGameHost` жизненным циклом графического кадра управляет host. Игровое приложение формирует команды на этапе рендеринга, но не должно повторно вызывать `BeginFrame` или `EndFrame` из собственного callback рендеринга.

У интерфейса также есть операции изменения размера:

~~~csharp
graphics.Resize(width, height);

graphics.Resize(
    logicalWidth,
    logicalHeight,
    framebufferWidth,
    framebufferHeight);
~~~

Первая перегрузка использует одинаковый размер для логической области и framebuffer. Вторая позволяет передать их отдельно, например когда размер framebuffer отличается от логического размера окна из-за масштабирования. Размеры должны соответствовать фактическому окну или поверхности вывода.

Устройство поддерживает `Submit(DrawWorldTextureData)` как дополнительную возможность. Стандартная реализация этого метода в интерфейсе выбрасывает `NotSupportedException`, если backend не переопределил его. Не считай прямую отправку world texture data обязательной возможностью любого `IGraphicsDevice`.

## 4. Render commands

Команда отрисовки реализует `IRenderCommand` из `Engine.Graphics.Commands` и предоставляет целочисленный `Layer`.

~~~csharp
using Engine.Graphics.Commands;

public interface IRenderCommand
{
    int Layer { get; }
}
~~~

`IGraphicsDevice.Submit` принимает такую команду. Фактическое исполнение выполняется позже render pipeline и зависит от того, поддерживает ли конкретный executor/backend данный тип команды.

### Слои

Стандартные значения `RenderLayers` находятся в `Engine.Graphics.Rendering`:

| Константа | Значение | Назначение |
|---|---:|---|
| `World` | 0 | Игровой мир |
| `Present` | 900 | Команды вывода промежуточного результата |
| `Ui` | 1000 | Пользовательский интерфейс |
| `Debug` | 2000 | Отладочная графика |
| `DebugText` | 2001 | Отладочный текст |

Слой является частью каждой команды. Он используется для маршрутизации команды в подходящие render passes и задаёт порядок внутри общей очереди.

### Порядок команд

`RenderQueue` сохраняет порядковый номер отправки. При сортировке команды располагаются:

1. по возрастанию `Layer`;
2. при одинаковом слое — в порядке отправки.

Это означает, что две команды одного слоя не переупорядочиваются по материалу или текстуре самой очередью. Специализированный renderer может выполнять собственную группировку до отправки команд, но базовый контракт очереди сохраняет layer/order.

## 5. RenderPipeline и RenderPass

`IGraphicsDevice.Pipeline` предоставляет экземпляр `RenderPipeline`. Pipeline содержит список проходов `Passes`, их количество `Count`, ревизию изменений `Revision` и цепочку `PostProcessing`.

### Добавление прохода

~~~csharp
using Engine.Graphics.Rendering;
using Engine.Graphics.Resources;

var customPass = new RenderPass(
    Name: "Custom",
    Target: RenderTargetHandle.Invalid,
    State: RenderState.Default2D,
    ClearColor: false,
    Layers: new RenderPassLayerRange(3000, 3099));

graphics.Pipeline.AddPass(customPass);
~~~

`RenderPass` — readonly record struct. Его основные поля:

| Поле | Назначение |
|---|---|
| `Name` | Имя прохода |
| `Target` | Render target; `RenderTargetHandle.Invalid` обозначает основную цель вывода |
| `State` | Состояние blending, depth, rasterizer и scissor |
| `ClearColor` | Нужно ли очищать color buffer при начале прохода |
| `Layers` | Включительный диапазон слоёв команд |

Дополнительные init-only свойства:

- `ClearDepth` — независимое управление очисткой depth buffer; по умолчанию наследует значение `ClearColor` для совместимости;
- `ContextData` — необязательные данные контекста прохода;
- `IsPostProcessSource` — пометка прохода, результат которого направляется в post-processing/presentation.

`RenderPassLayerRange(minimum, maximum)` требует, чтобы minimum не превышал maximum. `Contains(layer)` проверяет включение значения в диапазон. `RenderPassLayerRange.All` охватывает все значения `int`.

### Порядок проходов и очистка

`AddPass` добавляет проход в конец списка; существующие проходы автоматически не сортируются по имени или диапазону слоёв. Pipeline обрабатывает проходы в порядке списка. Перед выполнением соответствующего прохода очередь команд сортируется, а в каждый проход передаются только команды, чей слой попадает в его диапазон.

`Clear()` удаляет все зарегистрированные проходы и увеличивает `Revision`. Не вызывай его, если требуется сохранить стандартный pipeline backend.

Если post-processing включён, pipeline требует ровно один проход с `IsPostProcessSource = true`. Более одного такого прохода недопустимо; при включённой цепочке отсутствие source pass также приводит к исключению. Source pass требует executor, поддерживающий post-processing.

### RenderState

`RenderState` объединяет четыре группы настроек:

- `RenderBlendState` — смешивание цветов;
- `RenderDepthState` — depth test и связанные параметры depth;
- `RenderRasterizerState` — rasterizer/culling;
- `RenderScissorState` — scissor test.

Доступны `RenderState.Default` и `RenderState.Default2D`; в текущей реализации оба возвращают стандартное состояние. Для совместимости сохранён конструктор и свойства прежнего компактного API: `BlendMode`, `DepthTestEnabled` и `CullMode`. Для новой конфигурации предпочтительны полные state-структуры.

## 6. Текстуры

Текстура создаётся через `IGraphicsDevice.Textures`. Пользовательский код сохраняет `TextureHandle`, а не внутренний объект GPU.

~~~csharp
using Engine.Graphics.Resources;

byte[] pixels =
[
    255, 80, 30, 255
];

var data = new TextureData(
    width: 1,
    height: 1,
    format: TextureFormat.Rgba8,
    pixels: pixels);

TextureHandle texture = graphics.Textures.Create(data);
~~~

`TextureData` содержит `TextureDescription` и read-only view на пиксельные данные. Текущие форматы:

| Формат | Байтов на пиксель |
|---|---:|
| `TextureFormat.Rgba8` | 4 |
| `TextureFormat.Rgba16Float` | 8 |

Для `TextureData` длина pixel buffer должна точно совпадать с произведением ширины, высоты и числа байтов на пиксель. Неподдерживаемый формат или несовпадающий размер данных отклоняется.

`TextureDescription` задаёт ширину, высоту и формат. Также доступны:

- `Sampler` — необязательное описание фильтрации и wrap modes;
- `EffectiveSampler` — заданный sampler либо `TextureSamplerDescription.Default`;
- `ColorSpace` — `Linear` (по умолчанию) или `Srgb`;
- `GenerateMipmaps` — флаг создания mipmaps.

Alpha-канал всегда интерпретируется в linear space. Значение color space задаёт интерпретацию RGB.

По умолчанию sampler использует nearest filtering и clamp-to-edge для обеих осей. Другие режимы фильтрации и wrap выбираются через `TextureSamplerDescription`.

### Пустое хранилище и управление жизненным циклом

~~~csharp
TextureHandle targetTexture =
    graphics.Textures.Create(
        new TextureDescription(
            256,
            256,
            TextureFormat.Rgba8));

bool exists = graphics.Textures.Exists(targetTexture);
TextureDescription description =
    graphics.Textures.GetDescription(targetTexture);

graphics.Textures.Destroy(targetTexture);
~~~

`Create(TextureDescription)` создаёт хранилище текстуры без исходного массива пикселей. `GetDescription` возвращает описание действительного ресурса; для неизвестного handle backend может выбросить исключение. `TextureHandle.Invalid` — нулевой handle, `IsValid` возвращает false для него.

Уничтожай текстуру через тот же менеджер, который управляет ею. Не используй handle в новых командах после уничтожения ресурса.

## 7. Графические буферы

`IGraphicsDevice.Buffers` предоставляет менеджер для vertex и index buffers.

~~~csharp
using Engine.Graphics.Resources;

var description = new GraphicsBufferDescription(
    GraphicsBufferType.Vertex,
    sizeInBytes: 1024,
    GraphicsBufferUsage.Dynamic);

GraphicsBufferHandle buffer =
    graphics.Buffers.Create(description);

// Обновить данные с начала буфера.
graphics.Buffers.Update(buffer, vertexBytes);

// Освободить ресурс.
graphics.Buffers.Destroy(buffer);
~~~

`GraphicsBufferDescription` содержит:

- `Type`: `Vertex` или `Index`;
- `SizeInBytes`: положительный размер буфера;
- `Usage`: `Static`, `Dynamic` или `Stream`.

`Update(buffer, data, offsetInBytes)` записывает байты с заданного смещения; смещение по умолчанию равно нулю. Дополнительно менеджер предоставляет `Exists` и `GetDescription`.

`GraphicsBufferHandle` — value-type дескриптор; нулевое значение считается недействительным (`Invalid`). После `Destroy` не используй старый handle.

## 8. Шейдеры

Шейдеры создаются через `IGraphicsDevice.Shaders` из `ShaderDescription`.

~~~csharp
using Engine.Graphics.Resources;

var shader = graphics.Shaders.Create(
    new ShaderDescription(
        vertexSource,
        fragmentSource));
~~~

Совместимый двухстрочный конструктор создаёт GLSL-вариант с vertex и fragment stages. Более общий конструктор принимает один или несколько `ShaderVariant`.

`ShaderLanguage` содержит `Glsl` и `Hlsl`. Вариант шейдера содержит набор `ShaderStageSource` для следующих стадий:

- `Vertex`;
- `Fragment`;
- `Geometry`;
- `TessellationControl`;
- `TessellationEvaluation`;
- `Compute`.

Каждый stage source содержит непустой исходный код и entry point (по умолчанию `main`). Внутри варианта нельзя повторять одну и ту же стадию; в `ShaderDescription` нельзя повторять язык варианта.

`ShaderDescription.TryGetVariant` позволяет проверить наличие варианта для языка, а `GetVariant` возвращает его или выбрасывает `NotSupportedException`. Аналогичные методы `ShaderVariant.TryGetStage` и `GetStage` работают со стадиями.

Наличие GLSL и HLSL в модели данных не означает, что каждый backend поддерживает оба языка и все shader stages. Текущий `OpenGLShaderManager` выбирает только GLSL-вариант, требует vertex и fragment stages, отклоняет остальные стадии и требует entry point `main` для обеих стадий. HLSL-вариант, geometry/tessellation/compute stages и другие entry points этим менеджером не поддерживаются.

Менеджер шейдеров также предоставляет `Exists`, `GetDescription` и `Destroy`. Handle после уничтожения использовать нельзя.

## 9. Render Targets

Render target позволяет направлять результат прохода в off-screen цель вместо основной поверхности вывода. Менеджер доступен через `IGraphicsDevice.RenderTargets`.

~~~csharp
using Engine.Graphics.Resources;

var target = graphics.RenderTargets.Create(
    new RenderTargetDescription(512, 512));

// Получить цветовую текстуру для последующего использования.
TextureHandle colorTexture =
    graphics.RenderTargets.GetColorTexture(target);

// Изменить размер цели.
graphics.RenderTargets.Resize(target, 1024, 1024);

// Когда цель больше не нужна:
graphics.RenderTargets.Destroy(target);
~~~

Основные операции менеджера:

- `Create(RenderTargetDescription)`;
- `Exists(RenderTargetHandle)`;
- `GetDescription(RenderTargetHandle)`;
- `GetColorTexture(RenderTargetHandle)`;
- `Resize(RenderTargetHandle, width, height)`;
- `Destroy(RenderTargetHandle)`.

Создание render target не направляет отрисовку в него автоматически. Укажи его handle в `RenderPass.Target`, чтобы проход использовал эту цель.

Цветовая текстура принадлежит render target manager. Не уничтожай её отдельно через `Textures.Destroy`, пока ею владеет render target. Уничтожай сам render target через `RenderTargets.Destroy`.

`RenderTargetHandle.Invalid` обозначает основную поверхность вывода, а не пользовательскую off-screen цель.

## 10. Шрифты

`IGraphicsDevice.Fonts` предоставляет `IFontManager`. Менеджер содержит `DefaultFont` и операции создания, проверки, получения метрик и уничтожения шрифтов.

~~~csharp
using Engine.Graphics.Fonts;

FontHandle font = graphics.Fonts.DefaultFont;

FontTextMetrics metrics =
    graphics.Fonts.MeasureText(
        font,
        "Hello, VibeEngine2");
~~~

`FontTextMetrics` содержит:

- `Width` и `Height`;
- `Ascent` и `Descent`;
- `LineHeight`.

Для собственного шрифта используется `Create(ReadOnlyMemory<byte>, FontDescription)`. Для доступа к данным глифа доступны `GetGlyph`, `GetKerning` и `GetMetrics`. Менеджер предоставляет `Exists` и `Destroy`.

Не уничтожай `DefaultFont`, если он является общим ресурсом менеджера. Для созданных приложением шрифтов освобождай ресурсы через тот же `IFontManager`.

## 11. Backend и границы поддержки

Контракты `Engine.Graphics` отделяют запросы приложения от конкретных графических вызовов. Реальный набор возможностей определяется backend и его render pass executor.

В текущем репозитории:

- `Engine.Graphics.OpenGL` содержит OpenGL backend и реализацию графического устройства, ресурсов и исполнения render passes;
- конкретный `OpenGLGraphicsDevice` дополнительно предоставляет `Meshes` через `IMeshManager`, но это свойство не входит в общий `IGraphicsDevice` и не является гарантированной возможностью произвольного backend;
- стандартная desktop-композиция использует OpenGL backend через Silk.NET provider;
- общие интерфейсы графики не гарантируют одинаковую поддержку всех shader languages, stages, форматов, прямой world texture submission или расширений Render Graph.

Не смешивай общие контракты с реализацией OpenGL. Зависимость от классов и API OpenGL оправдана только в backend-специфическом коде.

Проект `Engine.Graphics.2D` (namespace `Engine.Graphics2D`) содержит более высокоуровневые механизмы 2D-отрисовки, включая спрайты, частицы и tilemaps. Этот документ описывает нижележащий общий Graphics API; практическое использование SpriteRenderer, ECS sprite rendering, TilemapRenderer и ParticleRenderer описано в отдельном [Graphics2D API](Graphics2D.md).

3D-структуры и команды расположены в отдельных графических проектах. Наличие общих ресурсов, 3D-команд или шейдерных стадий само по себе не подтверждает завершённость универсального 3D rendering workflow.

## 12. Владение ресурсами и практические правила

1. Создавай ресурсы через менеджер соответствующего `IGraphicsDevice`.
2. Освобождай их через тот же менеджер: `Textures.Destroy`, `Buffers.Destroy`, `Shaders.Destroy`, `RenderTargets.Destroy`, `Fonts.Destroy`.
3. Не используй дескрипторы после уничтожения ресурса.
4. Не уничтожай цветовую текстуру отдельно, если она принадлежит render target.
5. Не вызывай `BeginFrame` и `EndFrame` внутри стандартного callback приложения на `DesktopGameHost`.
6. Учитывай слой команды и диапазон слоёв render pass: команда должна попасть в проход, который её обрабатывает.
7. Проверяй возможности backend до использования нестандартного shader language, stage или специализированной команды.
8. Не считай наличие интерфейса в общем API доказательством поддержки всех его режимов каждым backend.

## 13. Связанные документы

- [Camera API](Camera.md) — 2D/3D-камеры, viewport и преобразование координат.
- [Input API](Input.md) — ввод, pointer и текстовые события.
- [Graphics System](../GRAPHICS.md) — архитектурное описание графики, Render Graph, проходы и результаты аудита.
- [Core API](Core.md) — базовые типы математики и игровой цикл.
- [Content API](Content.md) — источники ассетов, typed loaders, кэширование и владение данными ресурсов.
