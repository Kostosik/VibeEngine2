# ROADMAP WORLD — управление игровыми мирами VibeEngine2

**Дата:** 20.12.2026.  
**Ревизия аудита master:** `a02787533c7e0bdab8bd0a8379152f236780f129`.  
**Статус на 24.12.2026:** WORLD-01 и WORLD-02 реализованы и интегрированы в master. Последующие задачи требуют отдельного согласования.

Связанные документы: [ROADMAP](README.md), [ROADMAP SYSTEMS](SYSTEMS.md), [ROADMAP NET](NET.md), [ROADMAP PHYSICS](PHYSICS.md), [ROADMAP WEB](WEB.md), [World API](../API/Worlds.md), [Chunk lifecycle](../API/Chunk-Lifecycle-Streaming-Persistence.md), [Scene and World audit](../audits/03-SCENE-AND-WORLD.md).

## 1. Цель и границы

Развивать универсальные механизмы больших игровых миров для RPG, RTS, MMO и других жанров, сохраняя существующую Engine.Worlds. Начальный baseline — 2D, один процесс, одна связанная пара ECS и пространственного World. Не создавать новый проект или отдельный ECS World на каждый чанк без обоснованной необходимости.

| Подсистема | Ответственность |
|---|---|
| ECS | Сущности, компоненты, локальные идентификаторы, запросы, snapshot |
| World | Координаты, размещение, пространственные запросы, доступность и жизненный цикл территорий |
| Runtime | Координация фаз систем и жизненного цикла сервисов |
| Scene | Переключение игрового контекста, а не соседних чанков |
| Content | Загрузка ресурсов, кэш и владение |
| Serialization | Представление и сохранение состояния |
| Physics / Navigation | Собственные специализированные индексы, контакты и проходимость |
| Networking / Replication | Peer/session, сетевые идентификаторы, authority, per-client реплики |
| Game | Правила, источники интереса и политика активности |

Residency, Simulation, Presentation и Network Interest — независимые понятия. World предоставляет пространственный поиск, не сетевую политику. Чанк — существующая минимальная единица пространства; регион более высокого уровня вводится при необходимости, не дублируя хранилище сущностей.

## 2. Исходное состояние (аудит до WORLD-01)

- SpatialIndex, SpatialEntityManager, SpatialQuery, SpatialSyncSystem и целочисленная сетка чанков реализованы. Прямые изменения ECS и restore могут рассогласовать производный индекс. Нет общих read-only запросов по области/радиусу; чтение GetPosition и неизменившийся SetPosition помечают компоненты dirty.
- ChunkLifecycle разделяет residency, simulation и presentation. ChunkStreamingPolicy принимает один центр; budgets, hysteresis и multi-interest отсутствуют.
- ChunkStreamingService и JobScheduler поддерживают фоновую загрузку тайлов; стандартный Runtime не управляет сервисом. IChunkLoader синхронный; нет полноценной отмены и ограничений in-flight.
- Suspended не исключает сущности из систем ECS. Чанк с индексированными сущностями нельзя выгрузить.
- WorldPersistence и WorldSaveLoadService сохраняют весь ECS и чанки; IChunkPersistence по умолчанию хранит только tile state в памяти. Нет инкрементального durable entity/region persistence и устойчивой identity между выгрузками.
- SceneManager и Content Pipeline уже существуют; переиспользовать их. Tilemap, Physics и Navigation не заменять общим пространственным индексом.
- До NET-06 legacy ReplicationChannel отправлял все mapped entities при connection ready. NET-06 реализовал bounded authoritative snapshot/stream lifecycle; per-client interest sets по-прежнему отсутствуют.
- Spatial World интегрирован с WorldTransform2D; Fixed32 имеет 16 дробных битов и диапазон около ±32768 единиц. 3D и большие координаты требуют отдельного решения.
- World.AddToHash обрабатывает все зарегистрированные чанки; RollbackBuffer хранит ECS snapshots, не полный streaming lifecycle.

Проверка при аудите: Debian 13, .NET SDK 8.0.428, Release Engine.Worlds — 0 ошибок, 2 существующих предупреждения ECS. 49/49 существующих World-тестов в изолированном временном проекте (без SandboxTilemapRendererTests); полный Engine.Tests restore не завершился, интеграционные тесты не запускались. Это baseline, не доказательство готовности MMO.

## 3. Приоритеты и зависимости

P0 — фундамент данного направления; P1 — базовая функциональность большого мира; P2 — расширение и измеряемая оптимизация. Статусы относятся только к подтверждённому состоянию веток, не к намерениям.

| ID | Задача | Приоритет | Зависимости | Статус |
|---|---|---|---|---|
| WORLD-01 | Spatial Consistency & Queries | P0 | Нет | Завершена (PR #21) |
| WORLD-02 | Region & Interest Foundation | P0 | WORLD-01 | Завершена |
| WORLD-03 | Simulation Activity | P1 | WORLD-02, PHYS-02 | Не начата |
| WORLD-04 | Streaming Reliability | P1 | WORLD-02 | Не начата |
| WORLD-05 | Persistent Entity & Region State | P1 | WORLD-02 | Не начата |
| WORLD-06 | Populated Region Streaming | P1 | WORLD-03–05 | Не начата |
| WORLD-07 | Network Interest Management | P1 | WORLD-01/02, NET-06 (baseline и измерения завершены) | Не начата |
| WORLD-08 | Scalability & Diagnostics | P2 | По результатам предыдущих этапов | Не начата |
| WORLD-09 | 3D & Large Coordinate Spaces | P2 | Отдельное согласование 3D/координат | Не начата |

## 4. Содержание и критерии

### WORLD-01 — Spatial Consistency & Queries

Согласовать индекс с authoritative WorldPositionComponent: создание, перемещение, удаление, повторное использование generation и restore. Устранить лишние записи позиции, предоставить read-only запрос по чанку, точные point-based запросы по прямоугольнику и радиусу с корректными отрицательными координатами и границами. Не менять модель трансформаций или физические shapes, не вводить streaming и сетевые механизмы. Согласовать фазу актуализации, не очищать глобальный dirty tracking, не предполагать безопасность структурных изменений во время ECS query.

Критерий: корректные запросы после lifecycle transitions, отсутствие лишнего dirty tracking, проверены граничные координаты, точность фильтра, restore и отсутствие регрессий существующего World API. Целевая сборка и тесты headless.

**Итог (21.12.2026):** интегрирована [PR #21](https://github.com/Kostosik/VibeEngine2/pull/21). Проверенный SHA feature-ветки: `8939e8770c11eff48697fc461a02e60e13827a69`; merge SHA в master: `82969d4b61c05cd71732146eaf93e573feb6c82e`. Дерево исходников обоих коммитов совпадает (`a72cba79ae6af97acc17317ba491fa898dbdada4`).

- Индекс синхронизируется с ECS по версиям записи позиции, восстановления состояния и мутаций индекса. Проверки выгрузки и удаления населённых чанков используют актуализированный индекс.
- Добавлены read-only запрос по чанку, point-based запросы по прямоугольнику и радиусу; устранены лишние записи позиции. Покрыты отрицательные и предельные координаты, restore, прямые изменения индекса и защита lifecycle. Сохранены существующие публичные сигнатуры и dirty tracking других потребителей.
- Linux x64, .NET SDK 8.0.428: `dotnet build Engine.World/Engine.Worlds.csproj -c Release --no-restore` — 0 ошибок, 2 существующих предупреждения ECS CS8602. `dotnet test Engine.Tests/Engine.Tests.csproj -c Release --no-restore` с фильтром World, ECS, Physics, Runtime, SaveLoad, SceneRenderingIntegrationTests и PrefabAssetLifecycleIntegrationTests — **304/304** (0 failed, 0 skipped). После merge на master с идентичным деревом повторён тот же набор тестов с `--no-build`: **304/304**, 0 failed, 0 skipped.
- Общий `Engine.ECS/World.cs` совпадает с проверенной PHYS-02; PHYS-02 не интегрировалась в рамках WORLD-01. При прямых изменениях ECS или индекса возможна полная перестройка O(n); нагрузочные испытания, Windows Editor и Browser не проверялись. Готовность к масштабным MMO-сценариям не заявляется.

### WORLD-02 — Region & Interest Foundation

Несколько независимых источников интереса; union областей, pinning, разные residency/simulation/presentation политики, hysteresis. Критерий: движущиеся наблюдатели не освобождают территории, нужные другим; policy не зависит от genre/peer/graphics.

**Итог (24.12.2026):** проверенная ревизия master — `e98141a503c5c0d9f910c9ee3ce8c572bd44ae52`.

- Индивидуальные `ChunkInterestPolicy` и `ChunkInterestRange` задают enter/retain радиусы и отключение каждой области. Объединение источников, residency-only pinning и hysteresis по предыдущему общему request реализованы без зависимости от Game, Networking или Graphics. Simulation и Presentation содержатся в Residency; результаты доступны только для чтения и упорядочены детерминированно.
- Streaming service применяет актуальный request после завершения загрузок. Старый overload с одним источником без индивидуальной политики сохраняет прежнее управление Simulation. Населённые чанки защищены от выгрузки.
- Локальный Release: успешное прохождение целевых тестов (19 методов в трёх классах ChunkInterestPolicyTests, ChunkStreamingPolicyTests, ChunkStreamingServiceTests) и регрессий World, ECS, Physics, Runtime подтверждено разработчиком. Независимый повторный запуск не выполнялся; точное число регрессионных тестов не предоставлено.
- Производительность: три HashSet, сортировка результатов и обход предыдущих областей для каждого источника; нагрузочные измерения не проводились. Оптимизация по результатам измерений — WORLD-08. Browser/Editor и масштабируемость MMO не подтверждены.
- WORLD-02 снята как блокер начала разработки небольшой MMO. Реальное исключение сущностей из симуляции, cancellation/budgets, выгрузка населённых территорий и сетевой interest остаются в WORLD-03/04/06/07 соответственно.

### WORLD-03 — Simulation Activity

Контракт участия сущностей в ECS-системах, глобальные сущности, безопасная pause/resume, взаимодействия через границу и lifecycle Physics согласно PHYS-02. Критерий: приостановка реально снижает работу согласованных систем и возобновление корректно. Не добавлять отдельный scheduler на регион.

### WORLD-04 — Streaming Reliability

Ограниченные очереди, приоритеты, cancellation/устаревшие результаты, budgets, ownership и shutdown; безопасный commit фоновых результатов в фазе Runtime, совместимость с async Content и WASM. Критерий: длительное перемещение без бесконтрольного роста памяти/очередей, ошибки и отмена не оставляют переходных записей.

**Связь с JOBS:** согласовать [JOBS-01/02](JOBS.md) для lifecycle и зависимостей, JOBS-03 для общей отмены и ограничения нагрузки и JOBS-04 для однопоточного Job-based Browser execution. World владеет очередями и бюджетами территорий, актуальностью результатов, residency и commit; Jobs — общим исполнением. Не блокировать независимые синхронные/async I/O сценарии полным завершением JOBS.

### WORLD-05 — Persistent Entity & Region State

Стабильная identity сохраняемых сущностей, региональные snapshots и ссылки, incremental durable backend, versioning, обработка ошибок. Переиспользовать registry сериализаторов, prefab remapping и IChunkPersistence, согласовать миграции. Критерий: изменённая территория восстанавливается после перезапуска без materialization всего мира.

### WORLD-06 — Populated Region Streaming

Сохранение/восстановление ECS сущностей населённых территорий, migration через границы, ownership и освобождение ресурсов; взаимодействие Physics, Navigation, Content и Rendering. Критерий: населённая территория выгружается и корректно восстанавливается вместе с изменённым состоянием.

**Граница Tilemap integration (WORLD-04–06):** World предоставляет общие chunk lifecycle, residency, streaming и persistence, включая безопасную загрузку/выгрузку территорий. [ROADMAP_SYSTEMS, этап 5](SYSTEMS.md#8-этап-5-tilemap-и-worldchunk-integration) владеет адаптером между этими контрактами и Tilemap runtime representation; Graphics2D отвечает за визуальное представление, Content — за ресурсы, PHYS-06 — за физическую геометрию. Не вводить Tilemap-specific streaming/persistence в World и не дублировать World lifecycle в адаптере. Готовность необходимых контрактов согласуется перед реализацией bridge.

### WORLD-07 — Network Interest Management

Интеграционная задача World и Networking, а не самостоятельная реализация сетевого Interest Management. NET-06 завершён с ограничениями (master 81fb572); базовый lifecycle и benchmark доступны, пространственная фильтрация не реализована. World предоставляет пространственных кандидатов на основе WORLD-01/02; Game определяет источники интереса и игровую политику релевантности. [ROADMAP_NET, этап 7](NET.md#этап-7-authoritative-replication) владеет authoritative replication lifecycle, а [этап 10](NET.md#этап-10-надёжность-производительность-и-расширение) — расширенным per-client interest management после baseline и измерений. Сетевые sets, enter/leave, Spawn/Update/Despawn, глобальная релевантность, серверная авторизация и budgets реализуются только в Networking/Replication. Выход из interest не уничтожает authoritative entity.

Критерий совместной интеграции: клиенты в разных областях получают только разрешённое релевантное состояние; reconnect и смена видимости корректны. World не зависит от peer/session и не определяет сетевую политику.

### WORLD-08 — Scalability & Diagnostics

Измерять residency, активные сущности, стоимость query/stream/persistence, memory и replication volume; воспроизводимые Release workloads, без произвольных абсолютных timeout. Отдельно оценить стоимость полного state hash и совместимость rollback. Критерий: baseline и измеримые ограничения; оптимизации подтверждены сравнением.

Отдельно измерить WORLD-02 в Release: время и аллокации `ChunkStreamingPolicy.Evaluate()` при росте числа источников и радиусов, стоимость hysteresis при пересечениях областей, GC и стоимость `ChunkStreamingService.Update()` при росте числа зарегистрированных чанков. Оценить кеширование и инкрементальный пересчёт только по результатам измерений; сохранять публичные контракты без необоснованного усложнения.

WORLD-08 владеет специализированными метриками и нагрузочными сценариями World. Использовать общие контракты [CORE-06](CORE.md#следующие-задачи) и межсистемную интеграцию [ROADMAP_SYSTEMS, этап 6](SYSTEMS.md#9-этап-6-debugging-и-diagnostics-для-систем); не создавать отдельную общую инфраструктуру диагностики. Replication volume измеряется совместно с Networking (владелец сетевых счётчиков — ROADMAP_NET, этап 10), без дублирования счётчиков. Сбор/агрегация и визуализация остаются ответственностью Tooling/Editor.

### WORLD-09 — 3D & Large Coordinate Spaces

Согласовать global/local coordinates, точность и численные ограничения, 3D geometry/spatial query и интеграцию с 3D Runtime/Physics. Не блокировать 2D baseline и не вводить абстракции ради гипотетической parity. Критерий: проверенные крупные координаты и заявленные 3D сценарии.

## 5. Координация и проверка

- ROADMAP_SYSTEMS этап 5: Tilemap/World bridge; PHYS-06: tile collision lifecycle; WEB-CONTENT: browser asset source и async lifecycle; NET этапы 7/10: authoritative replication и interest; WORLD-07 — интеграция пространственных кандидатов с Replication. Один владелец реализации каждого механизма.
- Перед началом каждой задачи проверить актуальную master, активные ветки и общие контракты. Ветви независимы, merge последователен и требует отдельного разрешения. Не изменять другие feature-ветки.
- Использовать существующий Engine.Tests без нового постоянного тестового проекта. Целевой Release build Engine.World/Engine.Worlds.csproj и World-тесты; при изменении lifecycle дополнить ECS, restore/serialization, Runtime и dedicated server проверками по затронутому поведению.
- Указывать проверенный SHA, команды, результаты, ограничения окружения и статус только после проверки. Не объявлять Browser/Editor или MMO readiness по результату Linux unit tests.
- WORLD-01 и WORLD-02 интегрированы; WORLD-03 и дальнейшие задачи не реализовывать до отдельного согласования.

## 6. Вне текущего baseline

Шардинг, распределённая симуляция между процессами, MMO-specific zones, универсальная procedural generation, simulation LOD, полноценный редактор больших миров и обязательная 3D parity.
