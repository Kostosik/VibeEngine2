# Editor UI Authoring — внутренняя документация

**Статус:** актуализировано по исходникам ветки `master`  
**Дата проверки:** 7 декабря 2026 года  
**Проекты:** `Engine.Editor/Engine.Editor.csproj`, `Engine.Editor.UI/Engine.Editor.UI.csproj`  
**Целевая платформа:** .NET 8

Документ описывает текущую реализацию UI authoring в редакторе VibeEngine2: модель UI-документа, команды изменения иерархии, Inspector, Canvas Preview, работу с файлами `.ui` и связь с runtime-моделью `Engine.UI.Assets.UiAsset`.

**Аудитория:** разработчики и сопровождающие приложение Editor. Это описание внутренней реализации, а не публичный API игрового движка и не стабильный контракт для сторонних редакторов.

---

## 1. Разделение runtime и authoring

Редактирование UI состоит из двух слоёв:

| Слой | Проект | Ответственность |
|---|---|---|
| UI authoring document/model | `Engine.Editor` | `EditorUiDocument`, `EditorUiElement`, layout data, selection, undo/redo, inspector model, commands и converter |
| UI authoring workspace | `Engine.Editor.UI` | Canvas Preview, viewport transform, element rendering/gizmos, hierarchy panel и workspace layout |
| Runtime UI | `Engine.UI` | `UiSystem`, widgets, layout, input routing и rendering |
| UI asset serialization | `Engine.Serialization` | Бинарный `UiAssetSerializer` и файловый helper |

Authoring-типы используют namespace `Engine.Editor.UI.Authoring`, но часть модели и команд находится в сборке `Engine.Editor`. Canvas Preview и составные workspace views находятся в отдельном проекте `Engine.Editor.UI`, который ссылается на `Engine.Editor` и `Engine.UI`.

**Editor UI не является runtime UI.** `EditorUiDocument` хранит авторские данные и не содержит экземпляров `UiWidget`. Перед использованием в игре документ конвертируется в runtime `UiAsset`, который затем создаётся через `UiAssetLoader` или `UiActionRuntime`. См. [Engine.UI API](../API/UI.md).

---

## 2. EditorUiDocument

### 2.1. Создание и основные свойства

`EditorUiDocument` реализует `IEditorDocument` и имеет стабильный тип документа:

- `TypeId` / `DocumentTypeId`: `vibeengine.ui`;
- `Name` — имя ассета;
- `FilePath` — путь после сохранения/открытия через editor workflow;
- `DisplayName` — имя документа для вкладки;
- `Root` — корневой `EditorUiElement`;
- `Selection` — `SelectionSet<Guid>`;
- `CommandHistory` — история изменений;
- `IsDirty` — dirty state истории команд.

По умолчанию создаётся canvas размером 1280 × 720. Для загрузки используется внутренний конструктор с сохранёнными root GUID и CanvasSize.

~~~csharp
var document = new EditorUiDocument("MainMenu");

var panel = document.AddElement(
    EditorUiElementType.Panel,
    document.Root.Id,
    "MenuPanel");

var button = document.AddElement(
    EditorUiElementType.Button,
    panel.Id,
    "PlayButton");
~~~

Root нельзя создать повторно или удалить. Его размер задаёт canvas size, а остальные элементы располагаются относительно своего родителя.

### 2.2. Поиск и обход

- `GetElement(id)` возвращает элемент или выбрасывает `KeyNotFoundException`.
- `TryGetElement(id, out element)` позволяет проверить наличие.
- `ContainsElement(id)` проверяет регистрацию.
- `EnumerateDepthFirst()` обходит дерево от Root в порядке дочерних элементов.
- `CanAcceptChild(parentId, childType)` проверяет разрешённое отношение родитель/потомок.

GUID элемента сохраняется при конвертации в `UiAsset` и обратно. Это позволяет сохранять ссылки на элементы между editor-сессиями, при условии что сам asset не был пересоздан с другими GUID.

### 2.3. События и dirty state

`Changed` вызывается при изменениях selection и command history. Это событие уведомляет UI редактора, но само по себе не означает, что документ стал dirty.

`IsDirty` определяется только `CommandHistory.IsDirty`. Для сброса dirty state после успешного сохранения используется `MarkSaved()`.

Изменения свойств через Inspector проводятся через `SetEditorPropertyCommand`, а изменения layout — через layout commands. Прямое изменение доступных публичных setters у `EditorUiElement` обходит историю команд и не должно использоваться как способ редактирования документа, если изменение должно поддерживать Undo/Redo и dirty tracking.

---

## 3. EditorUiElement и допустимая иерархия

### 3.1. Типы элементов

`EditorUiElementType` соответствует runtime `UiAssetElementType`:

Root, Panel, Label, Button, Image, TextBox, Toggle, Dropdown, ScrollView, Slider, ProgressBar, Separator, Expander, List, PickerField и Spacer.

Элемент содержит:
- GUID и Type;
- Name, Text, optional Texture и Action;
- Layout: Anchor, Offset, Size, RotationDegrees;
- Visible, Enabled и ZIndex;
- специфичные данные контролов: dropdown options/index, toggle state, text placeholder/max length, image aspect ratio, slider/progress value, separator orientation и expander expanded state;
- Parent и Children.

Не все данные доступны для записи напрямую: многие свойства имеют internal setter и изменяются через Inspector/commands. Несколько value properties имеют публичный setter — поэтому для редакторских операций следует использовать command history.

### 3.2. Контейнеры и правила дерева

Дочерние элементы могут содержать только следующие типы:

| Родитель | Ограничение |
|---|---|
| Root | Несколько дочерних элементов |
| Panel | Несколько дочерних элементов |
| List | Несколько дочерних элементов |
| ScrollView | Ровно один непосредственный content element |
| Expander | Ровно один непосредственный content element |
| Остальные элементы | Не могут иметь дочерние элементы |

Root нельзя использовать как дочерний элемент. Элемент не может быть собственным родителем или потомком самого себя. При удалении контейнера из документа удаляется вся его subtree; Undo восстанавливает её и исходный индекс в родителе.

`EditorUiHierarchyRules` проверяет допустимость содержимого при создании, восстановлении и переподчинении элементов. Эти правила соответствуют runtime-модели: `UiScrollView` и `UiExpander` имеют один прямой Content, `UiList` принимает элементы списка.

---

## 4. Layout model

### 4.1. EditorUiLayout

`EditorUiLayout` — value type, содержащий:

| Поле | Назначение |
|---|---|
| `Anchor` | Нормализованная точка родительского canvas, диапазон 0–1 по каждой оси |
| `Offset` | Смещение от anchor |
| `Size` | Ширина и высота элемента |
| `RotationDegrees` | Поворот элемента в градусах |

`Resolve(parentSize)` вычисляет прямоугольник элемента в локальном пространстве родителя:

```text
position = parentSize * Anchor + Offset - Size * Anchor
```

Векторный конструктор `EditorUiLayout(anchor, offset, size, rotation)` проверяет граничные значения Anchor, неотрицательный Size и конечный RotationDegrees. При этом он не гарантирует конечность всех компонентов Anchor/Offset/Size (например, NaN может пройти сравнения). Конструктор `EditorUiLayout(x, y, width, height)` напрямую присваивает значения без этих проверок. При конвертации в runtime `UiAsset` типы `UiAnchor` и `UiAssetLayout` проверяют конечность координат, Offset и Size, поэтому некорректные значения будут отвергнуты на границе конвертации/сохранения. Inspector нормализует часть числовых полей, но Offset X/Y преобразуются напрямую.

### 4.2. Layout commands

- `SetEditorUiLayoutCommand` меняет layout одного элемента и хранит прежнее значение для Undo.
- `SetEditorUiLayoutsCommand` меняет сразу несколько layout; для команды требуется не менее двух элементов.
- Root запрещено изменять через эти команды.

Canvas transform tool использует `SetEditorUiLayoutCommand` при завершении операции перемещения/масштабирования/поворота. Во время drag промежуточное значение хранится как effective layout в Preview; в документ оно записывается при завершении drag.

---

## 5. Команды, история и selection

`EditorUiDocument.Execute(command)`, `Undo()` и `Redo()` делегируют работу `EditorCommandHistory`.

Основные UI authoring commands:

| Команда | Результат |
|---|---|
| `CreateEditorUiElementCommand` | Создаёт новый элемент и запоминает родителя/индекс |
| `RemoveEditorUiElementCommand` | Удаляет элемент вместе с subtree; Undo восстанавливает дерево и выбор |
| `DuplicateEditorUiElementCommand` | Клонирует subtree с новыми GUID и смещением корневого элемента |
| `PasteEditorUiElementCommand` | Вставляет клонированную subtree с новыми GUID |
| `ReparentEditorUiElementCommand` | Перемещает элемент под другого родителя и пересчитывает локальный layout |
| `SetEditorUiLayoutCommand` | Изменяет один layout |
| `SetEditorUiLayoutsCommand` | Применяет группу изменений layout |

Duplicate добавляет смещение корневого элемента 20 × 20 UI units и суффикс имени ` Copy`. Paste получает offset и суффикс от вызывающего кода.

### 5.1. Reparent

`ReparentEditorUiElementCommand`:
- запрещает перемещение Root;
- запрещает назначить родителем самого элемент или его потомка;
- проверяет правила нового контейнера;
- не разрешает операцию, если старый и новый родитель совпадают;
- вычисляет новый локальный Offset и RotationDegrees с учётом мирового положения и поворотов родительской цепочки;
- учитывает content area Expander и вертикальную раскладку List;
- сохраняет старого родителя, индекс и layout для Undo.

Следовательно, команда предназначена для переноса между разными контейнерами, а не для перестановки siblings внутри одного родителя. Текущий drag-and-drop hierarchy view перемещает элемент, когда он отпущен над допустимым родительским элементом.

### 5.2. Selection

Selection хранит GUID и поддерживает одиночный и множественный выбор. Удаление subtree удаляет GUID всех удаляемых элементов из Selection; Undo восстанавливает исходные выбранные элементы.

Canvas gizmo работает только при одиночном выборе. Команды Align/Distribute используют множественную selection.

---

## 6. Inspector и операции с несколькими элементами

`EditorUiInspector.TryGetSelectedElement` возвращает элемент, только если выбран ровно один GUID. `GetProperties(element)` формирует набор редактируемых `EditorProperty` для выбранного типа элемента.

Общие свойства:
- Name и read-only Type;
- Anchor Preset и Anchor X/Y;
- Offset X/Y, Width, Height и Rotation;
- Visible, Enabled и ZIndex.

В зависимости от типа добавляются Text, Action, Placeholder, Texture, PreserveAspectRatio, dropdown-related data, SliderValue, ProgressBarValue, SeparatorOrientation и ExpanderIsExpanded.

Визуальная `EditorUiInspectorPanelView` создаёт соответствующие controls и выполняет редактирование через `SetEditorPropertyCommand`. Для action property может использовать picker, для Texture — выбранный asset path проекта.

### Известная граница Inspector

Runtime UI asset loader поддерживает Action для Expander, и converter сохраняет это поле. Однако текущий `EditorUiInspector.GetProperties` не добавляет свойство Action для `EditorUiElementType.Expander`. Поэтому существующий Action на Expander может пройти round-trip через редактор, но изменить его через текущий Inspector нельзя.

### Align и Distribute

`EditorUiLayoutAlignment.Align(document, alignment)` требует не менее двух выбранных элементов. Поддерживаются Left, Right, Top, Bottom, HorizontalCenter и VerticalCenter.

`Distribute(document, axis)` требует не менее трёх выбранных элементов и равномерно распределяет внутренние элементы между крайними по Horizontal или Vertical axis.

Для повёрнутых элементов расчёт использует мировые bounds с учётом родительских rotation. Итоговая группа изменений записывается одной `SetEditorUiLayoutsCommand`, поэтому одна операция является одним undo step.

---

## 7. Canvas Preview и viewport

### 7.1. Canvas viewport

`EditorUiCanvasViewportTransform` отвечает за преобразование координат между экраном редактора и UI document.

- Canvas центрируется внутри viewport с padding 16 units.
- Scale подбирается по доступной ширине/высоте и умножается на Zoom.
- Zoom ограничен диапазоном 0.25–8.0; один scroll unit меняет Zoom с шагом множителя 1.15.
- `ZoomAt` сохраняет точку документа под указателем во время масштабирования.
- `BeginPan/UpdatePan/EndPan` управляют панорамированием, которое Canvas Preview привязывает к средней кнопке мыши.
- `ScreenToDocument` преобразует позицию указателя с учётом текущего canvas rectangle и масштаба.

Панорамирование и zoom изменяют только viewport состояние. Они не меняют canvas size или layout элементов в документе.

### 7.2. Выбор и трансформации

`EditorUiCanvasPreviewView` рисует canvas, grid, элементы, smart guides и gizmo выделенного элемента. Включены:
- выбор элемента по hit test;
- перемещение;
- изменение размера по edge/corner handles;
- вращение через отдельную ручку gizmo;
- привязка к grid;
- smart alignment guides;
- middle-button panning и wheel zoom.

SnapToGrid включён по умолчанию для перемещения и resize. Grid step по умолчанию 20 UI units; минимальный шаг — 1. Вращение не привязывается к grid. Размер элемента при resize ограничен минимумом 1 unit.

Hit tester:
- игнорирует невидимые элементы, но не фильтрует элементы по Enabled — выключенный элемент остаётся доступным для выбора в редакторе;
- проверяет дочерние элементы раньше контейнера с учётом ZIndex;
- учитывает родительские координаты, rotation и специальные области List/Expander;
- для Separator и Spacer использует минимальную область выбора 16 UI units, чтобы тонкие/пустые элементы можно было выбрать.

`SetCanvasPreviewSize` позволяет задать временный размер canvas для preview. Этот override меняет отображение и разрешение layout в preview, но не записывает размер в `document.Root.Layout`; для постоянного изменения canvas size требуется изменить layout Root через соответствующий document workflow.

### 7.3. Ограничения preview renderer

Canvas Preview — специализированный authoring renderer. Он рисует схематическое представление editor elements (рамки, подписи, изображения и отдельные визуальные значения контролов), но не создаёт runtime `UiAssetInstance` и не исполняет реальный `UiSystem`.

Поэтому Preview подходит для размещения, выбора и редактирования геометрии/свойств. Он не является гарантией точного runtime rendering, font/layout measurement, input behavior или поведения конкретного control. Проверяй итоговый asset в игре через настоящий `UiAssetLoader`/`UiSystem`.

---

## 8. Hierarchy и workspace

`EditorUiHierarchyPanelView` предоставляет:
- создание элементов через dropdown с поддерживаемыми типами;
- отображение и выбор иерархии;
- multi-select mode и очистку selection;
- duplicate/delete;
- alignment/distribution;
- context menu Copy/Paste/Delete/Duplicate, если переданы overlay и clipboard callbacks;
- drag-and-drop элемента на совместимый контейнер для reparent.

`EditorUiWorkspaceView` объединяет три области: Hierarchy, Canvas Preview и Inspector. Между областями расположены resize splitters. Ширины панелей можно настраивать перетаскиванием splitters.

`Refresh()` обновляет hierarchy и Inspector. `ReleaseResources()` освобождает ресурсы preview renderer и hierarchy view; workspace owner должен вызвать этот метод при закрытии соответствующего workspace.

---

## 9. Конвертация в runtime UiAsset

`EditorUiAssetConverter.Convert(document)` обходит дерево depth-first и создаёт `UiAsset`:
- сохраняет Name и canvas size;
- сохраняет GUID, ParentId и тип;
- преобразует layout, повороты, значения контролов, texture path и named Action;
- сохраняет порядок элементов, соответствующий порядку детей в документе.

`ConvertToDocument(asset)` выполняет обратное построение иерархии, сохраняя идентификаторы и свойства элементов. Загруженный документ помечается как сохранённый, поэтому `IsDirty == false`.

~~~csharp
UiAsset asset = EditorUiAssetConverter.Convert(document);

EditorUiDocument restored =
    EditorUiAssetConverter.ConvertToDocument(asset);
~~~

Для runtime загрузки используй `UiAssetLoader` или `UiActionRuntime` из [Engine.UI API](../API/UI.md). Converter не создаёт runtime widgets, не разрешает named actions и не загружает текстуры самостоятельно.

---

## 10. Файлы .ui и editor document workflow

### 10.1. EditorUiAssetFile

`EditorUiAssetFile.Save(document, path)`:
1. конвертирует EditorUiDocument в UiAsset;
2. передаёт UiAsset в `UiAssetFileSerializer.Save`.

`EditorUiAssetFile.Load(path)` читает `UiAsset` и конвертирует его в чистый EditorUiDocument.

Файловый helper — низкоуровневый метод. Его Save не меняет FilePath документа и не вызывает MarkSaved автоматически. Эти действия выполняет editor save workflow после успешной записи.

### 10.2. Открытие и сохранение в редакторе

Editor document open service распознаёт расширение `.ui`, загружает через `EditorUiAssetFile.Load`, назначает нормализованный FilePath и добавляет документ в `EditorSession`. Если документ с тем же путём уже открыт, активируется существующая вкладка.

Save service поддерживает `EditorUiDocument`:
- если FilePath задан, использует его;
- для нового документа вызывает UI save-file dialog;
- нормализует destination path;
- сохраняет через EditorUiAssetFile;
- только после успешной записи обновляет FilePath и вызывает MarkSaved.

Отмена диалога возвращает false и не очищает dirty state.

Полный бинарный формат и версия UiAsset описаны в [Serialization API](../API/Serialization.md#9-ui-asset-serialization).

---

## 11. Практические границы

1. Используй `EditorUiDocument.Execute` и editor commands для изменений, которым нужны Undo/Redo и dirty tracking.
2. Не смешивай editor element model и runtime widgets: между ними существует явный converter.
3. Для перестановки структуры используй поддерживаемые reparent operations; текущий Reparent command не меняет sibling order внутри того же родителя.
4. Не считай Canvas Preview полноценным исполнением runtime UI.
5. Named Action — это строковый идентификатор контракта между asset и игрой. Редактор не проверяет, что конкретная игра действительно зарегистрирует такой action.
6. Вызывай ReleaseResources при закрытии workspace, чтобы освободить preview resources.
7. Для проверки поведения элементов используй runtime `UiSystem` и настоящий UI asset.

Основные проверки находятся в `Engine.Tests/Editor/Authoring` и `Engine.Tests/Editor`: document hierarchy, command undo/redo, converter round-trip, file save/load, viewport transform, hit testing и layout. Это покрывает основные authoring operations, но не заменяет runtime UI tests из `Engine.Tests/UI`.

Связанные документы: [Engine.UI API](../API/UI.md), [Serialization API](../API/Serialization.md), [Core API](../API/Core.md).
