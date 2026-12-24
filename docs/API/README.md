# VibeEngine2 — API Reference

Практическая документация публичного API движка, организованная по подсистемам.

Каждая подсистема описывается в отдельном Markdown-файле. Документация актуализируется последовательно: перед подготовкой очередного файла проверяются исходники соответствующего проекта, публичные типы, сигнатуры, зависимости и примеры использования.

## Готовые документы

| Подсистема | Документ | Содержание |
|---|---|---|
| Engine.Core | [Core.md](Core.md) | Игровой цикл, время, системный планировщик, команды, события, ресурсы, детерминизм, Replay, диагностика и базовые коллекции |
| Engine.Core.Math | [Math.md](Math.md) | Векторы, кватернионы, матрицы, геометрические примитивы 2D/3D и fixed-point математика |
| Engine.Runtime | [Runtime.md](Runtime.md) | Состав Runtime, встроенные системы, жизненный цикл, EngineGame, Runtime Services и необязательный SceneManager |
| Engine.Tooling | [Tooling.md](Tooling.md) | Validation, profiling, debug console, entity inspection и debug visualization |
| Engine.Simulations | [Simulations.md](Simulations.md) | Simulation lifecycle, deterministic state, lockstep, network lockstep и ECS rollback snapshots |
| Engine.UI | [UI.md](UI.md) | Виджеты, layout, rendering, input routing, focus, screens, UI Assets и actions |
| Desktop Hosting | [Hosting-Desktop.md](Hosting-Desktop.md) | Практический desktop entry point, EngineGame/IApplication lifecycle, backend registries, состав сервисов и владение ресурсами |
| Dedicated Server Hosting | [Hosting-Server.md](Hosting-Server.md) | Запуск headless-игры, Content Pipeline, настройки серверного цикла, Runtime Services, владение ресурсами и отдельный WebSocket/Kestrel route adapter |
| Engine.Platform | [Platform.md](Platform.md) | Платформенное окно, graphics context contracts, Silk.NET/GLFW backend и ограничения поддерживаемых context kinds |
| Engine.ECS | [Обзор](ECS/README.md), [World и компоненты](ECS/World-and-Components.md), [Queries](ECS/Queries.md), [Commands](ECS/Commands.md), [Parallel processing](ECS/Parallel-Processing.md), [State and snapshots](ECS/State-and-Snapshots.md), [Prefabs](ECS/Prefabs.md) | Сущности и компоненты, запросы, command buffer, dirty tracking, параллельная обработка, состояние и snapshots, prefab lifecycle |
| Engine.Transform | [Transforms](ECS/Transforms.md) | Математические трансформации, fixed-point варианты, композиция TRS и интеграция иерархий с ECS |
| Engine.Navigation | [Navigation.md](Navigation.md) | Navigation grids и chunked maps, стоимость клеток, поиск пути, query results и выполнение через Jobs |
| Engine.Worlds | [Worlds.md](Worlds.md), [Chunk-Lifecycle-Streaming-Persistence.md](Chunk-Lifecycle-Streaming-Persistence.md) | Spatial World, координаты и индекс сущностей, chunks, streaming, lifecycle и persistence |
| Engine.Physics | [Physics.md](Physics.md) | Fixed-point 2D simulation, bodies, colliders, contacts, triggers, joints, queries, broad phase and current 3D limitations |
| Engine.Networking | [Networking.md](Networking.md) | Transports including reliable-only WebSocket, sessions, connections, topologies, authority and typed messaging; ECS replication remains separate |
| Engine.Networking.GameSessions | [Networking-GameSessions.md](Networking-GameSessions.md) | Game membership, entity ownership, admission, authorized resume and bounded command ingress |
| Engine.Networking.Replication | [Networking-Replication.md](Networking-Replication.md) | Network identities, ECS entity mapping, replicated component serializers, snapshots, spawn/update/despawn messages and authority-to-client channel |
| Engine.Localization | [Localization.md](Localization.md) | Locale and translation keys, tables, language/region fallback, formatted strings and integration boundaries |
| Engine.Particles | [Particles.md](Particles.md) | Particle model, emitters, deterministic effect simulation, JSON definitions, ECS/Runtime integration and 2D rendering |
| Engine.AI | [AI.md](AI.md) | ECS-агенты, Behavior Trees, Utility AI, Perception, типизированная память, планирование и диагностика |
| Engine.Animation | [Animation.md](Animation.md) | Ключевые кадры, типизированные дорожки, интерполяторы, bindings, player и JSON-сохранение |
| Engine.Audio | [Audio.md](Audio.md) | Аудиобуферы и источники, WAV PCM, listener, OpenAL и ECS-интеграция в Runtime |
| Engine.Content | [Content.md](Content.md) | Asset sources и catalog, типизированные loaders, кэширование, зависимости, async loading и hot reload |
| Engine.Serialization | [Serialization.md](Serialization.md) | Бинарный контракт и контейнер, ECS/World/Game Save, миграции, prefab, Content и UI-ассеты |
| Engine.Scripting | [Scripting.md](Scripting.md) | C# entity scripts, ScriptRegistry, JSON definitions, lifecycle, ECS assignments, события и faults |
| Engine.Memory | [Memory.md](Memory.md) | Управляемые и пуловые буферы, списки, арены, нативная память и статистика выделений |
| Engine.Jobs | [Jobs.md](Jobs.md) | Планировщик задач, зависимости, ParallelFor, JobScope и интеграция с системным планировщиком/ECS |
| Engine.Camera | [Camera.md](Camera.md) | 2D/3D-камеры, координатные преобразования, viewport, world limits, follow, shake, view/projection matrices и 3D controller |
| Engine.Graphics | [Graphics.md](Graphics.md) | Общий graphics device, RenderGraph и pipeline extensions, команды, ресурсы, render targets, шейдеры и шрифты |
| Engine.Graphics2D | [Graphics2D.md](Graphics2D.md) | Спрайты, материалы и normal maps, 2D lighting, ECS sprite rendering, texture atlas, tilemaps, animation bindings и 2D particle rendering |
| Engine.Input | [Input.md](Input.md) | Actions и bindings, update lifecycle, pointer и text input, cursor modes и ограничения SilkNet backend |

Существующие материалы не удаляются до проверки и переноса их полезного содержания:

- [AI Guide](../guides/AI.md) — обзорное практическое руководство; актуальные публичные контракты и ограничения приведены в [AI API](AI.md).
- [Graphics System](../architecture/GRAPHICS.md) — архитектура графики, Render Graph, OpenGL backend, Graphics2D/3D и результаты аудита. Общие контракты описаны в [Graphics API](Graphics.md), практическая 2D-отрисовка — в [Graphics2D API](Graphics2D.md).

## Соседняя документация

- [Внутренняя документация редактора](../editor/UI-Authoring.md) — реализация UI authoring; не входит в игровой API Reference.

- [Архитектура движка](../ENGINE.md) — внутреннее устройство и границы ответственности.
- [Индекс проектов](../PROJECT_INDEX.md) — расположение исходников, проектов и прямых зависимостей.
- [Матрица поддержки](../SUPPORT_MATRIX.md) — подтверждённые возможности, ограничения и непроверенные сценарии.
- [Диагностика проблем](../TROUBLESHOOTING.md) — проблемы создания, сборки и запуска проектов.

## Правила документации

1. Описывается существующий публичный API, сверенный с исходным кодом.
2. Примеры должны соответствовать фактическим сигнатурам и текущей модели интеграции.
3. Незавершённые или ограниченные возможности обозначаются явно.
4. Внутренние детали реализации не выдаются за публичный контракт.
5. Архитектурные описания не дублируются без необходимости.
6. При изменении публичного API соответствующий документ актуализируется.
