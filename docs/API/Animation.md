# Engine.Animation — Animation API

Практическое руководство по созданию анимационных клипов, типизированных дорожек и ключевых кадров, выбору интерполяции, воспроизведению, привязке анимации к игровому состоянию и сохранению клипов.

## 1. Модель анимации

`Engine.Animation` — общая keyframe-система. Она не зависит от конкретных игровых объектов и не знает, как менять спрайты, трансформации или свойства пользовательских компонентов.

| Тип | Ответственность |
|---|---|
| `AnimationClip` | Длительность и набор дорожек |
| `AnimationTrack<T>` | Типизированные ключевые кадры и интерполятор |
| `AnimationKeyframe<T>` | Значение типа `T` в конкретный момент времени |
| `AnimationPlayer` | Время, скорость, режим цикла и состояние воспроизведения |
| `AnimationBindingSet` | Применение значений дорожек к игровому состоянию через callbacks |

Пространство имён всех основных типов — `Engine.Animation`. Проект `Engine.Animation` зависит от `Engine.Core`.

Система разделяет данные клипа, воспроизведение и применение значений. Один `AnimationClip` можно использовать с несколькими `AnimationPlayer` и разными наборами bindings.

## 2. AnimationTrackId

Каждая дорожка получает идентификатор `AnimationTrackId` — строковый value type:

~~~csharp
using Engine.Animation;

var opacityId = new AnimationTrackId("visual.opacity");
var positionId = new AnimationTrackId("transform.position");
~~~

Конструктор отклоняет null, пустую строку и строку из пробелов; непустое значение обрезается по краям. ID используется для поиска дорожки в клипе и сопоставления её с binding.

В пределах одного клипа нельзя зарегистрировать две дорожки с одинаковым ID. В пределах одного `AnimationBindingSet` также нельзя зарегистрировать два bindings для одного ID.

## 3. Ключевые кадры и дорожки

### AnimationKeyframe<T>

`AnimationKeyframe<T>` — неизменяемая запись, содержащая:

- `TimeSeconds` — время ключа в секундах;
- `Value` — значение типа `T`.

Время должно быть конечным и неотрицательным. Сам тип допускает пользовательские типы значений; возможность интерполяции определяется переданным `IAnimationInterpolator<T>`.

### AnimationTrack<T>

Дорожка строится из списка ключевых кадров и интерполятора:

~~~csharp
var opacity = new AnimationTrack<float>(
    new[]
    {
        new AnimationKeyframe<float>(0.0, 0.0f),
        new AnimationKeyframe<float>(0.5, 1.0f),
        new AnimationKeyframe<float>(1.0, 0.25f)
    },
    new FloatLinearAnimationInterpolator());
~~~

Дорожка копирует переданный список ключей. Она должна содержать хотя бы один ключ, а времена ключей должны строго возрастать. Два ключа в одной и той же временной позиции запрещены.

Основные свойства и методы:

| API | Назначение |
|---|---|
| `KeyframeCount` | Количество ключей |
| `StartTimeSeconds`, `EndTimeSeconds` | Время первого и последнего ключа |
| `GetKeyframe(index)` | Получить ключ по индексу |
| `Sample(timeSeconds)` | Вычислить значение в заданный момент |
| `ValueType`, `InterpolatorType` | Тип значения и конкретного интерполятора через `IAnimationTrack` |

`Sample()` принимает конечное время. До первого ключа возвращается значение первого ключа, после последнего — значение последнего ключа. Между ключами вычисляется нормализованное время сегмента и вызывается интерполятор. Поиск сегмента выполняется по упорядоченным ключам.

### IAnimationInterpolator<T>

Интерполятор определяет переход от предыдущего значения к следующему:

~~~csharp
public interface IAnimationInterpolator<T>
{
    T Interpolate(T from, T to, double amount);
}
~~~

Встроенные реализации:

| Интерполятор | Значение |
|---|---|
| `FloatLinearAnimationInterpolator` | Линейная интерполяция `float` |
| `Vector2LinearAnimationInterpolator` | Линейная интерполяция `Engine.Core.Math.Vector2` |
| `Vector3LinearAnimationInterpolator` | Линейная интерполяция `Engine.Core.Math.Vector3` |
| `StepAnimationInterpolator<T>` | Ступенчатый переход: возвращает `from` до следующего ключа |

Для пользовательской математики можно реализовать `IAnimationInterpolator<T>` или использовать `DelegateAnimationInterpolator<T>`, передав функцию `Func<T, T, double, T>`. Интерполятор получает конечную долю сегмента; пользовательская реализация отвечает за корректную обработку конкретного типа значения.

## 4. Сборка клипа через builders

Для пошагового или редакторского построения клипа используются `AnimationClipBuilder` и `AnimationTrackBuilder<T>`.

~~~csharp
var builder = new AnimationClipBuilder(1.0);

var opacity = builder.AddTrack(
    new AnimationTrackId("visual.opacity"),
    new FloatLinearAnimationInterpolator());

opacity.AddKeyframe(0.0, 0.0f);
opacity.AddKeyframe(1.0, 1.0f);

var frame = builder.AddTrack(
    new AnimationTrackId("visual.frame"),
    new StepAnimationInterpolator<int>());

frame.AddKeyframe(0.0, 0);
frame.AddKeyframe(0.5, 1);

AnimationClip clip = builder.Build();
~~~

`AnimationTrackBuilder<T>` поддерживает:

- `AddKeyframe(time, value)` — добавление ключа с автоматической вставкой по времени;
- `SetKeyframeValue(index, value)` — изменение значения ключа;
- `MoveKeyframe(index, newTime)` — перемещение ключа с сохранением значения и пересортировкой;
- `RemoveKeyframe(index)` — удаление;
- `Build()` — создание неизменяемой дорожки.

Builder отклоняет повторное время ключа. Индексы в операциях изменения относятся к текущему отсортированному списку. `MoveKeyframe` возвращает новый индекс перемещённого ключа.

`AnimationClipBuilder` управляет длительностью и набором builders дорожек. Он позволяет получить или удалить дорожку, изменить длительность и вызвать `Build()`. Изменение длительности запрещено, если любая непустая дорожка выходит за её пределы.

При сборке пустые дорожки пропускаются. Пустая дорожка может временно существовать во время редактирования, но не попадает в готовый клип. Вызов `AnimationTrackBuilder<T>.Build()` напрямую для пустой дорожки завершится исключением.

Можно создать builder из существующего `AnimationClip` через `new AnimationClipBuilder(clip)`, внести изменения и собрать новый клип.

## 5. AnimationClip

`AnimationClip` задаёт положительную конечную длительность в секундах. Дорожки добавляются через `AddTrack<T>(id, track)`; временной диапазон каждого ключа должен находиться внутри клипа: первый ключ не раньше нуля, последний — не позже `DurationSeconds`.

~~~csharp
var clip = new AnimationClip(1.0);

clip.AddTrack(
    new AnimationTrackId("visual.opacity"),
    new AnimationTrack<float>(
        new[]
        {
            new AnimationKeyframe<float>(0.0, 0.0f),
            new AnimationKeyframe<float>(1.0, 1.0f)
        },
        new FloatLinearAnimationInterpolator()));
~~~

Для доступа к дорожкам используются:

- `AddTrack<T>()` и `RemoveTrack(id)`;
- `TryGetTrack<T>(id, out track)`;
- `GetTrack<T>(id)`;
- `Sample<T>(id, timeSeconds)`.

`GetTrack<T>` различает отсутствие дорожки и несовпадение типа: первое приводит к `KeyNotFoundException`, второе — к `InvalidOperationException`. `TryGetTrack<T>` возвращает false, если ID отсутствует или тип значения не совпадает.

## 6. Применение значений через AnimationBindingSet

Клип сам по себе не изменяет игровые данные. Для каждой нужной дорожки зарегистрируй callback, который получает вычисленное значение и применяет его к объекту игры.

~~~csharp
var opacityId = new AnimationTrackId("visual.opacity");

var clip = new AnimationClip(1.0);
clip.AddTrack(
    opacityId,
    new AnimationTrack<float>(
        new[]
        {
            new AnimationKeyframe<float>(0.0, 0.0f),
            new AnimationKeyframe<float>(1.0, 1.0f)
        },
        new FloatLinearAnimationInterpolator()));

var visualOpacity = 0.0f;

var bindings = new AnimationBindingSet();
bindings.Add<float>(
    opacityId,
    value => visualOpacity = value);

bindings.Apply(clip, 0.5);

// visualOpacity == 0.5
~~~

`AnimationBindingSet` предоставляет:

- `Add<T>(trackId, Action<T>)` — зарегистрировать применение значения;
- `Remove(trackId)` — удалить binding;
- `Clear()` — удалить все bindings;
- `Bindings` и `Count` — просмотр набора;
- `Apply(clip, timeSeconds)` — применить все bindings к клипу в заданный момент.

Если клип не содержит дорожку с соответствующим ID и типом, `AnimationBinding<T>` ничего не делает. Это позволяет одному набору bindings применяться к клипам с необязательными дорожками, но несовпадение типа не выдаётся как ошибка.

Bindings являются callbacks игрового кода. Сами по себе они не находят ECS-компоненты и не интегрируются с `SpriteComponent`, `WorldTransform2D` или другими типами автоматически.

## 7. AnimationPlayer

`AnimationPlayer` управляет временем воспроизведения конкретного клипа и применяет текущую позу через назначенный `AnimationBindingSet`.

~~~csharp
var player = new AnimationPlayer(clip)
{
    LoopMode = AnimationLoopMode.Loop,
    Speed = 1.0
};

player.SetBindings(bindings);
player.Play();

// Вызывай при каждом игровом обновлении:
player.Update(deltaSeconds);
~~~

Основные свойства:

| Свойство | Назначение |
|---|---|
| `Clip` | Текущий клип |
| `Bindings` | Текущий набор bindings или null |
| `LoopMode` | `Once` или `Loop` |
| `Speed` | Множитель скорости воспроизведения |
| `TimeSeconds` | Текущее время внутри клипа |
| `Progress` | Отношение текущего времени к длительности клипа |
| `IsPlaying` | Выполняется ли воспроизведение |
| `IsFinished` | Достигнут ли конец режима `Once` |

Событие `Completed` вызывается, когда обновление в режиме `Once` доходит до границы клипа. При обратном воспроизведении границей завершения является начало клипа. В режиме `Loop` время зацикливается, а `Completed` не вызывается.

### Методы управления

| Метод | Поведение |
|---|---|
| `Play()` | Начать или продолжить воспроизведение; завершённый клип запускается заново |
| `Pause()` | Приостановить, сохранив текущее время |
| `Stop()` | Остановить, сбросить время на ноль и применить начальную позу |
| `Reset()` | То же поведение, что у `Stop()` |
| `Seek(timeSeconds)` | Перейти к времени, ограниченному диапазоном клипа |
| `SetClip(clip, play = false)` | Заменить клип, сбросить время и при необходимости начать воспроизведение |
| `SetBindings(bindings)` | Назначить или снять bindings и сразу применить текущую позу |
| `Update(deltaSeconds)` | Продвинуть время и применить новую позу |

`Play()`, `Stop()`, `Seek()`, `SetClip()` и `SetBindings()` сразу применяют соответствующую текущую позу. `Pause()` не меняет время и не применяет новую позу. `Seek()` к концу клипа устанавливает `IsFinished = true` и останавливает player, но само по себе не вызывает `Completed`.

`Update()` отклоняет отрицательное, NaN или бесконечное `deltaSeconds`. Если player не воспроизводится или delta равна нулю, время и bindings не обновляются.

### Скорость и обратное воспроизведение

`Speed` задаёт множитель времени: положительное значение ускоряет или замедляет воспроизведение, ноль останавливает продвижение времени, отрицательное значение меняет направление. Свойство `AnimationPlayer.Speed` — обычный setter и не проверяет конечность значения; игровому коду следует задавать только конечные числа.

Для обратного воспроизведения в режиме `Once` сначала установи время в конец клипа, затем запускай player:

~~~csharp
player.Speed = -1.0;
player.Seek(player.Clip.DurationSeconds);
player.Play();
~~~

Новый player начинается с нулевого времени. Поэтому установка отрицательной скорости без предварительного `Seek(DurationSeconds)` приведёт к завершению на первой же ненулевой попытке обновления.

## 8. Сохранение и загрузка клипов

### AnimationClipJsonSerializer

`AnimationClipJsonSerializer` преобразует клип в JSON и обратно:

~~~csharp
var serializer = new AnimationClipJsonSerializer();

string json = serializer.Serialize(clip);
AnimationClip restored = serializer.Deserialize(json);
~~~

Текущая версия формата — `1`. JSON использует camelCase-поля для версии формата, длительности, списка дорожек, ID, типа значения, интерполятора и списка ключевых кадров.

Сериализатор намеренно поддерживает ограниченный набор пар «тип значения + интерполятор»:

| Тип значения | Код интерполятора |
|---|---|
| `float` | `linear` |
| `vector2` | `linear` |
| `vector3` | `linear` |
| `int` | `step` |

Остальные типы и пользовательские интерполяторы могут использоваться для построения и воспроизведения клипов в памяти, но текущий JSON-сериализатор их не сохраняет и не загружает. Попытка сериализовать неподдерживаемую дорожку или десериализовать неизвестную комбинацию завершается `NotSupportedException`. Неизвестная версия формата также не поддерживается.

### AnimationClipFileService

`AnimationClipFileService` — файловая оболочка над JSON-сериализатором:

~~~csharp
var files = new AnimationClipFileService();

files.Save("Assets/Animations/Walk.animation.json", clip);

AnimationClip loaded =
    files.Load("Assets/Animations/Walk.animation.json");
~~~

Конструктор допускает передачу собственного экземпляра `AnimationClipJsonSerializer`. `Save` и `Load` работают с файловым путём через `File.WriteAllText` и `File.ReadAllText`; это не интеграция с `AssetPath`, `IContentManager` или content loaders. Создание каталогов и управление путём остаются обязанностью вызывающего кода.

## 9. Интеграция с Runtime и Graphics2D

`Engine.Runtime` не создаёт и не обновляет общий `AnimationPlayer` автоматически. Игровая логика должна хранить player и вызывать `Update(deltaSeconds)` в подходящей фазе своего обновления. При применении bindings можно напрямую менять свойства игрового объекта или ECS-компоненты; выбор сущности, синхронизация с ECS и порядок обновления принадлежат игре.

Для покадровой анимации спрайтов проект `Engine.Graphics2D` содержит специализированный `SpriteAnimation`, который использует общие `AnimationClip` и `AnimationPlayer` внутри. Он работает со списком спрайтов или `SpriteAnimationDefinition`, предоставляет `Current`, `CurrentFrame`, `Update(float)`, управление воспроизведением и события `FrameChanged`/ `Completed`. Однако это отдельный объект, а не ECS-компонент: у `SpriteComponent` нет автоматической привязки к `SpriteAnimation`, и Runtime не управляет такими экземплярами.

Подробности покадровой анимации, определений спрайтов и работы с texture atlas приведены в [Graphics2D API](Graphics2D.md).

## 10. Практические ограничения

- Клип и дорожки являются данными анимации; сами по себе они не изменяют визуальные или игровые свойства.
- Для каждой дорожки, которую требуется применить, нужен callback в `AnimationBindingSet`.
- Generic `AnimationPlayer` нужно обновлять из игрового кода.
- В JSON доступны только четыре встроенные комбинации типов и интерполяции; для расширяемых пользовательских типов требуется отдельная сериализация.
- `AnimationClipFileService` работает с обычными файловыми путями и не использует Content API.
- Автоматической ECS-системы generic animation и автоматического обновления player в Runtime нет.

## 11. Связанные документы

- [Graphics2D API](Graphics2D.md) — `SpriteAnimation`, спрайты, texture atlas и 2D rendering.
- [Content API](Content.md) — общая загрузка ассетов; текущий `AnimationClipFileService` пока обходит Content API.
- [Core API](Core.md) — время и базовые типы `Engine.Core`.
- [ECS API](ECS/README.md) — сущности и компоненты, которые можно изменять через animation bindings.
- [Индекс проектов](../PROJECT_INDEX.md) — расположение `Engine.Animation` и прямых зависимостей.
