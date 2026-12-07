# Engine.Tooling — API Reference

Практическое руководство по runtime-инструментам разработки игр из `Engine.Tooling`: проверке ECS/Physics, профилированию, диагностической консоли, инспекции сущностей и debug visualization.

Документ охватывает только механизмы, которые можно использовать в игровом приложении. Внутренние инструменты редактора, сборки и разработки самого движка сюда не входят. Базовые диагностические контракты и метрики находятся в [Core API](Core.md#10-диагностика-логирование-и-метрики), а композиция инструментов в `EngineRuntime` — в [Runtime API](Runtime.md).

## 1. Подключение к EngineRuntime

`EngineRuntimeOptions.ToolingEnabled` управляет созданием набора runtime-инструментов. По умолчанию значение `true`.

При включённых инструментах Runtime создаёт:

- `ValidationService` с `WorldValidator` и `PhysicsValidator`;
- `DebugConsole`, реестр debug-команд и `EngineConsole`;
- `Profiler`, а по запросу — `FrameTimingProfiler` и `SchedulerProfiler`;
- `WorldInspectionService`;
- `PhysicsDebugVisualizer`, `DebugDrawList`, `DebugVisualizationService` и `DebugVisualizationRenderer`.

В соответствующих свойствах `EngineRuntime` эти сервисы nullable: при `ToolingEnabled = false` они не создаются.

Для headless Runtime без графических и прочих application services используй `ToolingEnabled = false`:

~~~csharp
using var runtime = new EngineRuntime(
    new EngineRuntimeOptions
    {
        ToolingEnabled = false
    });
~~~

Конструктор `EngineRuntime(EngineRuntimeOptions)` отклоняет включённый tooling, поскольку для debug visualization ему требуется графический сервис. Для включённых инструментов используй конструктор с заполненным `EngineRuntimeServices` или стандартный Desktop Host.

Если `ToolingEnabled = false`, базовая диагностика через `DiagnosticCollector` и `DiagnosticReporter` остаётся доступной, но консоль, profiler, validation и debug visualization отсутствуют.

## 2. Validation

Namespace: `Engine.Tooling.Validation`.

Validation позволяет объединить несколько проверок состояния в один результат. Основные контракты:

| Тип | Назначение |
|---|---|
| `IValidator` | Контракт проверки, возвращающий `ValidationResult` |
| `ValidationService` | Регистрация validators и объединение результатов |
| `ValidationContext` | Контекст проверки с флагом `DevelopmentMode` |
| `ValidationResult` | Список issues и итоговый `IsValid` |
| `ValidationIssue` | Severity, Code и Message |
| `ValidationSeverity` | `Info`, `Warning`, `Error` |
| `WorldValidator` | Проверка ECS World и описания компонентов |
| `PhysicsValidator` | Проверка обязательных ECS-конфигураций Physics 2D |
| `ContentValidator` | Проверка соответствия Content Catalog зарегистрированным loaders |

### 2.1. Использование

Runtime по умолчанию регистрирует `WorldValidator` и `PhysicsValidator`. Дополнительные validators можно зарегистрировать до вызова `Validate`:

~~~csharp
using Engine.Tooling.Validation;

var validation = runtime.Validation;

if (validation is not null)
{
    var result = validation.Validate(
        new ValidationContext());

    foreach (var issue in result.Issues)
    {
        Console.WriteLine(
            $"[{issue.Severity}] {issue.Code}: {issue.Message}");
    }

    if (!result.IsValid)
    {
        // В результате присутствует хотя бы одна ошибка.
    }
}
~~~

`Register` запрещает повторную регистрацию того же экземпляра validator. `Unregister` удаляет зарегистрированный экземпляр. Проверки выполняются последовательно в порядке регистрации, результаты объединяются.

`ValidationResult.IsValid` возвращает `false` только при наличии issue с уровнем `Error`. Issues уровня `Warning` и `Info` не делают результат невалидным.

### 2.2. Встроенные проверки

`WorldValidator` проверяет данные, предоставленные ECS inspector: валидность и уникальность EntityId, существование сущностей, соответствие EntityCount, типы компонентов и возможность получить значения компонентов.

`PhysicsValidator` проверяет три конфигурационных условия:

- Dynamic/Kinematic body или body с collider должен иметь `WorldTransform2D`;
- сущность с `Collider2D` должна также иметь `PhysicsBody2D`;
- Dynamic и Kinematic body не должны иметь `TransformParent2D`, поскольку Physics и transform hierarchy конкурировали бы за мировую трансформацию.

`ContentValidator` не регистрируется автоматически в Runtime. Для его использования передай ему `IContentCatalog` и `IContentLoaderRegistry` и зарегистрируй вручную. Он выдаёт Warning, если для asset не найден loader, и Error, если для одного asset type найдено несколько loaders.

**Ограничение текущей реализации:** свойство `ValidationContext.DevelopmentMode` сейчас не влияет на встроенные validators. Все три выполняют свои проверки независимо от значения этого флага. Сам `ValidationService` также не перехватывает исключения из пользовательских validators.

### 2.3. Команда validate

При включённых инструментах Runtime добавляет команду `validate`. Она запускает текущий `ValidationService` и сообщает общее число ошибок или предупреждений. Подробный список issues доступен непосредственно через `ValidationResult.Issues`; встроенная команда не выводит каждую issue отдельно.

## 3. Profiling

Namespace: `Engine.Tooling.Profiling`.

| Тип | Назначение |
|---|---|
| `IProfiler` | Контракт измеряемой scope-операции |
| `Profiler` | Сбор метрик и длительности именованных scopes |
| `SchedulerProfiler` | Автоматическое измерение выполнения систем через события Scheduler |
| `FrameTimingProfiler` | Кольцевой буфер измерений кадров и статистика |
| `FrameTimingSample` | Длительности отдельных фаз одного кадра |
| `FrameTimingStatistics`, `TimingStatistics` | Average, Minimum, Maximum, P95 и P99 |

### 3.1. Профилирование Runtime

`EngineRuntime.StartProfiling()` включает `Profiler`, создаёт `FrameTimingProfiler` и подключает `SchedulerProfiler`. Когда к Runtime прикреплён игровой цикл, frame timing recorder подключается к нему автоматически.

~~~csharp
runtime.StartProfiling();

// Во время работы приложения:
var frameStats = runtime.FrameTimingProfiler?.GetStatistics();
var metrics = runtime.Profiler?.Metrics;

runtime.StopProfiling();
~~~

`StopProfiling` останавливает сбор, но сохраняет уже полученные данные. Повторный `StartProfiling` начинает новую сессию и очищает предыдущие результаты. При `Shutdown` и `Dispose` Runtime прекращает активное профилирование.

`FrameTimingProfiler` по умолчанию хранит до 1024 последних samples. После заполнения новые записи заменяют самые старые. Для каждой фазы вычисляются среднее, минимум, максимум, P95 и P99:

- Frame Interval;
- Update CPU;
- FixedUpdate CPU;
- Render CPU;
- EndFrame CPU.

Первый кадр не формирует sample, так как для расчёта Frame Interval требуется предыдущая временная отметка. Frame profiler измеряет CPU-время фаз, а не GPU execution time.

### 3.2. Именованные scopes

Для пользовательского участка кода можно использовать `Profiler.BeginScope`:

~~~csharp
using var scope = runtime.Profiler?.BeginScope("AI.DecisionUpdate");

UpdateNpcDecisions();
~~~

При неактивном сборе возвращается no-op scope. Во время capture Profiler записывает количество вызовов и длительность scope. Имена метрик должны быть стабильными, если их требуется анализировать между кадрами.

`SchedulerProfiler` измеряет системные вызовы по имени фазы и типа системы. Он подключается и отключается методами Runtime; создавать его вручную обычно не требуется.

`Profiler.RecordFrame()` остаётся отдельной ручной точкой записи кадров для сценариев, не использующих штатную интеграцию `FrameTimingProfiler`. Runtime/GameLoop не вызывает этот метод вместо frame timing recorder.

### 3.3. Команда profile

Runtime регистрирует команду:

- `profile start` — начать сбор;
- `profile stop` — остановить сбор, сохранив данные;
- `profile status` — показать состояние и число samples;
- `profile report` — вывести статистику фаз;
- `profile reset` — очистить накопленные метрики и samples.

Команда `metrics` показывает метрики `Profiler`, в том числе данные scheduler scopes. Команда `profile report` использует `FrameTimingProfiler`.

## 4. Debug Console и команды

Namespace: `Engine.Tooling.Debugging`; модели сообщений и истории находятся в `Engine.Tooling.Console`.

Основные типы:

| Тип | Назначение |
|---|---|
| `DebugCommandRegistry` | Реестр команд по имени без учёта регистра |
| `IDebugCommand` | Контракт пользовательской debug-команды |
| `DebugCommandResult` | Результат выполнения команды |
| `DebugConsole` | Исполнение команд, история, сообщения и output sinks |
| `EngineConsole` | Упрощённая facade для выполнения команд и записи сообщений; Runtime использует вариант, перенаправляющий вызовы в DebugConsole |
| `ConsoleMessage`, `ConsoleHistory` | Модель сообщения и ограниченная история команд |
| `DebugConsoleOverlay` | Необязательная экранная консоль на базе text input и graphics |
| `IConsoleSink` | Приёмник сообщений консоли |
| `SystemConsoleSink` | Вывод сообщений в системную консоль |
| `ConsoleLogger` | Адаптер `ILogger` к DebugConsole |
| `ConsoleDiagnosticSink` | Адаптер `IDiagnosticSink` к DebugConsole |

### 4.1. Пользовательская команда

Команды реализуют `IDebugCommand` и регистрируются через `DebugConsole.RegisterCommand` или `DebugCommandRegistry.Register`.

~~~csharp
using Engine.Tooling.Debugging;

public sealed class GameStatusCommand : IDebugCommand
{
    public string Name => "game.status";

    public string Description => "Displays game status.";

    public DebugCommandResult Execute(
        IReadOnlyList<string> arguments)
    {
        if (arguments.Count != 0)
        {
            return DebugCommandResult.Fail("Usage: game.status");
        }

        return DebugCommandResult.Ok("Game is running.");
    }
}

// После создания Runtime:
runtime.Console?.RegisterCommand(new GameStatusCommand());
var result = runtime.Console?.Execute("game.status");
~~~

Имена команд в registry сравниваются без учёта регистра. Аргументы разделяются пробелами; текст в двойных кавычках передаётся одним аргументом. Неэкранированные вложенные кавычки и escape-последовательности tokenizer не поддерживает.

`DebugConsole.Execute` возвращает `DebugCommandResult`. Исключение, выброшенное пользовательской командой, преобразуется в неуспешный результат и сообщение консоли.

DebugConsole хранит ограниченный буфер сообщений (по умолчанию 5000) и историю команд (по умолчанию 100). `ConsoleMessage` содержит UTC timestamp, уровень, текст, необязательный code и exception. Sink получает каждое новое сообщение; стандартный `SystemConsoleSink` выводит его в `System.Console`. `EngineConsole` предоставляет аналогичные операции записи и выполнения и может работать как самостоятельная консоль с registry либо перенаправлять вызовы в существующий `DebugConsole`.

### 4.2. Встроенные команды Runtime

Runtime регистрирует следующие команды, если tooling включён:

| Команда | Назначение |
|---|---|
| `help` | Список зарегистрированных команд |
| `validate` | Запуск ValidationService |
| `entities` | Список ECS-сущностей |
| `inspect <entityIndex>` | Просмотр компонентов сущности |
| `metrics` | Метрики Profiler |
| `profile <action>` | Управление frame timing capture |
| `physics.debug <on\|off>` | Включение/выключение PhysicsDebugVisualizer |

Команды `pause`, `resume` и `step` регистрируются дополнительно после `EngineRuntime.AttachGameLoopController`. Desktop Host прикрепляет GameLoop автоматически, если tooling включён. При собственной композиции приложения этот метод нужно вызвать самостоятельно, передав объект с контрактом `IGameLoopController`.

### 4.3. Экранная консоль

`DebugConsoleOverlay` не создаётся и не обновляется автоматически Runtime или Desktop Host. Это вспомогательный UI-класс, который приложение может создать самостоятельно, передав `DebugConsole`, `ITextInput`, `IInput`, scroll action, `IGraphicsDevice` и размеры окна.

Приложение должно вызывать `Update()` каждый кадр и `Render()` во время активного graphics frame. По умолчанию F1 открывает/закрывает overlay, Escape закрывает его, Enter выполняет введённую команду, Up/Down перемещают историю, а scroll action управляет прокруткой вывода. Максимальная длина вводимой команды — 256 символов.

## 5. Entity Inspection

Namespace: `Engine.Tooling.Inspection`.

`WorldInspectionService` оборачивает `IWorldInspector` и предоставляет:

- `GetEntities()` — список EntityId;
- `InspectEntity(entity)` — EntityId и значения компонентов в виде `ComponentInspection`.

Runtime создаёт сервис для своего `EcsWorld.Inspector` и использует его в командах `entities` и `inspect`.

Inspection предназначен для чтения и диагностики. Значения компонентов выдаются как объекты и не являются ссылками для изменения компонентов исходного ECS World. Для записи используй обычный ECS API. Сервис также не является механизмом редакторских документов или управления выделением.

## 6. Debug Visualization

Namespace: `Engine.Tooling.DebugVisualization`.

`DebugDrawList` накапливает примитивы:

| Тип | Данные |
|---|---|
| `DebugLine` | Начальная и конечная FixedVector2, цвет, слой |
| `DebugRectangle` | FixedBounds2, цвет, слой и признак заполнения |
| `DebugCircle` | Центр, Fixed32 radius, цвет, слой и признак заполнения |

`DebugColor` хранит RGBA byte channels. Радиус круга должен быть больше нуля.

`IDebugVisualizationProvider.Draw(DebugDrawList)` позволяет игре добавлять собственные примитивы. `DebugVisualizationService` хранит providers и выполняет их при `Build()`; перед каждым построением draw list очищается. `DebugVisualizationRenderer` преобразует fixed-point координаты в float и отправляет graphics debug commands в world space.

### 6.1. Интеграция с Runtime

Runtime создаёт сервис и регистрирует в нём `PhysicsDebugVisualizer`. Визуализатор по умолчанию выключен; при включении он может рисовать 2D colliders и velocity-векторы.

Сам вызов отрисовки не входит в стандартный `EngineGame.Render`. Чтобы видеть debug geometry, вызови `Runtime.RenderDebugVisualization()` из своего render hook, пока graphics frame открыт:

~~~csharp
protected override void OnRender(double interpolationAlpha)
{
    Runtime.RenderDebugVisualization();
}
~~~

Встроенная команда `physics.debug on` включает визуализатор; `physics.debug off` выключает. Для пользовательских источников debug geometry зарегистрируй собственный `IDebugVisualizationProvider` в `Runtime.DebugVisualization`.

**Ограничения текущего API:** renderer предназначен для 2D примитивов и отправляет их в world space. Круги аппроксимируются 16 сегментами. В `PhysicsDebugVisualizer` отображение velocity использует отдельный цвет, а цвет collider выбирается по типу shape; публичное свойство `ColliderColor` сейчас не влияет на фактический цвет отрисовки.

## 7. Что включено автоматически

| Возможность | Tooling on | Tooling off |
|---|---|---|
| `DiagnosticCollector` и `DiagnosticReporter` | Да, диагностика также направляется в DebugConsole | Да, в collector |
| `ValidationService` с World/Physics validators | Да | Нет |
| DebugConsole и встроенные debug commands | Да | Нет |
| Entity inspection | Да | Нет |
| Profiler | Да, сбор включается отдельно | Нет |
| Frame timing profiling | Создаётся при `StartProfiling()` | Нет |
| Physics debug visualization | Создаётся, но визуализатор выключен и render вызывается вручную | Нет |

Runtime не регистрирует `ContentValidator` автоматически и не вызывает `RenderDebugVisualization` из стандартного render lifecycle.

## 8. Проверки реализации

В `Engine.Tests/Tooling/Profiling` проверяются базовый Profiler и FrameTimingProfiler: включение/остановка capture, очистка данных, кольцевой буфер, копирование samples и расчёт статистики.

В `Engine.Tests/Validation` проверяются ValidationService, WorldValidator, PhysicsValidator и команда `validate`. Интеграция профилирования и режима без tooling проверяется в `Engine.Tests/Runtime/EngineRuntimeTests.cs`.

Отдельных тестовых файлов для DebugConsoleOverlay, WorldInspectionService и DebugVisualizationService в текущем наборе `Engine.Tests` не обнаружено.
