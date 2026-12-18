# ROADMAP SYSTEMS — развитие подсистем VibeEngine2

**Дата формирования:** 2026-12-18  
**Ветка:** `master`  
**Ревизия Engine:** `5e57dc106f9168447fa8e064c58c3854c924e9e2`  
**Проверочный игровой проект:** [Kostosik/BomberMan](https://github.com/Kostosik/BomberMan), ревизия `97e2aba43e196ccc871d1e2423d205ef030ba7e1`.  
**Статус:** сформирован план по интеграционным пробелам, обнаруженным при создании браузерной сетевой 2D-игры. Реализация задач этого roadmap не начиналась, если явно не отмечено иное.  
**Связанные планы:** [ROADMAP](ROADMAP.md), [ROADMAP WEB](ROADMAP_WEB.md), [ROADMAP NET](ROADMAP_NET.md).

---

## 1. Назначение и границы

Этот документ описывает улучшения общих подсистем Engine: UI, 2D Graphics, Physics, Animation, Input и World. Он дополняет платформенные планы и не заменяет их.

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

В процессе интеграции выявились следующие повторяемые задачи:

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
**Текущее состояние:** `Engine.UI` имеет widgets, layout, focus, pointer/key routing, screens, overlays, UiAsset и UiActionRuntime. Но `EngineGame` и стандартный Host не управляют `UiSystem` автоматически. В Browser Host отсутствует `ITextInput`, а `UiSystem` создаёт input router только при наличии и pointer, и text input.

### Задачи

1.1. [ ] Определить опциональный UI lifecycle contract для игры: создание, Update, Render, Resize и Dispose. Не делать Engine.UI обязательной зависимостью Engine.Runtime для игр без UI.

1.2. [ ] Подключить этот lifecycle к Host/EngineGame через явную optional composition. Проверить, что UI обновляется в корректном порядке относительно game input, update и rendering.

1.3. [ ] Реализовать Browser `ITextInput` adapter и согласовать его с DOM focus, keyboard events, text composition/IME и системным вводом. Предотвратить одновременную обработку одного keyboard event игровыми bindings и UI text controls.

1.4. [ ] Проверить Browser `UiSystem` на WebGL Graphics: widgets, clipping, fonts, text rendering, pointer events, focus и resize. Не считать наличие WebGLGraphicsDevice достаточным доказательством UI workflow.

1.5. [ ] Проверить Desktop и Browser поведение UiAsset/UiAssetLoader/UiActionRuntime. Игровые UI actions должны обращаться к общим событиям/командам; DOM bridge не должен содержать игровые правила.

1.6. [ ] Зафиксировать подход к смешанному интерфейсу: Engine.UI для игровых экранов и DOM/HTML для browser shell, загрузочных страниц и нативных web controls. Не дублировать одно и то же игровое состояние и поведение в двух UI системах.

1.7. [ ] Добавить целевые проверки lifecycle, input focus, text entry, resize, render/dispose и повторного запуска сессии.

**Критерий:** типовая 2D игра использует общий Engine.UI на Desktop и Browser, а HTML оболочка нужна только для интеграции с браузером, а не для повторной реализации каждого игрового экрана.

## 5. Этап 2. 2D Physics и Tilemap Collision

**Приоритет:** P1 для tile-based игр.  
**Текущее состояние:** Physics2D уже предоставляет тела, формы, слои, материалы, запросы и систему столкновений. TileSet/Tilemap имеют отдельные assets/rendering, но не предоставляют готового общего механизма создания и обновления физической геометрии из выбранных tile layers.

### Задачи

2.1. [ ] Определить независимый от игры контракт collision source для Tilemap/grid data: какие tile IDs/layers создают collision, как задаются collision shape, layer/mask и material.

2.2. [ ] Реализовать построение static collision geometry из tile data. Оценить объединение соседних клеток/контуров, чтобы не создавать отдельный PhysicsBody/Collider на каждый tile без необходимости.

2.3. [ ] Реализовать обновление collision geometry при изменении тайлов. Изменения должны обновлять ограниченную область/region, а не пересобирать всю карту при каждой правке.

2.4. [ ] Определить lifecycle, ownership и cleanup сгенерированных collider entities. Не смешивать их с игровыми сущностями, которые принадлежат Game.

2.5. [ ] Проверить взаимодействие с Transform hierarchy, PhysicsSystem2D, collision layers/masks, triggers и spatial index.

2.6. [ ] Добавить Editor preview/diagnostics для tile collision там, где это не требует превращать Editor в игровой runtime.

2.7. [ ] Проверить статическую карту, частично разрушаемую карту и частые tile updates. Не реализовывать правила разрушения, урон, взрыв или добычу блоков в Engine.

**Критерий:** игра может подключить общую Tilemap/grid collision generation, а Engine отвечает только за перевод данных collision source в физические shapes и их lifecycle.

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

### Задачи

5.1. [ ] Зафиксировать границы Tilemap asset/runtime renderer и `Engine.World` chunk storage/streaming. Это разные модели данных и их не нужно сливать.

5.2. [ ] Спроектировать адаптер/bridge для загрузки и отображения tile data по world chunks, сохраняя адресацию, ownership и persistence каждого слоя.

5.3. [ ] Определить incremental update/unload для изменившихся chunk regions и согласование с spatial index.

5.4. [ ] Проверить Editor workflow для выбора/редактирования chunked tilemap без полного materialization большого мира.

5.5. [ ] Измерить память и время загрузки на representative map до выбора размера чанков и стратегии кэширования.

**Критерий:** большие Tilemap world могут использовать chunk streaming/persistence без копирования всей карты в один монолитный TilemapDefinition.

## 9. Этап 6. Debugging и diagnostics для систем

**Приоритет:** P2.

### Задачи

6.1. [ ] Определить согласованный способ включения debug visualization по возможностям Host/backend. Browser отсутствие внешней Console не должно ломать игровой Runtime.

6.2. [ ] Подключить Engine debug draw для основных 2D сцен: collision shapes, trigger, velocity, Tilemap collision и UI layout bounds.

6.3. [ ] Проверить сбор и отображение diagnostics от Content, UI, Input, Physics и Graphics в одном канале, сохраняя исходную подсистему и контекст сообщения.

6.4. [ ] Добавлять performance counters только для задач с реальным измерением: body/collider counts, active animations, UI widgets, texture/resource counts.

**Критерий:** разработчик может понять, какая подсистема не создала/не обновила ожидаемое состояние, без добавления ad-hoc debug UI в каждую игру.

## 10. Что не входит в этот план

- BomberMan-specific BoardState, BombComponent, ExplosionSystem, BonusDropSystem, MatchSystem, PlayerId и Lobby.
- Правила destructible blocks, взрывов, damage, cooldowns, бонусов и победы.
- Универсальная игровая state machine, которую движок навязывает каждой игре.
- Автоматическое создание Physics colliders из произвольной текстуры без явного collision data.
- Полная замена Engine.UI на DOM или обязательное использование HTML для всех Browser игр.
- Обязательный rollback, lockstep или deterministic networking для всех жанров.
- Полное переписывание ECS, Physics2D или Graphics из-за одного validation sample.

## 11. Порядок реализации

1. **Engine.UI lifecycle + Browser ITextInput.** Это закрывает очевидный Browser gap и даёт единый механизм HUD/menu/gameplay UI.
2. **Animation Runtime Integration.** Убирает ручные timer/frame системы при сохранении game-specific animation selection.
3. **Tilemap/grid collision bridge.** Даёт общий механизм для платформеров, top-down игр, tower defense и tile-based maps.
4. **Input composites.** Повышают повторное использование Input API и сокращают код игровых контроллеров.
5. **Tilemap/World chunk integration и debug diagnostics.** Выполнять после появления нагрузки/проекта, который действительно использует большие карты и streaming.

Порядок не означает, что все этапы нужно начинать одновременно. Для каждой задачи сначала повторно проверять код, потребителей и существующие ограничения в актуальном master.

## 12. Правила выполнения ROADMAP SYSTEMS

- Использовать BomberMan как validation sample, но не менять его игровые правила ради удобства Engine.
- Не переносить готовые классы игры в Engine под новыми именами.
- Сначала определить потребителей и минимальный универсальный контракт; только затем выбирать публичные типы/API.
- Проверять повторное использование хотя бы на двух независимых сценариях или явно фиксировать, почему механизм общий и востребованный.
- Системы должны иметь ясные ownership, lifecycle, threading и deterministic-state boundaries.
- Не связывать общие механизмы через скрытые глобальные зависимости; использовать явные контракты и контролируемую композицию.
- Добавлять тесты на поведение и ключевые отказные сценарии, но не дублировать уже покрытые проверки.
- Каждый этап завершать сквозной проверкой на Desktop и, если он затрагивает Browser, в реальном Browser WASM.
