# Engine.Navigation — Navigation API

Практическое руководство по навигационным координатам, клеточным сеткам, chunked maps, стоимости перемещения, поиску пути и выполнению запросов через Engine.Jobs.

## 1. Модель и границы подсистемы

`Engine.Navigation` предоставляет модель навигационной карты и механизм поиска пути поверх неё. Игровой проект отвечает за построение карты из игровых данных, преобразование координат мира в навигационные клетки и фактическое перемещение существа по найденному маршруту.

| Уровень | Основные типы | Ответственность |
|---|---|---|
| Координаты | `NavigationCoordinate`, `NavigationChunkCoordinate` | Целочисленные координаты клетки и чанка |
| Карта | `INavigationMap`, `NavigationGrid` | Доступность клеток и стоимость входа в клетку |
| Chunked map | `NavigationChunk`, `ChunkedNavigationMap` | Хранение сетки по зарегистрированным чанкам |
| Поиск пути | `INavigationPathfinder`, `AStarPathfinder`, `NavigationPath` | Построение маршрута |
| Query API | `NavigationPathQuery`, `NavigationQueryService`, `NavigationQueryResult` | Валидация запроса и структурированный результат |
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
}
~~~

- `Contains` отвечает, представлена ли координата картой;
- `IsTraversable` сообщает, можно ли пройти через клетку;
- `GetTraversalCost` возвращает стоимость входа в клетку.

Карта отделена от алгоритма. Поэтому `INavigationPathfinder` может работать как с готовыми `NavigationGrid`/ `ChunkedNavigationMap`, так и с собственной реализацией `INavigationMap`.

Для текущего `AStarPathfinder` стоимость каждой достижимой соседней клетки должна быть конечной и строго положительной. Нулевые, отрицательные, NaN и бесконечные значения не являются допустимой стоимостью перехода.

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

Методы чтения и изменения состояния клетки проверяют координату. Для `NavigationGrid` выход за границы приводит к `ArgumentOutOfRangeException`.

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

Глобальная координата клетки может быть отрицательной. При вычислении координаты чанка используется деление с округлением вниз, а не стандартное усечение целочисленного деления к нулю. Например, для размера чанка 16 координата клетки `(-1, 0)` относится к чанку `(-1, 0)`, локальная координата внутри него — `(15, 0)`.

### Отсутствующие чанки

`Contains(coordinate)` возвращает false, если соответствующий чанк не зарегистрирован. Следовательно, поиск пути не проходит через отсутствующие чанки: для алгоритма они являются областью вне карты.

`IsTraversable` и `GetTraversalCost` для координаты без зарегистрированного чанка выбрасывают `InvalidOperationException`. Сначала проверяй `Contains` либо используй `NavigationQueryService`, который выполняет эту проверку до обращения к проходимости.

Удаление чанка немедленно исключает его координаты из карты. Перестройка маршрутов, которые уже были возвращены вызывающему коду, автоматически не выполняется.

## 6. Поиск пути

### INavigationPathfinder

Алгоритм поиска отделён интерфейсом:

~~~csharp
public interface INavigationPathfinder
{
    bool TryFindPath(
        INavigationMap map,
        NavigationCoordinate start,
        NavigationCoordinate goal,
        out NavigationPath? path);
}
~~~

Метод возвращает true и заполненный `NavigationPath`, если маршрут найден. Если маршрут не найден или начало/цель недоступны, возвращает false и null в `path`.

Можно реализовать собственный pathfinder и передать его в `NavigationQueryService`.

### AStarPathfinder: фактическое поведение

Несмотря на имя класса, текущая реализация `AStarPathfinder` не рассчитывает эвристику расстояния до цели. Приоритет очереди равен накопленной стоимости пути до текущей клетки. По фактическому поведению это поиск Дейкстры, а не эвристический A*.

Соседями считаются только четыре ортогональные клетки:

- `(x + 1, y)`;
- `(x - 1, y)`;
- `(x, y + 1)`;
- `(x, y - 1)`.

Диагональные переходы не рассматриваются. При равном приоритете используется порядок координат Y, затем X, что делает порядок обработки кандидатов стабильным для одинакового состояния карты.

Стоимость перехода — стоимость клетки, в которую выполняется вход. Стоимость стартовой клетки не включается в `TotalCost`. Поэтому маршрут из клетки в саму себя содержит одну координату и имеет стоимость 0.

Алгоритм выбирает маршрут с минимальной суммой стоимостей входа в клетки при условии положительных конечных значений стоимости.

~~~csharp
using Engine.Navigation;
using Engine.Navigation.Maps;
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
    float totalCost = path.TotalCost;
}
~~~

Алгоритм сам проверяет наличие и проходимость начала и цели. Прямой вызов `TryFindPath` не сообщает причину неудачи: используй `NavigationQueryService`, если нужен структурированный статус.

## 7. NavigationPath

`NavigationPath` представляет результат построения маршрута:

| Свойство | Назначение |
|---|---|
| `Coordinates` | Последовательность координат клеток |
| `TotalCost` | Общая стоимость маршрута |

Маршрут не может быть пустым. Переданный список координат копируется. `TotalCost` должен быть конечным и неотрицательным.

Для пути, построенного текущим `AStarPathfinder`, список содержит начальную и конечную клетки. Если начало совпадает с целью, список содержит одну клетку.

`NavigationPath` — результат одного запроса, а не живой маршрут. Он не хранит ссылку на карту, версию карты, владельца агента или способ движения. После изменения проходимости/стоимости/состава чанков уже выданный маршрут не обновляется автоматически. Игра должна решать, когда перепроверять или строить маршрут заново.

## 8. NavigationQueryService

`NavigationQueryService` связывает карту и выбранный pathfinder:

~~~csharp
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

NavigationQueryResult result = service.FindPath(query);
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
| `NoPath` | PathFinder не нашёл маршрут |
| `NotExecuted` | Запрос ещё не был выполнен; используется в начальном состоянии Job |

`Succeeded` возвращает true только для статуса `Success`. При неуспехе `Path` равен null.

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

В `Schedule` можно передать дополнительные `JobHandle` зависимостей через параметр `dependencies`. Задача начнёт выполнение после успешного завершения зависимостей. Чтобы получить результат, дождись handle через `JobScheduler.Wait(handle)` или сначала проверь завершение через `IsCompleted(handle)`.

Не читай `job.Result` до завершения соответствующей задачи: до запуска сохраняется `NotExecuted`, а во время выполнения результат ещё не является готовым.

### Изменение карты во время job

`NavigationQueryService` не создаёт снимок карты и не блокирует её изменение. Запланированная задача читает переданные объекты карты при выполнении на worker-потоке.

Не изменяй проходимость, стоимости или набор чанков, пока выполняется запрос к этой карте. Сначала дождись завершения всех относящихся к ней navigation jobs. Для динамически меняющейся карты организуй собственную синхронизацию, версии/снимки данных или отдельные экземпляры карт.

Исключения, возникшие внутри `Execute()`, сохраняются механизмом Engine.Jobs и повторно выбрасываются при ожидании handle через `JobScheduler.Wait`.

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

- Текущий `AStarPathfinder` использует стратегию Дейкстры без эвристики, несмотря на имя класса.
- Поддерживаются только четыре ортогональных направления; диагональные переходы не реализованы.
- Стоимость должна быть строго положительной и конечной; стоимость стартовой клетки не включается в результат.
- Отсутствующий чанк в `ChunkedNavigationMap` трактуется как координата вне карты.
- Карты не создают собственные снимки и не синхронизируют конкурентные чтения с изменениями.
- `NavigationPath` не обновляется при изменении карты и не управляет движением персонажа.
- Нет встроенной генерации nav map из tilemap, physics geometry или Worlds chunk lifecycle.
- Запросы не принимают `CancellationToken`; для прерывания поиска до завершения job отдельного API нет.
- Нет готовой ECS-системы следования по маршруту и автоматической интеграции с AI.

## 12. Связанные документы

- [Jobs API](Jobs.md) — worker scheduler, зависимости, JobHandle и ожидание выполнения задач.
- [AI API](AI.md) — Behavior Trees и Utility AI, которые могут использовать собственную интеграцию с поиском пути.
- [ECS API](ECS/README.md) — сущности и компоненты для построения игровых систем движения.
- [Worlds API](Worlds.md) — игровые чанки и streaming; навигационные чанки не управляются Worlds автоматически.
- [Physics API](Physics.md) — физическая геометрия; преобразование препятствий в навигационные данные остаётся игровой логикой.
- [Индекс проектов](../PROJECT_INDEX.md) — проект `Engine.Navigation` и его зависимости.
