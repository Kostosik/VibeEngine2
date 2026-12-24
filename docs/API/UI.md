# Engine.UI — API Reference

**Статус:** актуализировано по исходникам ветки `master`  
**Дата проверки:** 7 декабря 2026 года  
**Проект:** `Engine.UI/Engine.UI.csproj`  
**Целевая платформа:** .NET 8

Документ описывает runtime UI toolkit: дерево виджетов, layout, отрисовку, маршрутизацию ввода, фокус, экраны, overlays, контролы и загрузку UI Assets. Редакторское authoring-приложение относится к проектам `Engine.Editor` и `Engine.Editor.UI` и не является частью игрового API.

---

## 1. Назначение и границы

**Engine.UI** — retained-mode UI toolkit для игровых интерфейсов. Интерфейс задаётся деревом объектов `UiWidget`, которое измеряется, размещается, обновляется, проверяется на попадание указателя и отрисовывается через графическую подсистему.

Проект зависит только от:

- `Engine.Core` — базовые математические типы;
- `Engine.Graphics` — графическое устройство, команды UI и шрифты;
- `Engine.Input` — pointer, text input и cursor contracts.

**Engine.UI не зависит от Engine.Runtime и не регистрируется в EngineGame автоматически.** Игра сама создаёт `UiSystem`, вызывает его Update/Render и передаёт актуальные сервисы ввода. Это позволяет использовать UI и с `EngineGame`, и с собственным `IApplication`, без обязательного runtime lifecycle.

Основные пространства имён:

| Пространство имён | Назначение |
|---|---|
| `Engine.UI.Core` | Дерево виджетов, root, overlays, render context и UiSystem |
| `Engine.UI.Layout` | Layout-контексты, геометрия, anchors, canvas, stack panel и scroll view |
| `Engine.UI.Controls` | Готовые элементы интерфейса |
| `Engine.UI.Input` | Маршрутизация pointer/keyboard, фокус, capture и drag-and-drop |
| `Engine.UI.Screens` | Стек экранов |
| `Engine.UI.Styling` | UiTheme |
| `Engine.UI.Assets` | UI asset model, runtime loader и instance |
| `Engine.UI.Actions` | Named actions и EventBus bridge |

---

## 2. Быстрый запуск и интеграция с приложением

`UiSystem` создаётся с графическим устройством и логическим размером UI viewport:

~~~csharp
var ui = new UiSystem(
    graphics,
    windowWidth,
    windowHeight,
    pointerInput,
    textInput,
    cursor);

var button = new UiButton("Continue")
{
    Width = 180.0f,
    Height = 42.0f,
    HorizontalAlignment = UiHorizontalAlignment.Left,
    VerticalAlignment = UiVerticalAlignment.Top
};

button.Clicked += StartGame;
ui.Root.AddChild(button);
~~~

В обычном desktop-приложении сервисы можно взять из `DesktopGameHostContext`:

~~~csharp
var ui = new UiSystem(
    context.Graphics,
    context.WindowWidth,
    context.WindowHeight,
    context.PointerInput,
    context.TextInput,
    context.Cursor);
~~~

Вызовы в игровом цикле:

~~~csharp
public override void Update(TimeSnapshot time)
{
    // Сначала обновляются платформенные/input services.
    ui.Update(time.Delta.TotalSeconds);
}

public override void Render(double interpolationAlpha)
{
    // Вызывать внутри активного graphics frame.
    ui.Render();
}
~~~

`UiSystem` не вызывает `IInput.Update()`, не начинает и не завершает graphics frame и не управляет камерой. Эти действия выполняет приложение или Host. Состояние pointer и text input должно быть обновлено до `UiSystem.Update()`.

После изменения размера окна вызови `ui.Resize(width, height)`. Для обычного Desktop Host событие `DesktopGameHostContext.Resized` сообщает логический размер окна; framebuffer size — отдельная величина. Размер, переданный в UI, и координаты pointer должны использовать согласованное пространство координат.

### 2.1. Подключение маршрутизации ввода

У `UiSystem` параметры `pointer`, `textInput` и `cursor` необязательны. Встроенный `UiInputRouter` создаётся только когда одновременно переданы и `IPointerInput`, и `ITextInput`.

Следствия:

- без pointer и text input UI продолжает layout/update/render, но не маршрутизирует pointer или клавиатурные события;
- передача только одного из двух сервисов не создаёт частичный router;
- cursor service необязателен: без него pointer routing продолжает работать, но UI не меняет форму курсора.

---

## 3. Дерево виджетов

### 3.1. UiWidget

`UiWidget` — базовый класс элементов интерфейса. Важные свойства:

| Свойство | Назначение |
|---|---|
| `Parent` | Родительский контейнер; назначается системой дерева |
| `Visible`, `Enabled` | Видимость и интерактивная доступность |
| `Focusable` | Может ли элемент получать keyboard focus |
| `ConsumesKeyboardInput` | Сообщает приложению, что сфокусированный виджет потребляет клавиатурный ввод |
| `IsHitTestVisible` | Участвует ли элемент в hit testing |
| `IsHovered`, `IsPressed`, `IsFocused` | Текущее визуальное/интерактивное состояние |
| `ZIndex` | Относительный render и hit-test порядок |
| `Margin` | Внешние отступы |
| `Width`, `Height` | Необязательный фиксированный размер |
| `HorizontalAlignment`, `VerticalAlignment` | Выравнивание в режиме Alignment |
| `LayoutMode`, `Anchor`, `Offset` | Выбор режима layout и anchor |
| `RotationDegrees` | Поворот вокруг центра виджета |
| `Bounds`, `DesiredSize` | Результаты последнего layout |

Для пользовательского виджета переопределяются `MeasureCore`, `ArrangeCore`, `OnUpdate` и `OnRender`, а при необходимости — pointer, focus, text и key hooks.

`Measure(context, availableSize)` вычисляет DesiredSize. `Arrange(finalRect)` задаёт итоговые Bounds и вызывает ArrangeCore. Обычно эти методы вызываются через `UiSystem`, а не вручную для каждого элемента.

### 3.2. UiContainer

`UiContainer` хранит дочерние виджеты и предоставляет:

- `AddChild(widget)`;
- `RemoveChild(widget)`;
- `ClearChildren()`;
- `Children`;
- `ClipChildren`.

Один виджет может быть дочерним элементом только одного родителя. Повторное присоединение без предварительного удаления запрещено. Нельзя добавлять виджет в самого себя или создавать циклическую иерархию.

При удалении виджету и его потомкам отправляется уведомление `OnDetachingFromTree` до сброса Parent. Это используется контролами для очистки временного интерактивного состояния.

Контейнер обновляет дочерние элементы по порядку коллекции, а при отрисовке сортирует их по возрастанию ZIndex. Hit testing проверяет более высокие ZIndex раньше, а при равенстве — более поздние элементы первыми.

### 3.3. UiRoot, overlays и UiSystem

`UiSystem.Root` — корень дерева и производный от `UiCanvas` объект `UiRoot`. При создании UiSystem в него автоматически добавляются:

- `Overlays` — слой popup/overlay элементов с высоким ZIndex;
- `Screens.Root` — root экрана, управляемый `UiScreenManager`.

`UiSystem` предоставляет `Root`, `Theme`, `Focus`, `Screens`, `Overlays` и `ConsumesKeyboardInput`.

Основные методы:

| Метод | Назначение |
|---|---|
| `Update(deltaSeconds)` | Выполняет layout, обработку UI input, обновление screen и дерева |
| `Render()` | Пересчитывает layout и отправляет UI draw commands в Graphics |
| `Resize(width, height)` | Обновляет размеры viewport |
| `ShowOverlay(widget, position)` | Добавляет overlay в заданной позиции |
| `HideOverlay(widget)` | Удаляет overlay |
| `AddOverlay(widget)`, `RemoveOverlay(widget)`, `ClearOverlays()` | Низкоуровневое управление overlay children |

`ConsumesKeyboardInput` возвращает true, когда сфокусированный виджет помечен как потребляющий клавиатуру, остаётся видимым и включённым вместе со всеми предками и принадлежит текущему UI root. Игровой код может использовать это свойство, чтобы не обрабатывать те же клавиши как игровые действия во время редактирования текста или навигации UI.

---

## 4. Layout

### 4.1. Общая модель

Layout проходит в два этапа:

1. Measure — каждый виджет получает доступный размер и вычисляет `DesiredSize`.
2. Arrange — родитель назначает прямоугольник, а виджет вычисляет итоговые `Bounds`.

`UiLayoutContext` предоставляет `Theme` и измерение текста через графический font manager.

`UiRect` хранит координаты и размер прямоугольника, предоставляет Right/Bottom, Position/Size, Contains и Deflate. `UiThickness` задаёт отступы Left/Top/Right/Bottom.

### 4.2. Alignment и Anchor

`UiLayoutMode.Alignment` — режим по умолчанию. Он использует:

- `UiHorizontalAlignment`: Stretch, Left, Center, Right;
- `UiVerticalAlignment`: Stretch, Top, Center, Bottom;
- `Width` и `Height`, если размер задан явно;
- `Margin` для уменьшения доступной области.

При Stretch размер по соответствующей оси заполняет доступную область, если Width/Height не задан. Остальные варианты используют желаемый размер и выбранное выравнивание.

`UiLayoutMode.Anchor` позиционирует виджет относительно точки родительского прямоугольника:

~~~csharp
button.LayoutMode = UiLayoutMode.Anchor;
button.Anchor = UiAnchor.BottomRight;
button.Offset = new Vector2(-24.0f, -24.0f);
button.Width = 180.0f;
button.Height = 42.0f;
~~~

`UiAnchor` содержит X и Y в диапазоне от 0 до 1 и стандартные точки TopLeft, TopCenter, TopRight, CenterLeft, Center, CenterRight, BottomLeft, BottomCenter, BottomRight. Offset задаёт смещение от anchor point; Width/Height определяют размер.

### 4.3. Контейнеры layout

| Тип | Назначение |
|---|---|
| `UiCanvas` | Ручное позиционирование дочерних элементов через SetPosition/GetPosition |
| `UiStackPanel` | Последовательная раскладка по вертикали или горизонтали с Spacing |
| `UiPanel` | Контейнер с Padding и Background |
| `UiScrollView` | Прокручиваемый viewport с одним Content, clipping и горизонтальным/вертикальным scroll |
| `UiList` | Контейнер элементов списка |
| `UiExpander` | Контейнер с раскрываемой областью Content |

`UiScrollView.SetContent` принимает один непосредственный элемент содержимого. Для него могут включаться HorizontalScrolling и VerticalScrolling; полосы прокрутки и их видимость настраиваются отдельно.

`UiContainer.ClipChildren` включает clipping дочерних элементов по Bounds контейнера. `UiScrollView` всегда клипует содержимое по своему viewport.

---

## 5. Отрисовка

`UiRenderContext` связывает UI с `IGraphicsDevice`. Он отправляет команды прямоугольников, текста и текстур, использует `UiTheme`, поддерживает вложенные clip regions и повороты.

Публичные основные операции:

- `DrawRectangle(rect, color, filled, layer)`;
- `DrawText(text, position, fontSize, color, layer)`;
- `DrawTexture(texture, rect, uv, layer)`;
- `MeasureText(text, fontSize)`;
- `PushClip(rect)` / `PopClip()`;
- `PushRotation(pivot, degrees)` / `PopRotation()`.

Контейнер добавляет собственный ZIndex к LayerOffset для своих draw commands и дочернего поддерева. Непосредственные дети контейнера обходятся при отрисовке по возрастанию ZIndex; hit testing проверяет их в обратном порядке, а при равенстве — более поздний элемент первым. Повороты учитываются при отрисовке и при преобразовании координат pointer hit testing.

`UiTheme` хранит DefaultFont, цвета панели и текста, а также базовые размеры, отступы и цвета кнопок. Если переданная тема не содержит валидный DefaultFont, UiSystem берёт `graphics.Fonts.DefaultFont`. Общий FontManager OpenGL/WebGL возвращает Invalid для DefaultFont, поэтому приложение должно явно создать шрифт и передать его в тему. Базовый текст и прямоугольники WebGL проверены в Browser Integration; автоматический lifecycle UiSystem остаётся отдельной задачей.

UI не начинает graphics frame и не меняет render pipeline самостоятельно. `UiSystem.Render()` нужно вызывать между BeginFrame и EndFrame, которыми управляет Host или приложение.

---

## 6. Ввод, маршрутизация и фокус

### 6.1. UiInputRouter

`UiInputRouter` принимает `UiRoot`, `IPointerInput`, `ITextInput`, `UiFocusManager` и необязательный `ICursorService`.

`Update(deltaSeconds)` выполняет:

- hit testing указателя и hover enter/leave;
- pointer down/move/up/wheel;
- обработку pointer capture;
- drag-and-drop;
- keyboard navigation;
- передачу текстовых символов сфокусированному виджету и обработку специальных клавиш.

`UiSystem` создаёт router внутри себя, если переданы оба обязательных input services. Сам router отдельным публичным свойством UiSystem не выдаётся.

### 6.2. Pointer events и bubbling

`UiPointerEvent` содержит Position, Button и ScrollDelta, а также флаг Handled. Виджет может вызвать:

- `RequestCapture()` — продолжить получать pointer movement/release после ухода указателя за его границы;
- `ReleaseCapture()` — снять захват;
- `Handled = true` — остановить распространение события по родителям.

Pointer down/up/key события маршрутизируются от целевого виджета вверх по родительской цепочке, пока событие не обработано. Pointer capture фиксирует виджет для последующих событий соответствующей кнопки. Scroll event передаётся hovered widget и его предкам.

### 6.3. UiFocusManager и keyboard navigation

`UiFocusManager` предоставляет:

- `SetFocus(widget)` и `ClearFocus()`;
- `FocusedWidget` и `ActiveScope`;
- `MoveNext()` и `MovePrevious()`;
- `Activate()` — вызывает submit hook текущего фокуса;
- `EnterScope(scope, initialFocus)` и `ExitScope(scope)`;
- `ValidateFocus()`.

Фокус можно назначить только виджету, который присоединён к root, видим, включён, помечен Focusable и находится внутри активной focus scope. Навигация Up/Down перебирает focusable элементы в порядке дерева и циклически переходит от последнего к первому. Enter активирует текущий виджет. Escape сначала маршрутизируется сфокусированному виджету; если событие не обработано, UI пытается передать его виджету под pointer, а затем очищает фокус.

Focus scopes ограничивают фокус своим поддеревом. При входе в scope сохраняется предыдущий фокус; при выходе он восстанавливается, если виджет всё ещё доступен.

### 6.4. Text input

`ITextInput.Characters` передаёт символы, а `TextInputKey` — специальные клавиши. Router отправляет символы текущему фокусу, поддерживает Backspace repeat с начальной задержкой 0.45 секунды и интервалом 0.05 секунды, а Delete обрабатывает как отдельное нажатие.

`UiKeyEvent` содержит Key и Handled и распространяется вверх по иерархии от сфокусированного виджета. Контролы могут переопределить OnKeyEvent и оставить событие необработанным для родителя.

### 6.5. Drag-and-drop

Для drag-and-drop виджет реализует интерфейс:

- `IUiDragSource` — создаёт `UiDragPayload` и получает callbacks начала, перемещения и завершения;
- `IUiDropTarget` — определяет `CanAcceptDrop`, получает enter/over/leave и решает, принять ли drop.

Данные передаются через `UiDragPayload<T>`. `UiDragContext` содержит payload, source, target, стартовую и текущую позиции. Результат завершения — Dropped, Rejected или Cancelled. По умолчанию drag начинается после перемещения более чем на 5 UI units. Escape отменяет активный drag.

---

## 7. Экраны, overlays и modal controls

### 7.1. UiScreenManager

`UiScreen` содержит Root и callbacks `OnEnter(focus)`, `OnExit()`, `Update(deltaSeconds)`. `UiScreenManager` предоставляет:

- `Replace(screen)` — заменить текущий экран;
- `Push(screen)` — временно убрать текущий экран и показать новый;
- `Pop()` — закрыть верхний экран и вернуть предыдущий;
- `Clear()` — удалить все экраны;
- `CurrentScreen`, `Count`, `Root`.

При Push/Replace предыдущий экран получает OnExit, его Root отсоединяется от host. При Pop предыдущий экран снова присоединяется и получает OnEnter. Менеджер не вызывает Dispose для UiScreen: владение жизненным циклом самого объекта и его ресурсов остаётся на стороне приложения.

### 7.2. Overlay layer

`UiOverlayLayer.Show(widget, position)` присоединяет виджет, задаёт позицию и делает его видимым. Hide удаляет его из дерева. Через `UiSystem.ShowOverlay/HideOverlay` эти операции доступны без прямой работы с родительским контейнером.

Overlay слой рисуется над screen root и hit-test проверяет его раньше обычного screen content.

### 7.3. Modal и Window

`UiModal` создаётся с `UiOverlayLayer` и `UiFocusManager`. Он предоставляет ContentHost, SetContent, SetSize, Show и Close. При Show добавляет себя в overlay и, если уже находится в root, вводит focus scope. По умолчанию Escape закрывает modal; это поведение можно отключить через CloseOnEscape.

`UiWindow` создаётся с `UiOverlayLayer` и заголовком. `Show(position)` добавляет окно в overlay либо обновляет его позицию; `Close()` закрывает его и вызывает Closed. Окно можно перемещать за header, а размер — менять через resize handles, если `Resizable = true`. `SetContent(widget)` задаёт единственный элемент содержимого; доступны `Title`, `Content`, `HeaderHeight`, `MinWidth` и `MinHeight`.

---

## 8. Готовые Controls

Runtime UI включает следующие стандартные виджеты:

| Тип | Назначение |
|---|---|
| `UiButton` | Кнопка, Clicked и опциональный RightClicked |
| `UiLabel` | Текстовая подпись |
| `UiImage` | Изображение из TextureHandle |
| `UiTextBox` | Ввод и редактирование текста, selection, caret и Submitted |
| `UiToggle` | Переключатель с ValueChanged |
| `UiDropdown` | Выбор значения из списка и popup |
| `UiSlider` | Выбор числового значения, поддерживает keyboard input |
| `UiProgressBar` | Отображение прогресса |
| `UiSeparator` | Горизонтальный или вертикальный разделитель |
| `UiSpacer` | Пустое пространство в layout |
| `UiScrollBar` | Полоса прокрутки |
| `UiContextMenu` | Контекстное меню |
| `UiTooltip` | Всплывающая подсказка |
| `UiModal` | Модальный overlay с focus scope |
| `UiWindow` | Оконный контейнер с заголовком |
| `UiPickerField` | Поле, запрашивающее внешний выбор |
| `UiExpander` | Раскрываемый контейнер |
| `UiList` | Контейнер элементов списка |

Для пользовательского поведения используй публичные события контролов (например Clicked, ValueChanged, SelectionChanged, TextChanged и Submitted), а игровые правила оставляй вне UI controls. Виджеты отвечают за визуальное и интерактивное представление, а не за хранение доменного состояния игры.

### 8.1. Tooltips

Любой `UiWidget` поддерживает декларативную подсказку:

~~~csharp
var button = new UiButton("Save")
{
    Icon = saveIcon,
    IconOnly = true,
    Tooltip = "Save document"
};
~~~

Для автоматических подсказок не требуется вручную создавать overlay. Каждый `UiSystem` с подключённой маршрутизацией ввода использует один экземпляр `UiTooltip` через внутренний `UiTooltipController`. Router проверяет доступность hovered widget и принадлежность дереву; контроллер выбирает владельца (включая родителей), управляет задержкой, позицией и видимостью. Подсказка не участвует в HitTest, скрывается при смене владельца, нажатии, прокрутке, capture и drag-and-drop. Позиция ограничивается Overlay; ClearOverlays сбрасывает контроллер.

| Свойство UiTheme | По умолчанию |
|---|---|
| `TooltipShowDelay` | 0.5 секунды |
| `TooltipOffset` | (12, 18) |
| `TooltipBackground` | RGBA (35, 35, 35, 255) |
| `TooltipBorder` | RGBA (80, 80, 80, 255) |
| `TooltipText` | White |
| `TooltipFontSize` | 14 |
| `TooltipPadding` | (8, 4, 8, 4) |

Публичный конструктор `UiTooltip(overlay, target, text)` сохранён: ручные экземпляры управляются самостоятельно и не входят в централизованный механизм.

Ограничения: отключённые элементы не показывают автоматические подсказки; перенос длинного текста отсутствует, слишком большая автоматическая подсказка скрывается. Сериализация Tooltip через UI Assets не входит в текущий этап. Повторное измерение текста и дублирование управления ручным и автоматическим режимами оставлены как технический долг.

Реализация платформенно независима на уровне Engine.UI; отдельная проверка браузерного backend для Tooltips не выполнялась.

---

## 9. UI Assets и именованные actions

### 9.1. UiAsset model

`UiAsset` — модель данных интерфейса, состоящая из CanvasSize и списка `UiAssetElement`. У элементов есть GUID, ParentId, тип, имя, layout, отображаемые свойства, optional texture и named action.

Текущие `UiAssetElementType`:

Root, Panel, Label, Button, Image, TextBox, Toggle, Dropdown, ScrollView, Slider, ProgressBar, Separator, Expander, List, PickerField и Spacer.

Конструктор `UiAsset` проверяет наличие ровно одного Root, уникальность ID, наличие родителей и связность дерева без циклов. Canvas size должен быть конечным положительным размером. Текущий `UiAsset.CurrentVersion` равен 9.

### 9.2. UiAssetLoader и UiAssetInstance

`UiAssetLoader.Load(asset)` строит runtime дерево и возвращает `UiAssetInstance`:

- `Root` — созданный `UiRoot`;
- `Get(elementId)` — вернуть виджет или выбросить KeyNotFoundException;
- `TryGet(elementId, out widget)` — безопасный поиск элемента по GUID.

Loader принимает необязательные `ITextureResourceManager` и `UiActionRegistry`:
- для Image с texture path требуется texture manager;
- для элементов с Action требуется action registry;
- ScrollView и Expander могут содержать один непосредственный Content;
- UiList принимает дочерние элементы через AddItem.

Поддержка Action при загрузке реализована для Button, Toggle, Dropdown, TextBox, Slider, Expander и PickerField. Action на неподдерживаемом типе элемента приводит к InvalidDataException. Сами свойства actions связываются с click/value/selection/submit callbacks соответствующего контрола.

`UiAssetInstance` не реализует IDisposable. Владение texture resources остаётся у переданного resource manager или более высокого приложения.

### 9.3. UiActionRegistry и UiActionRuntime

`UiActionRegistry` хранит именованные обработчики. Дублирующий ID запрещён; `Invoke(id, context)` возвращает false, если action отсутствует, и true после вызова найденного обработчика.

`UiActionContext` содержит:
- ElementId, ElementName и ElementType;
- Trigger: Click, Submit, ValueChanged или SelectionChanged;
- Value типа `object?`, зависящее от триггера.

`UiActionRuntime` связывает действия с `Engine.Core.Events.EventBus`. Регистрация задаёт factory типизированного события, который получает UiActionContext (или не получает аргументов). При вызове action создаётся событие и публикуется в EventBus.

~~~csharp
var uiActions = new UiActionRuntime(
    runtime.Events,
    textureResources);

uiActions.Register(
    "menu.start",
    _ => new StartGameRequested());

UiAssetInstance menu = uiActions.Load(uiAsset);
ui.Root.AddChild(menu.Root);
~~~

`UiActionRuntime.Dispose()` снимает только зарегистрированные им action handlers через bridge. Он не освобождает EventBus или переданные texture resources. Публикация события следует правилам EventBus; обработчик UI action не становится прямым вызовом игровой логики.

---

## 10. Сериализация и authoring

`Engine.UI` предоставляет runtime-модель и загрузчик `UiAsset`. Бинарное сохранение модели реализовано отдельно в `Engine.Serialization.UI`:

- `UiAssetSerializer` реализует `IBinarySerializer<UiAsset>`;
- `UiAssetFileSerializer.Save/Load` сохраняет и загружает UI asset file;
- структура UI Asset версии 9 читает версии 1–9, с defaults для исторически добавленных полей.

Подробности формата и примеры сохранения см. в [Serialization API — UI asset serialization](Serialization.md#9-ui-asset-serialization).

Редакторское создание, инспекция и визуальное редактирование UI assets относятся к `Engine.Editor` и `Engine.Editor.UI` и не являются частью runtime API `Engine.UI`. Модель документа, commands и converter, а также Canvas Preview и workspace описаны в [внутренней документации UI authoring редактора](../editor/UI-Authoring.md).

---

## 11. Границы и практические рекомендации

1. Создавай один `UiSystem` на нужный UI viewport и явно обновляй его из игрового цикла.
2. Обновляй platform input services до `UiSystem.Update()`; не вызывай повторный Input.Update из самих виджетов.
3. Передавай одновременно pointer и text input, если нужна полная маршрутизация UI.
4. Вызывай `UiSystem.Render()` в активном graphics frame.
5. Синхронизируй UI viewport и координаты pointer; не смешивай размер логического окна с framebuffer resolution без преобразования.
6. Не помещай игровые правила в Controls. Используй события, actions и EventBus для передачи намерений в игровую модель.
7. Освобождай `UiActionRuntime` и другие объекты-владельцы внешних подписок в приложении. `UiSystem` и `UiAssetInstance` не предоставляют общий Dispose lifecycle.
8. Учитывай, что `UiScreenManager` отсоединяет экраны, но не освобождает объекты экранов автоматически.

Основные автоматические проверки UI находятся в `Engine.Tests/UI`: pointer routing/capture, focus scopes, controls, layout, screen manager, UI asset loader и action bridge/runtime. Формат сериализованных assets проверяется отдельно в `Engine.Tests/Serialization/UI`.

Связанные документы: [Engine.Runtime API](Runtime.md), [Desktop Hosting API](Hosting-Desktop.md), [Input API](Input.md), [Graphics API](Graphics.md), [Serialization API](Serialization.md).
