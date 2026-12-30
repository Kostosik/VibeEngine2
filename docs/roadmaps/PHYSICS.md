# ROADMAP PHYSICS — физическая подсистема VibeEngine2

**Дата формирования:** 20.12.2026.  
**Исходная ревизия master:** `242b7bace8f3301992c440a8971c8699f03d670e`.  
**Статус:** Physics 2D интегрирована в Runtime; Physics 3D представляет низкоуровневую основу без полноценной симуляции. PHYS-01–PHYS-04 интегрированы и проверены в master (PR #16, #23, #30 и #32).\
**Последнее обновление:** 30.12.2026.

Связанные документы: [ROADMAP](README.md), [ROADMAP SYSTEMS](SYSTEMS.md) (этап 2 — Tilemap Collision), [ROADMAP NET](NET.md), [Physics API](../API/Physics.md), [Runtime API](../API/Runtime.md), [Simulations API](../API/Simulations.md), [ECS Transforms](../API/ECS/Transforms.md), [Hosting Server](../API/Hosting-Server.md), [Support Matrix](../SUPPORT_MATRIX.md).

## 1. Цель

Развивать универсальную физическую подсистему для 2D- и 3D-игр: достоверные пространственные запросы, устойчивые тела и контакты, удобное управление персонажами, пригодность для серверной симуляции и предсказуемая стоимость физических шагов.

Godot — ориентир по функциональности (тела, collision shapes, области/триггеры, запросы, кинематическое движение, joints, diagnostics), а не требование воспроизвести архитектуру Node/PhysicsServer. VibeEngine2 сохраняет ECS-композицию и существующий scheduler.

Приоритет получают законченные этапы, проверяемые в headless Linux без Editor, GPU, GUI и ручного участия. Наличие отдельного типа или успешная компиляция не означает готовность физического workflow.

## 2. Границы ответственности

| Подсистема | Ответственность |
|---|---|
| Engine.Physics | Формы, физические компоненты, геометрия и фильтрация, broad/narrow phase, интеграция тел, solver, constraints, запросы и события контактов; механизм кинематического перемещения |
| Engine.ECS | Хранение компонентов, identity и lifecycle сущностей, версии состояния, Transform hierarchy, snapshots |
| Engine.Runtime | Композиция систем, настройки, порядок fixed-систем и синхронизация физических и локальных/world transforms |
| Engine.Simulations | Исполнение последовательных fixed ticks, команд и событий, deterministic state; координация snapshot/restore через существующие механизмы |
| Hosting | Источник времени, запуск/остановка и платформенный lifecycle; сервер не обязан создавать графические сервисы |
| Networking | Доставка команд, admission, identity/authority и репликация; не выполняет физический solver |
| Game | Игровые намерения и правила: урон, прыжки, скорость, stamina, AI, обработка событий, выбор модели движения и правила валидации команд |

Сохранить зависимость Physics от Core/ECS; не вводить зависимость Physics от Networking, Graphics или конкретного Host. Не переписывать работающий solver или объединять 2D/3D в универсальную абстракцию без подтверждённой необходимости. Предпочитать существующие компоненты и внутренние helpers, а новые публичные контракты согласовывать до реализации.

Для текущего 2D Runtime порядок остаётся: TransformHierarchySystem → PhysicsSystem2D → PhysicsTransformSyncSystem → SpatialSyncSystem (с учётом явно заданных зависимостей других систем). Игровые силы/команды применяются перед физикой; обработчики результатов читают согласованные данные после шага. Не менять этот порядок без проверки интеграции.

## 3. Исходное состояние на master

### 3.1. Physics 2D

Реализованы:

- Fixed-point симуляция в `PhysicsSystem2D` (FixedUpdate), static/dynamic/kinematic bodies, линейная и угловая скорость, силы, torque, gravity, damping и sleeping.
- AABB (осевой прямоугольник), Circle, выпуклый Polygon, offset, материалы; collision layers/masks и trigger-фильтрация.
- Broad phase (`SpatialHashBroadPhase`, `BruteForceBroadPhase`), narrow phase, разрешение проникновения и импульсов, трение и упругость, substeps/iterations.
- Collision/Trigger Enter/Stay/Exit, `DistanceJoint2D`, связь с EventBus.
- `PhysicsQuery2D`: Raycast (ближайший hit), OverlapPoint, OverlapBounds, отдельный spatial index с инвалидированием по версиям ECS.
- Регистрация 2D physics компонентов в сериализации, validation, debug visualization, автоматические тесты и CLI-бенчмарки.

Ограничения и риски:

- На исходной master геометрия запросов не полностью согласована с симуляцией по scale, rotated offset и фильтрации OverlapBounds. Это граница PHYS-01.
- Для collision/trigger simulation необходимы PhysicsBody2D + Collider2D + WorldTransform2D; для запросов тело не требуется. Это разные контракты, а не дефект сам по себе.
- Динамические/кинематические тела в стандартной Transform integration должны оставаться корневыми. AABB не превращается в повёрнутый box.
- На исходной ревизии не было общего sweep/shape cast и контроллера движения персонажа. PHYS-03 добавила поступательный ShapeCast; дискретная симуляция по-прежнему не даёт общей гарантии от tunneling динамических тел.
- Есть единственный встроенный тип joint (distance без локальных anchors); готового общего compound collider/shape authoring нет.
- Query index существует отдельно от simulation broad phase. Записи Transform/Collider могут инициировать полную пересборку; общая структура данных не обязательна, её целесообразность надо измерять.
- Fixed-point, стабильная сортировка пар и хеши настроек — основа предсказуемости, но сами по себе не доказывают детерминизм всех сценариев, платформ и restore/rollback. История контактов хранится внутренне, доступен `ResetContactState()`; необходимо определить семантику восстановления.
- Долгие контактные сценарии, большие/плотные сцены, многократное создание и удаление сущностей, быстрое движение и память требуют целевых проверок; не считать эти риски выявленными регрессиями без воспроизведения.

### 3.2. Physics 3D

Есть `PhysicsBody3D`, `Collider3D`, настройки и материалы, fixed-point vectors/quaternions, Sphere/Box/Capsule/Plane shapes, bounds, proxy и `CollisionDetector3D`. Detector поддерживает Sphere–Sphere, Sphere–Box, Sphere–Plane, Box–Plane, Capsule–Plane; остальные сочетания не образуют полноценный набор столкновений.

Отсутствуют интегрированный PhysicsSystem3D, полный 3D broad phase/solver/response, 3D contact pipeline, queries, joints, стандартная Runtime/Transform integration и встроенная сериализация 3D physics компонентов. 3D-код не является готовой игровой физикой. В существующем наборе тестов есть bodies/shapes, но нет полноценного покрытия detector и 3D step.

## 4. Приоритеты и последовательность

- **P0:** корректность существующей физики и воспроизводимые регрессии.
- **P1:** базовые игровые и серверные механизмы, развитие минимальной 3D-симуляции.
- **P2:** расширение форм, constraints, authoring, оптимизация по измерениям.
- **По потребности:** сценарии, требующие конкретного проекта или дополнительных архитектурных решений.

Статусы: `Не начато`, `В работе`, `Реализовано в ветке`, `Интегрировано и проверено`, `Отложено`. «Реализовано в ветке» не означает готовность на master.

Ниже PHYS-05 и последующие — предлагаемые границы независимых задач для отдельного согласования; не разрешение на их реализацию.

| ID | Задача | Приоритет | Зависимости | Статус |
|---|---|---|---|---|
| PHYS-01 | Physics 2D Query Consistency | P0 | Нет | Интегрировано и проверено |
| PHYS-02 | Physics 2D Contact & Lifecycle Reliability | P0 | PHYS-01, WORLD-01 (единый StateRestoreVersion) | Интегрировано и проверено |
| PHYS-03 | Physics 2D Spatial Query & Motion foundation | P1 | PHYS-01, PHYS-02 | Интегрировано и проверено |
| PHYS-04 | Physics 2D Character Movement | P1 | PHYS-03 | Интегрировано и проверено |
| PHYS-05 | Physics Simulation Stability & Performance | P1 | PHYS-01, PHYS-02 | Не начато |
| PHYS-06 | Physics/Tilemap Collision Integration | P1 для tile-based игр | PHYS-01, PHYS-02; согласование ROADMAP_SYSTEMS §5 | Не начато |
| PHYS-07 | Physics 3D Narrow Phase & Geometry | P1 | Нет; локальна 3D-коду | Не начато |
| PHYS-08 | Physics 3D Simulation Foundation | P1 | PHYS-07 | Не начато |
| PHYS-09 | Physics 3D Queries & Runtime Integration | P1 | PHYS-08; согласование общих Runtime/Transform контрактов | Не начато |
| PHYS-10 | Physics 3D Character Movement | P2 | PHYS-09 | Не начато |
| PHYS-11 | Physics API, Shapes, Constraints & Authoring extensions | P2/по потребности | Проверенная 2D/3D основа | Не начато |

Рекомендуемый ближайший порядок (PHYS-01–PHYS-04 завершены): отдельное согласование и проектирование PHYS-05 с приоритетной оценкой стоимости пересборки query index при последовательном перемещении персонажей. PHYS-06 вести после соответствующих зависимостей; PHYS-07 можно проектировать независимо от 2D и NET. При конфликте общих файлов/контрактов задачи выполняются последовательно.

## 5. Содержание и критерии готовности задач

### PHYS-01 — Physics 2D Query Consistency

Согласовать Collider proxy construction для симуляции и запросов: форма, scale, rotated offset, position/bounds, enabled; одинаковый one-sided query layer filter для всех трёх запросов (без изменения взаимной collision mask симуляции). Не менять публичное API, наличие обязательного тела для симуляции, устройство ECS или стратегию broad phase.

**Критерий:** Raycast/OverlapPoint/OverlapBounds используют согласованную геометрию и фильтрацию, исключают нулевой scale и формы, вырожденные из-за точности Fixed32, до восстановления корректной геометрии, не модифицируют исходный collider, сохраняют query-only сценарий. Регрессии проверяют формы, отрицательные/нулевые масштабы, rotated offset, layer/mask, triggers.

**Фактический статус: интегрировано и проверено 20.12.2026.** [PR #16](https://github.com/Kostosik/VibeEngine2/pull/16), ветка [feature/phys-01-query-consistency](https://github.com/Kostosik/VibeEngine2/tree/feature/phys-01-query-consistency).

- Первоначальная реализация: [7ab2b37](https://github.com/Kostosik/VibeEngine2/commit/7ab2b3775ac27e54d245e0fb8ba7ab7ea2d24683); 130/130 целевых тестов, 12 новых регрессий.
- Исправление по ревью: [7cef095](https://github.com/Kostosik/VibeEngine2/commit/7cef09569a33c9bc9a5e079e373738f2fb162022); AABB/Circle/Polygon, вырожденные при малом ненулевом масштабе, исключаются из запросов и симуляции до восстановления корректной геометрии. Добавлены три регрессионных сценария, все три воспроизвели ошибку до исправления.
- База интеграции: `be81823638e874b7c0921adf47327928428e8f9d` (master с NET-01). Проверенный HEAD PR: [4b8e3ec7898c1129f220ef32c92d680fcc58eb64](https://github.com/Kostosik/VibeEngine2/commit/4b8e3ec7898c1129f220ef32c92d680fcc58eb64). Merge в master: [00fec60548edc3b82fbdd8fdee1e7063f149ef3b](https://github.com/Kostosik/VibeEngine2/commit/00fec60548edc3b82fbdd8fdee1e7063f149ef3b). Дерево обоих коммитов `42d39d739196aeb21f819c3f30b8115bb0753fda` идентично локально протестированной интеграционной ревизии.
- Debian 13 Linux x64, .NET SDK 8.0.428, Release: сборка Engine.Physics успешна (0 ошибок, 2 предупреждения CS8602 в неизменённых ECS-файлах); целевые тесты Physics, TransformRuntimeIntegrationTests, DedicatedServerGameIntegrationTests и PhysicsValidatorTests — **133/133 успешно**, 0 failed, 0 skipped, включая 15 новых сценариев. После merge повторный запуск того же фильтра на неизменном дереве master с `--no-build --no-restore`: **133/133 успешно**. Имеющиеся предупреждения CS0618 по Networking и VSTest не блокируют выполнение. Полный набор тестов и браузерный/визуальный запуск не проверялись.
- В PR изменено 8 файлов (6 Physics 2D, 1 тестовый файл и Physics API). Конфликтов с master и пересечений файлов NET-01 не обнаружено. Публичный API и зависимости сохранены.
- Исторический предварительный замер на первоначальной реализации: для 5000 colliders Raycast 0,045 → 0,043 мс, пересборка индекса 0,139 → 0,155 мс; один контрольный замер, не гарантия производительности. На объединённой ревизии бенчмарки повторно не запускались.

### PHYS-02 — Physics 2D Contact & Lifecycle Reliability

- Проверить появление/сохранение/завершение контактов при создании/удалении сущностей, смене shape/layer/mask/trigger/enabled и повторном использовании EntityId с новой generation; уточнить семантику контакта в пределах substeps.
- Проверить пробуждение sleeping bodies при движении/удалении опоры и изменении окружения, а также корректность временных списков и ECS query invalidation.
- Уточнить контракт сброса/восстановления физического состояния при world restore, смене сцены и остановке симуляции. Не добавлять полноценный rollback framework; согласовать изменения общих механизмов с ответственными за ECS/Simulation.
- Сохранить существующие EventBus и phase semantics, исправлять воспроизводимые проблемы.

**Критерий:** нет stale contacts, ссылок на уничтоженные сущности и ошибочных query results после lifecycle transitions; документирован контракт contact events при reset/restore; тесты проверяют выбранную семантику событий и ресурсы в headless режиме.

**Фактический статус: интегрировано и проверено 21.12.2026.** [PR #23](https://github.com/Kostosik/VibeEngine2/pull/23), ветка [feature/phys-02-contact-lifecycle-reliability](https://github.com/Kostosik/VibeEngine2/tree/feature/phys-02-contact-lifecycle-reliability).

- Надёжность Enter/Stay/Exit при изменении компонентов, типов контактов и generation сущностей; события отражают итог fixed-step, не все промежуточные подшаги. Sleeping dynamic bodies пробуждаются при изменении или потере опоры, включая временное отсутствие transform. Reset/restore и завершение Runtime инвалидируют производное контактное состояние; query index перестраивается после restore.
- Совместимость с [WORLD-01 (PR #21)](https://github.com/Kostosik/VibeEngine2/pull/21): используется единый `World.StateRestoreVersion`. Engine.ECS/World.cs и Engine.World не изменены относительно master; архитектура, порядок fixed-систем и зависимости сохранены. В PR 9 файлов (Physics, Runtime, тесты, документация Physics/ECS).
- База интеграции: `ee6b12a0d0d34faabd7ed14d48d57da39f424d0f` (master с WORLD-01 и исправлением тестового контракта Editor). Проверенный HEAD PR: [a766ab51512ff3db094a0beb3c1be446e24061f8](https://github.com/Kostosik/VibeEngine2/commit/a766ab51512ff3db094a0beb3c1be446e24061f8). Merge в master: [4ec2f53b87380a06b4a9b3c214c0147f27e31de5](https://github.com/Kostosik/VibeEngine2/commit/4ec2f53b87380a06b4a9b3c214c0147f27e31de5). Дерево обоих коммитов `a6acca4dc94bb6cad4dab71b8cd2552a56feae53` совпадает с локально протестированным.
- Debian 13 Linux x64, .NET SDK 8.0.428, Release: Engine.Tests и зависимости собраны (без ошибок; существующие предупреждения CS8602, CS0618). Целевые тесты Physics, ECS, World, Runtime, Simulations, Serialization, PhysicsValidatorTests: **360/360 успешно**, 0 failed, 0 skipped. После merge тот же фильтр и проверенное неизменное дерево master с `--no-build --no-restore`: **360/360 успешно**. Один тест `BinaryFileSerializerTests.Save_WhenReplacingLockedFileFails_PreservesOriginalAndRemovesTemporaryFile` заранее исключён: ошибка воспроизводится на baseline Linux. Полный Windows/GUI/WASM suite не запускался; GitHub Actions не вернул результатов проверок для PR. Последующие интеграции не входят в проверенный SHA.
- Оптимизация: пропуск обхода потерянных контактов при отсутствии sleeping dynamic bodies (включая проверку тел без transform/collider), обмен переиспользуемых словарей истории вместо копирования, пропуск нулевого damping. Без изменения solver или новых абстракций.
- Производительность: диагностические парные Release-замеры CPU-времени на одной CPU, 90 warm-up ticks для каждой версии, 16 пар по 6 ticks, одинаковые зависимости, один процесс с изолированными AssemblyLoadContext, повтор с обратным порядком. Медиана попарных отношений времени PHYS-02/master: sparse 5000 тел **+9,0% / +0,8%**; dense 3811 контактов **+0,9% / +9,2%**; 1000 sleeping dynamic + 1000 static supports **+2,5% / +14,0%**; 1000 awake dynamic + 1000 static supports **+4,0% / +12,6%**. Один повтор sleeping дал суммарное время около +17%, третий замер (24 пары) — +2,6% по медиане, +3,4% по сумме. Устойчивое превышение контрольного порога +15% не воспроизведено; в стабильных сценах существенного дополнительного allocation не обнаружено. Это ограниченные облачные workloads с вариативностью результатов, не гарантия production performance; диагностический harness не входит в PR. Системное профилирование и воспроизводимый benchmark suite — PHYS-05.
- Оставшиеся ограничения: Exit может содержать идентификатор уже уничтоженной сущности и последний manifold; перед обращением к ECS необходимо проверить актуальность entity/components. Restore/reset инвалидирует историю, но не внешнюю очередь EventBus и не воспроизводит solver state; выполняется на безопасной границе симуляции. Нет гарантий обнаружения контактов, существовавших только внутри substeps, CCD или полноценного rollback/replay. Motion API и управляемое кинематическое движение выделены в самостоятельные этапы PHYS-03 и PHYS-04; оба интегрированы. Подробные контракты: [Physics API](../API/Physics.md), [ECS State and Snapshots](../API/ECS/State-and-Snapshots.md).

### PHYS-03 — Physics 2D Spatial Query & Motion foundation

- Определить минимальный sweep/shape cast или иной проверяемый механизм непрерывного кинематического перемещения на существующих формах и фильтрах, включая начальное пересечение, ближайшее препятствие, нормаль и допустимую долю перемещения.
- Рассмотреть исключение self entity, повторяемый выбор hit при равенстве дистанций и безопасные пределы запросов. Не дублировать геометрию/фильтрацию PHYS-01.
- Не объявлять этим решённой continuous collision detection для всех динамических тел; CCD для динамики — отдельная задача при наличии воспроизводимых сценариев.

**Критерий:** проверяемое перемещение к тонкой стене, касание, старт внутри препятствия, фильтрация триггеров/слоёв и отсутствие ошибки при нулевом движении; задокументированы пары форм и ограничения.

**Фактический статус: интегрировано и проверено 22.12.2026.** [PR #30](https://github.com/Kostosik/VibeEngine2/pull/30), ветка [feature/phys-03-spatial-query-motion](https://github.com/Kostosik/VibeEngine2/tree/feature/phys-03-spatial-query-motion).

- Реализован `PhysicsQuery2D.ShapeCast`: все девять направленных сочетаний AABB/Circle/выпуклый Polygon, непрерывный перенос без дискретных подшагов, ближайшая цель, нормаль, консервативные `SafeFraction`/`SafeTranslation`, обработка начального проникновения/касания и нулевого движения, фильтрация слоёв/триггеров и self exclusion по полному EntityId. Используются расширенная целочисленная арифметика и точность момента контакта Q48; при совпадении времени выбор стабилен по EntityId. Для длинных запросов ограничено число ячеек индекса; доступен проход по proxy с проверкой bounds и непрерывным AABB-отсевом.
- Совместимость PHYS-01, PHYS-02 и WORLD-01: используются существующие proxy, фильтрация и `StateRestoreVersion`; solver, ECS, World, Runtime и порядки fixed-систем не изменены относительно базы. В PR только 8 файлов Physics, тестов, PhysicsQuery2DBenchmark и Physics API. Изменения master в CORE-05 учтены в проверенной интеграции.
- Исходный коммит реализации [a74dfe4](https://github.com/Kostosik/VibeEngine2/commit/a74dfe4cbe06e80c3ebf5880dc34f189e2235eb3). База интеграции master: `23f42294b27fff9d9cfebd7f44b8dd57bca3199e` (CORE-05). Проверенный HEAD PR: [e3390fc355bb606ee42dc61ced47c5e192ece831](https://github.com/Kostosik/VibeEngine2/commit/e3390fc355bb606ee42dc61ced47c5e192ece831). Merge в master: [875a351f06fa0fadbfc52be4397fc035fd54cc79](https://github.com/Kostosik/VibeEngine2/commit/875a351f06fa0fadbfc52be4397fc035fd54cc79). Дерево `80cc6f801a8889ec425b936220b855571843df8b` совпадает с локально протестированным; GitHub compare HEAD PR → merge не содержит различий файлов.
- Debian 13 Linux x64, .NET SDK 8.0.428, Release: Engine.Tests и зависимости собраны без ошибок; Engine.Benchmarks успешно (0 ошибок, 0 предупреждений в целевой сборке). Регрессии Physics, ECS, Core (включая отдельные namespaces), World, Runtime, Simulations/Replays: **941/941 до merge и 941/941 после merge** (`--no-build --no-restore` по неизменному проверенному дереву); 0 failed, 0 skipped; в том числе 33/33 новых ShapeCast-тестов. GitHub Actions/commit statuses на момент merge не возвращали запусков/проверок; результаты относятся к целевому Linux-прогону, не ко всей матрице платформ.
- Производительность: три парных прогретых Release-прогона относительно базы интеграции, одинаковые нагрузки, DOTNET_TieredCompilation=0; 20 сценариев Raycast/Overlap (9 samples × 500 calls) и 25 сценариев PhysicsSystem (15 samples). На 5000 коллайдерах Raycast 21,578 → 23,453 мкс (+8,7%), OverlapPoint 0,282 → 0,232 мкс (−17,7%); SpatialHash на 5000 тел 27,484 → 26,014 мс/step (−5,3%). Максимальное увеличение медианы в сравнении — +13,8% для запросов и +10,2% для физического шага; устойчивой регрессии выше 15% в измеренных сценах не выявлено. На 5000 коллайдерах короткий ShapeCast ≈ 4 мкс, длинный диагональный ≈ 2,161 мс; 0 B/call в измеренном прогретом workload. Это не универсальные гарантии задержки/аллокаций.
- Оставшиеся ограничения: только поступательное движение фиксированной формы/ориентации относительно целей в текущих позициях; корректные, представимые Fixed32 bounds, вырожденная мировая геометрия может быть отклонена. Нет автоматической депенетрации, sliding, step-up, углового sweep, Character Controller и динамического CCD; экземпляр query не предназначен для одновременного вызова потоками. Большие области могут требовать линейного обхода proxy; состояние целей может измениться после запроса. PHYS-04, Navigation и Physics 3D не изменены. Подробный контракт: [Physics API](../API/Physics.md#shapecast-непрерывное-кинематическое-перемещение).

### PHYS-04 — Physics 2D Character Movement

- Предоставить общий механизм управляемого кинематического движения с остановкой/скольжением по препятствиям и результатом контакта, используя PHYS-03.
- Проверить свободное top-down движение, диагональ, углы, последовательные столкновения и исключение собственного collider; grounded/floor logic — по отдельно согласованному платформенному сценарию.
- Скорость, input, управление игровым персонажем, pathfinding, «умный поворот» по клеткам и правила игры остаются Game. Избегать обязательной Character ECS-системы, если достаточно composable motion API.

**Критерий:** одинаковый fixed-step сценарий в headless и локальной игре, устойчивое движение вдоль стен/в углах без проникновения и зависания в проверенных случаях; не требуется Graphics/Input/Networking.

**Фактический статус: интегрировано и проверено 30.12.2026.** [PR #32](https://github.com/Kostosik/VibeEngine2/pull/32), ветка [feature/phys-04-character-movement](https://github.com/Kostosik/VibeEngine2/tree/feature/phys-04-character-movement).

- Реализован `PhysicsMotion2D.Resolve`: read-only разрешение поступательного кинематического движения с остановкой или ограниченным итерационным скольжением, результатом переноса и контактов (`PhysicsMotionResult2D`), без обязательного PhysicsBody2D или Character ECS-компонента. Используются PHYS-03, существующая фильтрация, self exclusion по полному EntityId и `StateRestoreVersion`; выбор и проекция движения выполняются в целочисленной арифметике. Применение результата к ECS, скорость и правила движения остаются ответственностью вызывающей системы. Публичный контракт ShapeCast сохранён.
- Исправления по ревью: чисто касательные попадания, в том числе стыки соседних коллайдеров, не блокируют Resolve; для проекции остатка используются точные направления нормалей, сохраняются ограничения ранее встреченных поверхностей в пределах вызова. Безопасный перенос подтверждается непрерывным sweep; бюджет итераций ограничен.
- База интеграции master: `049f369d43c9f6d314d859efe8d588419dc1237c`. Проверенный HEAD PR: [e369658405f991853bfca36633a6f72ca31cc3c7](https://github.com/Kostosik/VibeEngine2/commit/e369658405f991853bfca36633a6f72ca31cc3c7). Merge в master: [e801d67d83548fb119a85af4217838c2f84cbf3b](https://github.com/Kostosik/VibeEngine2/commit/e801d67d83548fb119a85af4217838c2f84cbf3b). Дерево `2924197c98e41d5a7351f6a12395befefcae4561` совпадает с локально протестированным и с деревом HEAD PR; GitHub compare не содержит различий файлов. PR содержит 8 файлов Physics, тестов, benchmark и Physics API; конфликты с master отсутствовали.
- Linux x64, .NET SDK 8.0.428, Release: `Engine.Tests` собран успешно; целевые регрессии Physics/ECS/Core/World/Runtime/Simulations и связанных механизмов — **1065/1065 до merge и 1065/1065 после merge**, 0 failed, 0 skipped. Повторный запуск выполнен с `--no-build --no-restore` после подтверждения идентичности дерева. Ранее на том же дереве: 38/38 целевых тестов PHYS-04, проверка 178 углов скольжения и независимый seeded oracle на 7813 сценариях AABB/Circle без выявленных пропусков, небезопасного перемещения, ложных остановок или недетерминированных результатов. Результаты CI GitHub Actions не были доступны; полный набор тестов, сквозной Desktop/Browser и межплатформенный детерминизм отдельно не подтверждены.
- Сравнительные Release-замеры на том же дереве не выявили существенной регрессии в проверенных workloads (максимальное отличие в парных замерах: Motion +6,14%, ShapeCast +3,44%). При 5000 статических коллайдерах прогретые запросы — 0 B/call, скольжение порядка 2,53 мкс/call. Отдельная headless нагрузка последовательного перемещения 100 персонажей при 1000/5000 статических коллайдерах показала примерно **43/207 мс на тик**, 0 B/tick; это стоимость существующей полной пересборки spatial query index после записи WorldTransform2D, а не гарантия достаточного серверного tick budget. Приоритет исследования и оптимизации — PHYS-05. Сравнивать только эквивалентные workloads на одинаковом окружении.
- Оставшиеся ограничения: цели рассматриваются в текущих позициях, результат не резервирует пространство и не гарантирует безопасность при последующем перемещении целей; пакет независимых read-only запросов не эквивалентен последовательному применению движений. Начальное проникновение возвращается как отдельная причина остановки, автоматической депенетрации нет. Точность Fixed32, узкие углы и лимит итераций могут привести к консервативной остановке. Нет общей гарантии безопасности относительно движущихся целей, grounded/floor, step-up, moving platforms, динамического CCD или Navigation; экземпляр query не предназначен для параллельного вызова. Resolve не создаёт solver contacts/EventBus-события и не изменяет World; двойная интеграция движения не допускается. Подробный контракт: [Physics API](../API/Physics.md#physicsmotion2d-управляемое-движение-с-остановкой-и-скольжением).

### PHYS-05 — Physics Simulation Stability & Performance

- Собрать reproducible Release workloads: sparse/dense bodies, опоры и stacks, sleep/wake, joints, быстрые тела, повторяемые ticks, несколько миров, массовый spawn/despawn.
- Проверить порядок пар/событий, целевые state hashes и restore/replay; формализовать область доказанных гарантий, а не обещать общую cross-platform детерминированность.
- Измерить step cost, allocations/GC, максимальные размеры временных коллекций; исследовать large bounds/spatial hash cells, rebuild query index и повторный narrow phase. Оптимизировать только на основании результатов, с тестами эквивалентности.
- Согласовать измеримый бюджет по workload, fixed tick rate и headroom; не использовать случайный абсолютный timeout облачной машины как единственную проверку производительности.

**Критерий:** зафиксированы параметры и baseline, нет необъяснённых утечек/неограниченного роста временного состояния при выбранных повторяемых нагрузках; существенные регрессии измерены и объяснены, критические воспроизводимые проблемы вынесены в отдельные задачи.

### PHYS-06 — Physics/Tilemap Collision Integration

Единственный владелец реализации Tilemap/grid collision bridge — PHYS-06. [ROADMAP_SYSTEMS, этап 2](SYSTEMS.md#5-этап-2-2d-physics-и-tilemap-collision) сохраняет направление и ссылку на эту задачу.

- Определить независимый от игры контракт collision source: tile IDs/layers, collision shape, layer/mask и material.
- Реализовать генерацию static collision geometry; оценить объединение соседних совместимых клеток/контуров при доказанной пользе, избегая отдельного PhysicsBody/Collider на каждый tile без необходимости.
- Обновлять геометрию локально при изменении tile data, без полной пересборки карты при каждой правке.
- Зафиксировать связь tile source и сгенерированных collider entities, lifecycle, ownership, unload/cleanup; не смешивать их с сущностями Game.
- Проверить взаимодействие с Transform hierarchy, PhysicsSystem2D, collision layers/masks, triggers и spatial index.
- Editor preview/diagnostics и chunk integration выполнять отдельно по согласованию с соответствующими направлениями; не превращать Editor в игровой runtime.
- Проверить статическую карту, частично разрушаемую карту и частые tile updates. Правила разрушения, урона, взрывов и добычи блоков остаются в Game.

**Критерий:** игра может подключить общий Tilemap/grid collision bridge; статическая карта и локальные изменения корректно отражаются в симуляции/запросах, удаление карты освобождает коллайдеры. Engine отвечает только за перевод collision source в физические shapes и их lifecycle. Проверки headless не требуют tilemap rendering.

### PHYS-07 — Physics 3D Narrow Phase & Geometry

- Проверить существующий CollisionDetector3D, tolerances fixed-point, нормали, penetration, contact points, offset/rotation/scale и bounds. Добавить целевые тесты существующих пар, перестановки аргументов и вырожденных/граничных случаев.
- Определить матрицу поддержанных shape pairs для минимального игрового 3D, явно отличать unsupported pair от доказанного отсутствия контакта в документации. Приоритет дополнения — пары, необходимые для базовых тел и персонажей (например, Box–Box, Capsule–Box, Capsule–Capsule), после выбора алгоритмов и численных гарантий.
- Не внедрять ECS runtime step или общий API 2D/3D в этой задаче.

**Критерий:** заявленная матрица пар покрыта тестами геометрии, ориентаций, симметрии и контактных данных; неподдерживаемая геометрия задокументирована, новая 3D-система ещё не объявляется готовой.

### PHYS-08 — Physics 3D Simulation Foundation

- Реализовать минимальный самостоятельный fixed step над существующими 3D-компонентами; выбрать broad phase с отдельной обработкой бесконечных planes, narrow phase из PHYS-07, integrate/solve/response и contact events.
- Согласовать обработку масс/инерции, линейных/угловых скоростей, нормалей, sleeping, restitution/friction и ограничения численного диапазона. Сначала простые устойчивые сценарии, затем усложнение по результатам.
- Не требовать Render/Editor/Host, не добавлять joints и сложные concave/mesh colliders на первом шаге.

**Критерий:** статические, динамические и кинематические тела, падение, устойчивый resting contact, столкновение/отскок и trigger behavior работают на согласованном наборе форм в headless тестах; порядок шага, ограничения и настройки задокументированы.

### PHYS-09 — Physics 3D Queries & Runtime Integration

- Реализовать raycast/overlap на согласованной геометрии, filters и пространственном индексе 3D; дополнительные motion queries добавлять по подтверждённой потребности.
- Согласовать регистрацию и порядок 3D fixed systems, Transform hierarchy/world/local synchronization, настройку Runtime и opt-in/выбор используемой размерности, не ухудшая 2D workflow.
- Предусмотреть сериализацию и validation 3D-компонентов через существующие механизмы, совместимость с общими задачами 3D Runtime/Serialization ROADMAP.
- Проверить Dedicated Server и повторное создание/остановку Runtime; Editor/визуальная диагностика не блокируют headless основу.

**Критерий:** без ручного запуска демонстрационных систем можно выполнить поддерживаемый 3D fixed-step и запрос в стандартном Runtime; корректны трансформации, lifecycle и serialization round-trip, нет регрессий 2D.

### PHYS-10 — Physics 3D Character Movement

После базовой 3D-симуляции и запросов спроектировать motion API для Capsule/других согласованных shapes: sweep, sliding по стенам, ground/slope, движение по опорам; step-up и другие расширения только по конкретным сценариям.

**Критерий:** headless тесты пола, наклонной поверхности, стены, угла, потолка и фильтров; игровая камера/input/правила прыжка не входят в физический механизм.

### PHYS-11 — Расширения

Выбирать отдельные задачи по нуждам проектов: CCD конкретных типов тел, дополнительные joints/anchors, compound shapes, concave/static mesh, расширенная диагностика и authoring. GPU/Editor workflow — отдельно, после автоматического подтверждения соответствующего физического механизма.

**Критерий:** заранее определены use case, API, ограничения и измеримые тесты; нет фиктивной parity 2D/3D или переписывания ради реализации всех возможностей Godot.

## 6. Dedicated Server и Listen Server

- Оба режима должны использовать одинаковые авторитетные physics components, settings, fixed step и игровые системы. Dedicated Server — отдельный headless Host; Listen Server совмещает тот же серверный контур с локальной презентацией.
- Не связывать физику с FPS рендера, input devices или сетевыми callbacks. Входящие игровые намерения поступают через согласованный command ingress; изменения World выполняются в контролируемых фазах Simulation.
- Реплицировать согласованное игровое состояние и необходимые идентификаторы/transform/velocity там, где это требуется выбранной моделью. Не сериализовать внутренние collider proxies, hash cells или временные solver buffers как сетевое API.
- Авторитетная симуляция не требует обязательной битовой идентичности с каждым клиентом. Prediction/reconciliation, lockstep и rollback — отдельные модели; физика должна явно описывать поддержку сохранения/восстановления своего значимого состояния, не реализуя сетевую политику.
- Проверять fixed tick step независимо от frame rate, изоляцию нескольких World, повторное создание/остановку headless Runtime и воспроизводимые результаты. Сквозной Listen Server сценарий согласовать с ROADMAP_NET, не считать графический запуск проверенным без выполнения.

## 7. Автоматическое тестирование и диагностика

Базовая среда: Linux x64, .NET 8 (предыдущие целевые проверки выполнены на Debian 13, SDK 8.0.428). Использовать существующие `Engine.Tests` и `Engine.Benchmarks`; не создавать новый проект тестов для каждой задачи.

Минимальные команды (из корня репозитория, адаптировать фильтр под конкретную задачу):

~~~bash
dotnet build Engine.Physics/Engine.Physics.csproj -c Release
dotnet test Engine.Tests/Engine.Tests.csproj -c Release --filter 'FullyQualifiedName~Engine.Tests.Physics'
# Если изменены runtime/lifecycle/validation/restore:
dotnet test Engine.Tests/Engine.Tests.csproj -c Release --filter 'FullyQualifiedName~Engine.Tests.Runtime.TransformRuntimeIntegrationTests|FullyQualifiedName~Engine.Tests.Runtime.DedicatedServerGameIntegrationTests|FullyQualifiedName~PhysicsValidatorTests|FullyQualifiedName~Engine.Tests.Simulations'
# Для измерения изменений в запросах или симуляции:
dotnet run --project Engine.Benchmarks/Engine.Benchmarks.csproj -c Release -- --benchmark physics-queries
dotnet run --project Engine.Benchmarks/Engine.Benchmarks.csproj -c Release -- --benchmark physics-system
~~~

При необходимости использовать существующие physics-broadphase, physics-narrowphase и physics-solver benchmarks. Проверять изменённое поведение, а не дублировать покрытие всех форм в каждом тесте; измерять Release в одинаковых условиях. Фиксировать SHA, команды, результаты, ограничения окружения. Для Browser WASM отдельно проверять workload и фактическое выполнение, если изменилось платформенное поведение; успешный Linux тест не подтверждает Browser/Windows Editor.

Общий критерий готовности: выполнены функциональные критерии задачи, API/архитектура согласованы, целевые тесты прошли, значимые performance-регрессии проверены, документация актуализирована с разрешения, есть ревью и подтверждение совместимости с актуальной master перед последовательной интеграцией.

## 8. Параллельная разработка

При старте PHYS-01 параллельно велись NET-01, WEB-UI-01, WEB-UI-02 и WEB-CONTENT-01. Пересечения файлов PHYS-01 с этими задачами при подготовке не обнаружены. NET-01 и PHYS-01 интегрированы в master; совместимость их изменений проверена на объединённой ревизии PHYS-01. Перед началом следующих задач заново проверить актуальные ветки.

| Направление | Граница |
|---|---|
| NET-01 | Admission/peer lifecycle не требует изменения Physics. Будущие ingress/replication/snapshot/rollback задачи согласовывать по фазам и значимому состоянию |
| WEB UI/Content | Чистые Physics задачи не требуют UI, WASM font/content или Browser Host изменений |
| Core/ECS/Runtime | Любые изменения общего Scheduler, Transform, entity lifecycle, versioning, reset/restore и Runtime composition предварительно согласовывать |
| ROADMAP SYSTEMS | Tilemap collision выполняется единым PHYS-06/связанным заданием, не дублировать |
| 3D Runtime/Editor | Runtime integration, serialization, authoring — согласовать с общим 3D roadmap, не начинать GUI работу как часть headless задач |

Каждая независимая задача — ветка `feature/phys-XX-description` от актуальной master, с заранее определённым набором файлов. Сначала проверить другие ветки и совместимость контрактов, затем получить соответствующее разрешение. Интеграцию выполнять последовательно; статус здесь обновлять только после проверки GitHub и тестов.

## 9. Ближайшее действие

1. PHYS-01: ревью, исправление, интеграция и регрессионные проверки завершены (PR #16).
2. PHYS-02: интеграция, проверка совместимости WORLD-01 и регрессии завершены (PR #23).
3. PHYS-03: интеграция, проверка совместимости CORE-05, регрессии и сравнительные замеры завершены (PR #30).
4. PHYS-04: интеграция, повторное ревью скольжения и детерминированности, целевая Release-сборка и регрессии до/после merge завершены (PR #32).
5. PHYS-05 — следующий рекомендуемый этап, не начат; отдельное согласование проектирования и реализации. Приоритет — измеримая стоимость query index при массовом кинематическом движении на Dedicated Server.
6. При наличии отдельного исполнителя рассмотреть независимый PHYS-07 (только 3D geometry/detector), не меняя общие контракты параллельно.

## 10. Вне текущего плана

Обязательная замена физического backend, универсальная 2D/3D иерархия типов, полная parity Godot, сетевой middleware, игровые контроллеры конкретных жанров, сложные soft bodies/fluids/destruction, полноценный визуальный редактор физики. Расширения инициируются реальными требованиями и отдельными задачами.
