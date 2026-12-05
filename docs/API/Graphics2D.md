# Engine.Graphics2D — 2D Rendering API

Практическое руководство по спрайтам, материалам, текстурным атласам, tilemaps и отрисовке частиц. Здесь описана интеграция с общими системами Engine.Animation, Engine.Particles и Engine.Runtime.

## 1. Границы API и пространства имён

Проект Engine.Graphics.2D (имя сборки Engine.Graphics2D) содержит механизмы 2D-отрисовки. Связанные типы распределены по нескольким проектам и пространствам имён:

| Область | Основные типы | Namespace |
|---|---|---|
| Sprite data и прямой renderer | Sprite, SpriteComponent, SpriteMaterialComponent, SpriteRenderer | Engine.Graphics2D.Sprites |
| ECS sprite render system | SpriteRenderSystem | Engine.Graphics.Sprites |
| Sprite materials | SpriteMaterial, SpriteMaterialParameters | Engine.Graphics.Materials |
| Texture resources и atlas | TextureResourceManager, TextureAtlas, AtlasRegion, ITextureResourceManager | Engine.Graphics.Resources |
| Tilemaps | TilemapComponent, TilemapDefinition, TileSetDefinition, TileSet, TileSetFactory, TilemapRenderer | Engine.Graphics.Tilemaps |
| 2D world texture command | DrawWorldTextureCommand | Engine.Graphics2D.Commands |
| Particle rendering | ParticleRenderer | Engine.Graphics2D.Particles |
| Animation data/player | AnimationClip, AnimationTrack<T>, AnimationPlayer | Engine.Animation |
| Particle simulation/effects | ParticleSystem, ParticleEffectDefinition, ParticleEffectComponent | Engine.Particles |
| Runtime particle orchestration | ParticleRuntime, ParticleEmitterInstance | Engine.Runtime.Particles |

Engine.Graphics2D зависит от Engine.Animation, Engine.Camera, Engine.ECS, Engine.Graphics и Engine.Particles. Он использует общий graphics device, texture manager и Camera2D, не заменяя их отдельной графической инфраструктурой.

## 2. Sprite и SpriteRenderer

### Описание спрайта

Sprite — readonly record struct, описывающий визуальный элемент:

| Член | Назначение |
|---|---|
| Material | Albedo, optional normal/emission maps и параметры материала |
| Texture | Совместимое свойство для albedo texture |
| UV | Прямоугольник текстуры в нормализованных координатах |
| Size | Размер спрайта в экранных или мировых единицах в зависимости от метода отрисовки |
| Layer | Слой render queue |
| NormalScale | Масштаб normal transform; по умолчанию (1, 1) |

Для простого спрайта используется конструктор с TextureHandle:

~~~csharp
using Engine.Core.Math;
using Engine.Graphics.Rendering;
using Engine.Graphics.Resources;
using Engine.Graphics2D.Sprites;

var sprite = new Sprite(
    texture,
    new Rectangle(0.0f, 0.0f, 1.0f, 1.0f),
    new Vector2(32.0f, 48.0f),
    RenderLayers.World);
~~~

UV (0, 0, 1, 1) покрывает всю текстуру. Размер спрайта не обязан совпадать с размером исходного изображения.

### SpriteRenderer

SpriteRenderer принимает graphics device и отправляет команды в общий render queue:

~~~csharp
using Engine.Camera;
using Engine.Core.Assets;
using Engine.Core.Math;
using Engine.Graphics.Rendering;
using Engine.Graphics.Resources;
using Engine.Graphics2D.Sprites;

var textureResources = new TextureResourceManager(
    context.Content,
    context.Graphics.Textures);

var texture = textureResources.Load(
    new AssetPath("Textures/hero.png"));

var sprite = new Sprite(
    texture,
    new Rectangle(0.0f, 0.0f, 1.0f, 1.0f),
    new Vector2(32.0f, 48.0f),
    RenderLayers.World);

var renderer = new SpriteRenderer(context.Graphics);

// Позиция задаёт верхний левый угол.
renderer.DrawWorld(
    sprite,
    new Vector2(100.0f, 50.0f),
    context.Camera);
~~~

Методы renderer:

| Метод | Поведение |
|---|---|
| Draw(sprite, position) | Отправляет экранную команду DrawTextureCommand без преобразования камерой |
| DrawWorld(sprite, position, rotationDegrees) | Отправляет world-space команду без camera culling |
| DrawWorld(sprite, position, camera, rotationDegrees) | Проверяет пересечение с камерой и отправляет команду только для видимой области |

rotationDegrees задаётся в градусах. Вращение выполняется вокруг центра спрайта. В overload с Camera2D камера используется для проверки видимости; позиция и размер спрайта остаются в мировых координатах.

SpriteRenderer не владеет текстурами и не освобождает их. Храни texture manager как ресурс приложения или игровой подсистемы и освобождай его при завершении владения. Не используй using внутри короткого render callback: команды отрисовки выполняются позже, на этапе завершения графического кадра, и текстура должна оставаться действительной до их исполнения. Не создавай новый texture manager каждый кадр.

## 3. SpriteMaterial: Albedo, Normal и Emission

SpriteMaterial из Engine.Graphics.Materials объединяет три текстурных канала:

- Albedo — основная цветовая текстура; обязательна для отрисовки спрайта.
- Normal — необязательная tangent-space normal map.
- Emission — необязательная emissive texture.

HasNormal и HasEmission показывают, заданы ли соответствующие handles. SpriteMaterial.AlbedoOnly(texture) создаёт материал только с albedo.

~~~csharp
using Engine.Core.Assets;
using Engine.Graphics.Materials;
using Engine.Graphics.Resources;
using Engine.Graphics2D.Sprites;

var albedo = textureResources.Load(
    new AssetPath("Textures/hero.png"));

var normal = textureResources.Load(
    new AssetPath("Textures/hero_normal.png"),
    TextureColorSpace.Linear);

var emission = textureResources.Load(
    new AssetPath("Textures/hero_emission.png"));

var material = new SpriteMaterial(
    albedo,
    normal,
    emission,
    new SpriteMaterialParameters(
        normalStrength: 1.0f,
        emissionStrength: 1.5f));

var sprite = new Sprite(
    material,
    new Rectangle(0.0f, 0.0f, 1.0f, 1.0f),
    new Vector2(32.0f, 48.0f));
~~~

SpriteMaterialParameters содержит NormalStrength и EmissionStrength. Оба значения должны быть конечными и неотрицательными; стандартное значение обоих параметров равно 1.0f.

### Требования к Normal Map

Текущий контракт SpriteMaterial.Normal описывает tangent-space карту:

- формат — RGBA8 UNorm;
- цветовое пространство — Linear;
- RGB кодирует нормаль в диапазоне [0, 1];
- плоская normal map соответствует RGB (0.5, 0.5, 1.0);
- +X направлен вправо, +Y вверх, +Z наружу от спрайта;
- alpha-канал игнорируется.

Normal map следует загружать как TextureColorSpace.Linear, иначе RGB-значения будут интерпретироваться не в том цветовом пространстве.

### SpriteMaterialComponent в ECS

SpriteMaterialComponent хранит пути к optional normal/emission текстурам и параметры материала. Пути разрешаются через texture resource manager, а не являются самостоятельными графическими handles.

~~~csharp
using Engine.Graphics.Materials;
using Engine.Graphics2D.Sprites;

world.Add(
    entity,
    new SpriteMaterialComponent(
        normalTexturePath: "Textures/hero_normal.png",
        emissionTexturePath: "Textures/hero_emission.png",
        parameters: new SpriteMaterialParameters(1.0f, 1.25f)));
~~~

Если компонент отсутствует, SpriteRenderSystem использует SpriteMaterial.AlbedoOnly. Пустые пути в SpriteMaterialComponent означают, что соответствующий канал не загружается.

## 4. 2D Lighting

Освещение 2D-сцены находится в `Engine.Graphics2D.Lighting`. Модель вкладов в освещение отделена от GPU-рендеринга: providers собирают данные, `LightingCore2D` формирует результат, а render-graph extension добавляет необходимые проходы в граф кадра.

### Каналы и providers

`LightingChannel2D` определяет четыре канала: `Direct`, `Ambient`, `Indirect` и `Emission`. Каждый `ILightingContribution2D` принадлежит одному каналу. `ILightingContributionProvider2D` объявляет поддерживаемые каналы и добавляет вклады через `LightingContributionWriter2D`.

Встроенные providers:

- `PointLightingProvider2D` хранит список `Light2D` и поддерживает добавление, замену, удаление и полную замену источников.
- `AmbientLightingProvider2D` предоставляет один `AmbientLight2D`, конфигурацию которого можно менять во время работы.

`LightingProviderRegistry2D` хранит providers в порядке регистрации и предоставляет потокобезопасные snapshots. `LightingCore2D.Collect(context)` вызывает providers и возвращает `LightingResult2D` с вкладами, сгруппированными по каналам. Для игровых систем можно реализовать собственный provider; готового ECS-компонента источника света в текущем API нет.

`Light2D` задаёт мировую позицию, RGB-цвет, радиус и интенсивность. Цвет должен быть в linear RGB и в диапазоне [0, 1]; радиус должен быть положительным, интенсивность — конечной и неотрицательной. `AmbientLight2D` задаёт linear RGB и интенсивность без позиции и радиуса.

### Включение в граф кадра

`LightingRenderGraphExtension2D` реализует `IRenderGraphExtension` и вставляется после pipeline pass с именем `World`. Она добавляет сбор вкладов, проход normal buffer, проходы lighting channels и composite pass. Итоговый composite output помечается как post-process source, поэтому стандартная цепочка post-processing применяется после освещения.

Пример подключения:

~~~csharp
using Engine.Graphics2D.Lighting;

var providers = new LightingProviderRegistry2D();
var pointLights = new PointLightingProvider2D();
pointLights.AddLight(
    new Light2D(
        camera.Position,
        new Vector3(1.0f, 0.75f, 0.5f),
        radius: 8.0f,
        intensity: 1.0f));

providers.Register(pointLights);
providers.Register(
    new AmbientLightingProvider2D(
        new AmbientLight2D(
            new Vector3(0.18f, 0.18f, 0.20f))));

var lightingCore = new LightingCore2D(providers);
var pointShader = graphics.Shaders.Create(
    LightingShaderSource2D.CreatePointLightingDescription());
var ambientShader = graphics.Shaders.Create(
    LightingShaderSource2D.CreateAmbientLightingDescription());
var compositeShader = graphics.Shaders.Create(
    LightingCompositeShaderSource2D.CreateDescription());

var extension = new LightingRenderGraphExtension2D(
    lightingCore,
    () => camera,
    new FullscreenLightingPassRenderer2D(
        pointShader, ambientShader),
    new FullscreenLightingCompositeRenderer2D(
        compositeShader));

graphics.RenderGraphExtensions.Register(extension);
~~~

Точка вставки `World` должна существовать ровно один раз в `RenderPipeline`. Стандартный OpenGL pipeline содержит такой проход через `RenderPass2D.World`; при собственном pipeline это имя необходимо сохранить или изменить точку вставки в собственной реализации расширения. Регистрация расширения увеличивает revision реестра, и OpenGL backend перестраивает граф перед следующим исполнением кадра.

**Освобождение ресурсов:** сначала вызови `graphics.RenderGraphExtensions.Unregister(extension.Name)`, затем уничтожь созданные shader handles через `graphics.Shaders.Destroy(...)`. Не оставляй расширение зарегистрированным после уничтожения шейдеров, на которые ссылаются его renderer-ы.

### Ограничения встроенных renderer-ов

- Встроенный `FullscreenLightingPassRenderer2D` обрабатывает `Direct` и `Ambient`. `Indirect` и `Emission` поддержаны моделью каналов и composite shader, но при наличии вкладов в них стандартный pass renderer выбрасывает `NotSupportedException`; для этих каналов нужны собственные реализации `ILightingPassRenderer2D`.
- Встроенный point-light shader поддерживает не более 64 источников за кадр.
- Отсутствие активного ambient-вклада даёт нейтральный ambient multiplier, сохраняющий исходный цвет сцены.
- Освещение не включается автоматически через `EngineGame` или ECS. Приложение создаёт providers, renderer-ы и extension, регистрирует extension и обновляет собственные данные источников света.

Проверки находятся в `Engine.Tests/Graphics2D/Lighting2D` и `Engine.Tests/Graphics2D/Lighting2DContractTests.cs`.

## 5. ECS SpriteRenderSystem и Runtime

SpriteComponent хранит описание albedo-ресурса и размеры спрайта:

~~~csharp
using Engine.Graphics.Rendering;
using Engine.Graphics2D.Sprites;

world.Add(
    entity,
    new SpriteComponent(
        texturePath: "Textures/hero.png",
        width: 32.0f,
        height: 48.0f,
        layer: RenderLayers.World));
~~~

Для автоматической отрисовки сущность также должна иметь WorldTransform2D.

SpriteRenderSystem находится в namespace Engine.Graphics.Sprites. Он выбирает сущности с парой SpriteComponent + WorldTransform2D и:

1. Пропускает пустой texture path и некорректные размеры.
2. Загружает albedo через ITextureResourceManager.
3. Учитывает масштаб WorldTransform2D; отрицательный scale отражает UV по соответствующей оси.
4. Если есть SpriteMaterialComponent, загружает normal map в linear color space и emission map в стандартном sRGB.
5. Считает WorldTransform2D.Position центром спрайта и преобразует её в верхний левый угол для команды отрисовки.
6. Переводит rotation из радиан в градусы.
7. Использует Camera2D для camera culling.

В обычной игре на EngineGame ручная регистрация SpriteRenderSystem не требуется: EngineGame.Render() после пользовательского OnRender() вызывает Runtime.RenderSprites().

**Граница автоматизации:** этот путь относится к базовому EngineGame. При самостоятельной реализации IApplication не следует рассчитывать, что EngineRuntime автоматически выполнит внутреннюю sprite rendering фазу. В таком приложении можно использовать SpriteRenderer непосредственно.

## 6. TextureResourceManager и TextureAtlas

### Загрузка текстур

TextureResourceManager реализует ITextureResourceManager и связывает IContentManager с ITextureManager.

~~~csharp
using Engine.Core.Assets;
using Engine.Graphics.Resources;

var textures = new TextureResourceManager(
    context.Content,
    context.Graphics.Textures);

TextureHandle texture = textures.Load(
    new AssetPath("Textures/terrain.png"));
~~~

Load(path) по умолчанию загружает текстуру как sRGB. Перегрузка Load(path, colorSpace) позволяет явно выбрать Linear или Srgb. Менеджер кэширует handles по пути и color space.

Доступные операции:

- Load — загрузить или вернуть ранее загруженную текстуру;
- LoadAtlas — загрузить текстуру и создать grid atlas;
- IsLoaded, TryGet, TryGetDescription — проверить кэш;
- Unload(path) — освободить все варианты color space для пути и удалить связанные atlas entries;
- UnloadAll() — выгрузить все ресурсы;
- Dispose() — освободить принадлежащие менеджеру текстуры и ссылки на TextureData.

Каждый созданный менеджер владеет загруженными им handles. Держи менеджер живым, пока команды или системы могут использовать созданные им handles; освобождай его после завершения такого использования. Если несколько renderer-систем используют общий менеджер, не освобождай его из отдельной системы, которая не владеет им.

### Grid atlas

LoadAtlas(path, tileWidth, tileHeight) создаёт сетку одинаковых ячеек. Размер ячейки передаётся в пикселях исходного изображения; ширина и высота текстуры должны делиться на эти размеры без остатка.

~~~csharp
var atlas = textures.LoadAtlas(
    new AssetPath("Textures/terrain.png"),
    tileWidth: 16,
    tileHeight: 16);

var region = atlas.GetRegion(
    column: 2,
    row: 1);

var uv = region.UV;
~~~

TextureAtlas предоставляет Texture, Count, IsGrid, Columns, Rows, TileWidth, TileHeight и GetRegion. Для grid atlas индексы строки и столбца начинаются с нуля. GetRegion(index) работает и для grid, и для явного списка регионов; GetRegion(column, row) доступен только для grid atlas.

Для atlas с произвольными регионами используется конструктор TextureAtlas(texture, description, regions). Каждый AtlasRegion хранит нормализованные UV-координаты; AtlasRegion.FromPixels(...) позволяет создать регион из пиксельных координат и проверить его границы.

## 7. Tilemap API

Tilemap-механизм разделяет три объекта:

| Тип | Назначение |
|---|---|
| TileSetDefinition | Данные TileSet: atlas descriptions и соответствие tile ID регионам |
| TilemapDefinition | Размер карты, путь к TileSet и массив tile IDs |
| TileSet | Runtime-таблица tile ID -> TileVisual(TextureHandle, UV) |

### TileSet и TileSetFactory

TileSet предоставляет Set, TryGet, Remove, Clear и Count. Значение tile ID 0 зарезервировано для пустой клетки.

Set можно вызвать с TextureAtlas и индексом региона либо напрямую с TextureHandle и UV. TileSetFactory.Create(definition, resources) преобразует TileSetDefinition в runtime TileSet: загружает atlas textures через ITextureResourceManager, проверяет atlas IDs и индексы регионов, затем регистрирует visuals.

TileSetDefinition версии 1 содержит:

- Atlases: уникальные строковые IDs, texture paths, размеры ячеек в пикселях;
- Tiles: уникальные ненулевые uint IDs, ссылки на atlas ID, индекс региона и необязательное имя.

Пути atlas textures должны быть относительными каталогу Assets и не могут содержать . или .. path segments.

### TilemapDefinition

TilemapDefinition версии 1 содержит TileSetPath, Width, Height и Tiles. Количество элементов строго равно Width × Height. Массив хранится построчно: индекс клетки (x, y) равен y * Width + x.

GetTile(x, y) проверяет границы координат. Tile ID 0 означает пустую клетку; ненулевые значения должны существовать в соответствующем TileSet.

Путь TileSetPath должен ссылаться на .tileset.json asset внутри Assets, без абсолютных путей и . / .. segments.

### JSON content loaders

Engine.Serialization.Content предоставляет:

- JsonTileSetContentLoader для .tileset.json;
- JsonTilemapContentLoader для .tilemap.json.

Оба загрузчика реализуют синхронный и асинхронный IContentLoader<T>. Стандартный DesktopGameHost регистрирует эти loaders заранее. Формат TileSet и Tilemap сейчас имеет версию 1.

### Ручное использование TilemapRenderer

TilemapRenderer принимает graphics device, Camera2D, готовый runtime TileSet и tileSize в мировых единицах:

~~~csharp
using Engine.Graphics.Tilemaps;

var tilemapRenderer = new TilemapRenderer(
    context.Graphics,
    context.Camera,
    tileSet,
    tileSize: 1.0f);

uint[] tiles =
[
    1, 2, 0,
    3, 4, 0,
    0, 0, 5
];

tilemapRenderer.RenderChunk(
    chunkX: 0,
    chunkY: 0,
    width: 3,
    height: 3,
    tiles: tiles);
~~~

RenderChunk проверяет размеры и точную длину входного span, отсекает чанк вне Camera2D.WorldBounds, затем отправляет только видимые ненулевые tile IDs, найденные в TileSet.

Для заранее подготовленной карты используется:

~~~csharp
tilemapRenderer.RenderMap(
    definition,
    position,
    scale,
    rotationRadians,
    layer: RenderLayers.World);
~~~

RenderMap поддерживает position, scale и rotation в мировом пространстве, учитывает поворот клеток при culling и отражает UV при отрицательном scale. Некорректные или вырожденные параметры преобразования приводят к пропуску отрисовки карты.

### TilemapComponent и Runtime integration

TilemapComponent содержит TilemapPath и Layer. Для автоматической отрисовки сущность должна также иметь WorldTransform2D.

TilemapRenderSystem выполняет запрос TilemapComponent + WorldTransform2D, загружает и кэширует TilemapDefinition и TileSetDefinition, строит runtime TileSet и вызывает TilemapRenderer.RenderMap.

В этой Runtime-интеграции WorldTransform2D.Position, Scale и Rotation задают преобразование карты; TilemapRenderSystem использует tileSize = 1.0f. Ресурсы и определения кэшируются в течение жизни системы и освобождаются при её disposal.

При использовании EngineGame Runtime автоматически вызывает RenderTilemaps() после пользовательского OnRender(). Ручная регистрация TilemapRenderSystem не требуется. Для собственной реализации IApplication используй TilemapRenderer напрямую или организуй свою систему рендеринга.

**Важно:** TilemapRenderer не является системой хранения и стриминга Engine.World. Он получает готовые definitions или данные чанка и отправляет команды отрисовки. Жизненный цикл игровых данных карты и загрузка мира относятся к World/Content API.

## 8. Animation и спрайты

Engine.Animation — отдельная общая keyframe-система, не специализированная под спрайты. Её основные типы:

- AnimationClip — временной диапазон и набор tracks;
- AnimationTrack<T> — ключевые кадры типа T и IAnimationInterpolator<T>;
- AnimationTrackId — стабильный строковый ID дорожки;
- AnimationBindingSet — набор callbacks, применяющих значение дорожки к игровому состоянию;
- AnimationPlayer — время воспроизведения, скорость, loop mode и событие Completed.

Минимальный пример generic animation:

~~~csharp
using Engine.Animation;

var trackId = new AnimationTrackId("visual.scale");

var clip = new AnimationClip(1.0);
clip.AddTrack(
    trackId,
    new AnimationTrack<float>(
        new[]
        {
            new AnimationKeyframe<float>(0.0, 1.0f),
            new AnimationKeyframe<float>(1.0, 1.5f)
        },
        new LinearFloatInterpolator()));

var bindings = new AnimationBindingSet();
bindings.Add<float>(
    trackId,
    value => visualScale = value);

var player = new AnimationPlayer(clip)
{
    LoopMode = AnimationLoopMode.Loop
};

player.SetBindings(bindings);
player.Play();

// Вызывай один раз за нужный шаг игрового обновления.
player.Update(deltaSeconds);
~~~

LinearFloatInterpolator в примере — пользовательская реализация IAnimationInterpolator<float>:

~~~csharp
public sealed class LinearFloatInterpolator :
    IAnimationInterpolator<float>
{
    public float Interpolate(
        float from,
        float to,
        double amount)
    {
        return from + (to - from) * (float)amount;
    }
}
~~~

AnimationPlayer.Update() вызывается игровым кодом. Сам EngineRuntime не обновляет generic AnimationPlayer автоматически. AnimationBindingSet применяет значения через callbacks; привязка к SpriteComponent, WorldTransform2D или другим игровым данным также определяется игрой.

Для покадрового воспроизведения спрайтов Engine.Graphics2D предоставляет отдельный класс `SpriteAnimation`. Он использует общий `AnimationClip`/`AnimationPlayer` внутри и работает со списком спрайтов, возвращая текущий кадр через `Current` и `CurrentFrame`. Управление включает `Play()`, `Pause()`, `Stop()`, `Reset()`, `Seek()`, `Update(float)`, `Speed`, `LoopMode`, события `FrameChanged` и `Completed`.

`SpriteAnimationDefinition` описывает кадры путями текстур, длительность кадра и режим цикла; сериализация выполняется через `SpriteAnimationDefinitionJsonSerializer`. Для кадров из texture atlas есть `TextureAtlasAnimationBuilder`.

**Текущая граница:** `SpriteAnimation` — самостоятельный объект, а не ECS-компонент. `SpriteComponent` не содержит ссылки на анимацию, а EngineRuntime не обновляет экземпляры `SpriteAnimation` автоматически. Игровой код должен хранить экземпляр, вызывать `Update(float)` и сам использовать `Current` в своём пути отображения. Общая модель клипов, дорожек, bindings и ограничений сериализации описана в [Animation API](Animation.md).

## 9. Particles и 2D rendering

Симуляция частиц находится в Engine.Particles, а визуализация — в Engine.Graphics2D.Particles.ParticleRenderer. Runtime orchestration предоставляется Engine.Runtime.Particles.ParticleRuntime.

Подробное описание модели Particle, эмиссии, ParticleEffectSimulation, формата .particle.json и ECS/Runtime-контракта вынесено в отдельное [руководство Engine.Particles](Particles.md). Здесь оставлены только сведения о взаимодействии с 2D renderer и порядке графической отрисовки.

### ParticleEffectComponent

ParticleEffectComponent содержит:

- EffectPath — путь к .particle.json asset;
- InitialBurstCount — количество частиц для начального burst; не может быть отрицательным.

Для entity с ParticleEffectComponent требуется WorldTransform2D. При обновлении ParticleRuntime загружает ParticleEffectDefinition, создаёт emitter instance и синхронизирует его с позицией source entity. Если компонент удалён или entity уничтожена, связанный emitter удаляется. Изменение effect path или initial burst count приводит к замене emitter instance.

ParticleEffectDefinition сейчас версии 2. Она содержит texture path, render layer, emitter definition (rate, capacity, emission shape), particle spawn ranges (lifetime, size, velocity) и modifiers. JSON loader поддерживает формы point, circle, rectangle и modifiers acceleration, drag, sizeOverLifetime. Стандартный DesktopGameHost регистрирует JsonParticleEffectContentLoader для .particle.json.

### Runtime.Particles

EngineRuntime.Particles лениво создаёт ParticleRuntime. Он использует ECS World, graphics device, content manager и текущую Camera2D.

У ParticleRuntime есть:

- CreateEmitter(...) — создать emitter для source entity;
- RemoveEmitter(instance) — удалить emitter;
- EmitterCount — число активных instances;
- Update(deltaSeconds) — обновить simulation и синхронизировать component-based emitters;
- Render() — отправить частицы в renderer.

CreateEmitter требует существующую source entity с WorldTransform2D; также передаются texture path, ParticleEmitter, максимальная вместимость, factory delegate и необязательные seed, initializers и layer. Возвращаемый ParticleEmitterInstance позволяет выполнить Burst(count) и получить доступ к ParticleSystem и Emitter.

В EngineGame Runtime автоматически обновляет particle runtime при наличии particle effect components (или после создания Runtime.Particles) и вызывает его Render() в render фазе. При ручной реализации приложения ответственность за обновление и отрисовку своих particle runtime остаётся у приложения.

### ParticleRenderer и текущие ограничения изображения

ParticleRenderer.Render(particleSystem, texturePath, layer) загружает текстуру и отправляет каждый валидный particle как квадратный sprite. Позиция частицы трактуется как центр; используется её XY, а размер применяется по обеим осям.

В текущем renderer не используются Particle.Rotation и Z-координата позиции. В модели Particle пока нет цветового канала, поэтому renderer не применяет цвет или alpha variation к отдельным частицам. Это ограничения именно текущего 2D particle renderer, а не общей модели графических материалов.

## 10. Порядок Runtime-отрисовки

Базовый EngineGame.Render() выполняет следующую последовательность:

1. Вызывает пользовательский OnRender(interpolationAlpha).
2. Выполняет Runtime.RenderTilemaps().
3. Выполняет Runtime.RenderSprites().
4. Выполняет Runtime.RenderParticles().

Все эти подсистемы отправляют команды в общий графический кадр. Дальше RenderQueue и RenderPipeline из Graphics API сортируют команды по Layer, а внутри одного слоя сохраняют порядок отправки. Поэтому слой важнее порядка подсистем; при одинаковом слое команды, отправленные ранее в OnRender, предшествуют автоматическим tilemap/sprite/particle submissions.

Этот порядок относится к EngineGame. Другой IApplication должен самостоятельно вызывать подходящие renderer APIs в своём render callback.

## 11. Управление ресурсами

- Используй один общий TextureResourceManager для нескольких систем, если они должны разделять загруженные текстуры и atlas resources.
- Для Runtime-managed Sprite/Tilemap/Particle systems ресурсами владеет Runtime и освобождает их при shutdown.
- Не вызывай Dispose() для общего менеджера из renderer-системы, которая получила его как внешний ресурс.
- Не уничтожай TextureHandle, пока он используется спрайтами, atlas, tile sets или отложенными render commands.
- SpriteRenderer сам текстуры не загружает и не освобождает.
- ParticleRenderer и ParticleRuntime освобождают texture resources только тогда, когда владеют переданным менеджером.

## 12. Связанные документы

- [Graphics API](Graphics.md) — общие графические контракты, render commands, resources и pipeline.
- [Particles API](Particles.md) — модель симуляции частиц, эффекты и Runtime lifecycle.
- [Camera API](Camera.md) — Camera2D, viewport, coordinate conversion и visibility.
- [ECS Transforms](ECS/Transforms.md) — WorldTransform2D и иерархии трансформаций.
- [Worlds API](Worlds.md) — хранение и пространственная организация мировых данных.
- [Core API](Core.md) — игровой цикл и системный runtime.
- [Content API](Content.md) — загрузка текстур, TileSet/Tilemap definitions, particle effects и время жизни ассетов.
