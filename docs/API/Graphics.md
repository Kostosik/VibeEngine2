# Engine.Graphics — Graphics API

Практическое руководство по общим графическим контрактам, RenderGraph, управлению ресурсами, командам отрисовки и render pipeline.

## 1. Границы графической подсистемы

Базовые графические контракты находятся в проекте `Engine.Graphics`. Они предоставляют общий API для графического устройства и его ресурсов, не требуя использовать напрямую конкретный backend.

| Область | Основные типы |
|---|---|
| Графическое устройство | `IGraphicsDevice` |
| Высокоуровневая оболочка | `Engine.Graphics.IGraphics`, `Engine.Graphics.IGraphicsApplication` |
| Команды | `IRenderCommand` |
| Render pipeline | `RenderPipeline`, `RenderPass`, `RenderQueue`, `RenderState` |
| Render Graph | `RenderGraphBuilder`, `RenderGraphCompiler`, `RenderGraphExecutor`, `IRenderGraphExtension` |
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
- `Engine.Graphics.Rendering` — pipeline, passes, очередь, render state, render targets и RenderGraph.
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

## 6. RenderGraph и расширения графа

`RenderGraph` из `Engine.Graphics.Rendering.RenderGraph` описывает зависимости между render passes и ресурсами. Это отдельный слой построения и исполнения графа; `RenderPipeline` остаётся публичным списком базовых проходов, который стандартный OpenGL backend преобразует в RenderGraph.

### Ресурсы и проходы

`RenderGraphBuilder` создаёт декларативное описание. На этом этапе GPU-ресурсы не выделяются:

- `CreateTexture(name, descriptor)` объявляет временную (`Transient`) текстуру, которой будет владеть executor.
- `ImportRenderTarget(name, handle, description)` импортирует существующую off-screen цель. Граф проверяет её существование и описание при исполнении, но не становится владельцем её жизненного цикла.
- `ImportBackbuffer(name, description)` импортирует backbuffer окна. Он предназначен для вывода и не предоставляет sampleable color texture.

`RenderGraphResourceDescriptor` задаёт размеры, формат, color space и наличие depth attachment.

`AddPass(name, configure)` описывает проход. В текущей версии проход может объявить не более одного color output через `WriteColor`; входы описываются через `Read`. Для color output доступны `RenderGraphLoadAction` и `RenderGraphStoreAction`; depth attachment задаётся отдельно через `SetDepthAttachment` или `SetClearDepth`.

Зависимости по чтению и записи ресурсов формируют граф автоматически. `DependsOn(previousPass)` задаёт дополнительную зависимость от уже объявленного прохода. Предпочитай зависимости ресурсов, когда они полностью описывают порядок; явную зависимость используй для дополнительных ограничений порядка.

По умолчанию проход обрабатывает команды из общей `RenderQueue`, ограниченные его `Layers`. `SetExecuteQueuedCommands(false)` отключает их обработку для прохода. `SetExecute(...)` задаёт callback прохода. `SetSideEffect()` помечает внешне наблюдаемый проход, который нельзя удалить при оптимизации, даже если он не влияет на graph outputs.

### Построение и компиляция

Для `Build()` требуется хотя бы один `SetOutput(resource)`. После `Build()` builder становится неизменяемым. `RenderGraphCompiler.Compile(graph)` проверяет handles, attachments, load/store actions и зависимости, строит топологический порядок и удаляет проходы, которые не влияют на outputs и не имеют side effects. Ни `Build`, ни `Compile` не создают GPU-ресурсы и не исполняют проходы.

~~~csharp
using Engine.Graphics.Rendering;
using Engine.Graphics.Rendering.RenderGraph;
using Engine.Graphics.Resources;

var builder = new RenderGraphBuilder();
var sceneColor = builder.CreateTexture(
    "SceneColor",
    new RenderGraphResourceDescriptor(1280, 720));
var backbuffer = builder.ImportBackbuffer(
    "Backbuffer",
    new RenderTargetDescription(1280, 720));

var worldPass = builder.AddPass(
    "World",
    pass => pass.WriteColor(sceneColor));

builder.AddPass(
    "Present",
    pass => pass
        .Read(sceneColor)
        .WriteColor(backbuffer)
        .DependsOn(worldPass));

builder.SetOutput(backbuffer);
var plan = new RenderGraphCompiler().Compile(builder.Build());
~~~

### Исполнение и владение ресурсами

`RenderGraphExecutor` получает `IRenderTargetManager` и `IRenderPassExecutor`. Он выделяет transient targets при первом использовании и возвращает их в собственный пул после последнего использования. Transient output остаётся арендованным до `RenderGraphExecutionResult.Dispose()`. `RenderGraphExecutor.Dispose()` уничтожает ресурсы своего пула, в том числе output targets, которые ещё удерживаются результатами. Imported render targets остаются во владении исходного менеджера; backbuffer не имеет доступной для выборки текстуры.

`RenderGraphContext.GetTexture(resource)` разрешает только ресурс, объявленный в текущем проходе для чтения, и не позволяет читать backbuffer. Контекст также предоставляет выполнение fullscreen операций и отправку поддерживаемых графических команд в активный color output.

**Граница общего API:** `IGraphicsDevice` не предоставляет самостоятельный `RenderGraphExecutor` и не позволяет передать ему произвольный execution plan. Для обычного приложения штатная точка подключения к кадру — `IGraphicsDevice.RenderGraphExtensions`. Самостоятельное исполнение графа требует собственного `IRenderPassExecutor` и управления их жизненным циклом.

### Расширения стандартного pipeline

`IRenderGraphExtension` добавляет проходы после именованного прохода `RenderPipeline`. Реестр доступен через `graphics.RenderGraphExtensions`; `Register` требует уникальное имя расширения, а точка вставки должна совпадать ровно с одним именем прохода pipeline. При одинаковой точке вставки расширения упорядочиваются сначала по `Order`, затем по `Name`.

`Build(builder, context)` вызывается при построении графа, а не для каждой отрисовки. В `RenderGraphExtensionContext` передаются размеры, исходный `PipelinePass`, его текущий `PipelineOutput`, `SceneColor`, `Backbuffer` и `PreviousPass`. Первый проход расширения должен явно вызвать `DependsOn(context.PreviousPass)`. Если расширение заменяет результат post-process source pass, его последний проход, производящий новый output, должен вызвать `SetPostProcessSource()`. Внешне наблюдаемые проходы должны вызывать `SetSideEffect()`.

Возвращаемый `RenderGraphExtensionResult` содержит `LastPass` и необязательный `Output`. `Output` передаёт следующему этапу pipeline новый ресурс; это позволяет применить post-processing уже к результату расширения.

Сокращённый каркас ниже показывает только объявление ресурсов и зависимостей; фактическую графическую операцию добавь через `SetExecute(...)`.

~~~csharp
public sealed class ExampleRenderGraphExtension : IRenderGraphExtension
{
    public string Name => "ExampleEffect";
    public string AfterPipelinePassName => "World";
    public int Order => 10;

    public RenderGraphExtensionResult Build(
        RenderGraphBuilder builder,
        in RenderGraphExtensionContext context)
    {
        var output = builder.CreateTexture(
            "ExampleEffect.Output",
            new RenderGraphResourceDescriptor(
                context.Width, context.Height));

        var pass = builder.AddPass(
            "ExampleEffect.Composite",
            p => p
                .Read(context.SceneColor)
                .WriteColor(output)
                .SetExecuteQueuedCommands(false)
                .DependsOn(context.PreviousPass)
                .SetPostProcessSource());

        return new RenderGraphExtensionResult(pass, output);
    }
}

// После регистрации граф будет перестроен backend-ом.
graphics.RenderGraphExtensions.Register(
    new ExampleRenderGraphExtension());
~~~

В стандартном `OpenGLGraphicsDevice` граф строится при создании устройства, после изменения размеров окна и при изменении `RenderPipeline.Revision` или revision реестра расширений. Изменения данных, используемых callback-ами проходов, не требуют повторной регистрации расширения: callback выполняется во время исполнения соответствующего прохода.

### Проверки реализации

Основные проверки находятся в `Engine.Tests/Graphics/Rendering/RenderGraph` и `Engine.Tests/Graphics/Rendering/RenderPipelineTests.cs`: builder, compiler, executor, порядок проходов, culling, очистка attachments, transient-resource lifecycle и адаптация pipeline к расширениям.

## 7. Текстуры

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

## 8. Графические буферы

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

## 9. Шейдеры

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

## 10. Render Targets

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

### Цветовое пространство финального вывода OpenGL

Приложение не должно компенсировать стандартный OpenGL presentation дополнительной gamma correction или изменением цветов UI. Семантика `TextureDescription.ColorSpace` и цветовое пространство промежуточных render targets не меняются. Это правило относится к стандартному OpenGL pipeline, а не гарантирует идентичное поведение других backend.

Механизм преобразования Linear → sRGB и предотвращения повторного кодирования описан в [архитектуре OpenGL Rendering](../architecture/GRAPHICS.md#121-цветовое-пространство-финального-вывода).


## 11. Шрифты

`IGraphicsDevice.Fonts` предоставляет `IFontManager`. Менеджер содержит `DefaultFont` и операции создания, проверки, получения метрик и уничтожения шрифтов.

~~~csharp
using Engine.Graphics.Fonts;

// fontData — загруженные байты TTF.
FontHandle font = graphics.Fonts.Create(fontData, new FontDescription(18));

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

В текущем общем FontManager `DefaultFont` равен Invalid; приложение явно создаёт шрифт. OpenGL и WebGL используют `Engine.Graphics.Fonts` (отдельный проект реализации), а контракты и `TextGlyphLayout` остаются в Engine.Graphics. FontSize при построении геометрии соответствует высоте строки; поддерживаются Unicode scalar values, kerning и fallback на '?', но не полноценный shaping. Padding пока не влияет на упаковку. Не уничтожай `DefaultFont`, если другой backend предоставляет общий ресурс. Для созданных приложением шрифтов освобождай ресурсы через тот же `IFontManager`.

## 12. Backend и границы поддержки

Контракты `Engine.Graphics` отделяют запросы приложения от конкретных графических вызовов. Реальный набор возможностей определяется backend и его render pass executor.

В текущем репозитории:

- `Engine.Graphics.OpenGL` содержит OpenGL backend и реализацию графического устройства, ресурсов и исполнения render passes;
- конкретный `OpenGLGraphicsDevice` дополнительно предоставляет `Meshes` через `IMeshManager`, но это свойство не входит в общий `IGraphicsDevice` и не является гарантированной возможностью произвольного backend;
- стандартная desktop-композиция использует OpenGL backend через Silk.NET provider;
- общие интерфейсы графики не гарантируют одинаковую поддержку всех shader languages, stages, форматов, прямой world texture submission или расширений Render Graph.

Не смешивай общие контракты с реализацией OpenGL. Зависимость от классов и API OpenGL оправдана только в backend-специфическом коде.

Проект `Engine.Graphics.2D` (namespace `Engine.Graphics2D`) содержит более высокоуровневые механизмы 2D-отрисовки, включая спрайты, частицы и tilemaps. Этот документ описывает нижележащий общий Graphics API; практическое использование SpriteRenderer, ECS sprite rendering, TilemapRenderer и ParticleRenderer описано в отдельном [Graphics2D API](Graphics2D.md).

3D-структуры и команды расположены в отдельных графических проектах. Наличие общих ресурсов, 3D-команд или шейдерных стадий само по себе не подтверждает завершённость универсального 3D rendering workflow.

## 13. Владение ресурсами и практические правила

1. Создавай ресурсы через менеджер соответствующего `IGraphicsDevice`.
2. Освобождай их через тот же менеджер: `Textures.Destroy`, `Buffers.Destroy`, `Shaders.Destroy`, `RenderTargets.Destroy`, `Fonts.Destroy`.
3. Не используй дескрипторы после уничтожения ресурса.
4. Не уничтожай цветовую текстуру отдельно, если она принадлежит render target.
5. Не вызывай `BeginFrame` и `EndFrame` внутри стандартного callback приложения на `DesktopGameHost`.
6. Учитывай слой команды и диапазон слоёв render pass: команда должна попасть в проход, который её обрабатывает.
7. Проверяй возможности backend до использования нестандартного shader language, stage или специализированной команды.
8. Не считай наличие интерфейса в общем API доказательством поддержки всех его режимов каждым backend.

## 14. Связанные документы

- [Camera API](Camera.md) — 2D/3D-камеры, viewport и преобразование координат.
- [Input API](Input.md) — ввод, pointer и текстовые события.
- [Graphics System](../architecture/GRAPHICS.md) — архитектурное описание графики, Render Graph, проходы и результаты аудита.
- [Core API](Core.md) — базовые типы математики и игровой цикл.
- [Content API](Content.md) — источники ассетов, typed loaders, кэширование и владение данными ресурсов.
