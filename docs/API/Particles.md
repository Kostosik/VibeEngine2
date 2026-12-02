# Engine.Particles — Particle Simulation API

Практическое руководство по модели частиц, эмиссии, детерминированной симуляции, определениям эффектов и связанной Runtime-интеграции.

## 1. Границы подсистемы

Механизм частиц разделён на три уровня:

| Уровень | Проект и namespace | Ответственность |
|---|---|---|
| Модель и симуляция | Engine.Particles, Engine.Particles.Particles, Engine.Particles.Emission, Engine.Particles.Initialization, Engine.Particles.Modifiers | Частицы, фиксированная ёмкость, эмиттеры, фабрики, инициализаторы, модификаторы и определения эффектов |
| Runtime orchestration | Engine.Runtime.Particles | Связь с ECS, отслеживание позиции сущности, загрузка определений через Content, обновление и жизненный цикл экземпляров эмиттеров |
| 2D-визуализация | Engine.Graphics2D.Particles | Преобразование активных частиц в обычные 2D sprite render commands |

Engine.Particles непосредственно зависит только от Engine.Core. Он не зависит от ECS, Content или графического backend. Поэтому базовую модель и ParticleEffectSimulation можно использовать отдельно от игрового Runtime.

Связанные API: [Graphics2D](Graphics2D.md), [Content](Content.md), [ECS](ECS/README.md), [Core](Core.md).

## 2. Particle и ParticleSystem

### Particle

Particle — изменяемая структура с текущим состоянием одной частицы:

| Поле или свойство | Назначение |
|---|---|
| Position | Текущая позиция Vector3 |
| Velocity | Скорость Vector3 |
| AgeSeconds | Возраст в секундах |
| LifetimeSeconds | Время жизни |
| Size | Текущий размер |
| InitialSize | Размер при создании |
| Rotation | Угол поворота |
| IsAlive | Проверка AgeSeconds < LifetimeSeconds |
| NormalizedAge | Возраст, нормализованный и ограниченный диапазоном [0, 1] |

Конструктор принимает позицию, скорость, положительное конечное время жизни, необязательный неотрицательный размер и конечный угол. Позиция и скорость сохраняются как переданы.

### ParticleSystem

ParticleSystem(maxParticles) создаёт массив фиксированной ёмкости. Массив не расширяется автоматически.

Основные члены:

- Capacity — исходная ёмкость;
- Count — число активных частиц;
- IsFull — достигнута ли ёмкость;
- Particles — ReadOnlySpan<Particle> только по активной части массива;
- Spawn(in Particle) — добавить частицу; возвращает false, если места нет;
- Update(deltaSeconds) — переместить и обновить активные частицы;
- Clear() — удалить все активные частицы;
- Modifiers — набор модификаторов, применяемых при обновлении.

Пример ручного использования:

~~~csharp
using Engine.Core.Math;
using Engine.Particles.Particles;

var particles = new ParticleSystem(maxParticles: 256);

particles.Spawn(new Particle(
    new Vector3(10.0f, 20.0f, 0.0f),
    new Vector3(0.0f, 12.0f, 0.0f),
    lifetimeSeconds: 1.5f,
    size: 4.0f));

particles.Update(deltaSeconds);

foreach (ref readonly var particle in particles.Particles)
{
    // Чтение активного состояния частицы.
}
~~~

Порядок обновления в текущей реализации:

1. Позиция изменяется на Velocity * deltaSeconds.
2. Увеличивается AgeSeconds.
3. Применяются модификаторы из Modifiers в порядке добавления.
4. Истёкшие частицы удаляются.

Удаление выполняется заменой освободившегося элемента последним активным элементом массива. Поэтому порядок частиц после удаления не гарантируется. Если ёмкость исчерпана, Spawn не меняет систему и возвращает false.

deltaSeconds должен быть конечным и неотрицательным. Текущий ParticleSystem.Update выполняет последовательный проход по CPU-массиву; отдельной интеграции с Engine.Jobs нет.

## 3. Эмиссия и создание частиц

### ParticleEmitter

ParticleEmitter управляет скоростью эмиссии, но самостоятельно не хранит и не создаёт частицы.

- RatePerSecond — конечное неотрицательное число частиц в секунду;
- Update(deltaSeconds) — возвращает целое количество частиц, которое следует создать за шаг;
- дробная часть количества сохраняется во внутреннем аккумуляторе;
- Burst(count) — возвращает запрошенное количество; count должен быть больше нуля;
- Reset() — очищает только дробный аккумулятор эмиссии.

### ParticleEmitterRuntime и фабрика

ParticleEmitterRuntime связывает ParticleEmitter с ParticleSystem. Он принимает фабрику и вызывает её для каждой запрошенной частицы:

~~~csharp
using Engine.Core.Determinism;
using Engine.Core.Math;
using Engine.Particles.Emission;
using Engine.Particles.Particles;

var emitter = new ParticleEmitter(ratePerSecond: 12.0f);
var emitterRuntime = new ParticleEmitterRuntime(emitter);
var particleSystem = new ParticleSystem(maxParticles: 128);
var random = new DeterministicRandom(123);

ParticleFactoryDelegate factory =
    static (ref DeterministicRandom random) =>
        new Particle(
            Vector3.Zero,
            new Vector3(
                random.NextFloat(-8.0f, 8.0f),
                random.NextFloat(-12.0f, -4.0f),
                0.0f),
            lifetimeSeconds: 1.2f,
            size: 4.0f);

int spawned = emitterRuntime.Update(
    particleSystem,
    deltaSeconds,
    ref random,
    factory);
~~~

ParticleFactoryDelegate получает DeterministicRandom по ссылке и возвращает новую Particle. Это основная точка для пользовательской логики выбора начальных параметров.

ParticleEmitterRuntime предоставляет Update, Burst, Emitter, Initializers и Reset. Update и Burst возвращают фактически добавленное количество. Если система заполняется, эмиссия прекращается. Остаток запроса не ставится в очередь на следующий кадр: аккумулятор эмиттера уже учёл запрошенное количество.

### Инициализаторы

IParticleInitializer.Initialize(ref Particle, ref DeterministicRandom) позволяет изменить созданную частицу до её добавления в систему.

ParticleInitializerSet хранит пользовательские инициализаторы в порядке добавления и предоставляет Add, Remove, Clear, Count и Apply. Инициализаторы могут использовать тот же детерминированный генератор случайных чисел, что и фабрика.

### Модификаторы

IParticleModifier.Modify(ref Particle, deltaSeconds) изменяет состояние частицы при каждом обновлении системы.

ParticleModifierSet предоставляет Add, Remove, Clear, Count и Apply. Модификаторы применяются последовательно в порядке регистрации. Для реализации через delegate доступен DelegateParticleModifier.

Модификатор вызывается после интеграции позиции и увеличения возраста. Например, изменение скорости через модификатор влияет на интеграцию позиции со следующего обновления.

## 4. Определения эффектов и ParticleEffectSimulation

### Модель определения

ParticleEffectDefinition — неизменяемое описание эффекта. Текущая версия формата — CurrentFormatVersion = 2.

| Тип | Содержимое |
|---|---|
| ParticleEmitterDefinition | RatePerSecond, MaxParticles, форма эмиссии |
| ParticleEmissionShapeDefinition | Абстрактный тип формы |
| PointParticleEmissionShapeDefinition | Эмиссия из точки |
| CircleParticleEmissionShapeDefinition | Радиус круга |
| RectangleParticleEmissionShapeDefinition | Размер прямоугольника |
| ParticleSpawnDefinition | Диапазоны времени жизни, размера и скорости; список определений модификаторов |
| ParticleFloatRange | Минимальное и максимальное значения float |
| ParticleVector2Range | Минимальное и максимальное значения Vector2 |

Конструкторы проверяют значения: скорость эмиссии конечна и неотрицательна, ёмкость положительна, время жизни положительно, размер неотрицателен, диапазоны упорядочены, а координаты и параметры форм конечны и находятся в допустимом диапазоне.

### Встроенные модификаторы определения

ParticleSpawnDefinition.Modifiers принимает список ParticleModifierDefinition:

| Тип | Поведение |
|---|---|
| AccelerationModifierDefinition | Добавляет ускорение по X/Y к скорости |
| DragModifierDefinition | Уменьшает скорость экспоненциальным затуханием с коэффициентом сопротивления |
| SizeOverLifetimeModifierDefinition | Линейно интерполирует множитель размера от начала к концу жизни |

### ParticleEffectSimulation

ParticleEffectSimulation — независимая от ECS и графики симуляция ресурсного эффекта:

~~~csharp
using Engine.Core.Math;
using Engine.Graphics.Rendering;
using Engine.Particles;

var definition = new ParticleEffectDefinition(
    ParticleEffectDefinition.CurrentFormatVersion,
    texturePath: "Textures/Particles/smoke.png",
    layer: RenderLayers.World,
    emitter: new ParticleEmitterDefinition(
        ratePerSecond: 16.0f,
        maxParticles: 128,
        shape: new CircleParticleEmissionShapeDefinition(8.0f)),
    particle: new ParticleSpawnDefinition(
        lifetimeSeconds: new ParticleFloatRange(0.8f, 1.4f),
        size: new ParticleFloatRange(2.0f, 6.0f),
        velocity: new ParticleVector2Range(
            new Vector2(-8.0f, -24.0f),
            new Vector2(8.0f, -4.0f)),
        modifiers:
        [
            new AccelerationModifierDefinition(new Vector2(0.0f, -18.0f)),
            new DragModifierDefinition(0.4f),
            new SizeOverLifetimeModifierDefinition(1.0f, 0.0f)
        ]));

var simulation = new ParticleEffectSimulation(
    definition,
    seed: 42);

simulation.Update(deltaSeconds, new Vector2(100.0f, 50.0f));
simulation.Burst(12, new Vector2(100.0f, 50.0f));
~~~

Симуляция предоставляет ParticleSystem, Emitter, Update(deltaSeconds, emitterPosition), Burst(count, emitterPosition) и Reset().

- Для точки смещение при создании равно нулю.
- Круг заполняется по площади, а не только по окружности.
- Прямоугольник использует случайное смещение в пределах его половинных размеров.
- Случайные время жизни, размер, скорость и положение формы вычисляются через DeterministicRandom.
- Конструктор принимает seed; одинаковый seed и одинаковая последовательность вызовов дают одинаковую последовательность созданных частиц.
- Reset() очищает частицы, сбрасывает аккумулятор эмиссии и восстанавливает исходное состояние генератора случайных чисел.

В ParticleEffectDefinition ещё присутствуют старый конструктор и свойства для прежней плоской модели параметров. В исходнике они обозначены как переходные; для нового кода используй вложенные Emitter и Particle definitions.

### Границы расширения определения

Общая модель допускает пользовательские реализации IParticleInitializer и IParticleModifier в ручном runtime-пути. Однако стандартный ParticleEffectSimulation распознаёт только встроенные типы форм и модификаторов, перечисленные выше. JSON parser и serializer также имеют фиксированный набор этих типов: произвольный пользовательский подкласс не становится сериализуемым автоматически.

## 5. Формат .particle.json и Content

JsonParticleEffectContentLoader создаёт ParticleEffectDefinition из JSON-ассета с суффиксом .particle.json. Суффикс проверяется без учёта регистра. Загрузчик предоставляет синхронные и асинхронные методы.

Пример ресурса версии 2:

~~~json
{
  "formatVersion": 2,
  "texturePath": "Textures/Particles/smoke.png",
  "layer": 0,
  "emitter": {
    "ratePerSecond": 12,
    "maxParticles": 128,
    "shape": {
      "type": "circle",
      "radius": 14
    }
  },
  "particle": {
    "lifetimeSeconds": { "min": 0.8, "max": 1.4 },
    "size": { "min": 2, "max": 6 },
    "velocity": {
      "min": { "x": -8, "y": -24 },
      "max": { "x": 8, "y": -4 }
    },
    "modifiers": [
      { "type": "acceleration", "x": 0, "y": -18 },
      { "type": "drag", "coefficient": 0.4 },
      {
        "type": "sizeOverLifetime",
        "startMultiplier": 1,
        "endMultiplier": 0
      }
    ]
  }
}
~~~

Допустимые значения emitter.shape.type: point, circle, rectangle. Для круга требуется radius, для прямоугольника — size.x и size.y.

Допустимые значения particle.modifiers[].type: acceleration, drag, sizeOverLifetime. Неизвестная версия, форма или модификатор, отсутствующие обязательные поля, некорректный JSON/UTF-8 и недопустимые числовые параметры приводят к ошибке загрузки.

JsonParticleEffectDefinitionSerializer предоставляет:

- Serialize(ParticleEffectDefinition) — UTF-8 JSON bytes;
- Deserialize(AssetPath, ReadOnlyMemory<byte>) — разбор тех же данных через общий parser.

Serializer поддерживает тот же фиксированный набор встроенных форм и модификаторов, что и загрузчик. Пользовательские расширения требуют отдельного формата или сериализатора.

Стандартный DesktopGameHost заранее регистрирует JsonParticleEffectContentLoader. При собственной конфигурации Content загрузчик можно зарегистрировать через DesktopGameHostOptions.ConfigureContentLoaders или непосредственно в используемый ContentLoaderRegistry.

JSON loader создаёт definition и не загружает GPU texture. TexturePath разрешается позднее через texture resource manager в renderer. Не следует считать строковое поле внутри определения автоматически загруженной или удерживаемой Content-зависимостью.

## 6. ECS и Runtime integration

### ParticleEffectComponent

Для автоматического управления эффектом сущность получает ParticleEffectComponent и WorldTransform2D:

~~~csharp
world.Add(
    entity,
    new ParticleEffectComponent
    {
        EffectPath = "Particles/Smoke.particle.json",
        InitialBurstCount = 24
    });
~~~

Компонент содержит:

- EffectPath — путь к .particle.json; пустая строка означает, что эффект не назначен;
- InitialBurstCount — число частиц начального burst; отрицательное значение отклоняется Runtime.

При обновлении ParticleRuntime синхронизирует компоненты с экземплярами эмиттеров:

- definition загружается через IContentManager;
- позиция источника берётся из WorldTransform2D.Position;
- при изменении EffectPath или InitialBurstCount старый экземпляр удаляется и создаётся новый;
- начальный burst выполняется при создании нового экземпляра;
- пустой путь удаляет связанный emitter;
- удаление компонента обнаруживается на следующем обновлении Runtime;
- уничтожение сущности обрабатывается через событие ECS и удаляет связанный emitter.

Отсутствие WorldTransform2D при назначенном непустом эффекте приводит к InvalidOperationException. Для component-driven эффекта используется позиция сущности; масштаб и поворот WorldTransform2D не применяются к форме эмиссии.

Изменение только InitialBurstCount также заменяет emitter и сбрасывает его существующее состояние. Для дополнительного burst без пересоздания используй ParticleEmitterInstance.Burst(count).

### Ручное создание эмиттера

EngineRuntime.Particles лениво создаёт ParticleRuntime. Через него можно создать эмиттер с пользовательской фабрикой:

~~~csharp
using Engine.Core.Determinism;
using Engine.Core.Math;
using Engine.Graphics.Rendering;
using Engine.Particles;
using Engine.Particles.Emission;
using Engine.Particles.Particles;
~~~

~~~csharp
var instance = engineRuntime.Particles.CreateEmitter(
    sourceEntity: entity,
    texturePath: "Textures/Particles/spark.png",
    emitter: new ParticleEmitter(ratePerSecond: 24.0f),
    maxParticles: 128,
    factory: static (ref DeterministicRandom random) =>
        new Particle(
            Vector3.Zero,
            new Vector3(
                random.NextFloat(-8.0f, 8.0f),
                random.NextFloat(-12.0f, -4.0f),
                0.0f),
            lifetimeSeconds: 1.2f,
            size: 4.0f),
    seed: 1234);

instance.Burst(16);
~~~

CreateEmitter требует существующую сущность с WorldTransform2D. Возвращённый ParticleEmitterInstance предоставляет SourceEntity, TexturePath, Layer, Emitter, ParticleSystem, IsActive и Burst(count).

В ручном factory-пути позиция, возвращённая фабрикой, трактуется как смещение относительно позиции исходной сущности. Runtime добавляет к ней текущую позицию источника. ParticleEmitterInstance обновляет эту позицию при каждом вызове Update/Burst; используются только координаты позиции, без scale/rotation.

ParticleRuntime предоставляет CreateEmitter, RemoveEmitter, EmitterCount, Update, Render и Dispose.

### Управление из EngineRuntime

EngineRuntime.Particles создаётся при первом обращении. Кроме того, EngineRuntime.Update создаёт particle runtime автоматически, когда в ECS World появляется хотя бы один ParticleEffectComponent, затем вызывает его Update.

В стандартном EngineGame Runtime вызывает RenderParticles() в render-фазе после пользовательского OnRender, Tilemap и Sprite rendering. При собственной реализации приложения ответственность за вызовы ParticleRuntime.Update и ParticleRuntime.Render остаётся у приложения.

### Владение ресурсами

У ParticleRuntime есть два конструктора:

- Без ITextureResourceManager: Runtime создаёт собственный TextureResourceManager и освобождает его при Dispose().
- С переданным ITextureResourceManager: Runtime использует внешний manager и не освобождает его.

При работе через EngineRuntime texture manager разделяется с другими runtime renderer-системами и освобождается самим EngineRuntime. Загруженные ParticleEffectDefinition выгружаются при удалении компонентного emitter, замене эффекта, уничтожении source entity или завершении particle runtime.

## 7. ParticleRenderer и границы текущего отображения

ParticleRenderer находится в Engine.Graphics2D.Particles. Он принимает IGraphicsDevice, Camera2D и либо IContentManager, либо внешний ITextureResourceManager.

Render(particleSystem, texturePath, layer) загружает текстуру через texture resource manager и отправляет каждую подходящую частицу как обычный квадратный sprite в общий render queue:

- позиция частицы трактуется как центр спрайта;
- используется только X/Y;
- Size применяется одинаково по обеим осям;
- Camera2D передаётся в SpriteRenderer.DrawWorld для проверки видимости;
- частицы с нечисловыми X/Y или Size, а также с размером <= 0, пропускаются.

Текущий renderer не использует Particle.Rotation и Z-координату. В структуре Particle нет per-particle color/alpha, поэтому renderer не задаёт индивидуальную окраску или прозрачность частиц. Это текущая 2D-визуализация, а не универсальный renderer для всех графических сценариев.

## 8. Проверки реализации и ограничения

В Engine.Tests есть отдельные проверки для:

- дробного аккумулятора и burst в ParticleEmitterTests;
- ёмкости, перемещения, времени жизни и удаления в ParticleSystemTests;
- фабрики и инициализаторов в ParticleEmitterRuntimeTests;
- порядка инициализаторов и модификаторов;
- детерминизма, диапазонов и burst в ParticleEffectSimulationTests;
- загрузки .particle.json и поддерживаемых форм/модификаторов;
- сериализации и десериализации ParticleEffectDefinition.

Эти тесты подтверждают отдельные контракты модели и формата, но сами по себе не доказывают производительность эффекта с большим количеством частиц или полную пригодность renderer для любого игрового сценария.

Итоговые границы текущей реализации:

1. Хранилище частиц имеет фиксированную ёмкость; автоматически не растёт.
2. Запрос эмиссии, который не помещается в систему, не откладывается на следующие кадры.
3. Базовая симуляция выполняется последовательно на CPU.
4. JSON-формат и built-in simulation поддерживают фиксированный набор форм и модификаторов.
5. Стандартная визуализация — 2D sprites; Rotation, Z и per-particle color/alpha не обрабатываются.

## 9. Связанные документы

- [Graphics2D API](Graphics2D.md) — sprite renderer и общая 2D-графическая интеграция.
- [Content API](Content.md) — типизированная загрузка .particle.json и другие content loaders.
- [ECS API](ECS/README.md) — компонентная модель и ECS World.
- [Core API](Core.md) — детерминированный генератор случайных чисел и общая инфраструктура.
- [API README](README.md) — индекс практической API-документации.
