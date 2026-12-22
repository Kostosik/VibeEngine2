# ROADMAP AUDIO — аудиосистема VibeEngine2

**Ветка:** `master`  
**Статус:** AUDIO-01 и AUDIO-02 завершены; AUDIO-03 в работе, интеграция Hosting заблокирована CONTENT-01; AUDIO-04–11 не начаты.  
**Связанные планы:** [ROADMAP](README.md), [WEB](WEB.md), [SYSTEMS](SYSTEMS.md), [CORE](CORE.md).  
**Основание:** статический аудит Audio, OpenAL, Runtime и тестов 2026-12-21; сборка и тесты в рамках подготовки плана не выполнялись.

## 1. Цель

Универсальная аудиосистема для 2D/3D игр: надёжное воспроизведение, ресурсы, платформенная независимость, масштабирование и опциональные расширенные механизмы.

## 2. Границы ответственности

Engine.Audio сохраняет существующую зависимость от Engine.Core (математика, asset contracts). Audio предоставляет механизмы, игра определяет их смысл. ECS, Scene, Runtime, Hosting, Content, Physics, World, NET, AI, Navigation, Graphics, UI и Editor не становятся обязательными зависимостями ядра Audio. Backend реализует общие контракты; Hosting выбирает и владеет композицией. Runtime-интеграция остаётся вне ядра. Dedicated Server может не подключать Audio. NPC hearing и игровые стимулы не зависят от фактического воспроизведения.

## 3. Исходное состояние (до AUDIO-01)

- Engine.Audio: IAudioDevice, IAudioBuffer, IAudioSource, IAudioListener, AudioManager, AudioResourceManager, AudioData, AudioLoader, WAV PCM.
- Engine.Audio.OpenAL: устройство, контекст, буферы, источники и listener; проверки принадлежности буферов устройству.
- Engine.Runtime/AudioEcsSystem: 2D spatial integration, создание и удаление источников, один активный listener.
- Существуют тесты AudioManager, ownership, ECS, WAV, data/components и OpenAL smoke.
- Ограничения: нет общего playback state/completion, managed one-shot, полноценного контракта владения активными буферами, общего mixer/streaming/effects; Browser backend отсутствует. Модель контекста/потоков и систематическая проверка native errors требуют уточнения. Потенциальные проблемы не подтверждены воспроизведением.
- Фактические возможности: [Audio API](../API/Audio.md), [Support Matrix](../SUPPORT_MATRIX.md).

## 4. Целевая архитектура

Развивать существующие контракты без переписывания ради терминологии. Декодированные данные, backend-ресурс и экземпляр воспроизведения разделены. High-level API использует общие механизмы ресурсов, playback, mixer, spatial, streaming и effects; backend contracts скрывают платформенные детали. Логическое воспроизведение может быть отделено от физического источника при необходимости виртуализации. Прямое воспроизведение остаётся простым. Расширения опциональны. Время воспроизведения не определяется частотой игровых кадров. Не фиксировать преждевременно классы, библиотеки и алгоритмы.

## 5. Приоритеты и последовательность

| ID | Направление | Приоритет | Статус |
|---|---|---|---|
| AUDIO-01 | Playback Lifecycle & Ownership | P0 | Завершено |
| AUDIO-02 | Backend Composition & Capabilities | P0 | Завершено |
| AUDIO-03 | Audio Resources & Content Integration | P1 | В работе, частично заблокировано CONTENT-01 |
| AUDIO-04 | Audio Mixer & Buses | P1 | Не начато |
| AUDIO-05 | Spatial Audio 2D/3D | P1 | Не начато |
| AUDIO-06 | Streaming & Audio Formats | P1 | Не начато |
| AUDIO-07 | Voice Management & Virtualization | P2 | Не начато |
| AUDIO-08 | Audio Events & Automation | P2 | Не начато |
| AUDIO-09 | Audio Effects & Processing | P2 | Не начато |
| AUDIO-10 | Audio Diagnostics & Editor Workflow | P2 | Не начато |
| AUDIO-11 | Acoustic Environment & Zones | P3 | Не начато |

P0 — фундамент; P1 — основные возможности; P2 — расширения; P3 — перспективное развитие. Порядок рекомендуемый, обязательные предпосылки указаны отдельно.

## 6. Содержание и критерии готовности задач

### AUDIO-01 — Playback Lifecycle & Ownership

**Приоритет:** P0. **Статус:** завершено 2026-12-22. Проверенный код: `ae2a0621cfc67052862f3dbcc4950ebb6c55f780`.

- **Objective / Scope:** Определить состояния, переходы, завершение, manual/managed/one-shot playback; безопасное владение устройствами, буферами и источниками; порядок shutdown, модель потоков и контекста, проверку ошибок OpenAL. Не вводить отдельный публичный AudioVoice без необходимости.
- **Result:** AudioPlaybackState, ручное и управляемое воспроизведение (PlayOneShot/Update), защита используемых OpenAL-буферов, отслеживание ресурсов устройства, проверка контекста и AL/ALC ошибок, повторяемые этапы shutdown, Runtime update независимо от ECS.
- **Dependencies:** Существующие Audio и Core.
- **Integration Scenarios:** Runtime и Hosting lifecycle; ECS cleanup.
- **Implementation Prerequisites:** Аудит контрактов и OpenAL; согласование совместимости API.
- **Acceptance Criteria:** Повторные play/pause/stop/restart и естественное завершение предсказуемы; используемые буферы не освобождаются преждевременно; managed playback освобождается.
- **Validation:** Разработчик подтвердил успешную Release-сборку решения, целевые регрессии Audio/Runtime/GameLoop/SpriteRender/TilemapRender и пять успешных последовательных запусков Audio Tests, включая OpenAL smoke. Код проверен статически; независимый запуск и количественные замеры производительности не проводились.
- **Remaining limitations:** Общая блокировка OpenAL, опрос состояния источников, отсутствие бюджета голосов; очистка one-shot требует Update или shutdown. При двойной ошибке инициализации устройства и очистки повторная попытка извне не гарантируется; ошибки освобождения API bindings после teardown не повторяются. Выбор backend, streaming, mixer и virtualization остаются последующим этапам.
- **Out of Scope:** Микшер, виртуализация, новые форматы.

### AUDIO-02 — Backend Composition & Capabilities

**Приоритет:** P0. **Статус:** завершено 2026-12-22. Проверенный код: `deaa44491d05814e1cb702979d1c9d04976473d4`.

- **Objective / Scope:** Выбор backend в Hosting, минимальный обязательный контракт, явные unsupported capabilities, политика отсутствия устройства, повторная инициализация; опциональный Null Audio для тестов/беззвучных приложений. Не создавать глобальный registry ради Audio.
- **Result:** Factory в DesktopAudioOptions, Required/Optional/Disabled, AudioCapabilities, типизированная ошибка недоступности, Null Audio с логическим playback и TimeProvider, перенос OpenAL в SilkNetDesktopHost, nullable audio service в Runtime, упаковка Null DLL.
- **Dependencies:** Контракты AUDIO-01.
- **Integration Scenarios:** Desktop Host; WEB владеет Web Audio и autoplay; server может не подключать Audio.
- **Implementation Prerequisites:** Согласованная семантика lifecycle и выполнения.
- **Acceptance Criteria:** Один игровой API для поддерживаемых backend; неподдерживаемые операции имеют определённое поведение.
- **Validation:** Разработчик подтвердил Release-сборку, целевые регрессии Audio/Runtime/GameLoop/BuildTools/ProjectCreationService, три последовательных запуска Audio Tests, сборку и проверку Desktop Runtime, ручные проверки Sandbox и Editor. Тесты композиции, повторной инициализации обоих backend и опционального Runtime-сервиса пройдены по подтверждению разработчика. Статическое ревью выполнено по указанному SHA; независимый запуск и количественные замеры не проводились.
- **Remaining limitations:** Optional fallback только при AudioDeviceUnavailableException; native library/context/cleanup errors не подавляются. Нет горячей замены и автоматического восстановления устройства. Null не выполняет физический вывод и spatial processing. Прямой DesktopGameHost требует фабрику в Required/Optional. Browser Audio остаётся в WEB.
- **Out of Scope:** Реализация Web Audio и универсальный registry.

### AUDIO-03 — Audio Resources & Content Integration

**Приоритет:** P1. **Статус:** в работе, частично заблокировано.

**Проверенная ревизия:** `55b1485c843ee158021b3697b11056495e4bd62f` (статическая сверка 2026-12-22). Этапы реализации 01–08 завершены: расширяемые декодеры, async provider, preload, дедупликация, cancellation, ownership, unload и адаптер Content в Engine.Runtime. Разработчик подтвердил зелёные целевые тесты Audio/Content, включая пять интеграционных тестов; независимый запуск не проводился.

**Блокер:** [CONTENT-01](CONTENT.md#content-01--lifecycle--concurrency-reliability) — общий жизненный цикл ContentManager. Отмена ожидания Audio не гарантирует завершения общей загрузки Content; возможны обращения к Content после Dispose. До устранения блокера не подключать ContentAudioDataProvider в стандартный Hosting. Собственный контракт завершения Audio можно развивать независимо. После CONTENT-01 завершить этап 09 (Runtime/Hosting), итоговые проверки и ревью. Переход к AUDIO-04 отложен до завершения AUDIO-03 по текущему порядку разработки, не как обязательная техническая зависимость Mixer от Content.

- **Objective / Scope:** Async load, preload, cancellation, безопасная выгрузка, совместное использование и дедупликация совместимых запросов; расширяемость декодеров; разделение данных и backend ресурсов.
- **Current State:** Автономный и Content-поставщики AudioData, синхронная и асинхронная загрузка, отдельный кэш backend-буферов; стандартная композиция Hosting пока автономная.
- **Dependencies:** Ownership AUDIO-01, execution model AUDIO-02.
- **Integration Scenarios:** Content, Editor, WEB, World — опциональные потребители/поставщики.
- **Implementation Prerequisites:** Согласовать кэширование, идентичность и отмену; проверить существующие asset contracts.
- **Acceptance Criteria:** Загрузка и выгрузка работают без Engine.Content; нет преждевременного освобождения или дублирования ресурсов при совместимых запросах.
- **Validation:** Целевые проверки cache, concurrent load, cancellation, unload и failure cleanup.
- **Out of Scope:** Обязательная зависимость Content, streaming codecs.

### AUDIO-04 — Audio Mixer & Buses

**Приоритет:** P1. **Статус:** не начато.

- **Objective / Scope:** Master и пользовательские шины, иерархическая маршрутизация, gain/mute/solo, назначение и изменение маршрута, запрет циклов, конфигурация; предусмотреть эффекты. Различать групповую громкость, маршрутизацию и реальное микширование.
- **Current State:** Есть gain источника и слушателя, общего микшера нет.
- **Dependencies:** Lifecycle и capabilities AUDIO-01/02.
- **Integration Scenarios:** UI settings, Serialization, Editor.
- **Implementation Prerequisites:** Исследовать OpenAL и Web Audio; согласовать модель сигналов и ограничения backend.
- **Acceptance Criteria:** Настраиваемые шины и маршрутизация с определённой семантикой; групповая громкость не выдаётся за полноценный микшер.
- **Validation:** Проверки графа, gain/mute/solo и поддерживаемой маршрутизации; прослушивание.
- **Out of Scope:** Собственный DSP без обоснования.

### AUDIO-05 — Spatial Audio 2D/3D

**Приоритет:** P1. **Статус:** не начато.

- **Objective / Scope:** Непространственный, 2D и 3D режимы; позиция, скорость, ориентация, attenuation, дистанции, направленность, panning, Doppler, активный listener; координаты и единицы.
- **Current State:** OpenAL поддерживает позицию/скорость; Runtime ECS использует WorldTransform2D.
- **Dependencies:** Lifecycle и spatial backend contracts.
- **Integration Scenarios:** ECS/Runtime 2D/3D, Camera, Physics и World опционально.
- **Implementation Prerequisites:** Согласовать семантику координат и capabilities.
- **Acceptance Criteria:** Spatial и non-spatial API доступны без ECS/Physics/Camera.
- **Validation:** Проверки преобразований, attenuation, listener lifecycle и ручное прослушивание.
- **Out of Scope:** Акустические препятствия и зоны.

### AUDIO-06 — Streaming & Audio Formats

**Приоритет:** P1. **Статус:** не начато.

- **Objective / Scope:** Контракт декодеров, потоковое чтение и очереди буферов, seek/loop, ограничение памяти, async подготовка, underrun и cancellation. Ogg Vorbis — кандидат P1; MP3, FLAC, Opus — кандидаты P2.
- **Current State:** WAV PCM mono/stereo 8/16-bit полностью загружается в память.
- **Dependencies:** AUDIO-01/02/03 и потоковый источник данных.
- **Integration Scenarios:** Content и WEB опционально.
- **Implementation Prerequisites:** Исследовать лицензии, WASM, производительность и доступность seek.
- **Acceptance Criteria:** Память streaming ограничена независимо от длительности записи; корректный lifecycle.
- **Validation:** Длинный поток, seek/loop, underrun, cancellation и измерение памяти.
- **Out of Scope:** Обязательная поддержка всех кодеков.

### AUDIO-07 — Voice Management & Virtualization

**Приоритет:** P2. **Статус:** не начато.

- **Objective / Scope:** Логические экземпляры и физические источники, приоритеты, concurrency limits, pooling, вытеснение, виртуализация и восстановление позиции; статистика. Игровые приоритеты задаёт потребитель.
- **Current State:** Нет общего бюджета и виртуализации.
- **Dependencies:** Lifecycle, Mixer и Spatial; Streaming для виртуализации потоков.
- **Integration Scenarios:** World activity и диагностика опционально.
- **Implementation Prerequisites:** Согласовать логическое время, бюджет и политику выбора; определить необходимость AudioVoice.
- **Acceptance Criteria:** Логические экземпляры могут превышать физический бюджет без неконтролируемого роста ресурсов.
- **Validation:** Stress test бюджета, вытеснение, восстановление и измерение ресурсов.
- **Out of Scope:** Игровые правила приоритета.

### AUDIO-08 — Audio Events & Automation

**Приоритет:** P2. **Статус:** не начато.

- **Objective / Scope:** Варианты ресурсов, random/weighted/sequential selection, gain/pitch variation, delay, fade, параметры, rate limits, последовательное/одновременное воспроизведение; независимая автоматизация параметров.
- **Current State:** Нет общего определения звукового поведения через данные.
- **Dependencies:** Managed playback, resources, routing; виртуализация не обязательна.
- **Integration Scenarios:** Animation, UI, NET, Serialization, Editor — опционально.
- **Implementation Prerequisites:** Согласовать время, конфигурацию и управление экземплярами.
- **Acceptance Criteria:** Настраиваемое поведение через данные без глобальной системы игровых событий.
- **Validation:** Проверки выбора, параметров, отмены и времени автоматизации.
- **Out of Scope:** Игровой event bus и специфические правила.

### AUDIO-09 — Audio Effects & Processing

**Приоритет:** P2. **Статус:** не начато.

- **Objective / Scope:** Цепочки источников и шин, параметры, bypass, порядок, конфигурация, capabilities и нагрузка. Кандидаты: low/high-pass, EQ, reverb, delay, compressor, limiter, distortion, chorus.
- **Current State:** Общих цепочек эффектов нет.
- **Dependencies:** Capabilities и маршрутизация; AUDIO-08 только для автоматизации эффектов.
- **Integration Scenarios:** Editor; внешние акустические параметры.
- **Implementation Prerequisites:** Исследовать OpenAL EFX и Web Audio, определить поддерживаемый набор.
- **Acceptance Criteria:** Эффекты подключаются через общий API с явными ограничениями.
- **Validation:** Проверки цепочек и параметров, нагрузка и прослушивание.
- **Out of Scope:** Обязательная эквивалентность всех эффектов и собственный DSP.

### AUDIO-10 — Audio Diagnostics & Editor Workflow

**Приоритет:** P2. **Статус:** не начато.

- **Objective / Scope:** 10A: статистика voices, buffers, memory, streams, underruns, errors, levels и budget. 10B: preview, waveform, inspector, mixer/event/effect editors, spatial debug и profiler по готовности функций. Диагностику развивать с AUDIO-01.
- **Current State:** Есть базовые тесты, специализированный workflow не установлен.
- **Dependencies:** Готовность конкретного диагностируемого механизма.
- **Integration Scenarios:** Core diagnostics, SYSTEMS, Editor/Graphics/UI как потребители.
- **Implementation Prerequisites:** Согласовать доступность метрик, стоимость измерений и Editor UX.
- **Acceptance Criteria:** Наблюдаемость и настройка поддерживаемых механизмов без зависимости Audio от Editor.
- **Validation:** Целевые проверки метрик и ручной Editor workflow.
- **Out of Scope:** Повторная реализация общих Developer Tools.

### AUDIO-11 — Acoustic Environment & Zones

**Приоритет:** P3. **Статус:** не начато.

- **Objective / Scope:** Профили, blending, приоритеты зон, reverb, occlusion/obstruction/transmission, внешние параметры и бюджет обработки. Геометрические запросы выполняет интеграционный слой.
- **Current State:** Общего акустического окружения нет.
- **Dependencies:** Spatial, Effects, Automation.
- **Integration Scenarios:** Physics, World, ECS, Scene, Editor — опционально.
- **Implementation Prerequisites:** Согласовать акустические параметры и политику смешивания.
- **Acceptance Criteria:** Звучание изменяется по переданным параметрам без обязательных Physics/World.
- **Validation:** Проверки blending, переходов, нагрузки и прослушивание.
- **Out of Scope:** Симуляция волн, дифракция, акустический ray tracing.

## 7. Межсистемная интеграция

AUDIO владеет общими Audio-механизмами и требованиями аудиоинструментов. WEB владеет Browser backend, JS interop, autoplay и Browser Host; общий ROADMAP — сквозными workflow; CORE — общими фундаментальными контрактами; SYSTEMS — межсистемной интеграцией диагностики; EDITOR_DESIGN — визуальными принципами и UX. Content может поставлять данные без владения backend-ресурсами. Physics/World могут поставлять акустические параметры или управлять активностью через адаптеры. Animation/UI/NET могут инициировать воспроизведение. Не дублировать задачи владельцев и не добавлять обязательные зависимости ради опциональных интеграций.

## 8. Тестирование и диагностика

Целевые Release-сборки и регрессии затронутых проектов, контрактные тесты, lifecycle/ownership/error handling, OpenAL smoke в подходящем окружении. Browser проверки принадлежат WEB. Измерять память, бюджет источников и нагрузку при изменении горячих путей. Ручное прослушивание там, где автоматические проверки не оценивают качество. Не дублировать тесты. Фиксировать проверенный SHA, окружение, результаты и ограничения в ROADMAP-владельце; API и Support Matrix обновлять только по фактически проверенной реализации.

## 9. Параллельная разработка

AUDIO-01 не требует завершения NET, PHYSICS, WORLD, NAVIGATION или WEB. AUDIO-04–06 могут развиваться параллельно после согласования необходимых контрактов. AUDIO-08 не требует полной виртуализации, AUDIO-09 не требует Audio Events. AUDIO-10 развивается постепенно. Перед реализацией проверять актуальный master и активные ветки, согласовывать пересечения Runtime/Hosting/Content/WEB. Не считать рекомендуемый порядок жёстким графом зависимостей.

## 10. Ближайшее действие

Согласовать контракт завершения Audio и выполнить CONTENT-01 в направлении Content. После устранения блокера продолжить AUDIO-03; к AUDIO-04 пока не переходить.

## 11. Вне текущего плана

Собственный DSP без обоснования, физическая симуляция волн, акустический ray tracing, voice chat, распознавание/синтез речи, генерация музыки, обязательные FMOD/Wwise и игровые звуковые правила.
