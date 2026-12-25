# ROADMAP SYSTEMS — развитие подсистем VibeEngine2

**Дата формирования:** 2026-12-18  
**Ветка:** `master`  
**Ревизия исходного аудита Engine:** `5e57dc106f9168447fa8e064c58c3854c924e9e2`  
**Проверочный игровой проект:** [Kostosik/BomberMan](https://github.com/Kostosik/BomberMan), ревизия `97e2aba43e196ccc871d1e2423d205ef030ba7e1`.  
**Актуализация границ ответственности:** 2026-12-21 (DOC-01).  
**Статус:** план общих подсистем и межсистемной интеграции на основе пробелов, обнаруженных при создании браузерной сетевой 2D-игры. Статусы делегированных задач ведутся в специализированных ROADMAP; собственные задачи не начаты, если явно не отмечено иное.  
**Связанные планы:** [ROADMAP](README.md), [ROADMAP WEB](WEB.md), [ROADMAP NET](NET.md), [ROADMAP PHYSICS](PHYSICS.md), [ROADMAP WORLD](WORLD.md), [ROADMAP CORE](CORE.md).

---

## 1. Назначение и границы

Этот документ владеет интеграцией UI в Runtime, общими задачами Animation и Input, а также межсистемной интеграцией Tilemap/World и diagnostics. Он сохраняет контекст делегированных направлений, но не заменяет специализированные и платформенные планы. Один механизм имеет одного владельца реализации; ссылки на задачи других ROADMAP не являются отдельными задачами реализации.

| Направление | Владелец плана |
|---|---|
| Внутреннее развитие Engine.UI | [ROADMAP UI](UI.md) |
| Общий UI lifecycle | SYSTEMS, этап 1 |
| Browser UI/Input/Content | ROADMAP_WEB |
| Tilemap/grid collision | ROADMAP_PHYSICS, PHYS-06 |
| Animation runtime | SYSTEMS, этап 3 |
| Input composites | SYSTEMS, этап 4 |
| Tilemap/World bridge | SYSTEMS, этап 5; World lifecycle — ROADMAP_WORLD |
| Межсистемная диагностика | SYSTEMS, этап 6; общие контракты — CORE-06 |
| Authoritative replication и network interest | ROADMAP_NET; пространственная интеграция — WORLD-07 |

Цель — уменьшить количество инфраструктурного кода, который разработчик вынужден вручную повторять в каждой игре, сохраняя возможность собирать специализированные системы на стороне Game.

Основной архитектурный принцип:

> Игра — это композиция специализированных систем, взаимодействующих через общие игровые механизмы и общее состояние мира.

Из этого следуют правила:

- Engine реализует повторно используемые механизмы и явные контракты.
- Game реализует смысл этих механизмов: правила движения, урона, разрушения, бонусов, победы, поведения персонажей.
- Engine не содержит типов, названных по правилам конкретной игры.
- Сначала проверяется потребность минимум на нескольких сценариях или жанрах; не создавать абстракции ради единственного частного случая.
- Новая система должна иметь понятное место в Runtime lifecycle, ownership ресурсов, сериализации и diagnostics.
- Улучшения не должны автоматически делать каждую подсистему обязательной для каждой игры.

## 2. Что показал BomberMan

BomberMan использует ECS, fixed-step Simulation, Physics2D, WebGL Graphics, Browser Input и DedicatedServerHost. Его игровые правила при этом остаются в отдельном Game проекте.

На ревизиях исходного аудита выявились следующие повторяемые задачи. Таблица фиксирует исторические наблюдения, а не текущую матрицу поддержки; актуальные статусы платформенных и специализированных механизмов ведутся в соответствующих ROADMAP.

| В игре | Что делает игра самостоятельно | Возможное улучшение Engine |
|---|---|---|
| UI | Lobby, HUD, кнопки, диагностика подключений размещены в HTML/CSS/JS | Общий UI lifecycle и Browser input/text integration |
| Анимация игроков | Ведётся отдельное visual time и вручную выбираются atlas frames | Animation runtime system и стандартный playback lifecycle |
| Игровое поле и столкновения | BoardPhysicsMap создаёт static collider для клеток и удаляет collider при разрушении | Механизм Tilemap/grid collision generation и обновления |
| Текстуры Browser | JS загружает изображения, декодирует и вручную передаёт RGBA в C# | Browser Content source/catalog и image decoder |
| Представление состояния | Клиент хранит предыдущие/текущие позиции и интерполирует snapshots | Общий presentation механизм можно оценить отдельно, не смешивая его с authoritative Simulation |
| Игровые правила | Bomb, Explosion, Bonus, Match, Player systems реализованы в Game | Оставить в игре; это не недостающие Engine systems |

BomberMan использует собственную BoardState и BoardPhysicsMap, а не обязан использовать Engine Tilemap. Улучшение Tilemap/Physics должно быть доступно как общий механизм для игр с tile-based world, но не должно навязывать перевод произвольного игрового поля на Tilemap assets.

## 3. Приоритеты

| Приоритет | Смысл |
|---|---|
| **P1 — основной** | Закрывает повторяемый интеграционный пробел в обычном 2D/browser workflow |
| **P2 — расширение** | Полезно нескольким жанрам, но не блокирует текущий 2D multiplayer baseline |
| **По потребности** | Выполнять при наличии конкретного проекта или workload |

Статусы: **[x] Проверено**, **[~] Частично реализовано**, **[ ] Не начато**, **[—] Отложено**. Этот roadmap является планом, а не утверждением, что перечисленные возможности уже доступны.

## 4. Этап 1. Engine.UI — единый runtime workflow

**Приоритет:** P1.  
**Статус:** READY WITH LIMITATIONS — общая архитектурная основа реализована; не является архитектурным блокером начала MMO. Проверенная ревизия кода: `cc54c35bb250d1bb148c9e72fe5159e1009999ad` (2026-12-25).

### Результат реализации SYSTEMS-UI-01–06

- Опциональный `IUiRuntime` в Engine.Core; EngineGame владеет созданным UI, синхронизирует логический viewport, вызывает Update/Render и Dispose. Engine.Runtime не зависит от Engine.UI; headless-игры не создают UI.
- Phased input: обновление backend, UI routing, фильтрация игровых actions, затем game/runtime update. Удерживаемые привязки подавляются до нейтрального состояния; Mouse.Scroll — только в потреблённом кадре.
- UiSystem владеет деревом, focus/capture, screens/overlays и опциональным UiActionRuntime. EventBus и графические ресурсы заимствуются; общий TextureResourceManager принадлежит EngineRuntime.
- Sandbox переведён на CreateUi, общий lifecycle и UiAsset/UiActionRuntime. Игровые правила остаются в Game.
- Целевые тесты UI/Input/Runtime и сборка Sandbox успешны по сообщениям разработчика. Полная итоговая Release-сборка решения и полный регрессионный набор отдельно не подтверждены; визуальная проверка Desktop не подтверждена; базовая Browser integration позднее подтверждена в WEB-UI-03–05.

### Input Performance Benchmark

.NET 8.0.34, 16 логических процессоров, Release; локальный результат разработчика, команда `dotnet run --project Engine.Benchmarks/Engine.Benchmarks.csproj -c Release -- input`.

| Действия / привязки | Без потребления, нс/кадр | Keyboard consumed, нс/кадр | Held bindings suppressed, нс/кадр | Б/кадр |
|---|---:|---:|---:|---:|
| 32 / 64 | 1980.8 | 3403.3 | 3403.3 | 0 |
| 128 / 256 | 7800.9 | 14209.6 | 14419.2 | 0 |

Синтетический benchmark Input, не всего UI. Относительно предыдущего замера рост 0.8–4.0%; существенная регрессия не выявлена, статистическая значимость не установлена.

### Остаточные ограничения и владельцы

- Browser UI baseline (WEB-UI-03–05, 2026-12-25, `71bbcc3b0292197237a894a65b205b800e05ab9e`): общий lifecycle, mouse actions после UI consumption, UiTextBox и focus подтверждены локально; целевые UI/Input/Runtime тесты успешны по отчёту разработчика. Блокер старта небольшой 2D MMO снят. UiAsset composition, расширенные resize/DPI и сквозные проверки остаются в [WEB, этап 2](WEB.md#этап-2-browser-input-и-ui-integration).
- Browser Content composition и декодирование ресурсов — WEB, этап 3.
- Потребление на уровне устройства, точные input contexts/composites — SYSTEMS, этап 4. Custom IInput без IPhasedInput сохраняет прежний workflow без автоматической фильтрации.
- Независимое подключение pointer/text router, реентерабельность пользовательских обработчиков — ROADMAP UI; DebugConsoleOverlay lifecycle — Tooling.

**Критерий общей архитектуры:** выполнен. Базовый Browser workflow подтверждён локально; полный платформенный паритет Desktop/Browser не объявляется подтверждённым.

## 5. Этап 2. 2D Physics и Tilemap Collision

**Приоритет:** P1 для tile-based игр.  
**Статус:** не начато.  
**Владелец реализации:** [PHYS-06 — Physics/Tilemap Collision Integration](PHYSICS.md#phys-06--physicstilemap-collision-integration).

Направление сохраняется в общем порядке развития подсистем. Требования бывших задач 2.1–2.7 и критерии готовности объединены в PHYS-06; отдельная реализация в ROADMAP_SYSTEMS не планируется. Editor preview/diagnostics и chunk integration согласуются с соответствующими направлениями.

## 6. Этап 3. Animation Runtime Integration

**Приоритет:** P1 для 2D workflow.  
**Текущее состояние:** Animation API и SpriteAnimation существуют, но текущий Runtime не предоставляет стандартную ECS animation system, которая автоматически обновляет playback и применяет tracks к компонентам. BomberMan демонстрирует собственный ручной atlas-frame/time код.

### Задачи

3.1. [ ] Определить ECS-компонент состояния воспроизведения и связь с AnimationClip/SpriteAnimation resource. Не дублировать данные самого clip в каждой сущности.

3.2. [ ] Реализовать Runtime animation update system, которая обновляет playback по игровому времени и учитывает pause, speed, loop, once и завершение.

3.3. [ ] Определить общий binding mechanism для применения animation tracks к зарегистрированным компонентам/свойствам. Не делать жёсткую зависимость только от SpriteComponent.

3.4. [ ] Сохранить выбор конкретной анимации и условия переходов на стороне Game. State machine/переходы между Idle, Walk, Attack и Death не должны автоматически становиться правилами Engine.

3.5. [ ] Определить события анимации и их delivery point относительно Simulation/Update. Не запускать игровые правила из renderer callback.

3.6. [ ] Подключить Content loaders и serialization для используемых animation resources к стандартным Host configuration.

3.7. [ ] Проверить работу в Desktop и Browser, pause/resume, entity destroy, resource unload и deterministic simulation boundaries.

**Критерий:** разработчик может назначить clip/playback state сущности и использовать общую систему воспроизведения, сохраняя game-specific selection/transition rules в Game.

## 7. Этап 4. Input Action Composition

**Приоритет:** P2.  
**Текущее состояние:** InputActionMap поддерживает несколько bindings на действие, но выбирает значение с максимальным абсолютным значением; значения нескольких bindings не компонуются. Для WASD/стрелок, осей и геймпадов проект игры сам формирует итоговый вектор.

### Задачи

4.1. [ ] Спроектировать optional composite bindings: digital axis, 2D vector, positive/negative keys и аналоговые оси.

4.2. [ ] Определить deadzone, scale, inversion и конфликтующие значения без изменения текущей семантики простого action binding.

4.3. [ ] Добавить input contexts/modifiers только при подтверждённом сценарии: UI focus, gameplay, pause/menu. Не перегружать InputActionMap системой игровых состояний.

4.4. [ ] Согласовать composite actions с Desktop и Browser backend-ами; platform-specific hardware names не должны проникать в игровую логику.

4.5. [ ] Добавить тесты цифровых/аналоговых комбинаций, переходов pressed/released и переключения контекста.

**Критерий:** типовая игра может получить единый 1D/2D action value от клавиатуры или gamepad без ручной сборки осей в каждом контроллере.

## 8. Этап 5. Tilemap и World/Chunk integration

**Приоритет:** P2; требуется в первую очередь для больших или бесшовных миров.

**Границы:** это межсистемная интеграция, а не второй механизм streaming/persistence. [ROADMAP_WORLD, WORLD-04–06](WORLD.md#world-04--streaming-reliability) владеет chunk lifecycle, residency, streaming и persistence; Graphics2D — Tilemap asset/runtime rendering и визуальным представлением; Content — загрузкой ресурсов, кэшем и ownership; [PHYS-06](PHYSICS.md#phys-06--physicstilemap-collision-integration) — генерацией и обновлением физической геометрии; Editor — workflow редактирования.

### Задачи

5.1. [ ] Зафиксировать границы Tilemap asset/runtime renderer и World chunk storage/streaming. Это разные модели данных; не сливать их и не дублировать World lifecycle.

5.2. [ ] Спроектировать адаптер/bridge для загрузки и отображения tile data по world chunks через существующие контракты World и Content, сохраняя адресацию, ownership и persistence каждого слоя.

5.3. [ ] Согласовать incremental update/unload визуального представления изменившихся chunk regions с World lifecycle и spatial index; физическую геометрию обновлять через PHYS-06. Не реализовывать отдельные streaming queues, persistence backend или пространственный индекс в bridge.

5.4. [ ] Проверить Editor workflow для выбора/редактирования chunked tilemap без полного materialization большого мира; изменения инструментов согласовать отдельно с Editor.

5.5. [ ] Измерить память и время загрузки на representative map до выбора размера чанков и стратегии кэширования; использовать измерения World и Content, не дублировать их механизмы диагностики.

**Критерий:** большие Tilemap world могут использовать chunk streaming/persistence без копирования всей карты в один монолитный TilemapDefinition; загрузка, локальное обновление и выгрузка согласованы с lifecycle World, Content, Rendering и Physics. Перед реализацией проверить готовность необходимых контрактов WORLD-04–06 и PHYS-06; не начинать эти задачи автоматически.

## 9. Этап 6. Debugging и diagnostics для систем

**Приоритет:** P2.

**Границы:** межсистемная интеграция диагностики. [CORE-06](CORE.md#следующие-задачи) владеет общими контрактами диагностики и логирования; Runtime обеспечивает доступ и lifecycle без обязательной зависимости от Tooling/Editor. Подсистемы владеют семантикой своих метрик и событий, Tooling — сбором, агрегацией и профилированием, Editor — инструментами отображения, Graphics — механизмами debug draw. Не создавать второй общий Diagnostics API.

### Задачи

6.1. [ ] Определить согласованный способ включения debug visualization по возможностям Host/backend через общие контракты; отсутствие внешней Console в Browser не должно ломать игровой Runtime.

6.2. [ ] Подключить существующий Engine debug draw для основных 2D сцен: collision shapes, trigger, velocity, Tilemap collision и UI layout bounds. Специализированные системы предоставляют данные, Graphics отвечает за отрисовку.

6.3. [ ] Проверить сбор и отображение diagnostics от Content, UI, Input, Physics и Graphics в одном канале через общие контракты CORE-06, сохраняя исходную подсистему и контекст сообщения. Не дублировать сбор и агрегацию Tooling.

6.4. [ ] Добавлять специализированные performance counters только для задач с реальным измерением: body/collider counts, active animations, UI widgets, texture/resource counts. Метрики World и Networking принадлежат соответствующим ROADMAP; использовать их при интеграции, не вводить параллельные счётчики.

**Критерий:** разработчик может понять, какая подсистема не создала/не обновила ожидаемое состояние, без добавления ad-hoc debug UI в каждую игру. Runtime сохраняет работоспособность без Tooling/Editor; готовность общих контрактов CORE-06 проверяется перед интеграцией.

## 10. Что не входит в этот план

- BomberMan-specific BoardState, BombComponent, ExplosionSystem, BonusDropSystem, MatchSystem, PlayerId и Lobby.
- Правила destructible blocks, взрывов, damage, cooldowns, бонусов и победы.
- Универсальная игровая state machine, которую движок навязывает каждой игре.
- Автоматическое создание Physics colliders из произвольной текстуры без явного collision data.
- Полная замена Engine.UI на DOM или обязательное использование HTML для всех Browser игр.
- Обязательный rollback, lockstep или deterministic networking для всех жанров.
- Полное переписывание ECS, Physics2D или Graphics из-за одного validation sample.

## 11. Порядок реализации

1. **Engine.UI lifecycle и Browser UI integration.** Общий lifecycle реализован; WEB-UI-01–05 завершены для проверенного baseline, WEB-UI-06–08 остаются открытыми. Платформенные работы ведутся в ROADMAP_WEB.
2. **Animation Runtime Integration.** Убирает ручные timer/frame системы при сохранении game-specific animation selection.
3. **Tilemap/grid collision bridge (PHYS-06).** Даёт общий механизм для платформеров, top-down игр, tower defense и tile-based maps; реализация ведётся только в ROADMAP_PHYSICS.
4. **Input composites.** Повышают повторное использование Input API и сокращают код игровых контроллеров.
5. **Tilemap/World chunk integration и debug diagnostics.** Выполнять после появления подтверждённой нагрузки/проекта и проверки необходимых контрактов WORLD-04–06, PHYS-06 и CORE-06; не запускать зависимые задачи автоматически.

Порядок сохраняет исходные приоритеты SYSTEMS и не заменяет последовательность специализированных ROADMAP. Порядок не означает, что все этапы нужно начинать одновременно. Для каждой задачи сначала повторно проверять код, потребителей и существующие ограничения в актуальном master.

## 12. Правила выполнения ROADMAP SYSTEMS

- Использовать BomberMan как validation sample, но не менять его игровые правила ради удобства Engine.
- Не переносить готовые классы игры в Engine под новыми именами.
- Сначала определить потребителей и минимальный универсальный контракт; только затем выбирать публичные типы/API.
- Проверять повторное использование хотя бы на двух независимых сценариях или явно фиксировать, почему механизм общий и востребованный.
- Системы должны иметь ясные ownership, lifecycle, threading и deterministic-state boundaries.
- Не связывать общие механизмы через скрытые глобальные зависимости; использовать явные контракты и контролируемую композицию.
- Добавлять тесты на поведение и ключевые отказные сценарии, но не дублировать уже покрытые проверки.
- Каждый собственный этап завершать сквозной проверкой на Desktop и, если он затрагивает Browser, в реальном Browser WASM. Для делегированных задач использовать критерии и подтверждённые результаты ROADMAP-владельца; не дублировать проверки без необходимости.
