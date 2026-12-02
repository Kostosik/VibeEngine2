# Engine.Scripting — Scripting API

Практическое руководство по C# entity scripts, их регистрации, конфигурации, жизненному циклу, ECS-привязкам и обработке ошибок.

## 1. Назначение и границы

`Engine.Scripting` предоставляет компонентную модель выполнения игрового поведения на C#. Скрипт — обычный экземпляр класса, реализующего `IEntityScript`; он получает `ScriptContext` и взаимодействует с ECS, временем и EventBus.

Подсистема не является интерпретатором или универсальной средой выполнения пользовательского кода. Текущая реализация:

- исполняет C#-классы, уже доступные приложению;
- создаёт экземпляры через зарегистрированные фабрики;
- связывает экземпляры с ECS-сущностями через `ScriptAssignmentsComponent`;
- вызывает callbacks в Update и FixedUpdate;
- предоставляет подписки на типизированные события;
- сообщает об ошибках скриптов через `ScriptFaulted`.

Нет встроенного Lua/C#/visual-script интерпретатора, загрузки сборок с диска, hot reload кода или автоматического обнаружения типов скриптов в игровых сборках. Эти процессы остаются ответственностью приложения и его build/content pipeline.

Основное пространство имён: `Engine.Scripting`. Проект зависит от `Engine.Core` и `Engine.ECS`.

## 2. Основные типы

| Тип | Назначение |
|---|---|
| `IEntityScript` | Контракт callbacks скрипта |
| `ScriptContext` | Доступ к сущности, ECS-компонентам, конфигурации и событиям |
| `ScriptRegistry` | Фабрики экземпляров по стабильному ScriptId |
| `ScriptRuntime` | Attach/detach, reconciliation назначений и вызов callbacks |
| `ScriptAssignment` | ScriptId и JSON-конфигурация одного назначения |
| `ScriptAssignmentsComponent` | ECS-компонент со списком назначений сущности |
| `ScriptDefinition` | Версионированное описание скрипта и его конфигурации |
| `ScriptFault` | Диагностическое описание ошибки |
| `ScriptExecutionPhase` | Фаза, в которой возникла ошибка |

## 3. Реализация IEntityScript

Все callbacks интерфейса имеют пустую реализацию по умолчанию. Реализуй только те, которые нужны конкретному скрипту:

~~~csharp
using Engine.Core.Time;
using Engine.Scripting;

public sealed class CounterScript : IEntityScript
{
    private int _step;

    public void OnAttach(ScriptContext context)
    {
        var configuration =
            context.DeserializeConfiguration<CounterConfiguration>();

        _step = configuration.Step;
    }

    public void Update(
        ScriptContext context,
        TimeSnapshot time)
    {
        ref var state = ref context.Get<CounterState>();
        state.Value += _step;
    }

    public void FixedUpdate(
        ScriptContext context,
        SimulationTime time)
    {
        // Logic tied to the fixed simulation step.
    }

    public void OnDetach(ScriptContext context)
    {
        // Release script-owned resources.
    }
}

public readonly record struct CounterConfiguration(int Step);

public struct CounterState
{
    public int Value;
}
~~~

Жизненный цикл callbacks:

| Callback | Когда вызывается |
|---|---|
| `OnAttach` | При создании экземпляра для назначения |
| `Update` | При каждом update-вызове ScriptRuntime |
| `FixedUpdate` | При каждом fixed update-вызове ScriptRuntime |
| `OnDetach` | При удалении экземпляра из runtime |

`Update` получает `TimeSnapshot`, а `FixedUpdate` — `SimulationTime`. Делай логику, зависящую от фиксированного шага симуляции, в `FixedUpdate`, а кадровую — в `Update`.

Каждый одновременно присоединённый экземпляр должен быть отдельным объектом. Если factory возвращает экземпляр, который уже присоединён к другому назначению, ScriptRuntime отвергает такое назначение.

## 4. ScriptRegistry и ScriptDefinition

### Регистрация фабрик

Простейший путь — зарегистрировать тип с публичным параметрическим конструктором без аргументов:

~~~csharp
runtime.ScriptRegistry.Register<CounterScript>(
    "game.counter");
~~~

Или передать фабрику:

~~~csharp
runtime.ScriptRegistry.Register(
    "game.counter",
    static () => new CounterScript());
~~~

`ScriptRegistry` поддерживает:

- `Register<TScript>(id)` для конкретного класса с публичным parameterless constructor;
- `Register(id, factory)` для пользовательской фабрики;
- `Register(definition)` для разрешения типа из уже загруженной сборки;
- `Register(definition, implementationType)` для явной передачи типа;
- `Contains(id)`, `Create(id)`, `Count` и отсортированный `RegisteredIds`.

ScriptId сравнивается ordinal и должен быть уникальным. Повторная регистрация приводит к `InvalidOperationException`, а запрос неизвестного ID через `Create` — к `KeyNotFoundException`.

Фабрика должна возвращать новый объект для каждого одновременно активного назначения. ScriptRuntime также проверяет, что фабрика не вернула `null`.

### ScriptDefinition

`ScriptDefinition` — модель описания скрипта с текущей версией формата `1`. Она содержит:

- `ScriptId` — стабильный ID, по которому назначение находит фабрику;
- `DefaultConfigurationJson` — JSON object с настройками по умолчанию;
- необязательные `ImplementationAssemblyName` и `ImplementationTypeName`.

Параметры реализации должны задаваться вместе. Если сборка и тип не указаны, определение всё ещё можно передать в `ScriptRuntime.Attach(entity, definition)`, но соответствующий ScriptId должен быть предварительно зарегистрирован в ScriptRegistry вручную.

При вызове `ScriptRegistry.Register(definition)` runtime ищет сборку только среди уже загруженных `AppDomain.CurrentDomain.GetAssemblies()`; он не загружает DLL самостоятельно. Тип должен быть конкретным закрытым generic class, реализовывать `IEntityScript`, иметь публичный конструктор без параметров и точно совпадать с именем сборки/типа из definition.

### JSON-файл определения

`JsonScriptDefinitionSerializer` читает и записывает JSON. `JsonScriptDefinitionContentLoader` загружает файлы с суффиксом `.script.json` в `ScriptDefinition`.

Пример структуры:

~~~json
{
  "formatVersion": 1,
  "scriptId": "game.counter",
  "implementationAssembly": "Game",
  "implementationType": "Game.Scripts.CounterScript",
  "defaultConfiguration": {
    "step": 2
  }
}
~~~

`formatVersion` обязателен и должен быть равен текущей версии. `scriptId` должен быть непустой строкой. `defaultConfiguration` необязателен и по умолчанию равен пустому объекту. Если указан один из полей реализации, обязательно второе.

Loader и serializer находятся в `Engine.Serialization.Content`, а не в `Engine.Scripting`. JSON loader не регистрируется стандартным DesktopGameHost автоматически. Добавь его через `DesktopGameHostOptions.ConfigureContentLoaders`:

~~~csharp
using Engine.Serialization.Content;

var options = new DesktopGameHostOptions
{
    ConfigureContentLoaders = loaders =>
        loaders.Register(
            new JsonScriptDefinitionContentLoader())
};
~~~

После загрузки definition приложение отдельно регистрирует его в ScriptRegistry:

~~~csharp
var path = new AssetPath("Scripts/Counter.script.json");
var definition = context.Content.Load<ScriptDefinition>(path);

context.Runtime.ScriptRegistry.Register(definition);
~~~

Наличие файла или успешная загрузка `ScriptDefinition` сами по себе не регистрируют script factory и не присоединяют скрипт к сущности. Учитывай обычное владение Content: освобождай полученную ссылку через `Content.Unload<ScriptDefinition>(path)`, когда объект больше не нужен. Подробнее о loader registry, кэшировании, ссылках и загрузке ассетов: [Engine.Content API](Content.md).

## 5. Script assignments и ECS

### ScriptAssignment

`ScriptAssignment` хранит два значения:

- `ScriptId`;
- `ConfigurationJson`.

Конфигурация должна быть корректным JSON object; значение по умолчанию — `{}`. Массив или scalar в корне конфигурации не принимаются.

### ScriptAssignmentsComponent

`ScriptAssignmentsComponent` — readonly ECS-компонент, содержащий набор назначений одной сущности. Он предоставляет:

- `Count` и `Assignments`;
- `Contains(scriptId)` и `TryGet(scriptId, out assignment)`;
- `WithAdded(assignment)` и `Without(scriptId)`.

Назначения сортируются по ScriptId в ordinal-порядке. Два назначения с одинаковым ScriptId в одном компоненте запрещены. Методы изменения возвращают новый компонент, а не изменяют существующий массив на месте.

Можно назначать скрипты напрямую через runtime:

~~~csharp
var entity = runtime.EcsWorld.CreateEntity();

runtime.Scripts.Attach(
    entity,
    "game.counter",
    """{"step":3}""");
~~~

Этот вызов сохраняет назначение в `ScriptAssignmentsComponent` и создаёт экземпляр скрипта. Повторное присоединение того же ScriptId к той же сущности запрещено.

Также можно добавить компонент напрямую через ECS. В этом случае ScriptRuntime создаст экземпляры при следующей фазе Update или FixedUpdate. Это позволяет хранить состав назначений в данных prefab/уровня, не создавая экземпляры вручную.

### Reconciliation

Перед исполнением callbacks ScriptRuntime сверяет текущие ECS-назначения со своими runtime instances:

- появившееся назначение создаёт экземпляр и вызывает `OnAttach`;
- удалённое назначение приводит к detach;
- изменение строки конфигурации приводит к detach старого и созданию нового экземпляра;
- уничтоженная сущность обнаруживается при следующем проходе runtime и отсоединяет её скрипты.

Поэтому прямое изменение `ScriptAssignmentsComponent` не выполняет немедленный lifecycle callback. Синхронизация происходит в ближайшем проходе Update или FixedUpdate.

`RebuildInstancesFromWorld()` принудительно отсоединяет все текущие экземпляры и заново строит их из ECS-компонентов. Вызов во время выполнения callbacks запрещён.

## 6. ScriptContext и доступ к игровому миру

`ScriptContext` передаётся каждому callback и предоставляет:

| API | Назначение |
|---|---|
| `Entity` | EntityId сущности, к которой прикреплён скрипт |
| `ConfigurationJson` | JSON-конфигурация назначения |
| `DeserializeConfiguration<T>()` | Десериализация конфигурации в тип приложения |
| `Has<T>()`, `Get<T>()`, `Set<T>()`, `Remove<T>()` | Работа с компонентами текущей сущности |
| `IsAlive(entity)` | Проверка существования другой сущности |
| `Has<T>(entity)`, `Get<T>(entity)` | Доступ к компоненту другой сущности |
| `Subscribe<TEvent>(handler)` | Подписка на событие EventBus |

`Get<T>()` возвращает `ref T`, поэтому скрипт может изменять struct-компонент напрямую:

~~~csharp
if (context.Has<CounterState>())
{
    ref var state = ref context.Get<CounterState>();
    state.Value++;
}
~~~

`Set<T>()` делегирует добавление/обновление компонента ECS World, а `Remove<T>()` возвращает результат удаления.

### События

Скрипт может подписываться на события, реализующие `IEvent`:

~~~csharp
public void OnAttach(ScriptContext context)
{
    context.Subscribe<DoorOpenedEvent>(
        @event =>
        {
            // React to the event using the captured ScriptContext.
        });
}
~~~

Подписки принадлежат конкретному экземпляру скрипта и автоматически снимаются при detach, dispose или отключении после ошибки. Если ScriptRuntime создан с внешним EventBus, он использует этот общий bus; если EventBus не передан, runtime создаёт и владеет собственным экземпляром.

В EngineRuntime ScriptRuntime получает общий `EngineRuntime.Events`, поэтому его скрипты могут взаимодействовать с событиями других подсистем, использующих этот EventBus.

## 7. Интеграция с EngineRuntime

Обычное приложение использует готовые свойства `EngineRuntime`:

- `ScriptRegistry` — реестр реализаций;
- `Scripts` — runtime назначений;
- `EcsWorld` — мир сущностей и компонентов;
- `Events` — общий EventBus.

EngineRuntime создаёт ScriptRuntime автоматически и добавляет его `UpdateSystem` в `SystemPhase.Update`, а `FixedUpdateSystem` — в `SystemPhase.FixedUpdate`. Дополнительная регистрация этих систем в scheduler не требуется:

~~~csharp
runtime.ScriptRegistry.Register<CounterScript>(
    "game.counter");

var entity = runtime.EcsWorld.CreateEntity();

runtime.EcsWorld.Add(
    entity,
    new CounterState());

runtime.Scripts.Attach(
    entity,
    "game.counter",
    """{"step":2}""");
~~~

При использовании ScriptRuntime отдельно, без EngineRuntime, передай `Engine.ECS.World` и `ScriptRegistry` в конструктор, а затем самостоятельно добавь `UpdateSystem` и `FixedUpdateSystem` в используемый `SystemScheduler`. Если нужны общие события, передай общий `EventBus` третьим параметром.

## 8. Ошибки и отключение

Ошибки callbacks передаются как `ScriptFault` через событие `ScriptRuntime.ScriptFaulted`. В `ScriptExecutionPhase` различаются `Attach`, `Update`, `FixedUpdate`, `Event` и `Detach`.

Поведение зависит от точки отказа:

| Сценарий | Поведение |
|---|---|
| Ошибка при явном `Attach` / `OnAttach` | Назначение и instance откатываются; исходное исключение передаётся вызывающему коду |
| Ошибка при reconciliation / `OnAttach` | Назначение удаляется, ошибка публикуется как Attach fault |
| Ошибка в `Update`, `FixedUpdate` или event handler | Скрипт отключается, подписки снимаются, публикуется fault; другие скрипты продолжают работу |
| Ошибка в `OnDetach` | Instance уже удалён; ошибка публикуется как Detach fault |

Отключение после ошибки не удаляет `ScriptAssignmentsComponent` и не вызывает автоматически `OnDetach`. Экземпляр остаётся в runtime, но последующие Update/FixedUpdate callbacks не выполняются. Чтобы запустить его заново, нужно инициировать пересоздание назначения, например изменить/удалить и добавить assignment или вызвать `RebuildInstancesFromWorld()`.

Исключения обработчиков события `ScriptFaulted` не должны останавливать обработку остальных подписчиков диагностики.

При `ScriptRuntime.Dispose()` все ещё присоединённые экземпляры отсоединяются. `EngineRuntime.Dispose()` выполняет это автоматически.

## 9. Детерминизм и сохранение состояния

`ScriptAssignmentsComponent` реализует `IDeterministicState`: в хеш попадают количество назначений, ScriptId и строка ConfigurationJson. Назначения сортируются по ScriptId, но JSON-конфигурация сравнивается и хешируется как строка. Поэтому изменение пробелов или порядка свойств в JSON может считаться изменением конфигурации, даже если JSON-семантика осталась прежней. `ScriptDefinition` нормализует default configuration при создании; прямой `ScriptAssignment` сохраняет переданную строку.

Встроенный `ScriptAssignmentsComponentSerializer` зарегистрирован через `EcsComponentSerializerRegistry.RegisterEngineComponents()` под стабильным ID `engine.scripting.assignments`. Поэтому ECS/World/Game save может восстановить ID и конфигурацию назначенных скриптов при условии, что вызвана встроенная регистрация сериализаторов.

**Состояние полей самого C# script object автоматически не сохраняется.** После восстановления ECS assignment runtime создаёт новые экземпляры при следующем Update/FixedUpdate проходе reconciliation и вызывает `OnAttach`; при необходимости немедленного пересоздания используй `RebuildInstancesFromWorld()`. Приватные поля старых объектов не восстанавливаются. Сохраняй игровое состояние в ECS-компонентах или в пользовательских persistent states через `Engine.Serialization.SaveLoad.Game.PersistentStateRegistry`.

Подробности файлового формата и регистрации сериализаторов: [Engine.Serialization API](Serialization.md). Для механизмов ECS state и команд: [ECS State and Snapshots](ECS/State-and-Snapshots.md).

## 10. Проверенные области

Основные тесты находятся в:

- `Engine.Tests/Scripting/ScriptRegistryTests.cs` — регистрация, создание, проверка типов и уникальность ID;
- `Engine.Tests/Scripting/ScriptRuntimeTests.cs` — lifecycle, Update/FixedUpdate, reconciliation, события, faults и disposal;
- `Engine.Tests/Scripting/ScriptWorkflowTests.cs` — интеграция скриптов с EngineRuntime и игровой логикой;
- `Engine.Tests/Content/ScriptDefinitionContentLoaderTests.cs` — загрузка JSON ScriptDefinition.

Тесты Editor для редактирования назначений и ScriptDefinition расположены в `Engine.Tests/Editor/`. Перечень показывает существующие области проверок и не означает, что все комбинации пользовательских скриптов автоматически покрыты тестами.
