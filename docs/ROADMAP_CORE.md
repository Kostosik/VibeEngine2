# ROADMAP CORE — Engine.Core

Дата: 2026-12-21. Основание: выборочная проверка master (842e8c731f8f8dcdc5f0e78e8b5ac3d483862b83), локальные результаты тестов по сообщению разработчика. Независимая сборка и платформенные smoke-тесты в рамках этой актуализации не выполнялись.

## Цель и границы

Core предоставляет платформенно-независимые механизмы времени, выполнения приложения, событий, систем, математики, коллекций и диагностики. Правила игры остаются вне Core. Сохраняем отсутствие зависимостей Core от других проектов движка. См. [общий ROADMAP](ROADMAP.md).

| Задача | Приоритет | Статус |
|---|---|---|
| CORE-01 Game Loop & Time Reliability | P0 | Реализовано; целевые локальные тесты подтверждены разработчиком; итоговая проверка открыта |
| CORE-02 Event Dispatch Reliability | P0 | Не начато |
| CORE-03 System Scheduler Reliability | P1 | Не начато |
| CORE-04 Determinism & Math Consistency | P1 | Не начато |
| CORE-05 Collections & Allocation Efficiency | P2 | Не начато |
| CORE-06 Diagnostics & Logging | P2 | Не начато |
| CORE-07 Resource Lifecycle & Asset Identity | P2 | Не начато |
| CORE-08 Core API & Cross-Platform Validation | P2 | Не начато |

## CORE-01 — Game Loop & Time Reliability

Реализованные этапы:

1. Time Reliability: checked-переполнение Tick; проверка SimulationRate, включая default.
2. Execution Safety: запрет повторного входа в Initialize, Update, Render, Shutdown; освобождение guard при исключении.
3. Overload Policy: DropBacklog, DropExcessTicks, PreserveBacklog.
4. Pause/Resume/Step: пауза очищает аккумулятор, запросы Step объединяются, пауза останавливает оставшиеся fixed steps, запрос shutdown отменяет pending step.
5. Lifecycle & Error Handling: исключение приложения имеет приоритет над ошибкой записи времени соответствующей фазы.
6. Diagnostics: неизменяемый снимок последнего успешного Update.
7. Host Integration: общая конфигурация GameLoopOptions, read-only диагностика Runtime, интеграция Desktop, Browser и Dedicated Server.
8. Validation & Documentation: документация подготовлена; итоговая регрессия и платформенные проверки остаются открытыми.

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

Перед закрытием CORE-01: Release-сборки Desktop, Browser, Server; регрессия Time, GameLoopTests, EngineRuntimeTests, DedicatedServerHost, ECS, Physics, World, Networking/Lockstep; smoke-тест запуска и завершения каждого Host. Зафиксировать фактический SHA и результаты. Не объявлять новую платформенную поддержку без проверки.

## Следующие задачи

- CORE-02: определить контракт EventBus (повторный вход, подписки во время dispatch, исключения, границы очереди, порядок); проверить потребителей и аллокации. Критерий: предсказуемая доставка и целевые регрессии.
- CORE-03: проверить граф зависимостей, порядок фаз, повторный вход, ошибки выполнения и наблюдателей Scheduler. Критерий: стабильные планы и сохранение исходной ошибки.
- CORE-04: проверить fixed-point арифметику, переполнения, округление, хеширование и воспроизводимость на целевых платформах.
- CORE-05: измерить горячие пути и выделения памяти; оптимизировать только подтверждённые узкие места.
- CORE-06: согласовать контракты диагностики и логирования, жизненный цикл и стоимость выключенной диагностики.
- CORE-07: проверить идентичность ресурсов, пути ассетов и ownership совместно с Content; не дублировать Content.
- CORE-08: проверить публичные контракты, совместимость и платформенные сценарии; актуализировать API и матрицу поддержки по подтверждённым результатам.

Каждая следующая задача начинается с отдельного аудита и согласования плана. CORE-02 не начата.
