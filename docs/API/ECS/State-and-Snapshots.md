# ECS State and Snapshots

Документ описывает три разных механизма работы с состоянием `Engine.ECS.World`:

- `EcsWorldState` — публичное представление состояния мира для переноса и сохранения;
- `WorldSnapshot` — непрозрачный снимок для восстановления того же экземпляра `World`;
- `World.AddToHash()` — вычисление детерминированного хеша части состояния ECS.

Эти механизмы решают разные задачи и не взаимозаменяемы.

## Как выбрать механизм

| Механизм | Основное назначение | Можно использовать с другим World | Файловая сериализация |
|---|---|---:|---:|
| `EcsWorldState` | Экспорт и восстановление состояния ECS | Да | Да, через Engine.Serialization |
| `WorldSnapshot` | Внутренний откат состояния того же World | Нет | Нет, публичный сериализатор не предоставлен |
| `AddToHash()` | Проверка детерминированного состояния | Хеш можно сравнивать между мирами | Не сохраняет состояние |

## EcsWorldState

### Захват состояния

`World.CaptureState()` создаёт объект `EcsWorldState` из текущего состояния сущностей и всех созданных component storage:

```csharp
using Engine.ECS;

using var world = new World();

var player = world.CreateEntity();

world.Add(
    player,
    new Health
    {
        Value = 100
    });

var state = world.CaptureState();
```

Типы данных находятся в пространстве имён `Engine.ECS.Persistence`:

- `EcsWorldState` — объединяет состояние сущностей и список состояний компонентных хранилищ;
- `EntityStoreState` — содержит следующий индекс, поколения, активные индексы и свободные индексы сущностей;
- `WorldComponentState` — базовый тип состояния одного component storage;
- `WorldComponentState<T>` — типизированное состояние: массивы `EntityId[]` и `T[]`.

Состояние сохраняет идентификаторы сущностей вместе с поколениями. Поэтому после восстановления действительные `EntityId` остаются прежними, а ссылки на уничтоженные или устаревшие поколения не превращаются в действующие сущности.

### Восстановление

`World.RestoreState(state)` восстанавливает состояние в экземпляре мира. Новый мир также подходит:

```csharp
using var source = new World();

var entity = source.CreateEntity();
source.Add(entity, new Health { Value = 100 });

var state = source.CaptureState();

using var restored = new World();
restored.RestoreState(state);

ref var health = ref restored.Get<Health>(entity);
// health.Value == 100
```

Восстановление заменяет состояние сущностей и компонентных хранилищ. Старые хранилища освобождаются, а необходимые создаются заново из переданного состояния. Очередь `World.Commands` очищается.

Это операция восстановления всего ECS-состояния, а не слияние: компоненты и сущности, отсутствующие в переданном состоянии, не сохраняются в целевом мире.

### Проверка перед восстановлением

Перед применением состояния можно отдельно вызвать `World.ValidateState(state)`. `RestoreState()` также выполняет эту проверку автоматически.

Валидация проверяет, в частности:

- согласованность `NextIndex` с массивом поколений;
- ненулевые поколения;
- допустимые диапазоны индексов активных и свободных сущностей;
- отсутствие повторяющихся индексов и пересечения активных/свободных сущностей;
- отсутствие повторяющихся типов component storage;
- принадлежность каждого компонента активной сущности с тем же поколением;
- отсутствие дублирования одной сущности внутри одного component storage.

Например, компонент не может ссылаться на сущность, которой нет в активной части состояния, или на старое поколение сущности.

```csharp
EcsWorldState state = LoadStateFromSomewhere();

world.ValidateState(state);
world.RestoreState(state);
```

Вызов `ValidateState()` не изменяет мир. Проверка выполняется и в начале `RestoreState()`, до замены текущих данных. Это позволяет отвергнуть структурно некорректное состояние без частичного применения. Тест `RestoreState_DuplicateComponentType_DoesNotMutateWorld` проверяет этот сценарий.

Валидация проверяет структурную согласованность ECS-данных. Она не заменяет проверку игровых правил конкретного компонента: например, допустимого диапазона здоровья или существования указанного игрового ресурса.

### Владение данными состояния

Конструкторы `EcsWorldState`, `EntityStoreState` и `WorldComponentState<T>` копируют переданные коллекции/массивы при создании. Однако их публичные свойства возвращают массивы, доступные для изменения. Список `EcsWorldState.Components` доступен как `IReadOnlyList`, но содержащиеся в нём typed state также предоставляют изменяемые массивы.

Поэтому рассматривай `EcsWorldState` как переносимую модель данных, а не как глубоко неизменяемый снимок. Не изменяй её массивы между валидацией и восстановлением и не разделяй один изменяемый экземпляр состояния между несогласованными потоками.

## WorldSnapshot

### Создание и восстановление

`World.CreateSnapshot()` создаёт непрозрачный `WorldSnapshot`, содержащий копии состояния entity store и компонентных хранилищ:

```csharp
var snapshot = world.CreateSnapshot();

// Изменения после снимка.
world.Get<Health>(player).Value = 0;
world.DestroyEntity(enemy);

// Возврат к состоянию снимка.
world.RestoreSnapshot(snapshot);
```

Снимок предназначен для быстрого восстановления состояния того же экземпляра `World`. Он хранит внутреннюю привязку к владельцу; попытка передать snapshot другому экземпляру мира приводит к `InvalidOperationException`, даже если два мира сейчас содержат одинаковые данные.

В отличие от `EcsWorldState`, публичный `WorldSnapshot` не предоставляет массивы сущностей или компонентов и не предназначен для сериализации на диск.

### Условия создания

`CreateSnapshot()` требует, чтобы:

- `World` не был уничтожен;
- не выполнялись активные ECS parallel jobs;
- `World.Commands.Count` был равен нулю.

Если в буфере есть ожидающие команды, метод выбрасывает `InvalidOperationException`. Сначала примени их через `World.ApplyCommands()` либо не создавай снимок до завершения отложенных изменений.

### Ограничения восстановления

`RestoreSnapshot(snapshot)` принимает только ненулевой снимок того же экземпляра `World` и не допускает активных ECS parallel jobs.

При восстановлении:

- состояние сущностей возвращается к снимку;
- component storage, появившиеся после снимка, удаляются;
- значения хранилищ, присутствовавших в снимке, восстанавливаются;
- dirty и removed tracking очищается;
- ожидающая очередь команд очищается.

Важно: текущая реализация не создаёт заново component storage, отсутствующее в мире на момент восстановления. Если после создания snapshot выполнить `RestoreState()` и тем самым удалить тип хранилища, который был в snapshot, последующий `RestoreSnapshot()` завершится ошибкой, когда попытается восстановить отсутствующее хранилище. Такой сценарий не является переносом snapshot в произвольное состояние мира. Важно и то, что восстановление не транзакционно: к моменту исключения entity store уже может быть возвращён к снимку, а часть текущих component storage уже удалена. Автоматического отката частично выполненных действий нет.

Для обычного цикла «создать snapshot → изменить этот же мир → восстановить snapshot» используйте один и тот же экземпляр `World` и не подменяйте его набор хранилищ через `RestoreState()` между этими операциями.

## Командная очередь и захват состояния

Команды не входят в `EcsWorldState` или `WorldSnapshot`.

- `CreateSnapshot()` явно запрещает создание снимка при непустом command buffer.
- `RestoreSnapshot()` и `RestoreState()` очищают очередь ожидающих команд.
- `CaptureState()` **не проверяет**, пуста ли очередь. Он захватывает только текущее состояние мира и не сериализует ожидающие операции.

Поэтому перед `CaptureState()` обязательно примени ожидающие команды:

```csharp
world.ApplyCommands();

EcsWorldState state = world.CaptureState();
```

Это особенно важно, когда в буфере есть `CommandBuffer.CreateEntity()`: идентификатор уже зарезервирован, но сущность ещё не активна. Само резервирование отражается в служебных данных entity store, а команда активации не попадает в состояние. После восстановления очередь команд будет очищена, и зарезервированная сущность не станет активной.

## Файловая сериализация через Engine.Serialization

`EcsWorldState` — модель данных ECS, но сам проект `Engine.ECS` не предоставляет файловый формат. Для бинарных сохранений используется отдельная подсистема `Engine.Serialization.SaveLoad.Ecs`:

- `EcsWorldStateSerializer` реализует `IBinarySerializer<EcsWorldState>`;
- `EcsComponentSerializerRegistry` связывает тип компонента со стабильным строковым ID и его `IBinarySerializer<T>`;
- `RegisterEngineComponents()` регистрирует поддерживаемый набор встроенных компонентов.

Для пользовательских типов сериализатор нужно зарегистрировать отдельно:

```csharp
using Engine.Serialization.SaveLoad.Ecs;

var registry = new EcsComponentSerializerRegistry();

registry.RegisterEngineComponents();
registry.Register(
    "game.health",
    new HealthSerializer());

var serializer = new EcsWorldStateSerializer(registry);
```

Для каждого компонента требуется уникальный ID и одна регистрация сериализатора на тип. Стабильный ID является частью контракта сохранения: сохраняй его между версиями игры, даже если CLR-имя класса или namespace изменится.

Сериализатор не может автоматически записать незарегистрированный тип. Если состояние содержит такой component storage, сериализация завершится ошибкой. При чтении неизвестного ID также будет ошибка. Не считай вызов `RegisterEngineComponents()` регистрацией всех типов движка и игровых компонентов: пользовательские типы регистрируются явно.

Полный пример файлового round-trip:

```csharp
using Engine.ECS;
using Engine.Serialization.Binary;
using Engine.Serialization.SaveLoad.Ecs;

var registry = new EcsComponentSerializerRegistry();
registry.RegisterEngineComponents();
registry.Register("game.health", new HealthSerializer());

var serializer = new EcsWorldStateSerializer(registry);

world.ApplyCommands();
var state = world.CaptureState();

BinaryFileSerializer.Save(
    savePath,
    state,
    serializer);

var loadedState = BinaryFileSerializer.Load(
    savePath,
    serializer);

world.ValidateState(loadedState);
world.RestoreState(loadedState);
```

`EcsWorldStateSerializer` сортирует хранилища по зарегистрированным строковым ID при записи и проверяет ограничения длины коллекций из `SerializationContext`. Порядок элементов внутри состояния компонента при этом соответствует порядку его данных, полученному из ECS storage.

Если требуется сохранить не только ECS, но и другие игровые данные, используй верхнеуровневый `GameSaveLoadService` из `Engine.Serialization.SaveLoad.Game`. Он объединяет состояние пространственного мира и зарегистрированные persistent states игры; это отдельный уровень над ECS persistence.

## Детерминированный хеш

### Вычисление

`World` реализует `IDeterministicState` и предоставляет `AddToHash(ref DeterministicStateHasher hasher)`. Метод добавляет ECS-состояние в переданный хешер:

```csharp
using Engine.Core.Determinism;

var hasher = DeterministicStateHasher.Create();

world.AddToHash(ref hasher);

DeterministicStateHash hash = hasher.GetHash();
```

Хеш включает:

- состояние идентификаторов сущностей: индексы, поколения, активность и свободные индексы;
- component storage типов, реализующих `IDeterministicState`;
- идентификаторы сущностей и данные детерминированных компонентов.

Хранилища компонент упорядочиваются по полному имени типа, а сущности внутри детерминированного хранилища — по `EntityId`. Поэтому результат не зависит от порядка создания component storage и от текущего плотного порядка хранения компонентов. Это проверяют тесты `StorageCreationOrder_DoesNotChangeHash` и `Hash_IsIndependentOfDenseStorageOrder`.

### Какие компоненты попадают в хеш

Компонент участвует в хешировании, если его тип реализует `Engine.Core.Determinism.IDeterministicState`. Сам факт добавления компонента в ECS не делает его содержимое частью хеша.

```csharp
using Engine.Core.Determinism;

public struct Position : IDeterministicState
{
    public int X;
    public int Y;

    public void AddToHash(ref DeterministicStateHasher hasher)
    {
        hasher.AddInt32(X);
        hasher.AddInt32(Y);
    }
}
```

Реализация `AddToHash` компонента должна учитывать все поля, которые влияют на детерминированное игровое состояние. Пропущенное поле не будет учитываться в результате. Компоненты, не реализующие интерфейс, намеренно исключаются из хеша; тест `NonDeterministicComponent_DoesNotChangeHash` фиксирует это поведение.

Хеш ECS не является автоматическим хешем всей игры: внешние сервисы, состояние систем, случайные генераторы вне компонентов, содержимое файлов и недетерминированные компоненты не добавляются сами по себе. Для сравнения полного состояния игры добавляй в хешер данные соответствующих подсистем отдельно.

### Ограничения

`AddToHash()` запрещён во время активных ECS parallel jobs и выбрасывает `InvalidOperationException`. Сначала дождись завершения связанных `JobHandle`.

Хеш предназначен для сравнения состояния, проверки детерминизма и диагностики расхождений. Он не заменяет сохранение: из `DeterministicStateHash` нельзя восстановить компоненты и сущности.

## Проверенные сценарии

Существующие тесты проверяют:

- точное восстановление сущностей и значений компонентов через `WorldSnapshot`;
- совпадение хеша до и после восстановления snapshot;
- отказ от некорректного состояния с дублирующимся типом компонента без изменения текущего мира;
- одинаковый хеш для одинаковых миров;
- независимость хеша от порядка создания component storage и плотного порядка элементов;
- исключение недетерминированных типов компонентов из хеша;
- отказ от хеширования при активной параллельной задаче;
- файловый round-trip `EcsWorldState` через `EcsWorldStateSerializer`.

Связанные тесты расположены в `Engine.Tests/ECS/` и `Engine.Tests/Serialization/SaveLoad/EcsWorldSaveLoadTests.cs`.
