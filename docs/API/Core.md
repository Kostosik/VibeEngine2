# Engine.Core — API Reference

**Статус:** актуализировано по исходникам ветки \`master\`  
**Дата проверки:** 22 декабря 2026 года (разделы CORE-05)  
**Проект:** \`Engine.Core/Engine.Core.csproj\`  
**Целевая платформа:** .NET 8

Документ описывает публичные механизмы проекта **Engine.Core**: базовый игровой цикл, время, системный планировщик, команды и события, низкоуровневую работу с ресурсами, детерминизм, диагностику и математические типы.

Это справочник по использованию API, а не описание внутренней архитектуры всего движка. За общей архитектурой см. [ENGINE.md](../ENGINE.md), за индексом исходных проектов — [PROJECT_INDEX.md](../PROJECT_INDEX.md).

---

## 1. Назначение и подключение

**Engine.Core** — фундаментальный проект движка. Он предоставляет общие механизмы, которые могут использовать остальные подсистемы и игровой код.

В текущем файле проекта включены:

- \`TargetFramework: net8.0\`;
- \`ImplicitUsings: enable\`;
- \`Nullable: enable\`;
- прямые ссылки на другие проекты решения отсутствуют.

Подсистема не требует подключения дополнительных проектов VibeEngine2. Для использования API достаточно ссылки на \`Engine.Core.csproj\` и соответствующих пространств имён.

Основные пространства имён:

| Пространство имён | Назначение |
|---|---|
| \`Engine.Core.Application\` | Контракт приложения, игровой цикл и управление его состоянием |
| \`Engine.Core.Time\` | Время кадра, фиксированное время симуляции, часы и тики |
| \`Engine.Core.Systems\` | Контракты систем и планировщик |
| \`Engine.Core.Simulations\` | Контракт симуляции |
| \`Engine.Core.Commands\` | Команды, очередь и диспетчеризация |
| \`Engine.Core.Events\` | События и подписки |
| \`Engine.Core.Assets\` | Пути к файлам ресурсов и источники данных |
| \`Engine.Core.Determinism\` | Детерминированный генератор и хеширование состояния |
| \`Engine.Core.Replays\` | Запись, сохранение и воспроизведение последовательностей команд |
| \`Engine.Core.Diagnostics\` | Диагностические сообщения, приёмники и метрики |
| \`Engine.Core.Logging\` | Контракт логирования |
| \`Engine.Core.Collections\` | Низкоуровневые коллекции |
| \`Engine.Core.Math\` | Векторная, матричная и fixed-point математика |
| \`Engine.Core.IDs\` | Универсальный тип идентификатора \`Id\` |

---

## 2. Приложение и игровой цикл

### 2.1. Контракт IApplication

\`IApplication\` описывает жизненный цикл приложения:

| Метод | Назначение |
|---|---|
| \`Initialize()\` | Однократная инициализация |
| \`Update(TimeSnapshot time)\` | Обновление на каждом кадре |
| \`FixedUpdate(SimulationTime time)\` | Обновление фиксированным шагом |
| \`Render(double interpolationAlpha)\` | Отрисовка с коэффициентом интерполяции |
| \`Shutdown()\` | Завершение работы и освобождение принадлежащих приложению ресурсов |

Абстрактный класс \`Application\` реализует \`IApplication\` и предоставляет виртуальные реализации методов без действий. Его можно использовать как базовый класс, переопределяя только необходимые этапы.

~~~csharp
using Engine.Core.Application;
using Engine.Core.Time;

public sealed class GameApplication : Application
{
    public override void Update(TimeSnapshot time)
    {
        // Логика, обновляемая каждый кадр.
    }

    public override void FixedUpdate(SimulationTime time)
    {
        // Логика, которой нужен фиксированный шаг.
    }

    public override void Render(double interpolationAlpha)
    {
        // Подготовка или выполнение отрисовки.
    }
}
~~~

### 2.2. GameLoop

\`GameLoop\` управляет последовательностью вызовов приложения и фиксированным шагом симуляции.

Основные конструкторы:

~~~csharp
var loop = new GameLoop(
    application,
    new SimulationRate(60));
~~~

Для внедрения часов и явной настройки ограничений доступен конструктор:

~~~csharp
var loop = new GameLoop(
    application,
    new SimulationRate(60),
    clock,
    Duration.FromMilliseconds(250),
    maxFixedStepsPerFrame: 8);
~~~

Параметры:

- \`IApplication\` — приложение, которому делегируются этапы жизненного цикла;
- \`SimulationRate\` — частота фиксированной симуляции;
- \`IClock\` — источник реального времени;
- \`maxFrameDelta\` — максимальный учитываемый интервал одного кадра;
- \`maxFixedStepsPerFrame\` — максимальное число фиксированных шагов за один вызов обновления.

В стандартном конструкторе используются \`StopwatchClock\`, ограничение кадра в 250 мс и максимум 8 фиксированных шагов за кадр.

Основные методы:

- \`Initialize()\` — инициализирует приложение и запускает часы;
- \`Update()\` — измеряет прошедшее время через внедрённый \`IClock\`;
- \`Update(Duration delta)\` — выполняет обновление с явно переданным интервалом;
- \`Render()\` — вызывает отрисовку приложения;
- \`Pause()\` и \`Resume()\` — управляют паузой;
- \`RequestStep()\` — запрашивает один фиксированный шаг, если цикл находится на паузе;
- \`RequestShutdown()\` — запрашивает завершение после текущего обновления;
- \`Shutdown()\` — завершает приложение и останавливает часы.

Доступные свойства включают \`IsInitialized\`, \`IsShutdown\`, \`IsPaused\`, \`Tick\`, \`Elapsed\`, \`Accumulator\`, \`MaxFrameDelta\`, \`MaxFixedStepsPerFrame\` и \`InterpolationAlpha\`.

### 2.3. Ограничения игрового цикла

При использовании \`GameLoop\` необходимо учитывать фактическое поведение реализации:

1. Отрицательный \`delta\` отклоняется исключением.
2. Значение \`delta\` больше \`MaxFrameDelta\` ограничивается сверху.
3. \`Update()\` приложения вызывается один раз на каждый вызов обновления игрового цикла.
4. Фиксированные обновления выполняются, пока в аккумуляторе достаточно времени и не исчерпан лимит шагов.
5. Если после достижения лимита в аккумуляторе всё ещё остался полный фиксированный шаг, остаток аккумулятора сбрасывается. Это предотвращает бесконечное накопление отставания, но означает, что часть прошедшего времени не будет симулирована.
6. Во время паузы обычный \`Update\` приложения продолжает вызываться, но время не добавляется в аккумулятор фиксированной симуляции.
7. \`Pause()\` очищает аккумулятор. \`RequestStep()\` принимается только на паузе; запрошенный шаг выполняется при следующем \`Update\`.
8. При паузе \`InterpolationAlpha\` равен 1.0.

\`RequestShutdown()\` не вызывает \`Shutdown()\` немедленно. Если запрос сделан во время \`Update\` приложения, текущий вызов игрового цикла не начинает последующие fixed-обновления. Владелец цикла должен отдельно вызвать \`Shutdown()\`.

Для использования цикла необходим следующий порядок:

~~~csharp
var loop = new GameLoop(
    new GameApplication(),
    new SimulationRate(60));

loop.Initialize();

try
{
    // Хост приложения вызывает эти методы в основном цикле.
    loop.Update();
    loop.Render();
}
finally
{
    loop.Shutdown();
}
~~~

\`GameLoop\` — низкоуровневый механизм. В обычном игровом проекте жизненный цикл обычно координируется через соответствующую подсистему Runtime и игровой Host, а не создаётся вручную.

### 2.4. Управление и измерение кадров

- \`IGameLoopController\` предоставляет \`IsPaused\`, \`Pause()\`, \`Resume()\` и \`RequestStep()\`.
- \`IFrameTimingGameLoop\` предоставляет свойство \`FrameTimingRecorder\`.
- \`IFrameTimingRecorder\` описывает точки фиксации времени Update, FixedUpdate, Render и кадра в целом.
- \`IShutdownGuard\` задаёт контракт \`CanShutdown\` и \`RequestShutdown()\` для объектов, которые должны контролировать возможность завершения работы.

Наличие этих контрактов само по себе не означает, что каждый игровой Host обязан использовать их напрямую. Интеграция базового игрового класса и систем описана в [Engine.Runtime API](Runtime.md), а desktop-композиция и управление окном — в [Desktop Hosting API](Hosting-Desktop.md).

---

## 3. Время

### 3.1. Основные типы

| Тип | Назначение |
|---|---|
| \`Duration\` | Обёртка над \`TimeSpan\` для интервалов времени |
| \`Tick\` | Беззнаковый номер фиксированного шага |
| \`SimulationRate\` | Частота фиксированной симуляции |
| \`TimeSnapshot\` | Снимок времени обычного обновления |
| \`SimulationTime\` | Данные времени фиксированного обновления |
| \`IClock\` | Контракт источника времени |
| \`StopwatchClock\` | Реализация часов на основе \`Stopwatch\` |

### 3.2. Duration

\`Duration\` содержит \`TimeSpan\` и предоставляет:

- \`Duration.Zero\`;
- \`FromSeconds(double)\`;
- \`FromMilliseconds(double)\`;
- \`TotalSeconds\` и \`TotalMilliseconds\`;
- проверку \`IsZero\` и \`IsNegative\`;
- операции сложения и вычитания.

Пример:

~~~csharp
Duration frameBudget = Duration.FromMilliseconds(16.67);
double seconds = frameBudget.TotalSeconds;
~~~

### 3.3. Фиксированная частота

\`SimulationRate\` создаётся с положительным числом тиков в секунду:

~~~csharp
var rate = new SimulationRate(60);

Duration tickDuration = rate.TickDuration;
var deterministicDelta = rate.SimulationDelta;
~~~

\`TickDuration\` возвращает обычную длительность шага, а \`SimulationDelta\` — значение \`Fixed32\`, используемое фиксированной симуляцией.

Нулевая или отрицательная частота недопустима. Слишком высокая частота также отклоняется, если её шаг не представим в текущей точности \`Fixed32\`.

### 3.4. Данные обновления

\`TimeSnapshot\` содержит:

- \`Delta\` — длительность текущего кадра;
- \`Elapsed\` — накопленное время;
- \`Tick\` — текущий номер фиксированного шага.

\`SimulationTime\` содержит:

- \`Delta\` — фиксированный шаг в формате \`Fixed32\`;
- \`Tick\` — номер выполняемого фиксированного шага.

Обычный игровой Update получает \`TimeSnapshot\`. Фиксированный Update получает \`SimulationTime\`. Не следует подменять фиксированный шаг переменной длительностью кадра в логике, для которой требуется стабильный шаг симуляции.

### 3.5. Часы

\`IClock\` предоставляет \`Elapsed\`, \`IsRunning\`, \`Start()\`, \`Restart()\` и \`Stop()\`.

\`StopwatchClock\` использует .NET \`Stopwatch\`. Собственную реализацию \`IClock\) можно передавать в расширенный конструктор \`GameLoop\`, например для контролируемого времени в тестах.

---

## 4. Системы и планировщик

В проекте \`Engine.Core\` находятся базовые контракты систем и \`SystemScheduler\`.

### 4.1. Контракты обновления

- \`IUpdateSystem.Update(SystemContext)\` — обновление на обычном шаге.
- \`IFixedUpdateSystem.FixedUpdate(FixedSystemContext)\` — обновление фиксированным шагом.
- \`SystemContext\` содержит \`TimeSnapshot\).
- \`FixedSystemContext\` содержит \`SimulationTime\).

Перечисление \`SystemPhase\` в текущей реализации содержит две фазы: \`Update\` и \`FixedUpdate\`.

### 4.2. Регистрация и выполнение

Планировщик создаётся с необязательной пользовательской стратегией выполнения:

~~~csharp
var scheduler = new SystemScheduler();

scheduler.Add(new InputSystem(), SystemPhase.Update);

scheduler.Add(new MovementSystem(), SystemPhase.Update)
    .After<InputSystem>();

scheduler.Build();

var time = new TimeSnapshot(
    Duration.Zero,
    Duration.Zero,
    Tick.Zero);

scheduler.Update(new SystemContext(time));
~~~

Для fixed-систем используется \`FixedUpdate(FixedSystemContext)\`.

\`Add(object system, SystemPhase phase)\` возвращает \`SystemRegistration\`. Регистрация поддерживает ограничения порядка:

- \`Before<TSystem>()\) — текущая система должна выполняться раньше указанного типа;
- \`After<TSystem>()\) — текущая система должна выполняться после указанного типа.

После \`Build()\` регистрация и её зависимости блокируются. Планировщик проверяет, что зависимости зарегистрированы и относятся к той же фазе. Циклические зависимости приводят к ошибке построения плана.

Другие важные свойства реализации:

- один конкретный тип системы нельзя зарегистрировать повторно;
- вызовы \`Update\` и \`FixedUpdate\` до \`Build()\` недопустимы;
- порядок внутри доступной группы определяется порядком регистрации;
- события \`SystemExecuting\` и \`SystemExecuted\` позволяют наблюдать начало и завершение выполнения системы;
- стандартная стратегия выполнения последовательная;
- пользовательская стратегия может быть передана через \`ISystemExecutionStrategy\`.

\`SystemScheduler.Dispose()\` освобождает внутренние структуры планировщика, но не вызывает \`Dispose()\` у зарегистрированных систем. Владение и освобождение экземпляров систем остаётся ответственностью кода, который их создал.

---

## 5. Команды

Команда — объект, представляющий намерение выполнить действие. В Engine.Core команда задаётся пользовательским типом, реализующим маркерный интерфейс \`ICommand\`.

Обработчик реализует \`ICommandHandler<TCommand>\`:

~~~csharp
using Engine.Core.Commands;

public sealed record DamageCommand(int Amount) : ICommand;

public sealed class DamageHandler : ICommandHandler<DamageCommand>
{
    public void Handle(DamageCommand command)
    {
        // Применить игровое действие.
    }
}
~~~

### 5.1. Очередь команд

\`CommandQueue\` предоставляет:

- \`Enqueue(ICommand)\`;
- \`TryPeek(out ICommand?)\`;
- \`TryDequeue(out ICommand?)\);
- \`Clear()\`;
- \`Count\`.

Очередь не выполняет команды самостоятельно. Она хранит их до обработки диспетчером.

### 5.2. Диспетчеризация

\`CommandDispatcher\` создаётся с экземпляром \`CommandQueue\`.

~~~csharp
var queue = new CommandQueue();

using var dispatcher = new CommandDispatcher(queue);
using var registration = dispatcher.Register(new DamageHandler());

queue.Enqueue(new DamageCommand(10));
dispatcher.DispatchPending();
~~~

\`Register<TCommand>(ICommandHandler<TCommand>)\` возвращает \`CommandHandlerSubscription\`. Освобождение подписки снимает зарегистрированный обработчик.

Особенности текущей реализации:

- регистрация допускает только конкретные типы команд; интерфейсы и абстрактные типы отклоняются;
- для каждого точного типа допускается один обработчик; поиск выполняется по фактическому типу;
- отсутствие обработчика вызывает исключение, команда остаётся в очереди;
- DispatchPending обрабатывает FIFO, включая добавленные обработчиками команды, до опустошения очереди или достижения лимита;
- DefaultMaxCommandsPerDispatch равен 100 000; перегрузка конструктора принимает положительный maxCommandsPerDispatch, свойство MaxCommandsPerDispatch доступно для чтения;
- при превышении лимита выбрасывается InvalidOperationException, оставшиеся команды сохраняются;
- повторный вход в DispatchPending и Dispose во время диспетчеризации запрещены; guard снимается в finally;
- команда извлекается до вызова обработчика; при его ошибке команда не возвращается в очередь, автоматического отката нет;
- CommandDispatched вызывается после успешного обработчика; исключение подписчика прерывает проход и может помешать последующим подписчикам;
- ClearPending очищает очередь без снятия обработчиков;
- Dispose очищает обработчики и событие, но не очищает переданную очередь;
- конкурентный доступ требует внешней синхронизации.

---

### 5.3. Guarded Dispatch (NET-05)

CommandQueue.Enqueue(command, Func<ICommand, bool>) и Enqueue<TState>(command, CommandGuard<TState>, in state) позволяют проверять команду непосредственно перед handler. TState — struct; CommandGuardPredicate<TState> принимает in TState и ICommand. CommandGuard переиспользует типизированное хранилище без boxing и замыканий на каждую команду. Capacity сохраняется после прогрева.

Отклонённая команда удаляется, учитывается в MaxCommandsPerDispatch и не вызывает CommandDispatched. Состояние освобождается также при исключении predicate, TryDequeue и Clear. TryPeek/TryDequeue — низкоуровневый доступ, не проверка авторизации; исполнять недоверенные команды следует только через Dispatcher. Predicate должен быть без побочных эффектов. Все операции на owning thread.

## 6. События

Событие — объект, реализующий маркерный интерфейс \`IEvent\`. Конкретные типы событий определяются игрой или другой подсистемой.

~~~csharp
using Engine.Core.Events;

public sealed record PlayerDiedEvent(int EntityIndex) : IEvent;

var eventBus = new EventBus();

using var subscription = eventBus.Subscribe<PlayerDiedEvent>(
    message =>
    {
        // Реакция на гибель игрока.
    });

eventBus.Publish(new PlayerDiedEvent(42));
eventBus.DispatchPending();
~~~

### 6.1. Поведение EventBus

\`EventBus\` предоставляет:

- \`Subscribe<TEvent>(Action<TEvent>)\`;
- \`Publish<TEvent>(TEvent)\`;
- \`DispatchPending()\`;
- \`HasSubscribers<TEvent>()\);
- \`ClearSubscriptions()\`;
- \`ClearPending()\`;
- \`PendingCount\`.

Подписка возвращает \`EventSubscription\), реализующую \`IDisposable\`.

В отличие от прямого вызова делегатов, \`Publish\` помещает событие в очередь. Обработчики вызываются при \`DispatchPending()\`.

Для одного типа события допускается несколько подписчиков. Доставка выполняется по точному фактическому типу события: подписка на базовый тип не означает автоматическую подписку на его производные типы.

При обработке одного события список обработчиков копируется в снимок. Изменение подписок во время обработки не изменяет текущий снимок.

---

## 7. Пути к ассетам и источники данных

### 7.1. AssetPath

\`AssetPath\` представляет относительный путь к ресурсу в терминах базовой подсистемы Engine.Core.

~~~csharp
var path = new AssetPath("textures/player.png");
string normalized = path.Value;
~~~

Конструктор нормализует разделители в /, удаляет повторные и конечные разделители и сегменты точки. Абсолютные пути, сегменты родительского каталога, двоеточия, управляющие символы, сегменты, состоящие только из пробельных символов, запрещены; пустые сегменты между разделителями нормализуются. Регистр и Unicode сохраняются; равенство и хеширование основаны на канонической строке с ordinal-сравнением. Канонический вход не требует новой строки. \`default(AssetPath)\` невалиден: \`IsValid\` возвращает false, Value может быть null, ToString возвращает пустую строку. Проверка существования файла и платформенных ограничений имён не входит в этот контракт.

### 7.2. Источники данных

- \`IAssetSource.Load(AssetPath)\` — синхронное чтение данных как \`ReadOnlyMemory<byte>\`.
- \`IAsyncAssetSource.LoadAsync(AssetPath, CancellationToken)\` — асинхронный контракт чтения.
- \`FileAssetSource\` реализует оба интерфейса и читает файлы из заданного корневого каталога.

Оба метода FileAssetSource используют общий механизм разрешения пути, проверяют IsValid, границы корня и reparse points корня и компонентов внутри него. Отсутствующие файлы и каталоги при разрешении пути приводят к FileNotFoundException; ошибки доступа не скрываются проверкой File.Exists. LoadAsync проверяет отмену до валидации пути и между проверками компонентов, передаёт токен чтению; проверки метаданных остаются синхронными. Защита не является файловой песочницей: предки корня не проверяются, возможны изменения файловой системы между проверкой и чтением. Другие источники определяют собственную модель безопасности.

~~~csharp
var source = new FileAssetSource("Assets");

ReadOnlyMemory<byte> data = source.Load(
    new AssetPath("configs/game.json"));
~~~

Асинхронная загрузка:

~~~csharp
ReadOnlyMemory<byte> data = await source.LoadAsync(
    new AssetPath("configs/game.json"),
    cancellationToken);
~~~

### 7.3. Границы ответственности

Core предоставляет идентичность ассетов и чтение байтов. Типизированная загрузка, каталог, кэш, зависимости и владение загруженными объектами относятся к [Content API](Content.md). Устаревшие ResourceManager<TResource>, IResourceLoader<TResource> и TextResourceLoader удалены в CORE-07; внешним потребителям необходимо перейти на Content или прямое чтение байтов. Специализированные менеджеры Graphics, Graphics3D и Audio не изменены.

---

## 8. Детерминизм и состояние

### 8.1. Генератор случайных чисел

\`DeterministicRandom\` — генератор псевдослучайных значений с явно задаваемым начальным состоянием.

~~~csharp
var random = new DeterministicRandom(seed);

int value = random.NextInt(0, 100);
bool decision = random.NextBool();
float normalized = random.NextFloat();
~~~

Доступные методы:

- \`NextUInt()\`;
- \`NextInt(minInclusive, maxExclusive)\`;
- \`NextBool()\`;
- \`NextFloat()\`;
- \`NextFloat(minInclusive, maxInclusive)\);
- \`NextFixed32()\` и \`NextFixed64()\` — значения в [0, 1).

При одинаковом seed и одинаковой последовательности вызовов генератор выдаёт одинаковую последовательность значений. Нулевой seed заменяется внутренним ненулевым начальным состоянием. Свойство State позволяет сохранить состояние, RestoreState(state) — восстановить его (ноль отклоняется). NextInt использует rejection sampling без modulo bias и может потреблять несколько значений генератора. Генератор не криптографический.

### 8.2. Хеширование состояния

\`IDeterministicState\` задаёт метод:

~~~csharp
void AddToHash(ref DeterministicStateHasher hasher);
~~~

\`DeterministicStateHasher.Create()\` создаёт хешер. В него можно добавлять:

- \`byte\` и \`bool\`;
- целые числа 32 и 64 бита со знаком и без знака;
- последовательности байтов;
- строки UTF-8;
- \`Fixed32\` и \`Fixed64\`;
- \`FixedVector2\`, \`FixedVector3\` и \`FixedQuaternion\`.

\`GetHash()\` возвращает \`DeterministicStateHash\`, значение которого доступно через свойство \`Value\`.

~~~csharp
var hasher = DeterministicStateHasher.Create();

hasher.AddInt32(playerHealth);
hasher.AddFixed32(position.X);
hasher.AddString(stateId);

DeterministicStateHash hash = hasher.GetHash();
~~~

`AddString` сохраняет прежнее кодирование UTF-8 с префиксом длины UInt32 little-endian и FNV-1a. До 256 байт включительно используется стек, далее — `ArrayPool<byte>.Shared` с возвратом в finally. Пул может выделять память; буферы не очищаются при возврате. Это не криптографический механизм. Версия детерминированной симуляции не изменена.

Хешер использует 64-битный FNV-1a аккумулятор. Для согласованного результата все участники должны добавлять поля в одинаковом порядке и одинаковым способом. Состав и порядок сериализуемых данных являются частью контракта детерминизма.

---

### 8.3. Версия симуляции

DeterministicSimulationVersion.Current = 2; IsCompatible проверяет точное совпадение. Версия меняется при несовместимых изменениях детерминированных алгоритмов и независима от формата сериализации, сетевого протокола и версии игровых правил. Межплатформенная воспроизводимость отдельно не подтверждена.

## 9. Replay

Подсистема Replay записывает уже обработанные команды, связывая их с номером фиксированного тика.

Основные типы:

| Тип | Назначение |
|---|---|
| \`Replay\` | Коллекция кадров воспроизведения |
| \`ReplayFrame\` | Команды одного тика |
| \`ReplayRecorder\` | Запись команд после их диспетчеризации |
| \`ReplayPlayer\` | Помещение команд выбранного тика в очередь |
| \`ReplayCommandRegistry\` | Сопоставление типов команд со стабильными идентификаторами |
| \`ReplaySerializer\` | Сохранение и загрузка файла Replay |
| \`ReplayCommandData\` | Идентификатор типа и сериализованная полезная нагрузка команды |

### 9.1. Регистрация команд

До сохранения или загрузки Replay нужно зарегистрировать используемые типы команд:

~~~csharp
var registry = new ReplayCommandRegistry();
registry.Register<DamageCommand>("game.damage");
~~~

Регистрация допускает только конкретные типы команд; интерфейсы и абстрактные классы отклоняются. Идентификатор должен быть стабильным в пределах формата сохранённых Replay. Повторная регистрация типа или идентификатора приводит к исключению.

Команды сериализуются с помощью \`System.Text.Json\`. Все типы команд должны быть совместимы с используемой JSON-сериализацией.

### 9.2. Запись

\`ReplayRecorder\` подписывается на событие \`CommandDispatcher.CommandDispatched\`.

~~~csharp
var replay = new Replay();

using var recorder = new ReplayRecorder(
    replay,
    dispatcher);

recorder.Start(Tick.Zero);

// Перед обработкой команд текущего тика:
recorder.SetTick(new Tick(1));

// Команды проходят через CommandDispatcher и попадают в Replay.

recorder.Stop();
~~~

\`SetTick\` необходимо вызвать до диспетчеризации команд соответствующего тика. Записываются только команды, обработчик которых был вызван через диспетчер. Простое добавление команды в очередь само по себе не записывает её в Replay.

### 9.3. Сохранение и воспроизведение

~~~csharp
ReplaySerializer.Save(replay, "session.replay.json", registry);

Replay loadedReplay = ReplaySerializer.Load(
    "session.replay.json",
    registry);

var player = new ReplayPlayer(loadedReplay);
player.EnqueueCommands(new Tick(1), queue);
~~~

\`ReplayPlayer.EnqueueCommands\` помещает команды указанного тика в \`CommandQueue\`; фактическая обработка по-прежнему выполняется через диспетчер.

`Replay.TryGetFrame(Tick, out ReplayFrame?)` использует существующий словарь: поиск в среднем O(1), отсутствующий тик не создаёт кадр. `ReplayPlayer` использует этот индекс и индексированный обход команд; отсутствующий тик не изменяет очередь. `Frames` и `Commands` — кешированные read-only представления живых списков, не снимки; объекты команд не становятся неизменяемыми. Порядок сохраняется. Расширение очереди может выделять память.

Текущая версия формата в \`ReplaySerializer\` — 2. Файл содержит SimulationVersion; отсутствующая или несовместимая версия отклоняется. Формат 1 не поддерживается, миграция не предусмотрена. Файл сохраняется в JSON. Неизвестная версия, незарегистрированный тип команды или некорректная структура файла приводят к ошибке загрузки.

---

## 10. Диагностика, логирование и метрики

### 10.1. Диагностические сообщения

`Diagnostic` — readonly record struct с уровнем, кодом, сообщением и необязательным Exception. Уровни `DiagnosticLevel`: Trace, Debug, Info, Warning, Error, Critical.

`IDiagnosticSink.Report(Diagnostic)` принимает сообщение; `IsEnabled(DiagnosticLevel)` по умолчанию возвращает true для совместимости существующих реализаций.

- `NullDiagnosticSink.Instance` отключает все уровни и игнорирует сообщения.
- `DiagnosticReporter` предоставляет Trace, Debug, Info, Warning, Error, Critical и IsEnabled. Проверяет непустые код и сообщение даже при отключённом уровне; формирует код source.code только после проверки фильтра.
- `CompositeDiagnosticSink` копирует массив приёмников, отклоняет null, сохраняет порядок и отправляет сообщения только включённым приёмникам. IsEnabled возвращает true при наличии хотя бы одного включённого приёмника. Пустая композиция отключена. Исключение прерывает доставку (fail-fast); владение и освобождение приёмников остаются у вызывающего кода.
- `DiagnosticCollector` предоставляет Count, MaxCount, Diagnostics и Clear. Конструктор без параметров сохраняет практически неограниченное хранение (int.MaxValue); конструктор с положительным maxCount сохраняет последние N сообщений. При заполнении перезапись старейшего сообщения выполняется за O(1). Память выделяется постепенно; лимит относится к количеству, не байтам. Diagnostics — защищённое живое read-only представление в хронологическом порядке, не снимок. Clear освобождает ссылки на сообщения, сохраняя ёмкость. Не изменяйте коллекцию во время обхода; для частого чтения предпочтителен индексный обход.

~~~csharp
var collector = new DiagnosticCollector(maxCount: 4096);
var diagnostics = new DiagnosticReporter(collector, "Game");
if (diagnostics.IsEnabled(DiagnosticLevel.Debug))
{
    diagnostics.Debug("Spawn", $"Entity count: {collector.Count}");
}
~~~

Предварительная проверка нужна для исключения затрат на вычисление аргументов и интерполяцию у вызывающего кода. Прямой вызов Report произвольного sink не гарантирует фильтрацию: это контракт конкретной реализации.

### 10.2. Фатальные ошибки

`FatalError.Throw(code, message)` и перегрузка с innerException пытаются отправить Critical, затем выбрасывают FatalEngineException. Ошибка отправки сохраняется в Exception.Data["DiagnosticReportingException"] и не подменяет фатальное исключение.

### 10.3. Логирование

`ILogger` сохраняет шесть методов Trace, Debug, Info, Warning, Error, Critical. Добавлены стандартные методы IsEnabled(level) (true по умолчанию) и Log(level, message, exception = null). Стандартный Log проверяет уровень и сообщение, фильтрует и передаёт сообщение соответствующему методу; исключение добавляется как текст Exception.ToString(). Реализация может переопределить Log для структурированной передачи исключения. Прямые вызовы старых методов фильтруются только самой реализацией.

`DiagnosticLogger` проверяет уровень, делегирует фильтрацию ILogger, формирует сообщение [code] message и передаёт Exception в Log. `NullLogger.Instance` отключает все уровни и игнорирует вызовы.

Core не определяет инфраструктуру вывода, ротации или асинхронной доставки логов.

### 10.4. Метрики

| Тип | Метод | Семантика |
|---|---|---|
| Counter | Increment(name, value = 1) | Накопление конечных неотрицательных значений |
| Gauge | Set(name, value) | Замена конечным значением, включая отрицательное |
| Timing | RecordTime(name, duration) | Замена неотрицательной длительностью в миллисекундах |

MetricCollector сравнивает непустые имена ordinal; тип фиксируется первой записью до Clear. Конфликт типа вызывает InvalidOperationException, некорректное значение — ArgumentOutOfRangeException, не конечный результат сложения Counter — OverflowException без изменения прежнего значения. Double ограничивает точность больших счётчиков. Count, TryGet, Metrics и Clear доступны; Metrics — живое read-only представление. Число имён не ограничено, история не хранится.

PerformanceTimer.Start() использует Stopwatch.GetTimestamp(), Elapsed — Stopwatch.GetElapsedTime(); default.Elapsed равен TimeSpan.Zero. Таймер неизменяемый, без создания объекта Stopwatch; это измерение длительности, не профилировщик.

### 10.5. Границы ответственности

DiagnosticCollector и MetricCollector требуют внешней синхронизации. Reporter, CompositeDiagnosticSink и DiagnosticLogger не гарантируют потокобезопасность переданных реализаций. Runtime координирует доступ и lifecycle, специализированные системы владеют семантикой метрик, Tooling агрегирует и профилирует, Editor отображает. Снимки GameLoop, EventBus и SystemScheduler сохраняются отдельно. Runtime пока использует неограниченный collector; Profiler должен избегать конфликтов имён метрик и продолжает выделять ProfileScope.

---

## 11. Математика и базовые коллекции

### 11.1. Математический API

Пространство имён \`Engine.Core.Math\` содержит векторы, кватернионы, матрицы, геометрические примитивы и fixed-point типы. В API представлены как 2D-, так и 3D-варианты.

Полное описание типов, сигнатур, соглашений преобразования, геометрических проверок и числовых ограничений вынесено в отдельное руководство: [Engine.Core.Math API](Math.md).

### 11.2. Fixed-point математика

\`Fixed32\` использует формат Q16.16, а \`Fixed64\` — Q32.32. На их основе доступны fixed-point векторы, кватернион и двумерные границы.

При использовании fixed-point вычислений важно учитывать точность и правила округления конкретного типа. Преобразования из \`float\` и \`double\` следует выполнять на внешних границах данных, а не внутри детерминированной симуляции. Детали арифметики и состав типов описаны в [Engine.Core.Math API](Math.md).
### 11.3. Идентификатор

\`Engine.Core.IDs.Id\` — универсальная обёртка над \`ulong\`. Значение 0 считается недействительным; проверка доступна через \`IsValid\`, а специальное значение — через \`Id.Invalid\`.

Этот тип не следует автоматически отождествлять с \`EntityId\` из ECS: это разные API и разные области ответственности.

### 11.4. SparseSet

`Engine.Core.Collections.SparseSet` — множество неотрицательных целых идентификаторов на основе sparse/dense-массивов.

- `Add`, `Remove`, `Contains`, `Get`, `AsReadOnlySpan`, `Clear`.
- `Count` — число элементов; `Capacity` — ёмкость dense; `SparseCapacity` — ёмкость sparse.
- Конструкторы `SparseSet(int capacity = 16)` и `SparseSet(int denseCapacity, int sparseCapacity)` принимают положительные ёмкости.
- `EnsureDenseCapacity(int capacity)` и `EnsureSparseCapacity(int capacity)` резервируют не менее указанной ёмкости, не уменьшая её. Для идентификатора v требуется sparse-ёмкость не менее v + 1.

Удаление переносит последний элемент на освободившуюся позицию; порядок не сохраняется. `Clear` сбрасывает число элементов за O(1), сохраняя ёмкости. `Contains` и `Remove` работают за O(1). Изменяемые `GetRef` и `AsSpan` удалены для защиты соответствия sparse/dense (изменение публичного API). Read-only span нельзя сохранять между мутациями. Коллекция не потокобезопасна.

Рост ограничен Array.MaxLength; это не гарантия доступности памяти. Sparse-хранилище требует память пропорционально максимальному зарезервированному идентификатору; для крайне разреженных больших ID следует выбирать другой механизм.


---

## 12. Владение ресурсами и границы использования

При работе с API Engine.Core следует учитывать следующие правила:

1. \`GameLoop\` владеет переданным ему приложением только в смысле вызова его методов жизненного цикла; само приложение отвечает за освобождение принадлежащих ему ресурсов в \`Shutdown()\`.
2. \`SystemScheduler\` не освобождает зарегистрированные системы автоматически.
3. \`CommandHandlerSubscription\` и \`EventSubscription\` нужно освобождать, когда обработчик или подписчик больше не должен получать вызовы.
4. \`ReplayRecorder\` следует освобождать, чтобы он снял подписку с \`CommandDispatcher\`.
5. Core не управляет жизненным циклом типизированных ресурсов; правила владения описаны в [Content API](Content.md).
6. \`EventBus\`, \`CommandQueue\`, \`CommandDispatcher\`, \`SystemScheduler\` используют изменяемые коллекции и не предоставляют встроенной синхронизации потоков. Не следует обращаться к одному экземпляру конкурентно без внешней синхронизации.

Engine.Core предоставляет фундаментальные механизмы. Более специализированные сценарии — полноценный Content Pipeline, ECS-мир, Runtime, физика, графика, ввод, аудио и UI — документируются в соответствующих разделах справочника API.

---

## 13. Состав публичного API по областям

Для навигации по исходникам:

- **Application:** \`Application\`, \`IApplication\`, \`GameLoop\`, \`IGameLoopController\`, \`IFrameTimingGameLoop\`, \`IFrameTimingRecorder\`, \`IShutdownGuard\`, `GameLoopOptions`, `GameLoopStatistics`, `IGameLoopDiagnostics`, `SimulationOverloadPolicy`.
- **Time:** \`Duration\`, \`Tick\`, \`SimulationRate\`, \`SimulationTime\`, \`TimeSnapshot\`, \`IClock\`, \`StopwatchClock\`.
- **Systems:** \`IUpdateSystem\`, \`IFixedUpdateSystem\`, \`SystemContext\`, \`FixedSystemContext\`, \`SystemPhase\`, \`SystemScheduler\`, \`SystemRegistration\`, \`ISystemExecutionStrategy\`, `SystemExecutionStatistics`.
- **Simulation contract:** \`ISimulation\`.
- **Commands:** \`ICommand\`, \`ICommandHandler<TCommand>\`, \`CommandQueue\`, \`CommandDispatcher\`, \`CommandHandlerSubscription\`.
- **Events:** \`IEvent\`, \`EventBus\`, \`EventSubscription\`, `EventDispatchStatistics`.
- **Assets and resources:** \`AssetPath\`, \`IAssetSource\`, \`IAsyncAssetSource\`, \`FileAssetSource\`.
- **Determinism:** \`DeterministicRandom\`, \`IDeterministicState\`, \`DeterministicStateHasher\`, \`DeterministicStateHash\`, \`DeterministicSimulationVersion\`.
- **Replay:** \`Replay\`, \`ReplayFrame\`, \`ReplayCommandData\`, \`ReplayCommandRegistry\`, \`ReplayRecorder\`, \`ReplayPlayer\`, \`ReplaySerializer\`.
- **Diagnostics:** \`Diagnostic\`, \`DiagnosticLevel\`, \`IDiagnosticSink\`, `NullDiagnosticSink`, \`DiagnosticReporter\`, \`DiagnosticCollector\`, \`DiagnosticLogger\`, \`CompositeDiagnosticSink\`, \`FatalError\`, \`FatalEngineException\`, \`Metric\`, \`MetricType\`, \`MetricCollector\`, \`PerformanceTimer\`.
- **Logging:** `ILogger`, `NullLogger`.
- **Collections:** \`SparseSet\`.
- **Math:** полный состав математического API — в [Engine.Core.Math API](Math.md).
- **IDs:** \`Engine.Core.IDs.Id\`.

