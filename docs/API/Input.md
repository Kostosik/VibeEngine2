# Engine.Input — Input API

Практическое руководство по действиям ввода, привязкам, клавиатуре, указателю, тексту и управлению курсором.

## 1. Модель ввода

Основной игровой API строится вокруг четырёх типов:

| Тип | Назначение |
|---|---|
| `InputAction` | Именованное игровое действие, например `Jump` или `MoveLeft` |
| `InputBinding` | Строковый путь к источнику ввода |
| `InputActionMap` | Связывает игровые действия с одной или несколькими привязками |
| `IInput` | Читает текущее значение действия и его переходы между кадрами |

`ActionInput` — стандартная реализация `IInput`. Она использует `IInputBackend` для получения значений bindings и хранит значения текущего и предыдущего обновления.

Игровая логика должна зависеть от `IInput`, `InputAction` и карты действий, а не от конкретных типов клавиатуры или backend. Это позволяет сохранить одну модель действий при замене реализации ввода.

Основные пространства имён:

- `Engine.Input` — действия, bindings, карты, интерфейсы ввода, pointer и text input.
- `Engine.Input.Cursors` — формы курсора и режим указателя.
- `Engine.Input.SilkNet` — текущая desktop-реализация backend и cursor service.

`ICursorService` в текущем исходнике объявлен в глобальном namespace, несмотря на расположение файла в `Engine.Input/Cursors`. Остальные перечисленные типы курсора (`CursorShape`, `PointerMode`) находятся в `Engine.Input.Cursors`.

## 2. Создание действий и карты

`InputAction` — readonly record struct с именем:

~~~csharp
using Engine.Input;

var moveLeft = new InputAction("MoveLeft");
var jump = new InputAction("Jump");
~~~

Действие действительно, если его `Name` не пустой и не состоит из пробелов. Создание `InputAction` само по себе не регистрирует его в системе и не назначает ему клавишу.

Для назначения источников используется `InputActionMap`:

~~~csharp
var actions = new InputActionMap();

actions.Bind(
    moveLeft,
    new InputBinding("Keyboard.A"));

actions.Bind(
    moveLeft,
    new InputBinding("Keyboard.Left"));

actions.Bind(
    jump,
    new InputBinding("Keyboard.Space"));
~~~

`InputBinding` — readonly record struct, содержащий непустой строковый `Path`. Формат и интерпретация этого пути определяются конкретным `IInputBackend`.

Правила `InputActionMap`:

- `Bind(action, binding)` проверяет валидность action и binding.
- Повторная привязка одинаковой пары не создаёт дубликат.
- Одному действию можно назначить несколько bindings.
- `IsBound(action)` проверяет, есть ли у действия bindings.
- `Unbind(action)` удаляет все bindings данного действия.
- `Clear()` очищает всю карту.

Отдельного публичного метода удаления одного binding из действия сейчас нет. Для полной замены набора привязок можно вызвать `Unbind(action)`, а затем выполнить новые `Bind(...)`.

Карту можно изменять во время работы: `ActionInput` увидит новые bindings при следующем `IInput.Update()`. `InputActionMap` не синхронизирует конкурентный доступ, поэтому не изменяй её из другого потока одновременно с обновлением ввода.

## 3. Подключение InputActionMap к DesktopGameHost

`DesktopGameHostOptions.InputActions` позволяет передать карту при запуске. Если карта не задана, host создаёт новую пустую `InputActionMap`.

Один и тот же экземпляр карты передаётся в `DesktopGameHostContext.InputActions` и `EngineRuntimeServices.InputActions`. Благодаря этому настройки, сделанные до запуска host, доступны игровой логике и runtime.

~~~csharp
using Engine.Hosting.Desktop;
using Engine.Input;

var actions = new InputActionMap();

var moveLeft = new InputAction("MoveLeft");
var jump = new InputAction("Jump");

actions.Bind(
    moveLeft,
    new InputBinding("Keyboard.A"));

actions.Bind(
    moveLeft,
    new InputBinding("Keyboard.Left"));

actions.Bind(
    jump,
    new InputBinding("Keyboard.Space"));

var options = new DesktopGameHostOptions
{
    InputActions = actions
};

DesktopGameHost.Run(
    runtime => new MyGame(runtime, moveLeft, jump),
    options);
~~~

В примере `MyGame` — пользовательский класс, производный от `EngineGame`. Для него карта доступна через защищённое свойство `InputActions` базового класса, а сервис ввода — через `Runtime.Services.Input`.

`EngineRuntimeServices.InputActions` выбрасывает `InvalidOperationException`, если карта не была передана в конструктор сервисов. Стандартный DesktopGameHost всегда передаёт карту, даже если она была создана автоматически и пока пуста.

## 4. Чтение состояния действий

Интерфейс `IInput` предоставляет:

| Метод | Поведение |
|---|---|
| `IsDown(action)` | Значение действия в текущем обновлении не равно нулю |
| `IsPressed(action)` | Значение перешло от нуля к ненулевому |
| `IsReleased(action)` | Значение перешло от ненулевого к нулю |
| `GetValue(action)` | Возвращает текущее числовое значение типа `float` |

Пример:

~~~csharp
var input = Runtime.Services.Input;

if (input.IsDown(moveLeft))
{
    // Действие активно.
}

if (input.IsPressed(jump))
{
    // Реагируем только на переход в активное состояние.
}

float moveValue = input.GetValue(moveLeft);
~~~

`IsPressed` и `IsReleased` сравнивают нулевое и ненулевое состояние, а не величину analog value. Изменение значения с `0.4` на `0.8` не считается новым нажатием, пока значение остаётся ненулевым.

Незарегистрированное или не привязанное действие возвращает ноль и считается неактивным.

### Несколько bindings у одного действия

Если одно действие имеет несколько bindings, `InputActionMap` не суммирует их значения. Она выбирает binding с наибольшим абсолютным значением:

~~~text
Keyboard.W            =  0.4
Gamepad.LeftStick.Up  =  0.8
Результат действия    =  0.8
~~~

Знак выбранного значения сохраняется. Например, значение `-0.75` остаётся отрицательным.

Это важно учитывать при проектировании осей. Несколько клавиш, назначенных одному действию, не образуют ось и не суммируются; текущая карта не поддерживает scale, inversion или композицию положительного и отрицательного направления. Для таких схем потребуется собственная логика или backend, возвращающий нужное analog value.

## 5. Когда обновлять ввод

`IInput.Update()` сдвигает предыдущее состояние, обновляет backend и считывает значения всех действий текущей карты. Его нужно вызывать один раз за кадровое обновление до чтения действий.

В VibeEngine2 порядок зависит от базового класса приложения.

### При использовании EngineGame

`EngineGame.Update(TimeSnapshot)` уже вызывает `Runtime.Services.Input.Update()` перед пользовательским `OnUpdate(time)` и перед `Runtime.Update(...)`.

Поэтому в наследнике `EngineGame` не нужно вызывать `Input.Update()` повторно:

~~~csharp
using Engine.Core.Time;
using Engine.Input;
using Engine.Runtime;

public sealed class MyGame : EngineGame
{
    private readonly InputAction _jump;

    public MyGame(
        EngineRuntime runtime,
        InputAction jump)
        : base(runtime)
    {
        _jump = jump;
    }

    protected override void OnUpdate(TimeSnapshot time)
    {
        if (Runtime.Services.Input.IsPressed(_jump))
        {
            // Начать прыжок.
        }
    }
}
~~~

### При реализации IApplication напрямую

Если приложение самостоятельно реализует `IApplication` и не наследуется от `EngineGame`, оно должно обновлять ввод самостоятельно. В DesktopGameHost сервис доступен как `context.Input`.

~~~csharp
using Engine.Core.Systems;
using Engine.Core.Time;

public void Update(TimeSnapshot time)
{
    _context.Input.Update();

    if (_context.Input.IsPressed(_jump))
    {
        // Обработать нажатие.
    }

    _context.Runtime.Update(
        new SystemContext(time));
}
~~~

Здесь `_context` — сохранённый `DesktopGameHostContext`, а `_jump` — ранее настроенный `InputAction`.

Сам по себе `EngineRuntime.Update()` не вызывает `Services.Input.Update()`. Автоматическое обновление относится к базовой реализации `EngineGame.Update`, а не ко всем возможным приложениям.

Не вызывай `Input.Update()` несколько раз за один кадр: каждый вызов сдвигает current/previous и может поглотить одноразовый переход до того, как его прочитает игровая логика.

## 6. Ограничения текущего SilkNet backend

`SilkNetInputBackend` — стандартная реализация `IInputBackend`, `ITextInput`, `IPointerInput` и cursor service для платформы SilkNet.

В bindings текущий backend распознаёт пути с префиксами:

| Путь | Значение |
|---|---|
| `Keyboard.W`, `Keyboard.Space`, `Keyboard.Left` | Состояние клавиши клавиатуры |
| `Mouse.Left`, `Mouse.Right`, `Mouse.Middle` | Состояние кнопки мыши |
| `Mouse.Scroll` | Вертикальная прокрутка мыши за обновление |

Имена клавиш и кнопок разбираются без учёта регистра через enum Silk.NET. Неизвестный префикс, имя клавиши или кнопки возвращает `0`.

Клавиши и кнопки в текущем backend дают цифровое значение `0` или `1`. `Mouse.Scroll` возвращает накопленное значение вертикальной прокрутки за период обновления; после чтения backend сбрасывает накопленную прокрутку.

### Другие устройства

`InputBinding` и `InputActionMap` не зашивают конкретный список устройств. Другой backend может распознавать, например, bindings для gamepad или собственного устройства.

Однако текущий `SilkNetInputBackend` реализует только чтение первой доступной клавиатуры и первой доступной мыши. Он не реализует gamepad input. Строки вроде `Gamepad.LeftStick.Up` могут быть использованы в тестовом или пользовательском `IInputBackend`, но стандартный SilkNet backend вернёт для них ноль.

Тестовый backend в `Engine.Tests` подтверждает общий контракт action map с произвольными строковыми путями, но не означает, что все такие устройства поддерживаются desktop host.

## 7. Указатель и кнопки мыши

`DesktopGameHostContext.PointerInput` имеет тип `IPointerInput?`: это необязательная возможность host. В стандартном SilkNet desktop backend интерфейс доступен при наличии мыши.

Интерфейс предоставляет:

| Свойство/метод | Значение |
|---|---|
| `Position` | Текущая позиция указателя в координатах, возвращаемых backend |
| `RelativeDelta` | Суммарное относительное перемещение с предыдущего обновления |
| `ScrollDelta` | Вертикальная прокрутка за последнее обновление |
| `IsDown(button)` | Кнопка удерживается |
| `IsPressed(button)` | Кнопка перешла в нажатое состояние |
| `IsReleased(button)` | Кнопка перешла в отпущенное состояние |

`InputMouseButton` содержит `Left`, `Right` и `Middle`.

~~~csharp
using Engine.Input;

var pointer = context.PointerInput;

if (pointer is not null)
{
    var position = pointer.Position;
    var delta = pointer.RelativeDelta;
    var scroll = pointer.ScrollDelta;

    if (pointer.IsPressed(InputMouseButton.Left))
    {
        // Начать взаимодействие с указателем.
    }

    if (pointer.IsDown(InputMouseButton.Right))
    {
        // Правая кнопка удерживается.
    }

    if (pointer.IsReleased(InputMouseButton.Middle))
    {
        // Средняя кнопка отпущена.
    }
}
~~~

`Position` не преобразуется автоматически в мировые координаты камеры или локальные координаты UI. Для этих преобразований используй соответствующие API Camera и UI.

`RelativeDelta` и `ScrollDelta` относятся к последнему обновлению backend. В стандартной связке они обновляются вызовом `context.Input.Update()`; отдельного `PointerInput.Update()` нет.

## 8. Текстовый ввод

`DesktopGameHostContext.TextInput` предоставляет `ITextInput`. В отличие от `PointerInput`, свойство не nullable в контракте DesktopGameHost.

Для текстовых полей используй `Characters`:

~~~csharp
foreach (char character in context.TextInput.Characters)
{
    // Добавить символ в собственный текстовый буфер.
}
~~~

`Characters` содержит символы, полученные через текстовые события backend за последнее обновление. Список обновляется при следующем `IInput.Update()`; для долгосрочного хранения копируй символы в собственный буфер.

Для специальных клавиш используется `TextInputKey`:

| Значения | Назначение |
|---|---|
| `Enter`, `Backspace`, `Delete` | Редактирование текста и подтверждение |
| `Up`, `Down`, `Left`, `Right` | Навигация |
| `Home`, `End` | Переход к началу/концу |
| `Escape`, `F1` | Специальные действия |

~~~csharp
using Engine.Input;

if (context.TextInput.IsPressed(TextInputKey.Enter))
{
    // Подтвердить ввод.
}

if (context.TextInput.IsPressed(TextInputKey.Backspace))
{
    // Удалить символ.
}
~~~

`ITextInput` предоставляет `Characters`, `IsPressed(TextInputKey)` и `IsDown(TextInputKey)`. Отдельного `IsReleased` для текстовых клавиш в интерфейсе сейчас нет. В самом интерфейсе `IsDown` имеет реализацию по умолчанию, которая вызывает `IsPressed`; собственный backend должен переопределить этот метод, если ему нужно состояние удержания. Стандартный `SilkNetInputBackend` переопределяет `IsDown` и возвращает фактическое состояние удерживаемой клавиши.

Обычный текст и специальные клавиши — разные каналы. Для получения символов используй `Characters`, для обработки специальных клавиш — `TextInputKey`.

## 9. Фокус окна

SilkNet backend получает изменение фокуса окна и сбрасывает ввод при его потере.

При потере фокуса:
- backend сразу начинает возвращать ноль для keyboard/mouse bindings;
- состояния кнопок указателя переводятся в отпущенное состояние;
- накопленный scroll и текстовые события/состояния специальных клавиш очищаются;
- `RelativeDelta` становится нулевым при следующем `IInput.Update()`, когда backend публикует состояние очередного обновления.

`ActionInput` хранит значения действий между обновлениями. Поэтому переход активного действия к нулю и `IsReleased` становятся видны после следующего `IInput.Update()`, а не в момент системного события потери фокуса.

## 10. Управление курсором

`DesktopGameHostContext.Cursor` предоставляет сервис управления стандартным курсором и режимом указателя.

### Формы курсора

`CursorShape` находится в `Engine.Input.Cursors` и содержит:

- `Default`;
- `Hand`;
- `Text`;
- `ResizeHorizontal`;
- `ResizeVertical`;
- `ResizeDiagonal`;
- `ResizeDiagonalReverse`.

Пример:

~~~csharp
using Engine.Input.Cursors;

context.Cursor.Set(CursorShape.Hand);
~~~

### Режимы указателя

`PointerMode` содержит:

| Режим | Назначение |
|---|---|
| `Normal` | Видимый курсор со свободным перемещением |
| `Hidden` | Скрытый курсор со свободным перемещением |
| `Locked` | Скрытый курсор, захваченный окном; используется относительное движение |

Перед переключением можно проверить возможность режима:

~~~csharp
if (context.Cursor.IsModeSupported(PointerMode.Locked))
{
    context.Cursor.SetMode(PointerMode.Locked);
}

// Позже вернуть обычный указатель.
context.Cursor.SetMode(PointerMode.Normal);
~~~

В текущем SilkNet backend режим `Locked` использует raw motion, если он поддерживается платформой, иначе пробует disabled cursor mode. Если мыши нет или режим не поддерживается, `SetMode` может выбросить `NotSupportedException`. Переключение режима также сбрасывает накопленное относительное движение, чтобы избежать скачка delta.

Стандартные формы курсора отображаются через native cursor платформы. Если конкретная форма не поддерживается, backend пытается использовать стрелку.

## 11. Низкоуровневые контракты

Для расширения системы также существуют:

- `IInputBackend` — обновляет физический backend и возвращает значение для `InputBinding`;
- `IInputDevice` — предоставляет `Current` и `Previous` snapshots и свой `Update()`;
- `InputSnapshot` — хранит значения bindings и предоставляет `GetValue` и `IsDown`.

Стандартный путь DesktopGameHost использует `ActionInput` и `IInputBackend`. `IInputDevice`/`InputSnapshot` — отдельный низкоуровневый контракт; текущий SilkNet action backend не публикует его как часть обычной модели действий. Конструктор `InputSnapshot` и методы изменения его содержимого имеют `internal`-доступ, поэтому этот тип сейчас не является самостоятельной точкой расширения для внешнего игрового проекта.

Для подключения нового backend реализуй `IInputBackend`: `Update()` обновляет физическое состояние, а `GetValue(InputBinding)` возвращает числовое значение соответствующего пути. Затем передай backend и `InputActionMap` в `ActionInput`, либо предоставь собственную реализацию `IInput`.

## 12. Практические рекомендации

- Создавай именованные действия для игровых намерений, а не привязывай игровую логику напрямую к физическим клавишам.
- Передавай единый `InputActionMap` через `DesktopGameHostOptions.InputActions`.
- Для `EngineGame` используй уже обновлённый `Runtime.Services.Input`; не вызывай `Update()` повторно.
- Для прямой реализации `IApplication` обновляй ввод один раз за кадр до чтения состояния.
- Используй `IsPressed` для одноразовых реакций и `IsDown` для удерживаемых действий.
- Читай `GetValue`, когда важна величина или знак analog input.
- Не ожидай суммирования или инверсии нескольких bindings: текущая карта выбирает значение с максимальным модулем.
- Проверяй nullable `PointerInput` и не считай его координаты мировыми без преобразования.
- Копируй `Characters`, если текст нужно хранить дольше одного обновления.
- Не полагайся на gamepad bindings при использовании текущего SilkNet backend.

Проверки общего action input находятся в `Engine.Tests/Input/ActionInputTests.cs` и `InputActionMapTests.cs`: переходы состояний, несколько bindings, выбор максимального значения по модулю и изменение карты. Эти тесты используют искусственный backend. Отдельных автоматических тестов `SilkNetInputBackend`, pointer/text events и `SilkNetCursorService` в текущем наборе тестов нет; их поведение описано по реализации платформенного backend.

Связанные документы: [Core API: игровой цикл](Core.md), [Engine.Runtime API](Runtime.md), [Desktop Hosting API](Hosting-Desktop.md), [Platform API](Platform.md), [Camera API](Camera.md), [UI API](../API.md#15-ui).
