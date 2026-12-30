# Engine.Navigation — Navigation API

Практическое руководство по навигационным координатам, клеточным сеткам, chunked maps, стоимости перемещения, поиску пути и выполнению запросов через Engine.Jobs.

Основа NAV-01 интегрирована в master (`2e7376b91cd36192c616e89805604402b925cb2c`); проверенный при ревью SHA — `fd17c01401a5132a45b133d9822cb58e79819025`. Проверки и измерения приведены в [ROADMAP NAVIGATION](../roadmaps/NAVIGATION.md#nav-01--foundation--reliability).

## 1. Модель и границы подсистемы

`Engine.Navigation` предоставляет модель навигационной карты и механизм поиска пути поверх неё. Игровой проект отвечает за построение карты из игровых данных, преобразование координат мира в навигационные клетки и фактическое перемещение существа по найденному маршруту.

| Уровень | Основные типы | Ответственность |
|---|---|---|
| Координаты | `NavigationCoordinate`, `NavigationChunkCoordinate` | Целочисленные координаты клетки и чанка |
| Карта | `INavigationMap`, `NavigationGrid`, `IVersionedNavigationMap`, `INavigationMapReadScope`, `NavigationMapRevision` | Доступность клеток, стоимость, согласованное чтение и версии |
| Chunked map | `NavigationChunk`, `ChunkedNavigationMap` | Хранение сетки по зарегистрированным чанкам |
| Поиск пути | `INavigationPathfinder`, `AStarPathfinder`, `NavigationPath` | Построение маршрута |
| Query API | `NavigationPathQuery`, `NavigationQueryService`, `NavigationQueryOptions`, `NavigationQueryResult`, `NavigationQueryStatistics` | Валидация запроса, бюджет и отмена, структурированный результат |
| Jobs integration | `NavigationPathQueryJob` | Выполнение запроса как задачи Engine.Jobs |

Проект зависит от `Engine.Core` и `Engine.Jobs`. Он не зависит напрямую от ECS, Physics, Worlds, Graphics2D или AI и не предоставляет автоматическую интеграцию с ними.

Основные пространства имён:

- `Engine.Navigation` — `NavigationCoordinate`;
- `Engine.Navigation.Maps` — карта и сетки;
- `Engine.Navigation.Chunks` — навигационные чанки;
- `Engine.Navigation.Pathfinding` — поиск пути и запросы;
- `Engine.Navigation.Pathfinding.Algorithms` — `AStarPathfinder`.

## 2. Навигационные координаты

`NavigationCoordinate` — целочисленная координата клетки:

~~~csharp
using Engine.Navigation;

var start = new NavigationCoordinate(2, 4);
var goal = new NavigationCoordinate(18, 12);
~~~

Координата не содержит единиц измерения, размера клетки, мирового смещения или ссылки на игровую карту. Это адрес клетки в координатной системе выбранного `INavigationMap`.

Преобразование из world-space или локальных координат tilemap в `NavigationCoordinate` остаётся ответственностью игры. Аналогично, найденные координаты нужно преобразовать обратно в мировые позиции перед управлением персонажем.

Для chunked maps используется отдельный `NavigationChunkCoordinate` с координатами чанка X/Y.

## 3. Контракт INavigationMap

Поиск пути работает с интерфейсом `INavigationMap`:

~~~csharp
public interface INavigationMap
{
    bool Contains(NavigationCoordinate coordinate);

    bool IsTraversable(NavigationCoordinate coordinate);

    float GetTraversalCost(NavigationCoordinate coordinate);

    bool TryGetTraversalCost(NavigationCoordinate coordinate, out float cost)
    {
        if (Contains(coordinate) && IsTraversable(coordinate))
        {
            cost = GetTraversalCost(coordinate);
            return true;
        }
        cost = default;
        return false;
    }
}
~~~

- `Contains` отвечает, представлена ли координата картой;
- `IsTraversable` сообщает, можно ли пройти через клетку;
- `GetTraversalCost` возвращает стоимость входа в клетку.
- `TryGetTraversalCost` возвращает true и стоимость только для существующей проходимой клетки, иначе false; встроенные карты выполняют проверку и чтение атомарно относительно изменений.

Карта отделена от алгоритма. Поэтому `INavigationPathfinder` может работать как с готовыми `NavigationGrid`/ `ChunkedNavigationMap`, так и с собственной реализацией `INavigationMap`.

Для текущего `AStarPathfinder` стоимость каждой достижимой соседней клетки должна быть конечной и строго положительной. Нулевые, отрицательные, NaN и бесконечные значения не являются допустимой стоимостью перехода.

### Согласованное чтение и версии

`NavigationGrid` и `ChunkedNavigationMap` реализуют `IVersionedNavigationMap`:

~~~csharp
public interface IVersionedNavigationMap : INavigationMap
{
    NavigationMapRevision Revision { get; }
    INavigationMapReadScope AcquireRead(CancellationToken cancellationToken = default);
}

public interface INavigationMapReadScope : INavigationMap, IDisposable
{
    NavigationMapRevision Revision { get; }
    bool UsesUnitTraversalCosts => false;
}
~~~

`NavigationMapRevision` содержит идентичность конкретной карты и её `ulong Version`. Две разные карты с одинаковым номером версии не эквивалентны. `IsKnown` отличает известную версию от `default`. Успешные изменения проходимости, стоимости или состава чанков меняют версию; операции без изменения данных и отклонённые операции её не увеличивают.

Встроенные карты используют блокировки чтения/записи, а не копирование всей карты. Запрос автоматически получает согласованный read scope на время поиска. При ручном чтении используй `using`, освобождай scope на том же потоке и передавай его в вложенный поиск вместо повторного захвата. Не изменяй карту, не захватывай второй scope той же карты и не ожидай работы, которой потребуется запись, пока scope удерживается. Scope не предназначен для передачи между потоками или через `await`. `UsesUnitTraversalCosts` допустимо выставлять в true только если все стоимости в данном представлении равны 1.

Для собственного `INavigationMap` без поддержки версий вызывающая сторона обеспечивает неизменность карты на протяжении запроса. Для собственной версионируемой карты требуется обеспечить согласованность read scope и идентичность/версию; регистрация с Engine.Worlds и StateRestoreVersion не выполняется автоматически.

## 4. NavigationGrid

`NavigationGrid` — сетка фиксированного размера с общими начальными параметрами для всех клеток:

~~~csharp
using Engine.Navigation;
using Engine.Navigation.Maps;

var grid = new NavigationGrid(
    width: 32,
    height: 24,
    defaultTraversalCost: 1.0f);
~~~

Ширина и высота должны быть положительными. Количество клеток вычисляется с проверкой переполнения. При создании все клетки проходимы, а их стоимость устанавливается в `defaultTraversalCost`, который должен быть конечным и строго положительным.

Основные свойства и методы:

| API | Назначение |
|---|---|
| `Width`, `Height` | Размер сетки в клетках |
| `Contains(coordinate)` | Проверка границ |
| `IsTraversable(coordinate)` | Проверка проходимости |
| `GetTraversalCost(coordinate)` | Получение стоимости клетки |
| `TryGetTraversalCost(coordinate, out cost)` | Стоимость существующей проходимой клетки |
| `Revision`, `AcquireRead(token)` | Версия и согласованное чтение самостоятельной сетки |
| `SetTraversable(coordinate, value)` | Разрешение или запрет прохода |
| `SetTraversalCost(coordinate, cost)` | Изменение стоимости входа в клетку |

Пример препятствия и дорогой поверхности:

~~~csharp
var wall = new NavigationCoordinate(5, 6);
grid.SetTraversable(wall, false);

var mud = new NavigationCoordinate(6, 6);
grid.SetTraversalCost(mud, 4.0f);
~~~

Стоимость можно менять и у заблокированной клетки. Пока клетка заблокирована, поиск не входит в неё; её стоимость начнёт влиять на маршрут после того, как клетка станет проходимой.

Методы `IsTraversable`, `GetTraversalCost` и изменения состояния клетки проверяют координату; выход за границы приводит к `ArgumentOutOfRangeException`. `Contains` и `TryGetTraversalCost` возвращают false при выходе за границы.

## 5. ChunkedNavigationMap

`ChunkedNavigationMap` хранит навигационные чанки одинакового размера. Она реализует тот же `INavigationMap`, поэтому алгоритм поиска не зависит от того, используется одна сетка или набор чанков.

~~~csharp
using Engine.Navigation;
using Engine.Navigation.Chunks;
using Engine.Navigation.Maps;

var map = new ChunkedNavigationMap(
    chunkWidth: 16,
    chunkHeight: 16);

map.AddChunk(
    new NavigationChunk(
        new NavigationChunkCoordinate(0, 0),
        width: 16,
        height: 16));

map.AddChunk(
    new NavigationChunk(
        new NavigationChunkCoordinate(1, 0),
        width: 16,
        height: 16));
~~~

`NavigationChunk` содержит:

- `Coordinate` — координату чанка;
- `Grid` — собственный `NavigationGrid`;
- `Width`, `Height` — размеры сетки.

Все клетки нового чанка изначально проходимы и имеют заданную стоимость по умолчанию. Размеры чанка обязаны совпадать с `ChunkWidth`/`ChunkHeight` карты.

### Регистрация и удаление чанков

- `AddChunk(chunk)` добавляет чанк; повторная регистрация той же координаты приводит к `InvalidOperationException`;
- `RemoveChunk(coordinate)` удаляет зарегистрированный чанк и возвращает false, если его не было;
- `TryGetChunk(coordinate, out chunk)` позволяет получить чанк без исключения;
- `ToChunkCoordinate(globalCoordinate)` и `ToLocalCoordinate(globalCoordinate, chunkCoordinate)` преобразуют координаты.

Методы `SetTraversable` и `SetTraversalCost` на самой карте перенаправляют изменение в соответствующую клетку чанка.

После успешной регистрации чанк имеет одного владельца. Изменять `chunk.Grid` напрямую или регистрировать его в другой карте нельзя (`InvalidOperationException`). Подготавливать сетку можно до регистрации, а после удаления — снова изменять или регистрировать. У зарегистрированного чанка допустимы отдельные операции чтения `Grid`, но независимый `Grid.AcquireRead()` и самостоятельный поиск по этой сетке не поддерживаются. Для согласованного поиска используй scope владеющей `ChunkedNavigationMap` и глобальные координаты. Регистрация ожидает освобождения standalone scope до блокировки карты; удаление и изменение зарегистрированных чанков согласованы с поиском.

Глобальная координата клетки может быть отрицательной. При вычислении координаты чанка используется деление с округлением вниз, а не стандартное усечение целочисленного деления к нулю. Например, для размера чанка 16 координата клетки `(-1, 0)` относится к чанку `(-1, 0)`, локальная координата внутри него — `(15, 0)`.

### Отсутствующие чанки

`Contains(coordinate)` возвращает false, если соответствующий чанк не зарегистрирован. Следовательно, поиск пути не проходит через отсутствующие чанки: для алгоритма они являются областью вне карты.

`IsTraversable` и `GetTraversalCost` для координаты без зарегистрированного чанка выбрасывают `InvalidOperationException`. Сначала проверяй `Contains` либо используй `NavigationQueryService`, который выполняет эту проверку до обращения к проходимости.

После завершения удаления чанк исключён из карты, версия изменена. Удаление ожидает текущих читателей. Перестройка ранее возвращённых маршрутов автоматически не выполняется.

## 6. Поиск пути

### INavigationPathfinder

Алгоритм поиска отделён интерфейсом:

~~~csharp
public interface INavigationPathfinder
{
    NavigationQueryResult FindPath(INavigationMap map, NavigationPathQuery query,
        NavigationQueryOptions options = default,
        CancellationToken cancellationToken = default);

    bool TryFindPath(INavigationMap map, NavigationCoordinate start,
        NavigationCoordinate goal, out NavigationPath? path)
    {
        var result = FindPath(map, new NavigationPathQuery(start, goal));
        path = result.Path;
        return result.Succeeded;
    }
}
~~~

`FindPath` — основной контракт со структурированным результатом. `TryFindPath` — совместимый по форме вызов для простых запросов: true при успехе, иначе false и null, в том числе при исчерпании бюджета. Пользовательские реализации старого интерфейса должны реализовать новый `FindPath`, соблюдать отмену и переданный бюджет, работать с предоставленным read view и поддерживать независимые конкурентные запросы при совместном использовании через Jobs.

### AStarPathfinder: фактическое поведение

Несмотря на историческое имя класса, текущая реализация не использует эвристический A*. На картах с гарантированно единичными стоимостями сначала проверяется один манхэттенский маршрут (X, затем Y); если он заблокирован, выполняется BFS. Для взвешенных карт используется Дейкстра по накопленной стоимости входа в клетки.

Соседями считаются только четыре ортогональные клетки:

- `(x + 1, y)`;
- `(x - 1, y)`;
- `(x, y + 1)`;
- `(x, y - 1)`.

Диагональные переходы не рассматриваются. BFS использует фиксированный порядок соседей, Дейкстра при равной стоимости — порядок Y, затем X. Воспроизводимость обеспечивается для одинаковой модели, данных и параметров запроса без конкурентного изменения версии; межплатформенный побитовый lockstep не подтверждён.

Стоимость перехода — стоимость клетки, в которую выполняется вход. Стоимость стартовой клетки не включается в `TotalCost`. Поэтому маршрут из клетки в саму себя содержит одну координату и имеет стоимость 0.

При успешном завершении алгоритм выбирает маршрут с минимальной суммой положительных конечных `float`-стоимостей входа. На обычном пути накопление выполняется в `double`; при обнаружении не представимой точно суммы взвешенный поиск повторяется с точной целочисленной арифметикой `BigInteger` в единицах 2^-149, с учётом уже потраченного бюджета. Итоговый `TotalCost` — представление суммы в `double` и может округляться. Точный режим может потребовать дополнительной работы и памяти.

~~~csharp
using Engine.Navigation;
using Engine.Navigation.Maps;
using Engine.Navigation.Pathfinding;
using Engine.Navigation.Pathfinding.Algorithms;

var map = new NavigationGrid(20, 12);

map.SetTraversable(
    new NavigationCoordinate(4, 3),
    false);

map.SetTraversalCost(
    new NavigationCoordinate(5, 3),
    3.0f);

var pathfinder = new AStarPathfinder();

bool found = pathfinder.TryFindPath(
    map,
    new NavigationCoordinate(0, 0),
    new NavigationCoordinate(10, 5),
    out NavigationPath? path);

if (found && path is not null)
{
    IReadOnlyList<NavigationCoordinate> cells = path.Coordinates;
    double totalCost = path.TotalCost;
}
~~~

Алгоритм сам проверяет наличие и проходимость начала и цели. `TryFindPath` не сообщает причину неудачи: для структурированного статуса используй `FindPath` или `NavigationQueryService`.

## 7. NavigationPath

`NavigationPath` представляет результат построения маршрута:

| Свойство | Назначение |
|---|---|
| `Coordinates` | Неизменяемая последовательность координат клеток |
| `TotalCost` | Общая стоимость маршрута (`double`, допускает округление) |

Маршрут не может быть пустым. Переданный список координат копируется и возвращается через read-only коллекцию. `TotalCost` должен быть конечным и неотрицательным.

Для пути, построенного текущим `AStarPathfinder`, список содержит начальную и конечную клетки. Если начало совпадает с целью, список содержит одну клетку.

`NavigationPath` — результат одного запроса, а не живой маршрут. Он не хранит ссылку на карту, версию карты, владельца агента или способ движения. После изменения проходимости/стоимости/состава чанков уже выданный маршрут не обновляется автоматически. Игра должна решать, когда перепроверять или строить маршрут заново; версию результата предоставляет `NavigationQueryResult`.

## 8. NavigationQueryService

`NavigationQueryService` связывает карту и выбранный pathfinder:

~~~csharp
using Engine.Navigation;
using Engine.Navigation.Maps;
using Engine.Navigation.Pathfinding;
using Engine.Navigation.Pathfinding.Algorithms;

var map = new NavigationGrid(32, 32);
var service = new NavigationQueryService(
    map,
    new AStarPathfinder());

var query = new NavigationPathQuery(
    new NavigationCoordinate(1, 1),
    new NavigationCoordinate(20, 12));

using var cancellation = new CancellationTokenSource();
NavigationQueryResult result = service.FindPath(query,
    new NavigationQueryOptions(maxWork: 50_000), cancellation.Token);

if (result.Succeeded && result.IsCurrent(map))
{
    // Использовать маршрут согласно политике актуальности игры.
}
~~~

Сервис хранит переданные `INavigationMap` и `INavigationPathfinder`. Сама карта остаётся владельцем данных и может изменяться игровым кодом.

Перед вызовом pathfinder сервис проверяет запрос в следующем порядке:

1. Начальная координата присутствует на карте.
2. Целевая координата присутствует на карте.
3. Начальная клетка проходима.
4. Целевая клетка проходима.
5. PathFinder пытается построить маршрут.

Для результата используется `NavigationQueryResult`:

| Status | Значение |
|---|---|
| `Success` | Маршрут найден |
| `StartOutsideMap` | Начальная координата отсутствует на карте |
| `GoalOutsideMap` | Целевая координата отсутствует на карте |
| `StartBlocked` | Начальная клетка заблокирована |
| `GoalBlocked` | Целевая клетка заблокирована |
| `NoPath` | Поиск завершился: маршрут не найден |
| `Cancelled` | Запрос отменён |
| `BudgetExceeded` | Исчерпан лимит работы отдельного поиска |
| `NotExecuted` | Запрос ещё не был выполнен; используется в начальном состоянии Job |

`Succeeded` возвращает true только для статуса `Success`. При неуспехе `Path` равен null. `Revision` соответствует прочитанной версии (может быть неизвестна для неверсионируемой карты или отмены до получения scope). `IsCurrent(versionedMap)` проверяет идентичность и версию на момент вызова, не гарантируя актуальность после последующего изменения карты; это не синоним успеха поиска. `Statistics` содержит `Work`, `ExpandedNodes`, `PeakFrontier`.

Параметры `NavigationQueryOptions` и `CancellationToken` необязательны. `default` задаёт лимит `DefaultMaxWork = 1_000_000`, явный `maxWork` должен быть положительным. Работа — пробы прямого пути, извлечения из очереди и шаги восстановления пути; повторный точный поиск входит в тот же бюджет. Это не таймаут, не лимит памяти и не общий бюджет множества запросов. Отмена кооперативна: ожидаемое `OperationCanceledException` с токеном отменённого запроса преобразуется в `Cancelled`, другие исключения не скрываются.

`NavigationQueryResult` теперь неизменяемый результат, создаваемый через `Success(path, statistics)` / `Failure(status, statistics)`; прежний публичный позиционный конструктор и deconstruction больше не предоставляются.

## 9. Выполнение запросов через Engine.Jobs

Для выполнения поиска в job scheduler доступен `NavigationPathQueryJob`. Сервис предоставляет метод `Schedule`, который создаёт job и возвращает `JobHandle`:

~~~csharp
using Engine.Jobs.Scheduling;
using Engine.Navigation.Pathfinding;

using var scheduler = new JobScheduler();

var handle = service.Schedule(
    scheduler,
    query,
    out NavigationPathQueryJob job);

scheduler.Wait(handle);

NavigationQueryResult result = job.Result;
if (result.Succeeded && result.Path is not null)
{
    ConsumePath(result.Path);
}
~~~

`NavigationPathQueryJob` реализует `IJob`. До выполнения его свойство `Result` имеет статус `NotExecuted`. В `Execute()` job вызывает `NavigationQueryService.FindPath()` и сохраняет результат.

В `Schedule` можно передать дополнительные `JobHandle` зависимостей через параметр `dependencies`. Перегрузка `Schedule(scheduler, query, options, cancellationToken, out job, dependencies)` передаёт бюджет и отмену в поиск. Задача начнёт выполнение после успешного завершения зависимостей. Чтобы получить результат, дождись handle через `JobScheduler.Wait(handle)` или сначала проверь завершение через `IsCompleted(handle)`.

Не читай `job.Result` до завершения соответствующей задачи: до запуска сохраняется `NotExecuted`, а во время выполнения результат ещё не является готовым.

### Изменение карты во время job

Запланированная задача читает карту в момент исполнения. Встроенные карты блокируют запись на время согласованного поиска без копирования всей карты. Версия результата отражает карту, прочитанную во время исполнения, а не в момент постановки в очередь. После изменения проверь `result.IsCurrent(map)`; игра определяет политику перепланирования.

Для собственных неверсионируемых карт обеспечивай стабильность данных самостоятельно. Не удерживай read scope при ожидании задачи, которой может требоваться запись. Ожидаемая отмена запроса возвращает `Cancelled`; неожиданные исключения из `Execute()` сохраняются Engine.Jobs и повторно выбрасываются при `JobScheduler.Wait`.

## 10. Интеграция с AI, ECS, Worlds и Physics

`Engine.Navigation` не регистрирует системы в `EngineRuntime` и не управляет сущностями. Он не содержит встроенных:

- `NavigationComponent` или ECS-системы движения по маршруту;
- связи между `NavigationGrid` и `Tilemap`;
- генерации навигационных клеток из коллайдеров Physics;
- синхронизации с загрузкой/выгрузкой чанков `Engine.Worlds`;
- автоматической перестройки пути после изменения карты;
- steering, движения, обхода препятствий или остановки агента в конечной точке.

Игровой код может использовать `NavigationQueryService` внутри собственного AI-поведения. Например, Utility AI action или Behavior Tree action может запрашивать маршрут и передавать его собственной системе движения. Сам `Engine.AI` не зависит от `Engine.Navigation`, и автоматического pathfinding binding между ними сейчас нет.

При построении общей навигации для игрового мира проект игры отвечает за согласованность:

1. координат клетки с координатами мира и размером tile;
2. навигационной доступности с препятствиями и правилами движения;
3. активных навигационных чанков с состоянием загруженных игровых чанков;
4. повторного запроса маршрута после изменения карты.

## 11. Практические ограничения

- `AStarPathfinder` — историческое имя; используются прямой манхэттенский путь, BFS и Дейкстра в зависимости от модели стоимости.
- Поддерживаются только четыре ортогональных направления; диагональные переходы не реализованы.
- Стоимость должна быть строго положительной и конечной; стоимость стартовой клетки не включается в результат.
- Отсутствующий чанк в `ChunkedNavigationMap` трактуется как координата вне карты.
- Встроенные карты синхронизируют чтение и запись; долгий поиск может задержать изменения карты. Нет глобального бюджета, очередей навигации и автоматического перепланирования (NAV-03 и последующие этапы).
- `NavigationPath` не обновляется при изменении карты и не управляет движением персонажа.
- Нет встроенной генерации nav map из tilemap, physics geometry или Worlds chunk lifecycle.
- Отмена кооперативна и бюджет измеряется работой, не временем. Точный режим при экстремальном диапазоне стоимостей может быть дороже; итоговая стоимость округляется в `double`.
- Синхронный путь не требует worker-потоков. Release-публикация тестового Browser WASM приложения подтверждена ранее, исполнение в Chromium и межплатформенный побитовый детерминизм не проверены.
- Нет готовой ECS-системы следования по маршруту и автоматической интеграции с AI.

## 12. Связанные документы

- [Jobs API](Jobs.md) — worker scheduler, зависимости, JobHandle и ожидание выполнения задач.
- [AI API](AI.md) — Behavior Trees и Utility AI, которые могут использовать собственную интеграцию с поиском пути.
- [ECS API](ECS/README.md) — сущности и компоненты для построения игровых систем движения.
- [Worlds API](Worlds.md) — игровые чанки и streaming; навигационные чанки не управляются Worlds автоматически.
- [Physics API](Physics.md) — физическая геометрия; преобразование препятствий в навигационные данные остаётся игровой логикой.
- [Индекс проектов](../PROJECT_INDEX.md) — проект `Engine.Navigation` и его зависимости.
