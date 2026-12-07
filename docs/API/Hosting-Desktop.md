# Engine.Hosting.Desktop — API Reference

**Статус:** актуализировано по исходникам ветки `master`  
**Дата проверки:** 7 декабря 2026 года  
**Проекты:** `Engine.Hosting.Desktop/Engine.Hosting.Desktop.csproj`, `Engine.Hosting.Desktop.SilkNet/Engine.Hosting.Desktop.SilkNet.csproj`  
**Целевая платформа:** .NET 8

Документ описывает стандартный desktop Host, контекст приложения, настройки окна и различие между универсальным `DesktopGameHost` и готовой интеграцией `SilkNetDesktopHost`.

---

## 1. Назначение и варианты запуска

Desktop Host связывает платформенное окно, graphics context, графическое устройство, ввод, аудио, Content, EngineRuntime и Core GameLoop.

Основные пространства имён:

| Пространство имён | Назначение |
|---|---|
| `Engine.Hosting.Desktop` | Универсальный desktop Host и контекст приложения |
| `Engine.Hosting.Desktop.SilkNet` | Готовая конфигурация Silk.NET + OpenGL |

Есть два публичных способа запуска.

### 1.1. Произвольный IApplication

~~~csharp
DesktopGameHost.Run(
    context => new MyApplication(context),
    options);
~~~

Host создаёт Runtime и передаёт его вместе с другими сервисами в `DesktopGameHostContext`. Приложение самостоятельно управляет своим жизненным циклом и использованием Runtime.

### 1.2. EngineGame

~~~csharp
SilkNetDesktopHost.Run(
    runtime => new MyGame(runtime),
    new DesktopGameHostOptions
    {
        Title = "My Game",
        Width = 1600,
        Height = 900
    });
~~~

Эта перегрузка предназначена для наследников `EngineGame`. Runtime создаётся Host и передаётся в конструктор игры.

### 1.3. Разница между Host-обёртками

`DesktopGameHost` использует backend registries, заполнение которых задаёт вызывающий код через `ConfigureGraphicsBackends` и `ConfigurePlatformBackends`. Сам по себе он не регистрирует конкретную платформенную или графическую реализацию.

`SilkNetDesktopHost` перед запуском регистрирует стандартные `OpenGLDesktopGraphicsBackend` и `SilkNetDesktopPlatformBackend`, а затем вызывает пользовательские callbacks регистрации. Поэтому для стандартного запуска Silk.NET + OpenGL обычно используется именно эта обёртка.

Низкоуровневые контракты `IPlatformWindow`, `IPlatformGraphicsContext` и реализация Silk.NET описаны отдельно в [Engine.Platform API](Platform.md).

### 1.4. Отдельный контракт Engine.Hosting.IGameHost

В проекте `Engine.Hosting` находится интерфейс `IGameHost` с доступом к `IGraphicsDevice`, `IInputBackend`, `Camera2D` и методом `Run(GameLoop)`. Он не является частью описанной выше стандартной desktop-композиции:

- `DesktopGameHost` и `SilkNetDesktopHost` — статические точки входа, они не реализуют `IGameHost`;
- `DesktopWindow` реализует `IDesktopWindow`, а не `IGameHost`;
- `Engine.Runtime` не принимает `IGameHost` и не использует его для запуска игрового цикла.

Поэтому `IGameHost` не требуется игре, которая запускается через `SilkNetDesktopHost` или `DesktopGameHost`. Рассматривать его стоит только при создании собственной host-интеграции; готовой реализации этого интерфейса в стандартном Desktop Host нет.

---

## 2. DesktopGameHostOptions

Настройки Host передаются через `DesktopGameHostOptions`.

| Свойство | Значение по умолчанию | Назначение |
|---|---|---|
| `GraphicsBackend` | `OpenGL` | Ключ выбранного graphics backend |
| `PlatformBackend` | `SilkNet` | Ключ выбранного platform backend |
| `Title` | `VibeEngine Game` | Заголовок окна |
| `Width`, `Height` | `1280 × 720` | Размер окна |
| `Fullscreen` | `false` | Полноэкранный режим |
| `VSync` | `false` | Вертикальная синхронизация |
| `AssetsDirectory` | `null` | Каталог игровых ресурсов |
| `RuntimeOptions` | Новый `EngineRuntimeOptions` | Настройки Runtime |
| `InputActions` | `null` | Необязательная карта действий |

Если `AssetsDirectory` не задан, Host использует каталог `Assets` рядом с базовым каталогом приложения и создаёт его при отсутствии.

Для `DesktopGameHost` выбранные значения backend должны присутствовать в соответствующих registries. Значения OpenGL и SilkNet по умолчанию сами по себе не означают, что универсальный Host зарегистрировал реализации.

### 2.1. Настройка расширений

- `ConfigureGraphicsBackends` регистрирует дополнительные или собственные graphics backends.
- `ConfigurePlatformBackends` регистрирует platform backends.
- `ConfigureContentLoaders` добавляет загрузчики до создания ContentManager.
- `InputActions` позволяет передать заранее настроенную карту действий.

Callbacks конфигурации вызываются до создания соответствующих сервисов. При прямом вызове `DesktopGameHost.Run` registries изначально пусты: callback должен зарегистрировать и platform backend, и graphics backend, соответствующие выбранным ключам. `Register` не заменяет существующую запись: повторная регистрация того же `Kind` вызывает `InvalidOperationException`. При запуске через `SilkNetDesktopHost` стандартные SilkNet/OpenGL backend уже зарегистрированы до вызова пользовательского callback, поэтому callback предназначен для добавления других backend, а не переопределения этих же ключей.

---

## 3. DesktopGameHostContext

Контекст передаётся фабрике приложения в перегрузке `DesktopGameHost.Run(Func<DesktopGameHostContext, IApplication>, ...)`.

| Свойство | Назначение |
|---|---|
| `Runtime` | Созданный для приложения EngineRuntime |
| `Graphics` | Графическое устройство Runtime |
| `Input` | Сервис ввода |
| `Audio` | Audio Manager |
| `Camera` | Камера окна |
| `Content` | Content Manager |
| `AssetSource` | Источник файловых ресурсов |
| `InputActions` | Карта действий, используемая ActionInput |
| `WindowWidth`, `WindowHeight` | Текущий размер окна |
| `IsFullscreen` | Текущий режим; доступно чтение и запись |
| `PointerInput` | Необязательная возможность pointer input |
| `TextInput` | Сервис текстового ввода |
| `Cursor` | Сервис курсора |

Контекст также предоставляет:

- `Resized` — событие изменения размера окна;
- `ApplyWindowSettings(width, height, fullscreen, vsync)` — применение параметров окна;
- `Close()` — запрос закрытия окна и завершения игрового цикла.

`PointerInput` имеет nullable-тип: не каждый platform backend обязан предоставлять pointer input. Проверяйте наличие сервиса перед использованием.

Сам контекст не создаёт и не освобождает Runtime, Content или окно. Он снимает собственную подписку на событие Resize при Dispose; остальными ресурсами владеет Host.

---

## 4. Что создаёт стандартный Host

В текущей реализации `DesktopGameHost.Run` выполняет следующую композицию:

1. Проверяет настройки окна и Runtime, определяет каталог Assets.
2. Создаёт platform window через выбранные backend registries и инициализирует его.
3. Создаёт файловые AssetSource и ContentCatalog.
4. Регистрирует стандартные Content loaders: image textures, JSON particle effects, tile sets и tilemaps. Затем вызывает `ConfigureContentLoaders`.
5. Создаёт файловые `FileAssetSource` и `FileContentCatalog`, затем ContentManager и AudioManager с `OpenALAudioDevice`. Текущие options позволяют выбрать каталог Assets и добавить Content loaders, но не позволяют заменить AssetSource, ContentCatalog или аудиоустройство. Стандартный desktop Host жёстко использует OpenAL; для другой аудиореализации или собственного источника ресурсов нужна собственная композиция сервисов/окна, а не только замена graphics/platform backend.
6. Создаёт InputActionMap, если карта не была передана в options, и строит ActionInput на основе platform input backend.
7. Создаёт EngineRuntimeServices из graphics device, input, camera, audio, content и карты действий.
8. Создаёт EngineRuntime и DesktopGameHostContext.
9. Создаёт приложение, оборачивает его в HostedApplication и передаёт в GameLoop с частотой из `Runtime.SimulationRate`.
10. При включённых Runtime tools подключает GameLoop как контроллер паузы и пошагового выполнения.
11. Инициализирует GameLoop и запускает platform window.

Graphics device создаётся на этапе загрузки окна. DesktopWindow начинает и завершает графический кадр вокруг вызова `GameLoop.Render()`.

**Ограничение текущей SilkNet-конфигурации:** `SilkNetDesktopPlatformBackend` объявляет `GraphicsContextKind.None` поддерживаемым, но `SilkNetGraphicsContextFactory` создаёт только OpenGL context. Поскольку `DesktopWindow` всегда вызывает эту фабрику при загрузке, режим `None` через стандартный Desktop Host сейчас не работает. Используй согласованную конфигурацию SilkNet + OpenGL.

---

## 5. Кто управляет жизненным циклом Runtime

Это ключевое различие между двумя overload.

### EngineGame overload

Если фабрика создаёт наследника `EngineGame`, его sealed lifecycle methods автоматически связывают хуки игры с Runtime:

- Update вызывает Input.Update, пользовательский OnUpdate и Runtime.Update;
- FixedUpdate вызывает OnFixedUpdate и Runtime.FixedUpdate;
- Render вызывает OnRender и встроенные ECS render systems;
- Initialize и Shutdown управляют Runtime.

Порядок и ограничения этих хуков описаны в [Engine.Runtime API](Runtime.md).

### IApplication overload

Для произвольного `IApplication` Host лишь вызывает методы приложения через GameLoop. Сам Host не вызывает `Runtime.Initialize`, `Runtime.Update`, `Runtime.FixedUpdate` или `Runtime.Shutdown` вместо приложения.

Если пользовательское приложение использует Runtime, оно должно явно определить:

- когда инициализируется Runtime;
- как регистрируются и обновляются собственные системы;
- как вызываются Update и FixedUpdate;
- как выполняется отрисовка;
- когда Runtime останавливается и освобождается.

Это позволяет интегрировать собственный application framework без обязательного наследования от `EngineGame`.

---

## 6. Владение ресурсами и завершение

Во время работы Host владеет созданными им окном, графическим устройством, ContentManager, AudioManager, EngineRuntime и DesktopGameHostContext.

Переданные в пользовательскую фабрику сервисы не следует освобождать из приложения, если Host продолжает ими пользоваться. Пользовательские ресурсы приложения освобождаются в `IApplication.Shutdown()` и/или `IDisposable.Dispose()`.

Host оборачивает приложение в HostedApplication:

- при завершении GameLoop вызывает `IApplication.Shutdown()`;
- затем, если приложение реализует `IDisposable`, вызывает `Dispose()`;
- повторный Dispose обёртки безопасен.

После завершения `window.Run` Host выполняет резервную проверку остановки GameLoop и освобождает обёртку приложения. Объекты Host освобождаются через область владения метода Run, в том числе при исключении во время запуска.

`DesktopGameHostContext.Dispose()` снимает обработчик изменения размера. Он не заменяет освобождение приложения или Runtime.

---

## 7. Практический выбор

| Требование | Подход |
|---|---|
| Обычная игра на стандартном Runtime lifecycle | `SilkNetDesktopHost.Run(runtime => new MyGame(runtime))` |
| Собственный application framework, но стандартное desktop окружение | `DesktopGameHost.Run(context => new MyApplication(context))` с регистрацией backend |
| Нужен доступ к окну, pointer/text input или cursor | Использовать перегрузку с `DesktopGameHostContext` |
| Нужен собственный platform или graphics backend | Настроить соответствующий registry callback |

API Host не определяет структуру игровых сцен, ECS-модели или пользовательского рендеринга. Эти решения остаются на уровне приложения и подключаемых подсистем.
