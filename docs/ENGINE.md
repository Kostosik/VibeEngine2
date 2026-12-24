# VibeEngine2

## 1. Назначение

VibeEngine2 — универсальный игровой движок на C#/.NET, предназначенный для создания различных типов игр без привязки ядра движка к конкретной игровой модели.

Основной архитектурный принцип:

> **Движок предоставляет механизмы, игра определяет смысл.**

Engine отвечает за предоставление инфраструктуры, систем, API и runtime-механизмов.

Game отвечает за конкретные правила, сущности, игровые состояния и смысл происходящего.

Поэтому в Engine не должны появляться понятия, специфичные для конкретной игры.

Например, Engine не должен содержать:

* `Player`
* `Enemy`
* `Building`
* `Server`
* `ProductionMachine`
* `ResourceChain`
* `NetworkCable`

Такие понятия относятся к игре или игровому проекту.

---

# 2. Основные архитектурные принципы

## 2.1. Domain Agnostic Engine

Engine не знает, какую именно игру он запускает.

Одна и та же инфраструктура должна позволять создавать разные типы игр:

* 2D;
* 3D;
* simulation-heavy games;
* networked games;
* single-player games;
* editor-driven projects.

Конкретная игровая логика находится за пределами Engine. Перечень направлений описывает назначение архитектуры, а не подтверждённую полноту реализации; готовность конкретных сценариев отражена в [SUPPORT_MATRIX](SUPPORT_MATRIX.md).

---

## 2.2. Mechanisms, not Meaning

Engine предоставляет механизмы:

* ECS;
* simulation;
* deterministic execution;
* networking;
* rendering;
* input;
* physics;
* audio;
* content loading;
* serialization;
* tooling;
* editor infrastructure.

Game определяет, как эти механизмы используются.

Например, Engine предоставляет `Entity`, `Component` и `System`.

Игра может использовать их для:

* персонажа;
* транспорта;
* здания;
* робота;
* частицы;
* производственной машины.

Сам Engine не должен знать, что такое «здание» или «робот».

---

## 2.3. Stable Boundaries

Основные архитектурные границы важнее количества абстракций.

Не следует создавать интерфейс или дополнительный слой только потому, что подобное решение существует в другом движке.

Новая абстракция должна решать конкретную проблему:

* разделять ответственность;
* предотвращать нежелательную зависимость;
* предоставлять реальную точку расширения;
* изолировать backend;
* обеспечивать требуемую производительность или детерминизм.

---

## 2.4. Hybrid Architecture

VibeEngine2 использует гибридный подход.

Обычный OOP применяется там, где важны:

* простота API;
* читаемость;
* управление ресурсами;
* backend implementations;
* tooling;
* editor systems.

Data-oriented подход применяется там, где он действительно необходим для производительности:

* ECS storage;
* queries;
* jobs;
* массовая обработка simulation data.

---

# 3. Архитектурные слои

Основная структура движка (логические группы, не граф ProjectReference):

```text
Game / Sandbox / Editor.Sandbox
    Runtime / Hosting / Editor / Tooling
    Специализированные механизмы:
        AI, Navigation, Animation, Particles
        Physics, World, Networking, Replication
        Graphics, Graphics2D, Graphics3D, Camera
        Audio, Input, UI, Content, Serialization
    Общие механизмы:
        ECS, Simulation, Transform, Jobs, Memory, Core
    Платформенные реализации и backends
```

Это логическая схема, а не требование, чтобы каждый проект напрямую зависел от каждого другого. Зависимости специализированных механизмов направлены к необходимым общим контрактам; фундаментальные механизмы не должны зависеть от игровой семантики. Полный перечень проектов и их прямые зависимости описаны в [PROJECT_INDEX](PROJECT_INDEX.md).

### Дополнительные специализированные механизмы

- **AI** — принятие решений, поведение, восприятие и память агентов. Игровые действия определяет игра; готовой автоматической интеграции с Navigation и Physics нет. [AI API](API/AI.md), [практическое руководство](guides/AI.md).
- **Navigation** — навигационные карты и поиск пути. Построение карты из игрового мира и движение по маршруту остаются ответственностью игры. [Navigation API](API/Navigation.md).
- **Animation** — данные клипов, воспроизведение и применение значений через bindings; не определяет конкретное представление объекта. [Animation API](API/Animation.md).
- **Particles** — модель и симуляция частиц, отдельно от Runtime-интеграции и графического представления. [Particles API](API/Particles.md).
- **Graphics3D** — специализированные 3D-графические механизмы. Наличие отдельных механизмов не означает готовый полный 3D workflow. [Графическая архитектура](architecture/GRAPHICS.md).

---

# 4. Engine.Core

`Engine.Core` содержит наиболее фундаментальные и независимые механизмы движка.

В Core находятся:

* базовая математика;
* идентификаторы;
* время;
* deterministic utilities;
* commands;
* events;
* replays;
* assets contracts;
* logging contracts;
* diagnostics;
* metrics.

Core не должен зависеть от:

* ECS;
* Graphics;
* UI;
* Networking;
* Physics;
* Editor;
* игровых концепций.

Core должен оставаться небольшим и стабильным.

Публичные контракты игрового цикла, времени, планировщика, команд, событий и базовых ресурсов описаны в [Core API](API/Core.md).

---

# 5. ECS

ECS предоставляет entity/component модель.

Основные элементы:

* `EntityId`;
* `EntityStore`;
* `ComponentStorage<T>`;
* `World`;
* queries;
* snapshots;
* deterministic state hashing.

ECS отвечает за хранение и доступ к state data.

ECS не определяет смысл компонентов.

Например:

```csharp
public struct Health
{
    public int Value;
}
```

может существовать в игре, но сам Engine не обязан иметь компонент `Health`.

Публичные операции с миром, компонентами, queries и отложенными командами описаны в [ECS API](API/ECS/README.md). ECS хранит данные; системы определяют порядок и правила их обработки.

---

# 6. Simulation

Simulation отвечает за выполнение игровой логики в фиксированном времени.

Основные механизмы:

* `Simulation`;
* `SystemScheduler`;
* `FixedSystemContext`;
* `SystemPhase`;
* `CommandQueue`;
* `EventBus`;
* fixed tick;
* system dependencies.

Systems могут задавать зависимости выполнения:

```text
System A
    ↓
System B
    ↓
System C
```

Simulation не определяет содержание игровых систем.

Она только предоставляет механизм их выполнения.

Следует различать игровой цикл и измерение времени (Core), выполнение зарегистрированных систем и обработку команд (Simulation), а также композицию подсистем и управление их жизненным циклом (Runtime). Simulation сама не создаёт игровой цикл. Подробные контракты: [Core API](API/Core.md), [Simulation API](API/Simulations.md) и [Runtime API](API/Runtime.md).

---

# 7. Determinism

Детерминированность является отдельной архитектурной частью движка.

Для неё существуют:

* `DeterministicRandom`;
* `DeterministicStateHasher`;
* `DeterministicStateHash`;
* `IDeterministicState`;
* deterministic ECS hashing;
* deterministic state processing.

Детерминированное состояние необходимо для механизмов, которым требуется воспроизводимость simulation.

В частности, это позволяет использовать:

* lockstep networking;
* replay;
* state comparison;
* desync detection.

Детерминированное хеширование, экспорт состояния и восстановление snapshot решают разные задачи. Хеш позволяет сравнивать состояние, но не восстанавливает его. Наличие этих механизмов само по себе не гарантирует детерминированность произвольной игровой логики.

Подробности: [Core — детерминизм и состояние](API/Core.md#8-детерминизм-и-состояние), [ECS — State and Snapshots](API/ECS/State-and-Snapshots.md), [Simulation API](API/Simulations.md).

---

# 8. Networking

Networking разделён на низкоуровневую транспортную инфраструктуру и более специализированные механизмы.

Основной слой:

```text
Engine.Networking
```

Он должен оставаться topology-neutral.

В нём находятся механизмы:

* network session;
* connections;
* packets;
* channels;
* reliable / unreliable delivery;
* command exchange;
* state hash exchange;
* desync detection;
* network topologies.

Lockstep — отдельный механизм синхронизации Simulation, использующий сетевые каналы, а не обязательная модель Networking.

Конкретная архитектура сетевой игры не должна заставлять `Simulation` зависеть от конкретной topology.

Например:

```text
Simulation
     ↑
Networking abstraction
     ↑
P2P / Client-Server / Other topology
```

а не:

```text
Simulation
     ↓
Server
```

`Server` и другие игровые роли являются частью конкретной игры или network architecture layer, а не универсального simulation API.

Целевая server-authoritative модель разделяет transport, peer lifecycle, Game Session, command ingress и replication. Серверная логика не должна зависеть от способа размещения (Dedicated или Listen Server). Подробности и границы текущей реализации: [сетевая архитектура](architecture/NETWORKING.md), [Networking API](API/Networking.md), [Simulation API](API/Simulations.md).

---

# 9. Replication

Состояние ECS может реплицироваться отдельным слоем:

```text
Engine.Networking.Replication
```

Replication использует ECS, Networking и Serialization. Базовая NetworkSession не запускает ECS-репликацию автоматически.

Она отвечает за передачу и применение состояния, но не определяет значение этого состояния для конкретной игры. Authority и ownership не являются взаимозаменяемыми понятиями; игровые права на действия определяются отдельно от передачи состояния.

Контракты идентичности, захвата и применения состояния описаны в [Replication API](API/Networking-Replication.md), целевой поток репликации — в [сетевой архитектуре](architecture/NETWORKING.md#55-replication-и-client-world).

---

# 10. Graphics

`Engine.Graphics` содержит backend-neutral graphics abstraction.

Он отвечает за общие механизмы:

* graphics device abstraction;
* render commands;
* render queue;
* render pipeline;
* render passes;
* render graph;
* render states;
* render targets;
* shaders;
* textures;
* buffers;
* resource handles;
* render layers.

Graphics не должен зависеть от OpenGL API или другого конкретного backend. Render Pipeline задаёт организацию отрисовки, Render Graph описывает зависимости проходов и ресурсов. Подробности: [графическая архитектура](architecture/GRAPHICS.md) и [Graphics API](API/Graphics.md).

---

Общие контракты шрифтов и TextGlyphLayout находятся в Engine.Graphics. Отдельный Engine.Graphics.Fonts реализует FontManager и изолирует StbTrueTypeSharp; OpenGL и WebGL используют его через ITextureManager. Подробнее: [архитектура Graphics](architecture/GRAPHICS.md).

# 11. Graphics backends

Конкретная graphics implementation находится отдельно.

Например:

```text
Engine.Graphics
        ↑
Engine.Graphics.OpenGL
```

Backend знает о конкретном graphics API.

Backend-neutral layer — нет.

Такой подход позволяет добавлять реализации за общей границей API. Наличие общего контракта не означает одинаковой поддержки всех возможностей каждым backend; ограничения описаны в [Graphics API](API/Graphics.md#12-backend-и-границы-поддержки) и [SUPPORT_MATRIX](SUPPORT_MATRIX.md).

---

# 12. Graphics2D

2D rendering является отдельным специализированным слоем:

```text
Engine.Graphics2D
```

Он использует общие Graphics mechanisms, но содержит 2D-specific functionality:

* sprites;
* sprite rendering;
* sprite animation rendering;
* tilemap rendering;
* world texture drawing;
* 2D render presets;
* 2D-specific rendering helpers.

При этом существующие публичные namespaces могут сохраняться ради API stability даже после разделения assemblies. Проект Engine.Graphics.2D использует имя сборки Engine.Graphics2D.

Graphics2D отвечает за представление, а не за игровую логику анимации, частиц или пространственного состояния. Подробности интеграции и публичные контракты описаны в [Graphics2D API](API/Graphics2D.md).

---

# 13. Camera

Camera является отдельной системой, а не частью Graphics. В `Engine.Camera` реализованы backend-independent `Camera2D` и `Camera3D`; для 3D также имеется `Camera3DController`.

```text
Engine.Camera
    ├── Camera2D
    ├── Camera3D
    └── Camera3DController
```

`Camera3D` предоставляет view/projection matrices, FOV, near/far planes, LookAt и настройку viewport.

Camera отвечает за преобразование между пространствами и camera-specific operations.

Например:

```text
World Space
    ↓
Camera
    ↓
Screen Space
```

Graphics может использовать Camera implementation в конкретном backend или renderer, но Camera не должна зависеть от Graphics.

Контракты камер и ограничения интеграции описаны в [Camera API](API/Camera.md) и [Runtime API](API/Runtime.md). Историческая оценка готовности 3D приведена в [отчёте аудита 3D Engine](audits/06-3D-ENGINE.md).

---

# 14. Transform and Hierarchy

Transform является отдельной универсальной частью движка:

```text
Engine.Transform
```

Transform отвечает за spatial state и hierarchy.

Основная идея:

```text
Local Transform
       ↓
Parent
       ↓
World Transform
```

Transform не является исключительно graphics concept.

Он может использоваться:

* rendering;
* physics;
* audio;
* gameplay;
* editor;
* tools.

Математические типы Transform и ECS-компоненты иерархии решают связанные, но разные задачи. Варианты 2D, 3D и fixed-point не взаимозаменяемы. См. [Transform API](API/ECS/Transforms.md).

---

# 15. Physics

Physics является отдельным механизмом simulation.

Архитектура физики разделяет представление тел и форм, обнаружение столкновений и выполнение симуляции. Наличие отдельных 2D или 3D механизмов не означает полноту соответствующего workflow. Историческая оценка состава 3D Physics и недостающих механизмов приведена в [отчёте аудита 3D Engine](audits/06-3D-ENGINE.md).

Основные механизмы:

* bodies;
* colliders;
* shapes;
* collision detection;
* collision resolution;
* physics queries;
* collision events;
* materials;
* physics settings.

Physics не знает, что именно представляет собой объект.

Collider может принадлежать:

* игроку;
* стене;
* предмету;
* зданию;
* двери;
* любому другому игровому объекту.

Эти значения определяются игрой.

Контракты физической симуляции, запросов и ограничения 2D/3D описаны в [Physics API](API/Physics.md); подтверждённые сценарии — в [SUPPORT_MATRIX](SUPPORT_MATRIX.md).

---

# 16. Audio

Audio разделён на backend-neutral API и backend implementation.

```text
Engine.Audio
      ↑
Engine.Audio.OpenAL
```

`Engine.Audio` предоставляет:

* audio device;
* audio buffer;
* audio source;
* audio listener;
* audio data;
* audio loading;
* audio resource management.

OpenAL implementation находится отдельно.

Важная граница:

```text
Engine.Audio
    не знает об OpenAL

Engine.Audio.OpenAL
    знает об Engine.Audio
    и OpenAL
```

Audio resources управляются отдельно от gameplay meaning. Runtime связывает аудиоисточники и слушателя с ECS; эта интеграция не является обязанностью backend. См. [Audio API](API/Audio.md).

---

# 17. Input

Input предоставляет абстракцию пользовательского ввода.

Конкретный window/input backend может быть реализован отдельно.

Общая архитектура должна позволять игре работать с input mechanisms без жёсткой зависимости от конкретной библиотеки. Игровые действия и их привязки отделены от получения сигналов конкретным backend. См. [Input API](API/Input.md).

---

# 18. UI

`Engine.UI` представляет retained-mode UI.

Это не игровой HUD framework, а общий UI mechanism.

Основные элементы включают:

* widgets;
* layout;
* focus;
* overlays;
* windows;
* modal dialogs;
* dropdowns;
* lists;
* scroll views;
* tooltips;
* context menus;
* text input;
* buttons;
* sliders;
* toggles.

UI предоставляет механизм взаимодействия и отображения.

Конкретное содержание UI определяется приложением или игрой. Runtime UI toolkit отделён от редакторского authoring; общий UI использует контракты Graphics и Input. См. [UI API](API/UI.md).

---

# 19. Content

`Engine.Content` отвечает за управление игровыми и engine assets.

Основные задачи:

* loading;
* catalogs;
* loaders;
* caching;
* dependency handling;
* cyclic dependency detection;
* serialization-related content operations.

Content layer отделён от конкретных subsystems. Источник ассетов отвечает за чтение данных, каталог — за сведения об ассетах, менеджер и зарегистрированные loaders — за типизированную загрузку и владение ресурсами. См. [Content API](API/Content.md).

Например:

```text
Content
   ↓
Audio Loader
   ↓
AudioData
```

или:

```text
Content
   ↓
Texture Loader
   ↓
Texture resource
```

---

# 20. Serialization

Serialization предоставляет механизм преобразования engine/game state в сохраняемое представление.

Она используется, в частности, для:

* save data;
* snapshots;
* persistent state;
* network data;
* replay-related data.

Serialization не должна определять игровую семантику. Формат и порядок полей задаются явными сериализаторами; регистрация пользовательских данных остаётся ответственностью игры. См. [Serialization API](API/Serialization.md).

---

# 21. World

World layer отвечает за организацию большого пространственного состояния.

Важное архитектурное правило:

> Spatial interest и simulation state — разные понятия.

То, что объект или chunk находится далеко от текущего игрока, не означает, что его simulation должна останавливаться.

Следовательно:

```text
Rendering / Spatial Interest
          ≠
Simulation Activity
```

Это позволяет поддерживать large-world и simulation-heavy сценарии.

Конкретная политика активности определяется приложением.

Пространственный World организует чанки и пространственный индекс сущностей, используя связанный ECS World как хранилище сущностей и компонентов. Пространственный запрос и ECS query решают разные задачи. См. [World API](API/Worlds.md).

---

# 22. Tooling

`Engine.Tooling` предназначен для инструментов разработки.

Он включает инфраструктуру для:

* inspection;
* debugging;
* validation;
* engine console;
* profiling;
* debug visualization;
* editor foundation.

Tooling не должен содержать игровые правила.

Например, validation может проверять:

```text
runtime invariants
configuration
authoring data
system consistency
```

но не должен предполагать существование конкретных игровых сущностей.

---

# 23. Editor

Editor является отдельным приложением/слоем над engine infrastructure.

Главная идея:

```text
Engine
    ↓
Editor infrastructure
    ↓
Editor.Sandbox
```

Editor использует engine mechanisms, но не определяет их.

`Editor.Sandbox` является запускаемым editor application / integration environment.

---

# 24. Game.Sandbox

`Game.Sandbox` предназначен для проверки движка в реальном сценарии.

Это не финальная игра.

Sandbox используется для:

* integration testing;
* демонстрации API;
* проверки взаимодействия систем;
* ручной проверки rendering/input/audio;
* проверки runtime integration.

Игровые элементы внутри Sandbox не являются частью Engine architecture.

---

# 25. Resource Ownership

Большинство runtime resources имеют явный lifecycle.

Например:

```text
Device
 ├── Buffer
 ├── Source
 └── Listener
```

Владение должно быть понятным.

Resource manager отвечает за ресурсы, которыми он владеет.

Object, который получил независимый runtime object, отвечает за его lifecycle согласно контракту API.

Автоматизация lifetime не должна добавляться без реальной необходимости.

---

# 26. Backend Isolation

Backend-specific API должен находиться в отдельном assembly.

Пример:

```text
Engine.Audio
        ↑
Engine.Audio.OpenAL
```

```text
Engine.Graphics
        ↑
Engine.Graphics.OpenGL
```

Backend-neutral layer определяет contracts.

Backend implementation реализует эти contracts.

Это предотвращает распространение конкретных технологий по всему движку.

---

# 27. Performance Philosophy

Производительность является важной частью архитектуры, но оптимизация не должна происходить преждевременно.

Сначала определяется корректная граница системы.

После этого производительность оптимизируется там, где есть реальная потребность.

Особенно это относится к:

* ECS;
* queries;
* jobs;
* memory;
* rendering;
* physics;
* networking.

Не следует добавлять сложные generic abstractions ради гипотетической производительности.

---

# 28. Testing Philosophy

Тесты должны проверять прежде всего архитектурные гарантии и важное поведение.

Предпочтение отдаётся небольшому количеству содержательных тестов вместо большого количества тестов каждого trivial API accessor.

Особенно важны тесты на:

* determinism;
* serialization;
* resource lifetime;
* backend boundaries;
* rendering pipeline;
* networking behavior;
* physics invariants;
* data validation.

Sandbox дополняет автоматические тесты интеграционными и ручными проверками.

---

# 29. What Engine Intentionally Does Not Contain

Engine не должен превращаться в game framework, который заранее диктует структуру игры.

В частности, Engine не должен содержать универсальные игровые понятия вроде:

```text
Player
Enemy
Building
Quest
Inventory
Weapon
ProductionMachine
ResourceChain
Server
Faction
Economy
```

если для них нет действительно domain-agnostic механизма.

Вместо этого Engine предоставляет инструменты, из которых игра может построить такие понятия самостоятельно.

---

# 30. Overall Architecture

Упрощённая модель VibeEngine2:

```text
Game (правила, состояние, композиция игровых систем)
    |
    +-- Runtime (композиция engine systems)
    |     +-- ECS / Simulation / Transform / World
    |     +-- Physics / AI / Navigation
    |     +-- Networking / Replication
    |     +-- Animation / Particles
    |     +-- Graphics / Camera / Audio / Input / UI
    |     +-- Content / Serialization
    |
    +-- Tooling (Validation / Debugging / Profiling / Inspection)
    +-- Editor (Authoring / Editor UI / Tools)

Hosting (запуск приложения, платформенные сервисы)
    +-- Desktop
    +-- Browser
    +-- Dedicated Server (headless)

Backend implementations (реализации общих контрактов)
    +-- Graphics: OpenGL / WebGL
    +-- Audio: OpenAL
```

Схема показывает логические области и точки композиции, а не обязательный набор систем каждого Runtime, порядок запуска или прямые зависимости проектов. В частности, AI и Navigation могут подключаться игрой отдельно.

Runtime собирает общие механизмы и управляет их жизненным циклом; Hosting связывает приложение с окружением запуска. Dedicated Server Host не требует клиентских устройств и сам по себе не реализует сетевой протокол или репликацию. Listen Server — способ композиции серверной роли внутри игрового приложения, а не отдельная модель authority.

См. [Runtime API](API/Runtime.md), [Desktop Hosting](API/Hosting-Desktop.md), [Server Hosting](API/Hosting-Server.md), [Browser roadmap](roadmaps/WEB.md). Готовность отдельных платформенных сценариев и ограничения следует проверять по [SUPPORT_MATRIX](SUPPORT_MATRIX.md).

---

# 31. Architectural Goal

VibeEngine2 должен оставаться engine-first системой.

Его задача — не предсказать конкретную игру, а предоставить устойчивый набор механизмов, на котором разные игры могут строить собственную архитектуру.

Итоговый принцип:

> **Engine предоставляет возможности.
> Game определяет правила.
> Sandbox проверяет интеграцию.
> Editor предоставляет инструменты создания и отладки.**
