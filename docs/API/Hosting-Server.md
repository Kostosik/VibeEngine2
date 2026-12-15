# Dedicated Server Hosting — API Reference

Документ описывает запуск игровой логики через `Engine.Hosting.Server`.
Dedicated Server Host использует общий `Engine.Runtime` без клиентских
устройств и предоставляет игре серверный Content Pipeline.

## 1. Назначение и границы

`DedicatedServerHost` — composition root серверного приложения.

Он создаёт файловые `FileAssetSource` и `FileContentCatalog`,
`ContentLoaderRegistry` со встроенными загрузчиками, `ContentManager`,
`EngineRuntime` с Content-сервисом и `GameLoop` для Update и FixedUpdate.

Host не создаёт графику, окно, физический ввод, камеру или аудиоустройство.
Он не вызывает Render и не требует отдельного класса серверной игры.

Dedicated Server Host не реализует сетевой транспорт, подключения клиентов,
replication или сетевую синхронизацию. Это отдельные задачи.

## 2. Запуск

Основной API:

```csharp
public static Task RunAsync(
    Func<EngineRuntime, IApplication> createApplication,
    DedicatedServerHostOptions? options = null,
    CancellationToken cancellationToken = default);
```

Пример:

```csharp
using Engine.Hosting.Server;
using Engine.Runtime;

using var cancellation = new CancellationTokenSource();

await DedicatedServerHost.RunAsync(
    runtime => new ServerGame(runtime),
    new DedicatedServerHostOptions
    {
        AssetsDirectory = Path.Combine(
            AppContext.BaseDirectory,
            "Assets")
    },
    cancellation.Token);
```

Игру можно реализовать через `EngineGame` или собственный `IApplication`.
`EngineGame` предоставляет привычные hooks `ConfigureRuntime`,
`OnInitialize`, `OnUpdate`, `OnFixedUpdate` и `OnShutdown`.

## 3. Настройки Host

| Свойство | Значение по умолчанию | Назначение |
|---|---|---|
| `RuntimeOptions` | `ToolingEnabled = false` | Настройки `EngineRuntime` |
| `AssetsDirectory` | `AppContext.BaseDirectory/Assets` | Корень игровых ресурсов |
| `ConfigureContentLoaders` | `null` | Регистрация загрузчиков игры |
| `UpdateInterval` | 1/60 секунды | Интервал серверного Update |
| `MaximumFrameDelta` | 250 мс | Максимальный обрабатываемый delta |
| `MaximumFixedStepsPerUpdate` | 8 | Лимит fixed steps за один Update |

`RuntimeOptions.ToolingEnabled` должен быть `false`; Host отклоняет
конфигурацию с включённым Tooling.

`UpdateInterval` задаёт период опроса игрового цикла и не является частотой
фиксированной симуляции. Частота симуляции задаётся отдельно через
`EngineRuntimeOptions.SimulationRate`.

## 4. Content Pipeline

Host создаёт файловые источник ресурсов и каталог на основе `AssetsDirectory`.
До создания `ContentManager` регистрируются встроенные серверно-совместимые
загрузчики через `RegisterBuiltInLoaders()`.

Для загрузчиков конкретной игры предназначен callback:

```csharp
ConfigureContentLoaders = loaders =>
{
    loaders.Register(new ServerConfigContentLoader());
};
```

Callback вызывается один раз после регистрации встроенных загрузчиков.
Content доступен через `Runtime.Services.Content`, например для загрузки
данных во время `OnInitialize()`.

Графические загрузчики не входят в стандартный серверный набор.

## 5. Состав Runtime Services

Dedicated Server Host создаёт Runtime через `EngineRuntimeServices(content)`.

| Сервис | Состояние |
|---|---|
| Graphics | Отсутствует |
| Input | Отсутствует |
| Camera | Отсутствует |
| Audio | Отсутствует |
| Content | Доступен |
| InputActionMap | Доступен как конфигурационные данные |

`EngineGame` проверяет наличие Input перед его обновлением и пропускает
графическую часть при отсутствии Rendering Services.

Пользовательская игровая логика должна учитывать отсутствие клиентских
сервисов. Обращение к отсутствующему сервису через его строгое свойство
приводит к `InvalidOperationException`.

## 6. Жизненный цикл и владение ресурсами

Упрощённая последовательность:

1. Создание Content Pipeline.
2. Создание `EngineRuntime`.
3. Создание приложения через factory.
4. Инициализация приложения.
5. Периодические Update и FixedUpdate.
6. Shutdown приложения.
7. Dispose приложения.
8. Dispose `EngineRuntime`.
9. Dispose `ContentManager`.

Host владеет созданными им Runtime и ContentManager. Runtime освобождается
до ContentManager, чтобы его внутренние ресурсы завершили работу до
уничтожения Content.

Приложение может реализовать `IDisposable`. Host вызывает освобождение
приложения отдельно от `Shutdown`.

## 7. Завершение и ошибки

`CancellationToken` управляет завершением серверного цикла. Отмена
переданного токена считается нормальным завершением.

Ошибки Initialize, Update, Shutdown и Dispose не должны мешать
последовательной очистке остальных ресурсов Host.

Если при завершении возникает несколько ошибок, Host сохраняет их
через `AggregateException`, не теряя исходные исключения.