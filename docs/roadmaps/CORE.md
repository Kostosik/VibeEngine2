# ROADMAP CORE — Engine.Core

Дата: 2026-12-22. Основание: ревью CORE-01 (842e8c731f8f8dcdc5f0e78e8b5ac3d483862b83), ревью CORE-02 (b5b8f88cec6ee61fc90b1929ecb6e1eebc1b4cf5, EventBus Fixes), ревью CORE-03 (63767e08620368c2211c6ab147d4593cd571f741), локальные результаты по сообщению разработчика. Независимая сборка и запуск тестов агентом не выполнялись.

## Цель и границы

Core предоставляет платформенно-независимые механизмы времени, выполнения приложения, событий, систем, математики, коллекций и диагностики. Правила игры остаются вне Core. Сохраняем отсутствие зависимостей Core от других проектов движка. См. [общий ROADMAP](README.md).

| Задача | Приоритет | Статус |
|---|---|---|
| CORE-01 Game Loop & Time Reliability | P0 | Завершено; локальная регрессия и запуск трёх Host подтверждены разработчиком |
| CORE-02 Event Dispatch Reliability | P0 | Реализация принята; локальная регрессия подтверждена |
| CORE-03 System Scheduler Reliability | P1 | Реализация принята; локальная регрессия подтверждена |
| CORE-04 Determinism & Math Consistency | P1 | Завершено в согласованных границах; локальная регрессия и baseline подтверждены |
| CORE-05 Collections & Allocation Efficiency | P2 | Завершено в согласованных границах; локальная регрессия и измерения подтверждены |
| CORE-06 Diagnostics & Logging | P2 | Завершено |
| CORE-07 Resource Lifecycle & Asset Identity | P2 | Завершено |
| CORE-08 Core API & Compatibility Validation | P2 | Завершено в согласованных границах |

## CORE-01 — Game Loop & Time Reliability

Реализованные этапы:

1. Time Reliability: checked-переполнение Tick; проверка SimulationRate, включая default.
2. Execution Safety: запрет повторного входа в Initialize, Update, Render, Shutdown; освобождение guard при исключении.
3. Overload Policy: DropBacklog, DropExcessTicks, PreserveBacklog.
4. Pause/Resume/Step: пауза очищает аккумулятор, запросы Step объединяются, пауза останавливает оставшиеся fixed steps, запрос shutdown отменяет pending step.
5. Lifecycle & Error Handling: исключение приложения имеет приоритет над ошибкой записи времени соответствующей фазы.
6. Diagnostics: неизменяемый снимок последнего успешного Update.
7. Host Integration: общая конфигурация GameLoopOptions, read-only диагностика Runtime, интеграция Desktop, Browser и Dedicated Server.
8. Validation & Documentation: локальная регрессия и запуск Desktop, Browser и Dedicated Server подтверждены разработчиком.

### API и семантика

EngineRuntimeOptions.SimulationRate задаёт частоту симуляции (по умолчанию 20 Hz). EngineRuntimeOptions.GameLoop содержит MaxFrameDelta (250 мс), MaxFixedStepsPerFrame (8), OverloadPolicy (DropBacklog). Существующие конструкторы GameLoop сохранены.

```csharp
var options = new EngineRuntimeOptions
{
    SimulationRate = new SimulationRate(60),
    GameLoop = new GameLoopOptions
    {
        MaxFrameDelta = Duration.FromMilliseconds(250),
        MaxFixedStepsPerFrame = 8,
        OverloadPolicy = SimulationOverloadPolicy.DropExcessTicks
    }
};
```

После достижения лимита fixed steps при наличии полного необработанного тика:

- DropBacklog очищает остаток целиком.
- DropExcessTicks удаляет полные необработанные тики, сохраняя дробный остаток.
- PreserveBacklog сохраняет остаток для последующих Update; ограничение входного delta всё равно действует.

Tick увеличивается только при попытке выполнения fixed step, не при отбрасывании времени. Интерполяция ограничена диапазоном 0–1. На паузе переменный Update и Render продолжаются, fixed update выполняется по запросу Step; интерполяция равна 1.

GameLoop.LastUpdateStatistics и EngineRuntime.LastGameLoopStatistics предоставляют InputDelta, AcceptedDelta, ClampedTime, FixedSteps, DroppedSimulationTime, Accumulator, IsOverloaded. Снимок публикуется после успешного Update; при ошибке сохраняется предыдущий. До первого Update снимок имеет нулевые значения; Runtime возвращает null без подключённой диагностики. Время, очищенное при паузе, не относится к DroppedSimulationTime. IGameLoopDiagnostics не зависит от Tooling и не заменяет IFrameTimingRecorder.

DedicatedServerHostOptions.MaximumFrameDelta и MaximumFixedStepsPerUpdate при явном задании переопределяют общие настройки. Политика берётся из RuntimeOptions.GameLoop. UpdateInterval задаёт частоту пробуждения, а не частоту симуляции.

### Ограничения

- GameLoop и чтение статистики не гарантируют потокобезопасность.
- PreserveBacklog может накапливать отставание; не гарантирует lockstep или соблюдение real-time deadlines.
- Ошибка FixedUpdate не откатывает Tick, аккумулятор и состояние приложения; автоматический повтор не предусмотрен.
- Ошибки BeginUpdate/IsCapturing не изолированы; вторичная ошибка записи времени подавляется при ошибке приложения.
- Статистика не содержит истории, накопительных счётчиков и CPU timing.
- Runtime хранит общую конфигурацию; серверные переопределения применяются при создании конкретного GameLoop.
- Запрос shutdown в Core прекращает дальнейшие fixed steps, но завершение внешнего цикла зависит от Host; единый контракт остановки требует отдельной проверки.

### Проверка

Разработчик подтвердил зелёные целевые тесты Time, GameLoop и интеграции Runtime/Server по этапам. Точные количества и журнал запуска не предоставлены; результат не является независимой проверкой указанного SHA.

Разработчик подтвердил успешную Release-регрессию Time, GameLoop, Runtime, DedicatedServerHost, ECS, Physics, World, Networking и Lockstep, а также работоспособность Desktop, Browser и Dedicated Server. Отдельные журналы сборок и проверки завершения каждого Host не предоставлены. Новая платформенная поддержка не заявляется.

## CORE-02 — Event Dispatch Reliability

### Реализация и контракт

1. Execution Safety: повторный вход в DispatchPending запрещён; guard освобождается в finally.
2. Dispatch Limits: MaxEventsPerDispatch по умолчанию 100 000, положительное значение обязательно. При превышении лимита выбрасывается InvalidOperationException до извлечения следующего события; остаток очереди сохраняется.
3. Handler Exception Contract: fail-fast с исходным исключением; текущее событие не повторяется, оставшиеся обработчики пропускаются, последующие события остаются в очереди.
4. Subscription & Disposal: изменения подписок действуют со следующего события; ClearPending очищает очередь, но не прерывает текущую доставку. Dispose во время dispatch запрещён.
5. Event Type Routing: точный фактический тип события; публикация через интерфейс допустима, подписки и HasSubscribers для интерфейсов и абстрактных типов отклоняются.
6. Allocation Efficiency: copy-on-write массивы обработчиков сохраняют порядок регистрации и стабильный снимок без ToArray при доставке.
7. Runtime Integration & Diagnostics: EngineRuntimeOptions.MaxEventsPerDispatch передаётся в EventBus; некорректный лимит отклоняется до создания подсистем.
8. Validation & Documentation: основные изменения прошли ревью, локальные регрессии подтверждены разработчиком.

Publish откладывает доставку. DispatchPending обрабатывает FIFO, включая каскадные события, до опустошения очереди или ошибки. События без подписчиков учитываются в лимите.

EventBus.LastDispatchStatistics (nullable EventDispatchStatistics) содержит InitialPendingCount, DequeuedCount, CompletedCount, RemainingPendingCount, LimitExceeded, HandlerFailed и вычисляемый IsSuccessful. Снимок обновляется после каждого начатого dispatch, включая пустой вызов и исключение; до первого вызова равен null. Доступ через runtime.Events.LastDispatchStatistics не зависит от Tooling.

### Проверка

Ревью основных исходников и EventBusTests выполнено для состояния master, соответствующего коммиту b5b8f88cec6ee61fc90b1929ecb6e1eebc1b4cf5. Разработчик подтвердил успешный локальный запуск Release-регрессии:

```powershell
dotnet test Engine.Tests/Engine.Tests.csproj -c Release --filter "FullyQualifiedName~EventBus|FullyQualifiedName~Runtime|FullyQualifiedName~ECS|FullyQualifiedName~Physics|FullyQualifiedName~World|FullyQualifiedName~Networking|FullyQualifiedName~Lockstep"
```

Целевой тест отсутствия аллокаций при dispatch заранее заполненной очереди также подтверждён разработчиком. Точные количества тестов и журналы не предоставлены. Независимый запуск, полный аудит потребителей и отдельные платформенные smoke-тесты CORE-02 не выполнены. Замечание ревью: лишний префикс /// в XML-комментарии EventBus (не блокирует реализацию).

### Ограничения

- EventBus не потокобезопасен; copy-on-write не является механизмом синхронизации.
- Лимит ограничивает число извлечённых событий за вызов, но не размер очереди, длительность обработчиков или объём их публикаций. Значение по умолчанию не подтверждено нагрузочным бенчмарком.
- Boxing структурных событий сохраняется; изменение подписок требует копирования массива.
- Полиморфная доставка не поддерживается. Запрет неконкретных типов подписки является изменением API.
- Исключения не откатывают побочные эффекты обработчиков; автоматическое восстановление или повтор доставки не предусмотрены.
- Диагностика хранит только последний dispatch, без истории, CPU timing и накопительных счётчиков.

## CORE-03 — System Scheduler Reliability

### Реализация и контракт

1. Execution Safety: общий атомарный guard для Update и FixedUpdate; повторное и конкурентное исполнение отклоняется, guard освобождается в finally.
2. Exception & Observer Contract: ошибка SystemExecuting предотвращает запуск системы; SystemExecuted вызывается после попытки исполнения, включая ошибку системы. Исходная ошибка системы имеет приоритет над вторичной ошибкой SystemExecuted.
3. Lifecycle Reliability: Dispose исключён во время исполнения, последовательный повторный Dispose безопасен; регистрации блокируются при освобождении Scheduler. Ownership экземпляров систем не изменён.
4. Dependency Graph Reliability: оба плана строятся до публикации; ошибочный Build не блокирует дальнейшую конфигурацию. Самозависимость отклоняется, диагностика показывает конкретный цикл без заблокированных downstream-систем. Порядок регистрации внутри batch и дедупликация рёбер сохранены.
5. Execution Strategy Contract: оба уровня коллекций плана защищены от изменения. Стратегия обязана соблюдать порядок batches, выполнять каждую систему ровно один раз при успешном проходе и завершать начатую работу до возврата или исключения. JobSystemExecutionStrategy пытается дождаться уже запланированных заданий при ошибке планирования, сохраняя исходное исключение.
6. Execution Efficiency: используется существующий индекс регистраций вместо линейного поиска и повторного создания словаря. Stateful sequential path сохранён.
7. Runtime Integration & Diagnostics: отдельные nullable снимки LastUpdateStatistics и LastFixedUpdateStatistics доступны через runtime.Scheduler независимо от Tooling.
8. Validation & Documentation: ревью исходников и локальная регрессия подтверждены.

SystemExecutionStatistics содержит Phase, PlannedSystemCount, StartedSystemCount, CompletedSystemCount и IsSuccessful. Снимок публикуется после начатого прохода, включая исключения и пустой план; до первого прохода соответствующей фазы равен null. Отклонённые вызовы не перезаписывают статистику. Started учитывает вход в метод системы после SystemExecuting, Completed — успешный возврат из метода системы до SystemExecuted. Ошибка наблюдателя или стратегии делает проход неуспешным. Последние снимки сохраняются после Dispose.

### Проверка

Ревью основных исходников Scheduler, execution plan, контракта стратегии, JobSystemExecutionStrategy, интеграции Runtime и наличия регрессионных тестов выполнено для состояния master, соответствующего коммиту 63767e08620368c2211c6ab147d4593cd571f741 (CORE-03.8). Разработчик подтвердил успешную локальную Release-регрессию:

```powershell
dotnet test Engine.Tests/Engine.Tests.csproj -c Release --filter "FullyQualifiedName~SystemScheduler|FullyQualifiedName~Jobs|FullyQualifiedName~Simulation|FullyQualifiedName~Runtime|FullyQualifiedName~GameLoop|FullyQualifiedName~ECS|FullyQualifiedName~Physics|FullyQualifiedName~World|FullyQualifiedName~Networking|FullyQualifiedName~Lockstep"
```

Целевой тест SequentialExecutionDoesNotAllocate подтверждён разработчиком. Точные количества тестов и журналы не предоставлены. Независимый запуск, отдельная проверка внутренних реализаций JobScope и JobCompletion, инъекция ошибки частичного планирования, платформенные smoke-тесты и измерение стоимости счётчиков не выполнялись.

### Ограничения

- Конфигурация и конкурентное чтение статистики не гарантируют потокобезопасность; регистрация возможна только до Build, один экземпляр на тип.
- Контракт пользовательских стратегий не контролируется принудительно; отсутствие зависимости не означает безопасность параллельного доступа к состоянию.
- Владелец JobScheduler обязан сохранять его до завершения исполнения: конкурентный Dispose может препятствовать ожиданию заданий. Исправление lifecycle и безопасности зависимостей относится к [JOBS-01/02](JOBS.md), дальнейшая интеграция ECS — к JOBS-05. CORE-03 сохраняет ответственность за контракт планирования и порядка выполнения систем; не дублировать разработку планировщика Jobs.
- Диагностика показывает один цикл и не предоставляет удаления ошибочных зависимостей.
- Статистика не содержит истории или CPU timing; два атомарных инкремента на систему добавляют неизмеренную вычислительную стоимость.
- Автоматическая параллельность, новые фазы и динамическая регистрация не вводились.

## CORE-04 — Determinism & Math Consistency

### Реализация и контракт

- Fixed32 и Fixed64: единое округление к ближайшему, половины от нуля; checked-переполнение, целочисленный Sqrt с округлением вниз.
- FixedVector2/3, FixedBounds2 и FixedQuaternion: расширенные промежуточные вычисления, устойчивые нормализация, расстояние, композиция и вращение; raw-форматы сохранены.
- Тригонометрические приближения сохранены, добавлены проверки точности и симметрии.
- DeterministicRandom: сохранение/восстановление состояния, rejection sampling, fixed-point значения.
- DeterministicStateHasher: FNV-1a, корректное default-состояние, Fixed64, контрольные хеши.
- DeterministicSimulationVersion.Current = 2; Replay format 2 и Peer Protocol v2 проверяют совместимость симуляции. NetworkLockstep проверяет версию и допуск при наличии Peer Protocol.

### Проверка и baseline

Разработчик подтвердил зелёные локальные тесты и предоставил результаты четырёх Release-бенчмарков (.NET 8.0.34, 16 логических процессоров). Точные количества тестов и SHA локального запуска не предоставлены. Ревью отдельных исходников выполнено; полный аудит всех потребителей и независимый запуск не проводились.

| Сценарий | Медиана |
|---|---:|
| Fixed32 Multiply | 8,4 нс/op |
| Fixed32 Divide | 12,4 нс/op |
| FixedVector2 Length | 664,5 нс/op |
| FixedVector2 Distance | 195 нс/op |
| Position Solver, 2500 контактов | 2,1134 мс |
| Velocity Solver, 2500 контактов | 8,1463 мс |
| SpatialHash, 5000 тел без контактов | 12,786 мс/step |
| Awake, 1000 контактов, 4 substeps | 21,014 мс/step |
| Transform, 5000 корней | 1,685 мс/tick |
| Transform, цепочка 500 сущностей | 0,346 мс/tick |

Во всех предоставленных измерениях управляемые аллокации равны нулю. Результаты приняты как baseline, а не доказательство отсутствия регрессий: сопоставимых замеров до CORE-04 нет. Отдельные замеры Quaternion, Random и StateHasher отсутствуют.

### Ограничения

- Межплатформенный Determinism Probe исключён из текущего этапа по решению разработчика; проверку Desktop/Browser/Server предлагается выполнить в CORE-08.
- Replay формата 1 не поддерживается; миграция не предусмотрена. Raw network sessions не проверяют версию автоматически.
- Совпадение версии движка не гарантирует совпадение игровых правил, начального состояния или порядка выполнения.
- 1000 активных контактов в измеренном сценарии превышают бюджет тика 60 Гц; оптимизация физики не входит в закрытие CORE-04.

См. [Core API](../API/Core.md), [Math API](../API/Math.md), [Networking API](../API/Networking.md).

## CORE-05 — Collections & Allocation Efficiency

Завершено в согласованных границах Engine.Core. ECS не изменялся. Статическое ревью актуальных реализаций SparseSet, Replay, ReplayFrame, ReplayPlayer, DeterministicStateHasher и CollectionsBenchmark выполнено после публикации разработчиком.

- CORE-05.1: аудит коллекций и выделений памяти.
- CORE-05.2: удалены изменяемые GetRef/AsSpan, проверены инварианты SparseSet.
- CORE-05.3: независимые dense/sparse ёмкости, резервирование и безопасный рост; CommandQueue без изменений.
- CORE-05.4: индексированный поиск Replay, read-only представления списков, обход команд без перечислителя.
- CORE-05.5: AddString использует стек до 256 байт и ArrayPool далее; формат хеша и SimulationVersion сохранены.
- CORE-05.6: целевые тесты, полная Release-регрессия и два запуска collections подтверждены разработчиком.
- CORE-05.7: актуализирован [Core API](../API/Core.md).

### Результаты измерений

.NET 8.0.34, 16 логических процессоров; 3 прогревочных и 7 измеряемых серий, медиана, управляемые аллокации текущего потока. Ниже диагностический повтор с отключённой Tiered Compilation.

| SparseSet | нс/операцию | Б/операцию |
|---|---:|---:|
| Создание с ростом (10 000 элементов) | 58769 | 262584 |
| Создание с резервированием (10 000) | 55265 | 80088 |
| Clear и повторное заполнение (10 000) | 48312 | 0 |
| Contains | 2,6 | 0 |
| Remove + Add | 8,5 | 0 |

Резервирование уменьшило аллокации на 69,5% в обоих запусках.

| Replay, кадров | Линейный, нс | Индексированный, нс |
|---:|---:|---:|
| 100 | 439 | 23,3 |
| 1000 | 3595,5 | 24,6 |
| 10000 | 34745,3 | 22,6 |

Аллокации сравнительных сценариев: 80 → 0 Б/операцию при прогретой очереди.

| AddString, UTF-8 байт | Прежний, нс | Новый, нс | Прежний → новый, Б |
|---:|---:|---:|---:|
| 16 | 42,7 | 24,3 | 40 → 0 |
| 128 | 198,1 | 228,1 | 152 → 0 |
| 256 (кириллица) | 433,1 | 391,1 | 280 → 0 |
| 257 | 308,2 | 368,5 | 288 → 0 |
| 4096 | 4506,5 | 3933,6 | 4120 → 0 |

Команды проверки: `dotnet run --project Engine.Benchmarks/Engine.Benchmarks.csproj -c Release -- --benchmark collections` и `dotnet test Engine.Tests/Engine.Tests.csproj -c Release`. Все тесты зелёные по сообщению разработчика; агент независимо не запускал сборку или тесты.

Ограничения: сравнительный линейный поиск использует новые read-only коллекции, а SparseSet сравнивается с резервированием и без него; полноценного исторического baseline нет. Измерения на одной платформе, пул прогрет, стоимость удерживаемой памяти и записи Replay не измерялась. Время AddString зависит от состава строки и JIT; отдельные сценарии медленнее прежнего алгоритма. Порог 256 байт сохранён как компромисс. Полное отсутствие регрессий не доказано. ECS, диагностика и lifecycle ресурсов вне реализации CORE-05.

## CORE-06 — Diagnostics & Logging

Завершено в согласованных границах Core. Реализации после push проверены статически; разработчик подтвердил целевые и полные Release-тесты.

- CORE-06.1: аудит контрактов и основных потребителей.
- CORE-06.2: IsEnabled, NullDiagnosticSink, фильтрация до формирования кода.
- CORE-06.3: защищённая композиция с fail-fast, ограниченный кольцевой collector и read-only представление.
- CORE-06.4: ILogger.Log и IsEnabled с совместимыми стандартными реализациями, NullLogger, передача Exception.
- CORE-06.5: стабильные типы метрик, конечные значения, проверка знака и переполнения.
- CORE-06.6: PerformanceTimer без объекта Stopwatch.
- CORE-06.7: бенчмарк diagnostics и проверка основных потребителей Runtime/Tooling.
- CORE-06.8: актуализирован [Core API](../API/Core.md).

### Проверка и baseline

.NET 8.0.34, 16 логических процессоров, стандартные настройки JIT; медианы 7 серий после 3 прогревочных. Управляемые аллокации текущего потока.

| Сценарий | нс/операцию | Б/операцию |
|---|---:|---:|
| Disabled reporter | 11,8 | 0 |
| Disabled reporter with guard | 4,4 | 0 |
| Disabled composite reporter | 32,4 | 0 |
| Enabled reporter | 33,2 | 40 |
| Bounded collector overwrite | 10,2 | 0 |
| Collector indexed read | 18,8 | 0 |
| Indexed traversal (4096) | 10529,3 | 0 |
| Foreach traversal (4096) | 36666,9 | 64 |
| Disabled diagnostic logger | 13,5 | 0 |
| Enabled diagnostic logger | 59,3 | 64 |
| Counter increment | 67,0 | 0 |
| Gauge update | 56,4 | 0 |
| Timing update | 51,7 | 0 |
| Metric lookup | 27,6 | 0 |
| Stopwatch StartNew + Elapsed | 35,7 | 40 |
| PerformanceTimer Start + Elapsed | 37,9 | 0 |
| PerformanceTimer + RecordTime | 90,9 | 0 |

Команды: `dotnet run --project Engine.Benchmarks/Engine.Benchmarks.csproj -c Release -- --benchmark diagnostics` и `dotnet test Engine.Tests/Engine.Tests.csproj -c Release`. Полная регрессия зелёная по сообщению разработчика. Независимый запуск, точное количество тестов и SHA локального запуска не подтверждены.

### Ограничения и ответственность

- Замеры одной платформы, заполненный collector и зарегистрированные метрики; нет полноценного исторического baseline. Нулевые аллокации относятся к измеренным сценариям, не ко всем вызовам. PerformanceTimer в данном сравнении на 2,2 нс медленнее Stopwatch, но устраняет 40 Б/операцию.
- Collector и метрики требуют внешней синхронизации; Runtime пока использует неограниченный collector. Лимит по количеству не гарантирует лимит памяти.
- Вызывающий код должен проверять IsEnabled до дорогого формирования аргументов. Старые ILogger получают текст исключения; прямые старые методы не фильтруются автоматически.
- Profiler совместим при отсутствии конфликтов имён метрик (Frame, Frame.FPS, имя области и суффикс .Calls); ProfileScope продолжает выделяться. Полный аудит всех косвенных потребителей не проводился.
- Core владеет общими контрактами, Runtime — доступом и координацией lifecycle без обязательного Tooling/Editor. Специализированные системы владеют семантикой метрик; Tooling агрегирует и профилирует, Editor отображает. Снимки GameLoop, EventBus и SystemScheduler не заменены. [ROADMAP_SYSTEMS, этап 6](SYSTEMS.md#9-этап-6-debugging-и-diagnostics-для-систем) отвечает за межсистемную интеграцию, не за второй Diagnostics API.

## CORE-07 — Resource Lifecycle & Asset Identity

Завершено в согласованных границах Core.

- CORE-07.1: аудит потребителей; git grep не выявил внутренних потребителей старого ResourceManager вне его реализации.
- CORE-07.2: канонический AssetPath, ordinal-идентичность, IsValid, запрет абсолютных путей и родительских сегментов.
- CORE-07.3: общий механизм разрешения пути FileAssetSource, проверка reparse points, обработка отсутствующих файлов и ранняя отмена.
- CORE-07.4: удалены ResourceManager, IResourceLoader и TextResourceLoader; типизированный lifecycle остаётся в Content.
- CORE-07.5: статическое ревью master, целевые и полные Release-тесты зелёные по сообщению разработчика. Независимый запуск и SHA локального тестирования не подтверждены. Канонический путь не выделяет новую строку, устранены повторные проверки источника; инструментальные замеры не проводились.
- CORE-07.6: актуализированы [Core API](../API/Core.md) и [Content API](../API/Content.md).

Ограничения: изменение публичного API и допустимых путей; внешние потребители не проверены. Default AssetPath невалиден. FileAssetSource не является песочницей: предки корня не проверяются, остаётся гонка между проверкой и чтением; метаданные проверяются синхронно. Переносимость имён пакета остаётся ответственностью Content. Исключения при освобождении ресурсов ContentManager требуют отдельного рассмотрения в Content, его реализация не изменена. Межплатформенные сценарии и измеренная производительность не подтверждены.

## CORE-08 — Core API & Compatibility Validation

Завершено в согласованных границах. Межплатформенная воспроизводимость исключена из обязательной проверки по решению разработчика, а не признана подтверждённой.

- CORE-08.1: сверка публичных типов и API Reference; Id перенесён в каталог IDs.
- CORE-08.2: CommandDispatcher получил лимит прохода (100 000 по умолчанию), защиту от повторного входа и Dispose во время прохода; регистрация абстрактных типов и интерфейсов запрещена в Dispatcher и ReplayCommandRegistry. Добавлены целевые тесты диспетчеризации.
- CORE-08.3: проверены зависимости проекта и исходников; внешних пакетов, ссылок на другие проекты и обнаруженных платформенных привязок нет.
- CORE-08.4: целевая проверка потребителей Simulation, Runtime, Hosting, ECS, Jobs, Networking, Content, Graphics3D, Editor и Tooling. Исправлена передача GameLoopOptions в BrowserGameHost.StartAsync.
- CORE-08.5: разработчик подтвердил локальную Release-сборку и полную регрессию.
- CORE-08.6: актуализированы [Core API](../API/Core.md) и [матрица поддержки](../SUPPORT_MATRIX.md).

### Проверка

Статически проверены ключевые изменения в master b183283a771e783c0196c51b33853833f7ede251. Команды итоговой локальной проверки: `dotnet build -c Release` и `dotnet test Engine.Tests/Engine.Tests.csproj -c Release --no-build`. Результаты зелёные по сообщению разработчика. SHA локального запуска, точное число тестов и независимый повторный запуск не подтверждены.

### Ограничения

- Аудит потребителей целевой, не исчерпывающий; внешние потребители не проверены.
- Межплатформенная воспроизводимость, фактическое применение настроек в WebGL-сессии и новые показатели производительности отдельно не проверялись.
- Диспетчеризация fail-fast, без отката состояния; исключение подписчика может прервать доставку уведомлений Replay. Требуется внешняя синхронизация.
- Избыточная проверка пути в Editor не блокирует совместимость; конфликты имён метрик Profiler остаются задачей Tooling. Lifecycle ContentManager остаётся ответственностью Content.

## Состояние ROADMAP

Все восемь задач текущего ROADMAP Core завершены в согласованных границах. Новые задачи определяются отдельным аудитом и согласованием плана.
