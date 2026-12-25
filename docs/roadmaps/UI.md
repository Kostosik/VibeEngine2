# ROADMAP UI — Engine.UI

**Дата:** 2026-12-25  
**Статус:** план согласован; отдельные улучшения foundation реализованы в SYSTEMS и WEB, собственные этапы остаются открытыми.  
**Основание:** статический аудит контролов, Core, Layout, Graphics, Input и Assets; дерево Git `ff6346781c26ab806fe9dc9150e2016e568af8db`. Сборка и тесты в рамках аудита не выполнялись.

## Цель и границы

Развивать универсальный retained-mode UI для игр разных жанров, сохраняя дерево виджетов, Measure/Arrange, общие Graphics API и UI Actions. Ориентир — Godot. Не вводить CSS-движок, обязательный ECS, отдельный UI backend или специализированную логику Editor/игр.

UI владеет внутренними контрактами виджетов, layout, стилями, маршрутизацией и декларативным форматом. [SYSTEMS](SYSTEMS.md) владеет опциональным Runtime lifecycle, общим Input и Animation; [WEB](WEB.md) — платформенной адаптацией; [CONTENT](CONTENT.md) — загрузкой и владением ресурсами; [CORE](CORE.md) — общей диагностикой и identity; [EDITOR_DESIGN](EDITOR_DESIGN.md) — редакторским оформлением. Graphics владеет графическими примитивами и backend-исполнением.

## Foundation

### UI-01 — Widget & Tree Reliability
- Согласовать локальные и эффективные Visible/Enabled, attach/detach, принадлежность дереву, перестановку дочерних элементов и hit-test modes.
- Проверить динамическое изменение дерева и уведомления потребителей.
- Критерий: изменения дерева не оставляют некорректное состояние виджетов.
- Пересечения: SYSTEMS, CORE, EDITOR_DESIGN.

### UI-02 — Rendering Consistency
- Согласовать ZIndex, порядок команд внутри виджета, overlays, clipping, rotation и hit testing. Проверить разделение слоёв текста и фона.
- Не менять глобальную сортировку Graphics без обоснования.
- Критерий: перекрытие и hit testing согласованы.
- Зависимость: UI-01; пересечения Graphics, WEB.

### UI-03 — Layout Foundation
- Корректность размеров Canvas/StackPanel/ScrollView, Min/Max Size, Hidden/Collapsed, invalidation и кэширование Measure/Arrange.
- Не удалять повторный layout без учёта изменений после input/update.
- Критерий: корректные размеры и обновление layout при изменениях.
- Зависимость: UI-01; пересечения EDITOR_DESIGN, UI Assets.

### UI-04 — Input & Focus Reliability
- Реализовано в WEB-UI-05 (2026-12-25, `71bbcc3b0292197237a894a65b205b800e05ab9e`): сброс focus при нажатии на непотребляющую область без активного FocusScope; учёт цепочки родителей и сохранение назначения focus фокусируемым виджетам. Регрессионный тест сброса, восстановления и ввода символа; локальные UI/Input/Runtime тесты успешны. Остальные задачи UI-04 открыты.
- Focus lifecycle и scopes, потеря capture, независимость pointer/text input, общий popup management вместо зависимости router от Dropdown.
- Согласовать потребление событий с gameplay input; общие Input Contexts остаются в SYSTEMS.
- Критерий: фокус и capture корректно освобождаются, ввод согласован с деревом.
- Зависимости: UI-01, согласование UI-02; SYSTEMS, Runtime, WEB.

## Capabilities

### UI-05 — Theme & Style System
- Типизированные Box/Text/Control styles, визуальные состояния, именованные варианты, локальные темы и overrides, смена темы.
- Разделить focus и hover/pressed; сохранить совместимость существующих свойств.
- Критерий: контролы используют общие стили без дублирования.
- Зависимости: UI-02, UI-03; EDITOR_DESIGN.

### UI-06 — Visual Primitives
- Nine-slice и текстурное оформление через существующие UV-команды; границы, радиусы, opacity, градиенты и тени через согласованные Graphics-контракты.
- Сложные маски и backdrop blur вне ближайшего объёма.
- Критерий: поддерживаемые примитивы доступны через общий API, ограничения backend документированы.
- Зависимости: UI-02, UI-05, Graphics; WEB.

### UI-07 — Adaptive Layout
- Edge anchors, UI scale/DPI, weights, Grid/Wrap/Split/Dock/AspectRatio containers по подтверждённым сценариям.
- Критерий: адаптация интерфейсов к viewport и согласованные координаты ввода.
- Зависимость: UI-03; WEB, Hosting, EDITOR_DESIGN.

### UI-08 — Control Improvements
- Button: IconOnly, размещение иконок, состояния; Panel: Box Style; Toggle: switch/checkbox/toggle button; Slider/ProgressBar: range, step, orientation, finite values; Image: fit/cover/tile/UV; List: selection/templates; ScrollView: режимы полос и ScrollIntoView.
- Window: развить существующий resize и ограничения; Dropdown/ContextMenu/Expander/Tooltip/PickerField: композиция содержимого и общие стили.
- Критерий: контролы используют общие контракты, сохраняют корректность ввода.
- Зависимости: UI-04, UI-05 и необходимые примитивы.

### UI-09 — Text & Typography
- Индивидуальные шрифты, согласованные measure/render, Unicode truncation, wrap, multiline, line spacing, RichText и развитие TextBox (read-only, validation, password, undo/redo).
- Критерий: измерение и отрисовка текста согласованы.
- Зависимости: UI-03, UI-05; Graphics, WEB-UI-02.

### UI-10 — Advanced Interaction
- TabIndex, направленная навигация, явные соседи, семантические действия, Drag Preview, auto-scroll, pointer events и touch по общим Input-контрактам.
- Критерий: расширенные сценарии ввода не нарушают focus/capture.
- Зависимости: UI-04 и необходимые layout-контракты; SYSTEMS, WEB.

### UI-11 — Visual Transitions
- Переходы цвета, opacity и трансформаций; согласовать с общим Animation Runtime, не дублировать его.
- Критерий: переходы не нарушают layout и hit testing.
- Зависимость: UI-05; SYSTEMS Animation.

## Authoring и оптимизация

### UI-12 — UI Assets & Serialization
- Типизированные специализированные данные вместо роста монолитного UiAssetElement, согласовать Root, контейнерный layout, стили, регистрацию фабрик, версионирование и миграции.
- Не создавать отдельный runtime layout или обязательную Reflection-регистрацию.
- Критерий: round-trip новых контрактов и совместимость поддерживаемых форматов.
- Зависимость: необходимые стабильные runtime-контракты; SYSTEMS, Editor.

### UI-13 — Resources & Ownership
- Определить владение текстурами/шрифтами, preload, зависимости и освобождение экземпляров UI; использовать ContentManager, не создавать второй pipeline.
- Критерий: определённый lifecycle ресурсов без поздних обращений после завершения.
- Зависимости: UI-12, CONTENT-01 (основной архитектурный блокер устранён, учитывать ограничения shutdown и оставшиеся проверки), CORE-07, WEB, Runtime/Hosting. Остальные UI-этапы не блокируются CONTENT-01.

### UI-14 — Templates & Data Binding
- Переиспользуемые UI Assets с независимым состоянием экземпляров, несколько action bindings, диагностика отсутствующих действий, простые типизированные привязки.
- Не вводить полноценный MVVM или прямую привязку к ECS.
- Критерий: шаблоны переиспользуются без разделения изменяемого состояния.
- Зависимости: UI-12, UI-13; SYSTEMS, Content.

### UI-15 — Performance & Diagnostics
- Измерить layout, sorting, allocations, batching и большие коллекции; виртуализация по реальному сценарию.
- Использовать CORE-06 и SYSTEMS diagnostics, не дублировать сбор метрик.
- Критерий: оптимизации подтверждены измерениями, ограничения документированы.
- Производительность учитывается на всех этапах; отдельный этап не блокирует ранние исправления.

## Порядок и проверки

Начать с UI-01. UI-02/03/04 допускают параллельную работу после согласования общих файлов и контрактов; зависимости относятся к необходимым возможностям, а не полному завершению всех этапов. Собственные этапы остаются открытыми; реализованные пересечения отмечены отдельно. Перед каждым этапом повторно проверить master, потребителей, тесты и пересечения ROADMAP. Использовать целевые unit/regression tests, backend smoke checks только при необходимости. WEB-UI-02–05 завершены для desktop-browser baseline; общий lifecycle, mouse actions и текстовый ввод подтверждены локально. Browser UI не блокирует старт небольшой 2D MMO; полный workflow и расширенные платформенные проверки остаются в WEB-UI-06–08. Общий опциональный Runtime lifecycle реализован в SYSTEMS, этап 1 (READY WITH LIMITATIONS); UI владеет дальнейшим развитием внутренних механизмов, включая независимость pointer/text routing и надёжность обработчиков. Сквозные платформенные проверки остаются в WEB. Не отмечать поддержку без проверки.

Связанные документы: [UI API](../API/UI.md), [UI Authoring](../editor/UI-Authoring.md), [общий ROADMAP](README.md).
