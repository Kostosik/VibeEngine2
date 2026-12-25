# ROADMAP WEB — браузерная платформа VibeEngine2

**Дата актуализации:** 2026-12-25\
**Ветка:** `master`  
**Ревизия VibeEngine2:** `71bbcc3b0292197237a894a65b205b800e05ab9e` (WEB-UI-05 и исправление focus)\
**Проверочный игровой проект:** [Kostosik/BomberMan](https://github.com/Kostosik/BomberMan), ревизия `97e2aba43e196ccc871d1e2423d205ef030ba7e1`.  
**Связанные планы:** [ROADMAP](README.md), [ROADMAP NET](NET.md), [ROADMAP SYSTEMS](SYSTEMS.md), [ROADMAP AUDIO](AUDIO.md).  
**Статус:** Browser Host, WebGL graphics backend, базовый keyboard/pointer input и Browser `ITextInput` для desktop-browser baseline реализованы; WEB-UI-01 и WEB-CONTENT-01 интегрированы в `master`; WEB-UI-02–05 завершены для desktop-browser baseline с ограничениями; Browser UI не блокирует начало небольшой 2D MMO. Browser Asset Source/Catalog, явный preload и публикация ассетов проверены; автоматическая Content-композиция Browser Host остаётся отдельным этапом. BomberMan подтверждает запуск реальной 2D-игры в Browser Host и использование WebSocket. Универсальные Browser Content, Audio, UI workflow и сборка произвольного игрового проекта через BuildTools ещё не завершены.

---

## 1. Цель

Сделать Browser полноценной целевой платформой VibeEngine2. Обычный игровой проект должен запускаться в браузере на общих API движка без отдельной реализации игровых правил или обязательного переписывания игрового класса.

Browser — это отдельная композиция Host и платформенных backend-ов, а не отдельный движок. HTML/JavaScript допустимы для bootstrap, загрузки, DOM-интеграции и браузерных API, но игровые системы не должны напрямую зависеть от них без необходимости.

Основной целевой workflow:

1. Создать или открыть обычный игровой проект.
2. Выбрать Browser как целевую платформу.
3. Выполнить Build/Publish.
4. Получить web-пакет с runtime, игрой и ресурсами.
5. Разместить пакет на локальном или внешнем HTTP(S)-сервере.
6. Запустить игру с тем же набором игровых систем, что используется на Desktop.

**Критерий:** платформенные различия локализованы в Host, backend-ах и сборке. Игровые правила, ECS-системы и данные не требуют browser-specific ветвлений.

## 2. Текущее подтверждённое состояние

### 2.1. Browser Host и игровой цикл

В `Engine.Hosting.Browser` существуют `BrowserGameHost`, `BrowserGameHostSession`, `BrowserInputBackend` и JS Interop. Browser Host создаёт Runtime, Graphics/WebGL, Camera2D и базовый Input, а игровой цикл вызывается браузером через `requestAnimationFrame`.

Подтверждено в Browser Integration и фактическом игровом проекте:

- `EngineGame` и `EngineRuntime` запускаются через Browser Host.
- `Initialize`, `Update`, `FixedUpdate`, `Render` и `Shutdown` подключены к циклу браузера.
- Browser Host не зависит от Desktop window host.
- Сессия принимает resize Canvas и передаёт новый размер Graphics device и Camera2D.
- Keyboard events и mouse pointer подключены к общим Input interfaces.

Подтверждение не распространяется автоматически на скрытие/восстановление вкладки, восстановление потерянного WebGL context и все браузеры.

### 2.2. Graphics / WebGL

Проект `Engine.Graphics.WebGL` уже реализован и содержит `WebGLGraphicsDevice`, контекст, factory, resource managers, render command dispatcher, render pass executor и JavaScript module.

Это больше не прямой WebGL triangle probe. BomberMan создаёт Browser Host с `WebGLGraphicsDevice`, загружает текстуры и выводит игровую 2D-сцену через Graphics API. Это подтверждает реальный рабочий путь WebGL backend для конкретной игры.

При этом не подтверждён полный паритет с Desktop OpenGL: вся матрица состояний, render target formats, shader variants, advanced lighting, particles, Tilemap и базовый 3D должны оцениваться отдельно.

### 2.3. Input

`BrowserInputBackend` реализует `IInputBackend`, `IPointerInput` и `ITextInput`. Поддерживаются keyboard bindings и mouse pointer state/coordinates. Текстовый ввод через DOM textarea и JS Interop предоставляется общим API `Characters`, `IsDown` и `IsPressed`. Проверены Unicode, все 11 `TextInputKey`, focus/blur, сброс удерживаемых клавиш и ожидающего текста, возвращение фокуса по клику и освобождение DOM-ресурсов при завершении/пересоздании сессии.

WEB-UI-01 завершён для проверенного desktop-browser baseline. Полная матрица IME, clipboard, мобильная системная клавиатура, Gamepad, touch, Pointer Lock и DPI/viewport scaling не подтверждены этим этапом. Специальные клавиши опрашиваются покадрово: очень короткое нажатие между обновлениями может быть пропущено.

### 2.4. UI — базовая интеграция

`Engine.UI` — общая retained-mode подсистема и использует `IGraphicsDevice`; в ней нет обязательной зависимости от Desktop Host. UI создаётся опционально игровой композицией через EngineGame.CreateUi; общий lifecycle не дублируется в Browser Host.

Текущий `UiSystem` создаёт `UiInputRouter` только при наличии одновременно `IPointerInput` и `ITextInput`. После WEB-UI-01 Browser Host предоставляет оба контракта через `EngineRuntimeServices`; Desktop Host передаёт существующий `window.TextInput`, прежние сигнатуры конструкторов Runtime сохранены. Рендеринг текста через WebGL реализован; общий опциональный lifecycle `IUiRuntime` реализован в EngineGame (SYSTEMS, этап 1); Browser Integration использует этот lifecycle, общие actions и UiTextBox; базовый интерактивный workflow подтверждён локально. UiAsset composition и расширенные платформенные проверки остаются открытыми.

В BomberMan lobby, кнопки Start/Stop, список игроков, connection diagnostics и HUD вынесены в HTML/CSS/JavaScript. Это рабочая браузерная оболочка конкретной игры, но не общий UI workflow VibeEngine2.

**Цель:** обеспечить работу общего `Engine.UI` с Browser Graphics и Browser Input, включая текстовый ввод, focus, keyboard routing и resize. DOM overlay должен оставаться допустимым инструментом для browser shell и интеграции с HTML, а не обязательной заменой Engine.UI.

### 2.5. Content и Audio

Browser Host не предоставляет общий Content Pipeline, который автоматически загружает ресурсы опубликованной игры. В BomberMan JavaScript отдельно выполняет Fetch и `createImageBitmap`, преобразует изображение в RGBA и передаёт данные в C# через JS Export. Игра затем создаёт `TextureData` вручную.

Этот путь подтверждает возможность загрузить текстуру в WASM/WebGL, но не использует общий Content workflow. WEB-CONTENT-01 добавил `Engine.Content.Browser.BrowserAssetSource` и manifest-based каталог: приложение может вручную создать общий `ContentManager` поверх опубликованного пакета. Browser image decoding и автоматическая композиция Host пока не реализованы.

Browser Audio backend в текущей композиции отсутствует. `IAudioDevice` и AudioManager не подключены к Web Audio API.

### 2.6. Build и Deployment

В `BuildTools.Core` существует `BrowserRuntimeBuilder`, который публикует фиксированный интеграционный проект `Game.Browser.Integration`, извлекает runtime-файлы и проверяет manifest. Это полезная основа, но не универсальный Browser Build/Publish workflow для произвольного проекта.

BomberMan имеет собственный WASM project, script публикации и Dockerfile. Это проверка отдельного игрового решения, а не автоматическая публикация произвольной игры редактором VibeEngine2.

## 3. Архитектурные принципы

Общие контракты виджетов, layout, rendering и UI input развиваются в [ROADMAP UI](UI.md); WEB сохраняет платформенную адаптацию и проверки, SYSTEMS — общий runtime lifecycle.


- Сохранять общие API Engine.Core, ECS, Runtime, Graphics, Input, Content и UI там, где их семантика подходит браузеру.
- Не переносить OpenGL/Silk.NET, OpenAL или файловые Desktop backend-и в Browser dependency graph.
- JS Interop должен оставаться платформенной границей; не передавать большие объёмы пиксельных данных через Base64 без необходимости.
- Browser UI должен использовать общие UI widgets и actions там, где это возможно. DOM/HTML допускается для оболочки страницы, системного взаимодействия и специализированных браузерных компонентов.
- Сборка Browser — платформенная цель существующего проекта, а не отдельная разновидность игровой архитектуры.
- Не объявлять поддержку функции только по наличию класса или успешной компиляции. Нужны фактический запуск и проверка соответствующего сценария.
- Не требовать WebTransport, WebGPU, WebAssembly threading или полного 3D parity для первого рабочего 2D Browser workflow.

## 4. Этапы реализации

Обозначения: **[x] Проверено**, **[~] Частично реализовано/подтверждено**, **[ ] Не начато**, **[—] Отложено**. Статусы ниже отражают просмотренный код, ручные подтверждения и зафиксированные результаты проверки WEB-UI-01–05 и WEB-CONTENT-01. Документационное обновление не требует повторной сборки.

## Этап 0. Browser WASM и базовый Host

**Статус:** закрыт ранее.

- [x] Проверить `net8.0` / `browser-wasm`, JS Interop и загрузку общих Core/ECS механизмов.
- [x] Реализовать Browser Host и связать его с EngineRuntime / EngineGame / GameLoop.
- [x] Перевести выполнение кадров на `requestAnimationFrame`.
- [x] Зафиксировать границу между Browser Host и Desktop Host.

Не возвращаться к этому этапу ради повторения отдельных BrowserProbe проверок. Новые несовместимости устранять в соответствующей задаче.

## Этап 1. WebGL backend и базовый Browser 2D workflow

**Статус:** базовый backend реализован; широкий feature parity требует проверки.

- [x] Создать отдельный `Engine.Graphics.WebGL`.
- [x] Подключить `IGraphicsDevice`, WebGL context, shader/texture/buffer managers и render command pipeline.
- [~] Подключить и подтвердить общий Render Graph на реальном браузерном workload; BomberMan подтверждает draw path и 2D сцену, но не полный набор Render Graph features.
- [ ] Зафиксировать матрицу WebGL capabilities: texture/render-target formats, blending, depth/stencil, sampler states, scissor, anisotropic filtering и ограничения draw calls.
- [~] Проверить shader source variants и unsupported states. Backend содержит WebGL shader implementation, но полная матрица совместимости с Desktop GLSL и все diagnostics не подтверждены.
- [~] Проверить владение GPU resources и штатный dispose. Восстановление после WebGL context loss остаётся отдельной задачей.
- [~] Добавить отдельные Browser smoke checks для Graphics. Реальная BomberMan интеграция подтверждает конкретный путь, но не заменяет минимальный набор engine-level browser tests.

**Критерий:** общий Graphics API и поддерживаемый набор Render Graph операций устойчиво работают в браузере; unsupported capabilities явно диагностируются.

## Этап 2. Browser Input и UI integration

**Приоритет:** P1.

- [x] Подключить keyboard и mouse pointer к общим `IInputBackend` / `IPointerInput`.
- [~] Завершить обработку focus/blur, отпускания клавиш, координат указателя, resize и DPI на согласованных браузерах.
- [x] **WEB-UI-01 — Browser Text Input:** добавить Browser `ITextInput`, DOM textarea/JS Interop, Unicode и специальные клавиши, focus/blur, очистку и повторное создание сессии; сохранить совместимость Desktop Input.
- [x] **WEB-UI-02 — WebGL Font Manager:** общий FontManager, GPU-атласы, текстовые команды и базовый Engine.UI rendering подтверждены в Browser Integration. READY WITH LIMITATIONS.
- [x] **WEB-UI-03 — Browser UI Lifecycle:** Browser Integration использует CreateUi и общий опциональный lifecycle SYSTEMS; без обязательного UI для всех игр.
- [x] **WEB-UI-04 — Input Coordination:** Mouse.Left/Right/Middle/Scroll bindings, игровые actions после UI consumption, подавление удерживаемых привязок.
- [x] **WEB-UI-05 — Text Input Integration:** UiTextBox, Submitted, focus и возврат управления игре; целевые регрессии UI/Input/Runtime успешны по локальному отчёту.
- [ ] **WEB-UI-06 — UI Asset Composition:** проверить UiAsset loading и UiActionRuntime на общих контрактах; автоматическая Content-композиция относится к этапу 3.
- [ ] **WEB-UI-07 — Viewport & Rendering:** расширенная проверка layout, clipping, hit testing, resize и DPI.
- [ ] **WEB-UI-08 — Integration Validation:** сквозные проверки, повторное создание сессии и согласованная матрица браузеров; определить границы Engine.UI и DOM overlay без дублирования игровых правил.
- [—] Gamepad, touch, Pointer Lock, расширенные IME/clipboard и мобильная клавиатура — отдельные сценарии, не блокирующие desktop-browser baseline.

**Блокер начала небольшой 2D MMO:** снят для Browser UI Integration. WEB-UI-06–08 остаются необходимыми для расширения и подтверждения полного workflow, но не являются блокерами старта при текущем baseline.


### WEB-UI-01 — результат интеграции (2026-12-20)

**Статус:** завершён, интегрирован в `master` ([PR #17](https://github.com/Kostosik/VibeEngine2/pull/17)). Этап 2 в целом остаётся открытым.

- Проверенный head: `0c163d1d9454639b8e42b9e8966470201d5ffcb3` (с актуальным на момент проверки master `f951af38ef82a1967e7910c283b36fc04e93ad7c`).
- Merge SHA в master: `ba932ade75798069e5157b7ca9f3c90dc00405cb`; дерево `029b7cc618bc4868c1f4d4733540069dc3056114` совпадает с проверенным кандидатом.
- Debian 13, .NET SDK 8.0.428, `wasm-tools`, Release: Desktop Host — сборка успешна, 0 ошибок и 0 предупреждений; Browser Integration — опубликованный WASM-пакет проверен, 73 ресурса соответствуют SHA-256 манифеста.
- Целевые xUnit Input, Runtime (`EngineRuntimeTests`) и UI Input Router: **61/61**, 0 ошибок, 0 пропусков.
- Headless Chromium (C# WASM end-to-end): **49/49 проверок**, включая Unicode, 11 специальных клавиш, `IsDown`/`IsPressed`, focus/blur, повторный Start/Stop и очистку DOM; ошибок страницы нет.
- GitHub Actions не предоставил результатов CI; интеграция выполнена по успешным локальным проверкам. Нативное окно Windows и сетевой сервер в браузерном smoke-тесте не запускались. Полный `UiSystem` lifecycle, WebGL Font Manager и широкая матрица браузеров не входили в WEB-UI-01; Font Manager позднее завершён в WEB-UI-02.

### WEB-UI-02 — завершение (2026-12-24)

**Статус:** READY WITH LIMITATIONS; базовый сценарий завершён. Исследовательский этап — [PR #27](https://github.com/Kostosik/VibeEngine2/pull/27).

- Исходная ревизия probe: `b1ef7f65da798d1537db142ba82166e4d90cba7c`. Проверенный кандидат: `c0f76ac03247b9634cdfdc305435fb598df86088` (master на момент проверки: `bcc0c3a9a772e9e2ce0dd0cab317bd8a2dadf4dc`).
- Merge SHA: `931803e9597b323fadfeaf057d1a132caa6c2315`; дерево `1722c1159869e08cccbf0619fea6326372f70b1e` совпадает с протестированным кандидатом.
- В `Game.Browser.Integration` добавлен отдельный `font-probe.html` с C# WASM probe и зависимостью `StbTrueTypeSharp 1.26.13`. WebGL и Desktop backend не изменены. Probe принимает TTF-файл от пользователя, проверяет наличие A и Ж, непустой bitmap и корректность метрик глифов; контекст WebGL не создаёт.
- Debian 13, .NET SDK 8.0.428, `wasm-tools`: Release publish с `PublishTrimmed=false` успешен (0 ошибок, 6 предупреждений в существующих ECS/WebGL/Browser Host файлах). Обрезанная публикация не проверена: в доступном кэше нет Microsoft.NET.ILLink.Tasks. AOT и другие браузеры не проверялись.
- Headless Chromium 159.0.8154.112: **4/4 запуска Font Probe** (дважды в корне и под `/game/`), Arial 18 px, Latin advance 10.75, Cyrillic advance 14.88. **4/4 запуска Content Smoke**, в том числе чтение байтов шрифта, preload, async load, cache, cancellation и dispose; использован явный тестовый каталог, без повторной проверки AssetPublisher. SHA-256 StbTrueTypeSharp.dll и Engine.Content.Browser.dll совпали с boot manifest.
- Реализация на `9772291005ec4390bffe8f4cf28133de09434a37`: Engine.Graphics.Fonts изолирует StbTrueTypeSharp; OpenGL/WebGL используют общий FontManager, метрики, kerning, fallback и TextGlyphLayout. WebGL поддерживает текст, прямоугольники, rotation и clipping. Интеграционное приложение явно создаёт UiSystem и загружает TTF через BrowserAssetSource, освобождаемый до запуска Host.
- Разработчик подтвердил Release-сборку, целевые регрессии Graphics/UI/Content/Runtime, браузерный вывод латиницы и кириллицы, UI, ввод, resize и повторный Start/Stop, включая проверку после корректировки BrowserEntryPoint. Независимый повторный запуск не выполнялся; количество тестов и SHA каждого запуска не зафиксированы.
- Ограничения: визуальный паритет OpenGL/WebGL отдельно не проверялся; AOT, trimming, другие браузеры, context loss оставались открытыми; общий UI lifecycle позднее подключён в WEB-UI-03. Ранее наблюдавшийся сбой `_starting` не воспроизводится, первопричина не установлена. Оптимизация атласов — отдельное направление общего ROADMAP. WEB-UI-02 не является архитектурным блокером начала небольшой 2D MMO.

### WEB-UI-03–05 — результат интеграции (2026-12-25)

**Статус:** READY WITH LIMITATIONS. Проверенная ревизия: `71bbcc3b0292197237a894a65b205b800e05ab9e`.

- WEB-UI-03 (`817dd94fb7f842e51b75fd261db1dfa9c7700a8f`): Browser Integration переведён на CreateUi, общий resize/update/render/dispose.
- WEB-UI-04 (`d6145f7733185f92b198ebd496c08e1f68c2ddb2`): Browser mouse bindings используют снимок состояния backend; игровое управление переведено на actions.
- WEB-UI-05: UiTextBox с латиницей/кириллицей, специальными клавишами и Submitted; общий UiInputRouter сбрасывает focus при нажатии на непотребляющую область вне активного FocusScope, сохраняя назначение focus фокусируемым виджетам. Регрессионный тест проверяет сброс, повторное получение focus и ввод символа.
- Разработчик подтвердил браузерную проверку и успешные целевые тесты UI/Input/Runtime. Независимый повторный запуск, полный Release решения и количество тестов не зафиксированы.
- Новые постоянные покадровые аллокации в изменении focus статически не обнаружены; отдельный benchmark не выполнялся.
- Ограничения: расширенные IME/clipboard, горизонтальная прокрутка текста, мобильная клавиатура, расширенный Unicode, матрица браузеров и DPI. ProbeTextInput — только диагностика интеграционного проекта, не production-журналирование пользовательского ввода.

**Критерий:** обычная игра может построить интерактивный UI на Engine.UI в Browser без обязательной HTML/CSS реализации каждого игрового элемента.

## Этап 3. Browser Content и ресурсы

**Приоритет:** P1.

- [x] Реализовать Browser Asset Source/Catalog для ресурсов опубликованного web package и предварительно загруженной памяти.
- [x] Зафиксировать явный bootstrap preload как допустимую стартовую стратегию; синхронное чтение допускается только для preloaded bytes.
- [ ] Подключить общий ContentManager/cache/dependency/ref-count lifecycle к Browser Host.
- [x] Определить URL/base path для размещения сайта в корне и подкаталоге; оба сценария проверены в C# WASM.
- [~] Обеспечить browser-compatible image decoding без зависимости от native `StbiSharp`. BomberMan использует `createImageBitmap`, но общий Texture loader пока не использует единый Browser decoder.
- [~] Проверить JSON, fonts, TileSet/Tilemap и прочие поддерживаемые ресурсы на browser-wasm. JSON через общий Content Pipeline и чтение байтов TTF подтверждены; font rasterization и прочие typed loaders здесь не проверялись.
- [~] Async loading, cancellation, preload/release, dispose и общий typed cache/ref-count проверены. Полноценный streaming и интеграция lifecycle с Browser Host остаются открытыми.

### WEB-CONTENT-01 — результат интеграции (2026-12-21)

- PR [#24](https://github.com/Kostosik/VibeEngine2/pull/24), интеграционный коммит `aafe14e67c33edc32ccbf6552ea8aec9854b1553`; предынтеграционный проверенный SHA `1f3853c703a06581d10be1e4bd5c69d2f342e371`.
- Linux x64, .NET SDK 8.0.428, `wasm-tools` 8.0.34, Release: Content, Assets, ProjectCreationService и EngineRuntimeBuilder — **90/90**, 0 ошибок, 0 пропусков. После параллельного merge PHYS-02 этот набор повторно пройден на интеграционном коммите (90/90).
- BuildTools CLI (Release) — 0 ошибок и предупреждений; Browser Runtime Builder и `runtime verify-browser` прошли на предынтеграционном SHA. `Engine.Content.Browser.dll` присутствует в compile references, runtime assemblies и `_framework`; SHA-256 DLL в WASM boot manifest проверен до и после merge. Запуск Builder выполнен через Linux native apphost, дочерний publish — последовательно (`-m:1`).
- Chrome Headless Shell 159.0.8154.112: **4/4** C# WASM smoke-запуска до merge и **4/4** на интеграционном коммите. В корне и подкаталоге проверены manifest, JSON, явный preload, typed cache/ref-count, release, отмена запроса и dispose с активной загрузкой, повторный запуск; байты TTF загружены. Ошибок страницы нет; intentional `ERR_ABORTED` соответствует cancellation.
- Пакет: `asset-catalog.json` и `Assets/`; CLI `assets publish-browser <assetsDirectory> <wwwrootDirectory>`. Каталог immutable, без content hash ассетов; загрузка проверяет длину, обычное async-чтение не удерживает raw bytes.
- Остаточные ограничения: ручная композиция, полное буферизованное чтение, нет streaming/hot reload, декодирования изображений, Audio и автоматического Browser Host lifecycle. Desktop Windows UI и широкая матрица браузеров не проверялись. GitHub Actions не предоставил результатов для проверенного head; интеграция основана на выполненных целевых проверках. [Content API](../API/Content.md).

**Критерий:** игра загружает текстуры, шрифты и игровые данные через общий Content API; JS не передаёт игровые ресурсы в ручном Base64 формате.

## Этап 4. Browser Audio

Общие контракты и развитие Engine.Audio принадлежат [ROADMAP_AUDIO](AUDIO.md). WEB владеет Web Audio backend, JavaScript interop, autoplay policy и Browser Host integration. Согласовать необходимые lifecycle и capabilities (AUDIO-01/02); завершение всего AUDIO не является предпосылкой Browser Audio. Не дублировать общие механизмы.

**Приоритет:** P1 для игр со звуком; не блокирует беззвучный Browser prototype.

- [ ] Реализовать Browser audio backend на Web Audio API с общим `IAudioDevice` контрактом.
- [ ] Подключить AudioManager и Audio ECS systems к Browser Host через optional runtime services.
- [ ] Учесть autoplay policy: создание/возобновление AudioContext после пользовательского жеста.
- [ ] Определить форматы и декодирование; не предполагать, что desktop WAV decoder автоматически подходит браузеру.
- [ ] Проверить stop/dispose/restart и освобождение audio nodes/buffers.

**Критерий:** игра использует общие Engine.Audio API в браузере без прямых Web Audio вызовов из игровых систем.

## Этап 5. Browser Build и Publish через BuildTools

**Приоритет:** P1.

- [~] Есть BrowserRuntimeBuilder для фиксированного `Game.Browser.Integration`; это ещё не публикация произвольной пользовательской игры.
- [ ] Ввести Browser target для существующего игрового проекта/manifest.
- [ ] Разделить shared game assembly и Browser entry/host composition, не требуя отдельных игровых правил.
- [ ] Формировать HTML, JS modules, WASM runtime, managed assemblies, game assets и manifest.
- [ ] Поддержать publish base path, MIME types, compression и диагностику отсутствующего SDK/workload.
- [ ] Не включать native Desktop backend dependencies в Browser package.
- [ ] Проверить запуск опубликованной игры вне репозитория VibeEngine2 и повторно проверить Desktop publish/build.

**Критерий:** произвольный обычный игровой проект публикуется в Browser через стандартный BuildTools workflow.

## Этап 6. 2D и 3D feature coverage

**Приоритет:** P1 для полного 2D; P2 для 3D.

- [~] Базовый texture/atlas/camera/draw path подтверждён на BomberMan. Это не доказывает полную интеграцию всех стандартных ECS render systems.
- [ ] Проверить `SpriteRenderSystem`, Sprite Materials, animation, Tilemap renderer и particles на WebGL.
- [ ] Проверить UI renderer и 2D lighting/normal mapping после закрытия UI этапа.
- [ ] Определить Browser support matrix для render targets, depth, texture formats и shader features.
- [ ] Проверить базовый 3D путь: mesh, depth, camera, material, texture sampling и glTF; не начинать PBR parity до подтверждения базового mesh path.

**Критерий:** заявленный набор 2D функций работает на общих игровых API; 3D поддерживается только в явно подтверждённом объёме.

## Этап 7. Надёжность и распространение

**Приоритет:** P2.

- [ ] Проверить Chromium, Firefox и Safari на согласованной матрице ОС/устройств.
- [ ] Проверить resize, hidden/visible lifecycle, focus loss и recovery после WebGL context loss.
- [ ] Измерить startup time, frame time, memory, draw calls и interop overhead.
- [ ] Проверить HTTPS hosting, MIME types, compression, caching и размещение в подкаталоге.
- [ ] Определить diagnostics для загрузки runtime, shader compilation, Content и WebGL failures.
- [—] WebAssembly threading/SIMD оптимизировать только после измерения реального bottleneck.

**Критерий:** имеется повторяемый Browser build/publish, диагностируемый запуск и документированная browser support matrix.

## 5. Связь с другими планами

- [ROADMAP NET](NET.md) описывает Browser Client → Server транспорт, protocol lifecycle и multiplayer. Browser networking не должен встраиваться в Browser Host как игровое правило.
- [ROADMAP SYSTEMS](SYSTEMS.md) описывает общий Engine.UI lifecycle, Input, Animation и 2D system integration. Здесь остаются только Browser-specific backend и hosting tasks.

## 6. Что не входит в обязательный первый Browser baseline

- Полная функциональная паритетность с Desktop OpenGL.
- WebGPU backend.
- Обязательное многопоточное выполнение Jobs/Simulation.
- Полный 3D/PBR workflow.
- Полный набор Gamepad, Touch, IME и Pointer Lock до появления подтверждённого сценария.
- Автоматическая публикация Dedicated Server как части статического Browser пакета. Сервер размещается отдельно.

## 7. Правила выполнения ROADMAP WEB

- Перед каждой задачей проверять актуальные реализации Browser Host, WebGL, Input, BuildTools и соответствующих общих API.
- Не возвращаться к закрытым BrowserProbe этапам без конкретного воспроизводимого блокера.
- Одна задача должна закрывать узкий вертикальный сценарий и его критерии, а не переписывать весь Browser stack.
- Проверять Browser-specific behavior в настоящем браузере; desktop unit tests сами по себе не доказывают WASM совместимость.
- Не считать BomberMan обязательным архитектурным шаблоном. Использовать его как проверку того, что общие Engine API пригодны для реальной игры.
- Не изменять игровую логику BomberMan в рамках задач этого roadmap; новые engine improvements подтверждать отдельным минимальным integration sample или новым использованием на будущем проекте.
- После каждого изменения Browser сохранять работоспособность Desktop workflow.

