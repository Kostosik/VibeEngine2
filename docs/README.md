# Документация VibeEngine2

Единая точка входа в документацию движка. Этот индекс описывает назначение документов, а не дублирует контракты, статусы реализации или результаты проверок.

## С чего начать

| Задача | Документ |
|---|---|
| Понять устройство движка | [Общая архитектура](ENGINE.md) |
| Использовать публичный API | [Справочник API](API/README.md) |
| Найти проект, тип или зависимость | [PROJECT_INDEX](PROJECT_INDEX.md) |
| Уточнить поддержку сценария или ограничения | [SUPPORT_MATRIX](SUPPORT_MATRIX.md) |
| Решить проблему создания, сборки или запуска | [Troubleshooting](TROUBLESHOOTING.md) |
| Выбрать направление дальнейшей разработки | [Стратегия](strategy/ENGINE_DEVELOPMENT_PLAN.md), [общий ROADMAP](roadmaps/README.md) |

## Архитектура

- [ENGINE](ENGINE.md) — общие принципы, подсистемы и границы ответственности.
- [Graphics](architecture/GRAPHICS.md) — графическая архитектура, pipeline, Render Graph и ресурсы.
- [Networking](architecture/NETWORKING.md) — сетевая архитектура, transport, authority и интеграция.
- [Network Connection Lifecycle](architecture/NETWORK_CONNECTION_LIFECYCLE.md) — жизненный цикл транспортных соединений.

## API и практические руководства

- [API Reference](API/README.md) — подробный индекс публичных контрактов и примеров по подсистемам.
- [ECS API](API/ECS/README.md) — отдельный индекс ECS, компонентов, запросов, команд и состояния.
- [AI Guide](guides/AI.md) — практическая интеграция AI в игру.
- [Editor UI Authoring](editor/UI-Authoring.md) — внутренняя инфраструктура редактора, не публичный игровой API.

## Развитие движка

[Стратегия развития](strategy/ENGINE_DEVELOPMENT_PLAN.md) определяет долгосрочные направления. [Общий ROADMAP](roadmaps/README.md) координирует приоритеты и зависимости. Подробные задачи, критерии и статусы ведутся в профильных планах:

| ROADMAP | Направление |
|---|---|
| [CORE](roadmaps/CORE.md) | Общие фундаментальные механизмы |
| [NET](roadmaps/NET.md) | Networking и multiplayer |
| [PHYSICS](roadmaps/PHYSICS.md) | Физическая система |
| [WORLD](roadmaps/WORLD.md) | Пространственный мир и chunks |
| [WEB](roadmaps/WEB.md) | Браузерная платформа |
| [SYSTEMS](roadmaps/SYSTEMS.md) | Общие системы и межсистемные интеграции |
| [EDITOR_DESIGN](roadmaps/EDITOR_DESIGN.md) | Дизайн и взаимодействие с редактором |
| [NAVIGATION](roadmaps/NAVIGATION.md) | Навигация и поиск пути |
| [AUDIO](roadmaps/AUDIO.md) | Аудиосистема |
| [CONTENT](roadmaps/CONTENT.md) | Content Pipeline и ресурсы |
| [DOCUMENTATION](roadmaps/DOCUMENTATION.md) | Временный план реорганизации документации |

## Исторические материалы

Эти документы фиксируют результаты и контекст на указанные в них даты и ревизии. Они не заменяют актуальные контракты или статусы поддержки.

### Аудиты

- [Общая архитектура](audits/00-ARCHITECTURE.md)
- [Editor](audits/01-EDITOR.md)
- [Content Pipeline](audits/02-CONTENT-PIPELINE.md)
- [Scene и World](audits/03-SCENE-AND-WORLD.md)
- [Runtime](audits/04-RUNTIME.md)
- [2D Engine](audits/05-2D-ENGINE.md)
- [3D Engine](audits/06-3D-ENGINE.md)
- [Developer Tools](audits/07-DEVELOPER-TOOLS.md)
- [Build и Platforms](audits/08-BUILD-AND-PLATFORMS.md)

### Отчёты и исследования

- [Readiness Report](reports/READINESS_REPORT.md) — исторические сведения о CI, интеграционном сценарии и Editor Session.
- [Support Matrix History](reports/SUPPORT_MATRIX_HISTORY.md) — исторические таблицы аудитов и платформенных проверок.
- [Graphics Verification History](reports/GRAPHICS_VERIFICATION_HISTORY.md) — исторические результаты проверок Render Graph и sRGB.
- [Network Transport Evaluation](architecture/NETWORK_TRANSPORT_EVALUATION.md) — исследование транспортных вариантов и контекст решений от 17.12.2026.

## Правила навигации и актуализации

- Этот индекс отвечает за поиск документов; PROJECT_INDEX — за поиск реализации.
- API Reference и специализированные ROADMAP сохраняют собственные подробные индексы и статусы.
- При изменении документа обновлять ссылки и индекс, если изменились путь или назначение.
- Исторические результаты не выдавать за новую проверку реализации.
- Правила работы с репозиторием: [AGENTS.md](../AGENTS.md).
