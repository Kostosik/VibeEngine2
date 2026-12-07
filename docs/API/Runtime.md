# Engine.Runtime — API Reference

**Статус:** актуализировано по исходникам ветки `master`  
**Дата проверки:** 7 декабря 2026 года  
**Проект:** `Engine.Runtime/Engine.Runtime.csproj`  
**Целевая платформа:** .NET 8

Документ описывает композицию Runtime, базовый класс игры, жизненный цикл систем, сервисы приложения и отдельный менеджер сцен. Низкоуровневые контракты игрового цикла и планировщика описаны в [Core API](Core.md); отдельные подсистемы — в соответствующих документах этого справочника.

---

## 1. Назначение и границы

**Engine.Runtime** собирает несколько подсистем в единый runtime-контекст игры. Он создаёт ECS World, Spatial World, Simulation, SystemScheduler, EventBus, CommandQueue, скриптовый runtime и стандартные системы физики и трансформаций.

Runtime не определяет структуру пользовательской игры и не требует использовать сцены. Игровые правила, собственные компоненты и системы остаются ответственностью проекта игры.

Основные пространства имён:

| Пространство имён | Назначение |
|---|---|
| `Engine.Runtime` | Runtime, его настройки, сервисы и базовый класс игры |
| `Engine.Runtime.Scenes` | Необязательный менеджер сцен и контракт сцены |
| `Engine.Runtime.Particles` | Runtime-интеграция частиц |
| `Engine.Runtime.Tilemaps` | Runtime-интеграция ECS tilemaps |

---

## 2. Создание Runtime и настройки

### 2.1. EngineRuntimeOptions

Настройки задаются через `EngineRuntimeOptions`:

| Свойство | Значение по умолчанию | Назначение |
|---|---:|---|
| `ChunkSize` | `32 × 32` | Размер чанка Spatial World |
| `SimulationRate` | `20` тиков/с | Частота фиксированной симуляции |
| `Physics` | Новый `PhysicsSettings2D` | Параметры физики |
| `ToolingEnabled` | `true` | Включение инструментов диагностики и отладки |

При необходимости параметры переопределяются через инициализатор:

~~~csharp
var options = new EngineRuntimeOptions
{
    ChunkSize = new ChunkSize(64, 48),
    SimulationRate = new SimulationRate(30),
    ToolingEnabled = false
};
~~~

### 2.2. Два режима создания

Runtime предоставляет два конструктора.

**Headless Runtime:**

~~~csharp
var runtime = new EngineRuntime(
    new EngineRuntimeOptions
    {
        ToolingEnabled = false
    });
~~~

Этот конструктор создаёт пустой набор `EngineRuntimeServices`. Поэтому он подходит для сценариев, которым нужны ECS, Simulation, команды, события и системы, не обращающиеся к графике, вводу, камере, аудио или Content.

Для этого конструктора обязательно `ToolingEnabled = false`. При включённых инструментах он выбрасывает `ArgumentException`, поскольку инструменты требуют графический сервис.

**Runtime с сервисами приложения:**

~~~csharp
var services = new EngineRuntimeServices(
    graphics,
    input,
    camera,
    audio,
    content,
    inputActions);

var runtime = new EngineRuntime(
    new EngineRuntimeOptions(),
    services);
~~~

Конструктор `EngineRuntimeServices` требует реализации графики, ввода, камеры, аудио и Content. Карта `InputActionMap` необязательна. Если она не передана, обращение к `Services.InputActions` выбросит `InvalidOperationException`.

Когда `ToolingEnabled = true`, Runtime обращается к графическому сервису уже при создании. Следовательно, сервисы должны быть полностью настроены до вызова конструктора Runtime.

> **Важно:** `EngineGame.Update` всегда вызывает `Runtime.Services.Input.Update()`. Поэтому для игры на базе `EngineGame` недостаточно одного headless-конструктора — нужен Runtime с настроенным сервисом ввода. Headless-режим предназначен для прямого использования Runtime без этого игрового адаптера.

---

## 3. Состав Runtime

Главные публичные свойства:

| Свойство | Назначение |
|---|---|
| `EcsWorld` | ECS World, принадлежащий Runtime |
| `World` | Spatial World, связанный с тем же ECS World |
| `Services` | Сервисы приложения, переданные Runtime |
| `Scheduler` | Планировщик систем |
| `Simulation` | Управляет построением плана, Update и FixedUpdate |
| `SimulationRate` | Частота фиксированной симуляции |
| `Commands` | Очередь команд |
| `Events` | Шина событий |
| `Physics`, `PhysicsSettings` | Физическая система и её настройки |
| `SpatialSync` | Синхронизация Spatial World с ECS |
| `ScriptRegistry`, `Scripts` | Регистрация и выполнение entity scripts |
| `DiagnosticCollector`, `DiagnosticReporter` | Сбор и публикация диагностики |
| `FatalError` | Публикация критической диагностики с выбрасыванием исключения |

При включённых инструментах дополнительно создаются сервис инспекции мира, debug-команды и консоль, профилировщик, валидаторы и визуализатор отладки. Свойства этих инструментов nullable: при `ToolingEnabled = false` они не создаются. Подробные контракты и ручная интеграция описаны в [Engine.Tooling API](Tooling.md).

Свойство `Particles` лениво создаёт `ParticleRuntime` при первом обращении. Для него требуются графика, Content, камера и texture resources.

---

## 4. Системы по умолчанию

Runtime регистрирует следующие системы в своём `SystemScheduler`:

| Фаза | Система | Порядок |
|---|---|---|
| Update | `Scripts.UpdateSystem` | Выполняется в фазе Update |
| FixedUpdate | `Scripts.FixedUpdateSystem` | Выполняется в фазе FixedUpdate |
| FixedUpdate | `TransformHierarchySystem` | До `PhysicsSystem2D` |
| FixedUpdate | `PhysicsSystem2D` | После разрешения иерархии трансформаций |
| FixedUpdate | `PhysicsTransformSyncSystem` | После физики |
| FixedUpdate | `SpatialSyncSystem` | После синхронизации физики и трансформаций |

Порядок задаётся регистрациями и зависимостями систем. Это стандартная композиция Runtime, а не обязательный список для любой игры: пользователь может добавлять собственные системы и зависимости.

### 4.1. Регистрация пользовательских систем

Для игры на базе `EngineGame` предназначен хук `ConfigureRuntime()`. Он вызывается до инициализации Simulation:

~~~csharp
protected override void ConfigureRuntime()
{
    Runtime.Scheduler
        .Add(new MyMovementSystem(), SystemPhase.FixedUpdate)
        .After<PhysicsSystem2D>();
}
~~~

При прямом использовании Runtime пользовательские системы добавляются в `runtime.Scheduler` до `runtime.Initialize()`.

Во время `Simulation.Initialize()` вызывается `SystemScheduler.Build()`. После построения плана регистрация систем и изменение зависимостей блокируются. Повторный вызов `Initialize()` не поддерживается.

### 4.2. Системы, которые не регистрируются в Scheduler

Не вся runtime-интеграция представлена обычными `IUpdateSystem` или `IFixedUpdateSystem`:

- ECS audio system создаётся при появлении audio-компонентов и обновляется после `Simulation.Update`;
- ParticleRuntime создаётся при первом обращении либо при обнаружении particle-компонентов и обновляется после Simulation;
- tilemap и sprite render systems создаются при наличии соответствующих ECS-компонентов и вызываются на этапе рендеринга `EngineGame`.

Не следует считать эти подсистемы частью порядка `SystemScheduler`. Для пользовательских обновляемых систем используйте явную регистрацию через Scheduler.

---

## 5. Жизненный цикл EngineRuntime

### 5.1. Инициализация

`Initialize()` передаёт управление `Simulation.Initialize()`. Simulation строит план Scheduler. Инициализация должна выполняться один раз, после завершения регистрации пользовательских систем.

### 5.2. Update

Вызов `EngineRuntime.Update(SystemContext)` выполняет:

1. `Simulation.Update`: системы фазы Update, затем диспетчеризацию ожидающих событий;
2. обработку вывода команды пересборки движка, если инструменты включены;
3. обновление ECS audio system при наличии audio-компонентов;
4. обновление ParticleRuntime, если он был создан или в ECS появились particle-компоненты.

### 5.3. FixedUpdate

`EngineRuntime.FixedUpdate(FixedSystemContext)` передаёт фиксированный шаг в Simulation. Внутри Simulation сначала диспетчеризуются ожидающие команды, затем выполняются системы FixedUpdate и после них — ожидающие события.

### 5.4. Shutdown и Dispose

`Shutdown()` предназначен для остановки уже инициализированного Runtime. Он останавливает профилирование, завершает Simulation и освобождает runtime-подсистемы, включая созданные audio/render/particle системы и связанные texture resources.

`Shutdown()` не является заменой `Dispose()`: ECS World и Spatial World остаются до полного освобождения Runtime. Вызов Shutdown до Initialize или повторный вызов после Shutdown приводит к ошибке состояния Simulation.

`Dispose()` — окончательное освобождение Runtime. Оно безопасно при повторном вызове. Runtime завершает Simulation, если она была запущена, освобождает собственные системы и ресурсы, очищает очереди и события и освобождает World и ECS World.

Переданные через `EngineRuntimeServices` сервисы приложения принадлежат вызывающему коду или Host. Runtime использует их, но не освобождает графическое устройство, Input, Audio Manager или Content Manager.

### 5.5. Хеш состояния и профилирование

- `GetStateHash()` возвращает детерминированный хеш зарегистрированных состояний Simulation. Доступен после инициализации и до Shutdown.
- `StartProfiling()` и `StopProfiling()` управляют профилировщиком Runtime. Для профилирования требуется `ToolingEnabled = true`.
- `AttachGameLoopController(IGameLoopController)` подключает управление паузой и пошаговым выполнением к debug-командам. Метод доступен только при включённых инструментах и вызывается не более одного раза для Runtime.
- При подключённом `IFrameTimingGameLoop` Runtime может передавать игровому циклу recorder профилирования кадров.

---

## 6. EngineGame — адаптер игрового приложения

`EngineGame` наследуется от Core `Application` и связывает пользовательские хуки с Runtime. Host передаёт уже созданный `EngineRuntime` через конструктор:

~~~csharp
public sealed class MyGame : EngineGame
{
    public MyGame(EngineRuntime runtime)
        : base(runtime)
    {
    }

    protected override void ConfigureRuntime()
    {
        Runtime.Scheduler.Add(
            new MySystem(),
            SystemPhase.FixedUpdate);
    }

    protected override void OnInitialize()
    {
        // Создание игровых сущностей и начального состояния.
    }

    protected override void OnUpdate(TimeSnapshot time)
    {
        // Логика конкретной игры.
    }

    protected override void OnFixedUpdate(SimulationTime time)
    {
        // Пользовательская логика фиксированного шага.
    }

    protected override void OnRender(double interpolationAlpha)
    {
        // Собственная подготовка отрисовки.
    }

    protected override void OnShutdown()
    {
        // Освобождение ресурсов, принадлежащих игре.
    }
}
~~~

Публичное свойство `Runtime` предоставляет связанный Runtime. Защищённое свойство `InputActions` возвращает карту действий из `Runtime.Services.InputActions`; оно доступно только если карта была настроена.

### 6.1. Точный порядок хуков

| Этап | Последовательность |
|---|---|
| Initialize | `ConfigureRuntime` → `Runtime.Initialize` → `OnInitialize` |
| Update | `Runtime.Services.Input.Update` → `OnUpdate` → `Runtime.Update` |
| FixedUpdate | `OnFixedUpdate` → `Runtime.FixedUpdate` |
| Render | `OnRender` → встроенная отрисовка tilemaps → sprites → particles |
| Shutdown | `OnShutdown` → `Runtime.Shutdown` |

Методы жизненного цикла, объявленные в `EngineGame`, запечатаны (`sealed override`). Расширять поведение следует через защищённые хуки, а не через переопределение методов `Initialize`, `Update`, `FixedUpdate`, `Render` или `Shutdown`.

### 6.2. Ошибки и повторные вызовы

- Повторный `Initialize()` запрещён.
- Игровые Update/FixedUpdate/Render до успешной инициализации или после остановки завершаются `InvalidOperationException`.
- Если ConfigureRuntime или OnInitialize завершается ошибкой, EngineGame вызывает OnShutdown, пытается остановить Runtime и повторно выбрасывает исходную ошибку.
- При Shutdown пользовательский OnShutdown вызывается до остановки Runtime. Даже если пользовательская очистка завершается ошибкой, Runtime всё равно получает попытку Shutdown.
- Повторный Shutdown после завершения или неудачной инициализации не повторяет пользовательскую очистку.

---

## 7. SceneManager — необязательная интеграция

`SceneManager<TContext>` из `Engine.Runtime.Scenes` управляет жизненным циклом сцен, но **не подключается к EngineRuntime или EngineGame автоматически**.

Менеджер создаётся с пользовательским контекстом и запускается с начальной сценой:

~~~csharp
var scenes = new SceneManager<GameContext>(context);
scenes.Start(new MainMenuScene());
~~~

Контракт `IScene<TContext>` требует:

- `Initialize(context, requestScene)`;
- `Update(TimeSnapshot)`;
- `Render(interpolationAlpha)`;
- `Dispose()`.

Вызовы `scenes.Update(time)` и `scenes.Render(alpha)` выполняет сама игра. Отдельного fixed-update метода у контракта сцены нет.

`RequestScene(scene)` планирует переход. Новый объект активируется после завершения текущего Update; предыдущая сцена освобождается после успешной активации новой. Менеджер не принимает запрос перехода до Start, во время очистки или при уже ожидающем переходе.

`SceneManager.Dispose()` освобождает активную и ожидающую сцену, но не владеет переданным контекстом. Менеджер следует хранить и освобождать на стороне игры.

---

## 8. Выбор модели приложения

| Сценарий | Подход |
|---|---|
| Игра использует стандартные Runtime hooks, Input и встроенный ECS rendering | Наследоваться от `EngineGame` |
| Приложение имеет собственный жизненный цикл и само решает, когда обновлять Simulation | Реализовать `IApplication` и управлять Runtime вручную |
| Нужны ECS/Simulation без графики и сервисов Host | Создать headless Runtime с `ToolingEnabled = false` |
| Нужны переходы между сценами | Подключить `SceneManager<TContext>` явно |
| Нужен retained-mode UI | Создать `UiSystem` и явно обновлять/отрисовывать его из приложения |

`Engine.UI` — отдельная подсистема. Runtime не создаёт `UiSystem`, не управляет его layout/input/render lifecycle и не освобождает UI assets автоматически. Интеграция описана в [Engine.UI API](UI.md).

Core-контракты `IApplication`, `GameLoop`, Scheduler и Simulation описаны в [Core API](Core.md). Стандартная desktop-композиция и способы запуска представлены в [Desktop Hosting API](Hosting-Desktop.md).
