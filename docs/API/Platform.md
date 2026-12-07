# Engine.Platform — API Reference

**Статус:** актуализировано по исходникам ветки `master`  
**Дата проверки:** 7 декабря 2026 года  
**Проекты:** `Engine.Platform/Engine.Platform.csproj`, `Engine.Platform.SilkNet/Engine.Platform.SilkNet.csproj`  
**Целевая платформа:** .NET 8

Документ описывает низкоуровневые платформенные контракты окна и graphics context, а также их текущую реализацию на Silk.NET. Композиция сервисов и запуск игрового цикла находятся на уровне [Desktop Hosting API](Hosting-Desktop.md).

---

## 1. Разделение ответственности

Платформенный слой отделяет оконную систему и получение graphics context от Runtime и графического backend.

| Проект | Ответственность |
|---|---|
| `Engine.Platform` | Контракты окна, фабрик и graphics context; типы настроек и идентификаторы backend |
| `Engine.Platform.SilkNet` | Реализация окна на Silk.NET/GLFW и адаптер OpenGL context |
| `Engine.Hosting.Desktop` | Выбор backend, создание окна, graphics device и сервисов приложения |

`Engine.Platform` зависит от `Engine.Input`, поскольку платформенное окно предоставляет интерфейсы физического ввода, текстового ввода, указателя и курсора. Сам платформенный проект не зависит от Silk.NET или конкретной оконной библиотеки.

---

## 2. Настройки платформенного окна

`PlatformWindowOptions` — immutable record с init-only параметрами:

| Свойство | Значение по умолчанию | Назначение |
|---|---|---|
| `Title` | `VibeEngine Game` | Заголовок окна |
| `Width`, `Height` | `1280 × 720` | Начальный размер окна |
| `Fullscreen` | `false` | Запустить в полноэкранном режиме |
| `VSync` | `false` | Вертикальная синхронизация |
| `GraphicsContext` | `OpenGL` | Требуемый тип graphics context |

Сам record не выполняет проверку значений. Текущая реализация `SilkNetWindow` проверяет непустой заголовок и положительные размеры при создании окна.

---

## 3. IPlatformWindow

`IPlatformWindow` — основной контракт платформенного окна.

### 3.1. Состояние и сервисы

| Свойство | Назначение |
|---|---|
| `Width`, `Height` | Размер клиентской области окна в логических координатах |
| `FramebufferWidth`, `FramebufferHeight` | Размер framebuffer в пикселях |
| `IsFullscreen` | Текущий полноэкранный режим; доступно чтение и запись |
| `InputBackend` | Физический backend клавиатуры и других input bindings |
| `TextInput` | Интерфейс символьного и специального текстового ввода |
| `PointerInput` | Необязательный интерфейс pointer input |
| `Cursor` | Управление формой и режимом курсора |

Размер окна и размер framebuffer — разные величины. На дисплеях с масштабированием DPI framebuffer может иметь другое разрешение. Передавай обе пары размеров graphics device; не подменяй framebuffer-размер значением логического размера окна.

Сервисы ввода создаются платформенной реализацией в процессе загрузки окна. Их использование до соответствующей инициализации может завершиться исключением. `PointerInput` nullable и не гарантируется каждой реализацией интерфейса.

### 3.2. События

| Событие | Значение |
|---|---|
| `Loaded` | Окно и его платформенная инфраструктура загружены |
| `Updating(deltaTime)` | Платформенный update callback |
| `Rendering(deltaTime)` | Платформенный render callback |
| `Resized(width, height)` | Изменился логический размер окна |
| `FramebufferResized(width, height)` | Изменился размер framebuffer |
| `CloseRequested` | Запрос на закрытие; обработчики возвращают разрешение |
| `Closing` | Закрытие принято платформенной реализацией |

`CloseRequested` позволяет отклонить запрос на закрытие. Когда обработчик возвращает `false`, реализация должна отменить закрытие. `Closing` уведомляет о принятом закрытии.

Платформенная реализация может получать эти события в оконном потоке. Контракт не объявляет события потокобезопасными и не гарантирует вызов из произвольного потока.

### 3.3. Методы

- `Initialize()` — инициализация окна и платформенных ресурсов.
- `Run()` — запуск оконного цикла.
- `ApplyWindowSettings(width, height, fullscreen, vsync)` — применение параметров окна.
- `CancelCloseRequest()` — отмена текущего запроса закрытия.
- `Close()` — запрос на закрытие.
- `Dispose()` — освобождение окна и принадлежащих реализации ресурсов.

Создание и использование конкретного окна обычно выполняется через Desktop Host, а не напрямую игровым кодом.

---

## 4. Graphics context contracts

Платформенный слой не создаёт графический API device. Он предоставляет объект graphics context, который графическая реализация использует для доступа к платформенным функциям.

### 4.1. Основные типы

- `GraphicsContextKind` — перечисление поддерживаемых видов контекста: `None` и `OpenGL`.
- `IPlatformGraphicsContext` — предоставляет `Kind`.
- `IPlatformGraphicsContextFactory` — создаёт контекст для заданного `IPlatformWindow` и типа.
- `IPlatformGraphicsProcedureAddressProvider` — дополнительный контракт получения адресов функций через `GetProcAddress(string name)`.

`IPlatformGraphicsProcedureAddressProvider` наследует `IPlatformGraphicsContext`. Он нужен backend, который загружает OpenGL entry points через платформенный контекст.

### 4.2. Идентификатор платформы

`PlatformBackendKind` сейчас содержит только `SilkNet`. Добавление другого backend требует отдельной реализации платформенных фабрик и регистрации на уровне Desktop Hosting.

---

## 5. Реализация Silk.NET

### 5.1. SilkNetWindow

`SilkNetWindow` реализует `ISilkNetWindow`, расширяющий `IPlatformWindow` двумя Silk.NET-специфичными свойствами:

- `NativeWindow` — исходный `Silk.NET.Windowing.IWindow`;
- `OpenGLContext` — исходный `Silk.NET.Core.Contexts.IGLContext`.

`OpenGLContext` недоступен до инициализации нативного контекста и выбрасывает `InvalidOperationException`, если Silk.NET его ещё не создал.

Реализация использует Silk.NET Windowing и GLFW. При создании окна она:
- применяет заголовок и размеры из `PlatformWindowOptions`;
- выбирает OpenGL API либо `GraphicsAPI.None` в соответствии с `GraphicsContextKind`;
- запрашивает sRGB-capable framebuffer через GLFW window hint;
- подключается к событиям загрузки, обновления, отрисовки, изменения размеров, фокуса и закрытия.

После загрузки окна создаётся `SilkNetInputBackend`, который также предоставляет text input, pointer input и cursor service. Потеря фокуса передаётся input backend, чтобы он сбросил состояние устройств.

### 5.2. Оконный цикл

`SilkNetWindow.Run()` требует предварительного `Initialize()`. Цикл выполняет обработку событий, затем update и render, если окно ещё не закрывается. После выхода из оконного цикла оставшиеся события обрабатываются ещё раз.

Реализация использует callback-перегрузку Silk.NET и явно вызывает `DoEvents`, `DoUpdate` и `DoRender`. Это позволяет контролировать порядок оконных callback и не полагаться на стандартный цикл `IWindow.Run()`.

### 5.3. Полноэкранный режим и размеры

`ApplyWindowSettings` проверяет положительные размеры, применяет VSync и изменяет оконный или полноэкранный режим. При переходе в fullscreen сохраняются предыдущая позиция и размер окна; при выходе они восстанавливаются с учётом запрошенного размера.

События изменения логического размера и framebuffer размера публикуются раздельно. При нулевых или отрицательных размерах события игнорируются.

### 5.4. Закрытие и освобождение

Обработчики `CloseRequested` вызываются последовательно. Если хотя бы один из них запрещает закрытие, нативный запрос отменяется. Иначе публикуется `Closing`.

`Dispose()` снимает подписки с событий Silk.NET, освобождает созданный `SilkNetInputBackend` и нативное окно. Ошибки освобождения агрегируются.

---

## 6. SilkNet graphics context factory

`SilkNetGraphicsContextFactory` принимает только окна, реализующие `ISilkNetWindow`. Для `GraphicsContextKind.OpenGL` она создаёт `SilkNetOpenGLGraphicsContext`.

`SilkNetOpenGLGraphicsContext` реализует `IPlatformGraphicsProcedureAddressProvider` и перенаправляет `GetProcAddress(name)` в исходный `IGLContext.GetProcAddress(name)`.

### Ограничение GraphicsContextKind.None

Текущая реализация имеет несогласованность:

- `SilkNetDesktopPlatformBackend.SupportedGraphicsContexts` объявляет `None` и `OpenGL`;
- `SilkNetWindow` умеет запросить окно с `GraphicsAPI.None`;
- `SilkNetGraphicsContextFactory.Create` поддерживает только `OpenGL` и выбрасывает `NotSupportedException` для остальных значений;
- `DesktopWindow` вызывает graphics context factory при загрузке окна независимо от выбранного graphics backend.

Поэтому пара с `GraphicsContextKind.None` сейчас не работает через стандартный SilkNet Desktop Host, несмотря на объявление поддержки в platform backend. Для обычного запуска используй согласованную пару SilkNet + OpenGL. Поддержка headless/window-only конфигурации требует отдельного исправления фабрики и Host-композиции.

---

## 7. Зависимости и расширение

`Engine.Platform` ссылается на `Engine.Input`. `Engine.Platform.SilkNet` добавляет пакеты `Silk.NET.Windowing` и `Silk.NET.Windowing.Glfw` версии 2.23.0, а также ссылается на `Engine.Input.SilkNet`.

Для новой платформы нужно реализовать:
1. `IPlatformWindow` и `IPlatformWindowFactory<TWindow>`;
2. `IPlatformGraphicsContextFactory` и конкретный `IPlatformGraphicsContext`;
3. при необходимости `IPlatformGraphicsProcedureAddressProvider`;
4. desktop backend, который объединяет эти фабрики, объявляет поддерживаемые context kinds и регистрируется через `DesktopPlatformBackendRegistry`.

Платформенный backend отвечает за окно и графический контекст. Создание graphics device и координация с игровым циклом остаются на уровне Desktop Hosting.

Связанные документы: [Desktop Hosting API](Hosting-Desktop.md), [Input API](Input.md), [Graphics API](Graphics.md).
