# Engine.Content — Content API

Практическое руководство по источникам ассетов, каталогу содержимого, типизированной загрузке, кэшированию, зависимостям и hot reload.

## 1. Модель Content

Подсистема разделяет три ответственности:

| Контракт | Ответственность |
|---|---|
| `IAssetSource` | Чтение исходных байтов по `AssetPath` |
| `IContentCatalog` | Перечень доступных ассетов и их метаданные |
| `IContentManager` | Загрузка ассета в запрошенный тип через зарегистрированный loader, кэширование и владение объектом |

Наличие файла в каталоге не означает, что он автоматически может быть загружен в произвольный тип. Для пары «тип ресурса + ассет» должен существовать подходящий `IContentLoader<T>`.

Основные пространства имён:

- `Engine.Core.Assets` — `AssetPath`;
- `Engine.Content` — `IContentManager`, `ContentManager`, `ContentHandle<T>`;
- `Engine.Content.Assets` — каталог, сведения об ассете и source-контракты;
- `Engine.Content.Loading` — loaders, loader registry и load context;
- `Engine.Content.HotReload` — `ContentHotReloadService`.

## 2. AssetPath

`AssetPath` — readonly value type из `Engine.Core.Assets`. Общий контракт и правила нормализации описаны в [Core API — AssetPath](Core.md#71-assetpath).

~~~csharp
using Engine.Core.Assets;

var path = new AssetPath("Textures\\terrain.png");

// Value: "Textures/terrain.png"
string normalized = path.Value;
~~~

Путь задаётся относительно корня источника ассетов. AssetPath нормализует разделители и сегменты точки, запрещает абсолютные пути и родительские сегменты; регистр сохраняется. Проверяй IsValid для default-значений. Manifest дополнительно проверяет каноничность и переносимость имён пакета и коллизии. Не привязывай игровой код к абсолютным путям рабочей станции или каталогу, из которого случайно запущен процесс.

`AssetPath` не разрешает путь через файловую систему и не проверяет наличие файла. Проверка доступности выполняется каталогом и источником ассетов.

## 3. Источник байтов и каталог

### IAssetSource

`IAssetSource` предоставляет исходные данные ассета в виде `ReadOnlyMemory<byte>`. В `DesktopGameHostContext` источник доступен через `AssetSource`.

~~~csharp
using Engine.Core.Assets;

ReadOnlyMemory<byte> bytes =
    context.AssetSource.Load(
        new AssetPath("Data/config.json"));
~~~

Стандартный desktop-host использует `FileAssetSource`. Корневой каталог задаётся через `DesktopGameHostOptions.AssetsDirectory`; по умолчанию используется каталог `Assets` рядом с приложением. Источник ограничивает файловое чтение своим корневым каталогом. Общие синхронный и асинхронный контракты источников, а также ограничения безопасности `FileAssetSource` описаны в [Core API — источники данных](Core.md#72-источники-данных).

### IContentCatalog и ContentAsset

Каталог описывает доступные файлы и их метаданные. `ContentAsset` содержит:

| Свойство | Назначение |
|---|---|
| `Path` | Нормализованный `AssetPath` |
| `Extension` | Расширение файла |
| `SizeBytes` | Размер файла в байтах |
| `LastModifiedUtc` | Время последнего изменения в UTC |

Контракт `IContentCatalog` предоставляет:

- `GetAssets()` — текущий список ассетов;
- `Contains(path)` — проверку наличия пути;
- `TryGet(path, out asset)` — получение описания;
- `Refresh()` — обновление каталога.

Стандартный `FileContentCatalog` рекурсивно сканирует корневой каталог и подкаталоги. Возвращаемый список отсортирован по пути без учёта регистра. Обновлённый снимок каталога публикуется после успешного сканирования.

Каталог не читает содержимое файлов. Для получения байтов используется `IAssetSource`.

### Когда обновлять каталог

Если файлы добавляются, удаляются или меняются после создания `FileContentCatalog`, вызывай `Refresh()` либо используй `ContentHotReloadService.Update()`, который обновляет каталог самостоятельно.

### Browser Asset Source и manifest-based каталог

WEB-CONTENT-01 добавляет платформенный проект `Engine.Content.Browser`, зависящий только от `Engine.Core` и `Engine.Content`. Общие контракты и `ContentManager` не зависят от Browser. Приложение явно создаёт источник и менеджер; автоматическое создание в Browser Host не входит в этот этап.

После обычного WebAssembly publish подготовь каталог ресурсов (из корня репозитория):

~~~powershell
dotnet run --project BuildTools/BuildTools.CLI/BuildTools.CLI.csproj -c Release -- assets publish-browser Assets path/to/publish/wwwroot
~~~

Команда публикует `wwwroot/Assets/` и `wwwroot/asset-catalog.json` (версия 1: относительный путь, размер в байтах, время изменения UTC). Имена проверяются на переносимость, case-only коллизии и traversal; каталоги/файлы через символические ссылки или reparse points не допускаются. Источник и выход не должны пересекаться. Подготовка пакета выполняется до его установки; запускай publisher до старта HTTP-сервера, без параллельной публикации. При ошибке очистки staging возможны оставшиеся временные файлы.

~~~csharp
using Engine.Content;
using Engine.Content.Browser;
using Engine.Content.Loading;
using Engine.Core.Assets;

using var http = new HttpClient();
await using var source = await BrowserAssetSource.OpenAsync(
    http, new Uri("https://example.com/game/"), cancellationToken);

var path = new AssetPath("Data/config.json");
await source.PreloadAsync([path], cancellationToken);
ReadOnlyMemory<byte> startupBytes = source.Load(path);
ReadOnlyMemory<byte> runtimeBytes = await source.LoadAsync(
    new AssetPath("Data/runtime.json"), cancellationToken);

using var content = new ContentManager(
    source, source.Catalog, new ContentLoaderRegistry());
// Register existing compatible loaders before typed Load/LoadAsync.
// Unload typed resources via ContentManager.Unload<T>().
source.ReleasePreloaded(path);
~~~

- `OpenAsync` получает manifest; абсолютный HTTP(S) application base URI должен оканчиваться `/`, без query/fragment. URL строится относительно приложения, а не origin; сегменты путей экранируются.
- `ManifestContentCatalog` — immutable snapshot, чувствительный к регистру путей. `Refresh()` не изменяет данные: для новой публикации открой новый источник. Чтение вне каталога не допускается; размер ответа сверяется с manifest.
- `PreloadAsync` последовательно загружает и удерживает байты. При частичном сбое уже успешно загруженные остаются доступны. `Load` не выполняет синхронный сетевой I/O и требует preload; обычный `LoadAsync` не удерживает байты после завершения, но переиспользует существующий preload.
- `ReleasePreloaded` удаляет ссылку на raw buffer из источника; типизированным кэшем и reference count отдельно управляет `ContentManager`. Выгрузка типизированного ресурса не освобождает автоматически preload.
- Токен в прямом вызове source отменяет HTTP-чтение; `HttpClient.Timeout` охватывает получение тела. `DisposeAsync` отменяет и дожидается активных чтений и освобождает preload; переданный клиент остаётся во владении вызывающего кода. Семантика cancellation общего ContentManager описана в разделе 8.
- Без streaming, browser hot reload, декодирования изображений, font manager, Audio или автоматической интеграции Browser Host. JSON через общий Content Pipeline и raw font bytes проверены в WASM; это не подтверждение поддержки произвольного typed loader.

Сквозной пример типизированной загрузки через общий Content API: `Game.Browser.Integration/BrowserContentSmoke.cs`, страница `content-smoke.html`.

## 4. IContentManager

В приложении на базе `DesktopGameHost` типизированный менеджер доступен через `context.Content`. Основной контракт:

~~~csharp
using Engine.Core.Assets;
using Engine.Content;

IContentManager content = context.Content;

var path = new AssetPath("Data/config.json");

ConfigAsset asset = content.Load<ConfigAsset>(path);
bool loaded = content.IsLoaded<ConfigAsset>(path);
bool released = content.Unload<ConfigAsset>(path);
~~~

`IContentManager` предоставляет:

| Метод | Назначение |
|---|---|
| `Load<T>(path)` | Синхронная загрузка или получение объекта из кэша |
| `LoadAsync<T>(path, token)` | Асинхронная загрузка или ожидание общей незавершённой загрузки |
| `IsLoaded<T>(path)` | Проверка присутствия ресурса в кэше |
| `Unload<T>(path)` | Освобождение одной внешней ссылки |
| `Reload<T>(path)` | Контролируемая замена загруженного объекта |
| `ClearCache()` | Полная очистка кэша |

Все методы загрузки ограничены ссылочными типами: `where T : class`.

### Пример с TextureData

Стандартный desktop-host регистрирует загрузчик изображений, возвращающий `TextureData`:

~~~csharp
using Engine.Core.Assets;
using Engine.Graphics.Resources;

var path = new AssetPath("Textures/terrain.png");

TextureData data =
    context.Content.Load<TextureData>(path);

// TextureData — CPU-side данные изображения.
// Отдельно создаётся GPU texture через Graphics API.
TextureHandle texture =
    context.Graphics.Textures.Create(data);

// Когда данные изображения больше не нужны:
context.Content.Unload<TextureData>(path);
~~~

`TextureData` и `TextureHandle` — разные ресурсы с разными владельцами. `IContentManager` управляет объектом данных; графическая текстура управляется `IGraphicsDevice.Textures`.

Стандартный host также регистрирует JSON loaders для particle effects, TileSet и Tilemap. `JsonScriptDefinitionContentLoader` не входит в стандартный набор и добавляется приложением через `DesktopGameHostOptions.ConfigureContentLoaders`; пример регистрации и дальнейшего подключения ScriptDefinition к ScriptRegistry приведён в [Engine.Scripting API](Scripting.md).

## 5. Кэширование и владение

`ContentManager` управляет типизированным кэшем и ссылками на ресурсы и их зависимости.

Ключ записи кэша включает **тип ресурса и AssetPath**. Один файл может существовать в кэше одновременно как разные типы, если для каждого типа зарегистрирован подходящий loader.

Повторная загрузка уже закэшированного объекта возвращает тот же экземпляр и увеличивает счётчик внешних ссылок:

~~~csharp
var path = new AssetPath("Data/config.json");

var first = context.Content.Load<ConfigAsset>(path);
var second = context.Content.Load<ConfigAsset>(path);

bool sameInstance = ReferenceEquals(first, second);

// Две внешние ссылки — освободить нужно обе.
context.Content.Unload<ConfigAsset>(path);
context.Content.Unload<ConfigAsset>(path);
~~~

Каждому успешному вызову `Load<T>()` или завершившемуся успешным получением ресурса `LoadAsync<T>()` соответствует одна внешняя ссылка. `IsLoaded<T>()` только проверяет наличие записи и не увеличивает счётчик.

Когда внешних ссылок и ссылок-зависимостей не остаётся, запись удаляется. Если объект реализует `IDisposable`, менеджер вызывает `Dispose()` при удалении записи.

**Правило владения:** не используй объект после освобождения последней ссылки. Если другие системы продолжают его использовать, они должны сохранять согласованное владение и не допускать преждевременного `Unload`.

### ClearCache и Dispose

`ClearCache()` допускается только при отсутствии активных операций и очищает весь кэш и вызывает `Dispose()` для закэшированных disposable-объектов. Он не предназначен для освобождения одного ресурса и может инвалидировать объекты, на которые ещё ссылается игровой код.

`ContentManager` реализует `IDisposable` и `IAsyncDisposable`. `Dispose()` инициирует shutdown (Active → ShuttingDown → Disposed), запрещает новые операции и отменяет общие загрузки, но может вернуться до завершения активных операций. `DisposeAsync()` ожидает полное завершение; повторные вызовы используют общую задачу. Ошибки финальной очистки агрегируются. Источник остаётся во владении вызывающего кода и освобождается после завершения менеджера. Ресурсы Content должны допускать освобождение из произвольного потока. Некооперативные загрузчики могут задерживать shutdown; не ожидай shutdown из собственной операции или callback менеджера.

## 6. Собственные Content Loaders

Для нового типа данных реализуй `IContentLoader<T>` из `Engine.Content.Loading`.

~~~csharp
using System.Text;
using Engine.Content.Assets;
using Engine.Content.Loading;
using Engine.Core.Assets;

public sealed record TextAsset(string Text);

public sealed class TextAssetLoader : IContentLoader<TextAsset>
{
    public Type AssetType => typeof(TextAsset);

    public bool CanLoad(ContentAsset asset)
    {
        return asset.Extension.Equals(
            ".txt",
            StringComparison.OrdinalIgnoreCase);
    }

    public TextAsset Load(
        AssetPath path,
        IContentLoadContext context)
    {
        var bytes = context.ReadBytes(path);
        return new TextAsset(Encoding.UTF8.GetString(bytes.Span));
    }

    object IContentLoader.Load(
        AssetPath path,
        IContentLoadContext context)
    {
        return Load(path, context);
    }
}
~~~

Контракт загрузчика:

- `AssetType` — точный тип объекта, который создаёт loader;
- `CanLoad(ContentAsset)` — проверка расширения или других метаданных;
- `Load(path, context)` — синхронное чтение и создание объекта;
- `LoadAsync(path, context, token)` — необязательная асинхронная реализация.

Базовая реализация `IContentLoader<T>.LoadAsync()` вызывает синхронный `Load()`. Если загрузчик должен действительно выполнять асинхронное чтение или декодирование, переопредели `LoadAsync()`.

### Регистрация в DesktopGameHost

~~~csharp
using Engine.Hosting.Desktop;

var options = new DesktopGameHostOptions
{
    ConfigureContentLoaders = loaders =>
    {
        loaders.Register(new TextAssetLoader());
    }
};

DesktopGameHost.Run(
    context => new MyGame(context),
    options);
~~~

Host создаёт стандартные loaders, затем вызывает `ConfigureContentLoaders`, после чего создаёт `ContentManager`. Таким образом, пользовательские loaders доступны в течение всей жизни host-managed content manager.

### Выбор загрузчика

`ContentLoaderRegistry` выбирает loader по двум условиям:

1. `AssetType` должен точно совпадать с запрошенным `typeof(T)`.
2. `CanLoad(asset)` должен вернуть `true`.

Если подходящего loader нет, загрузка завершается `InvalidOperationException`. Если для одного типа и ассета подходят несколько loaders, registry также выбрасывает `InvalidOperationException`, а не выбирает первый по порядку.

## 7. Зависимости между ассетами

Во время выполнения loader получает `IContentLoadContext`. Через него можно прочитать байты или загрузить другой типизированный ресурс:

~~~csharp
public sealed record MaterialAsset(TextureData Albedo);

public sealed class MaterialAssetLoader :
    IContentLoader<MaterialAsset>
{
    public Type AssetType => typeof(MaterialAsset);

    public bool CanLoad(ContentAsset asset) =>
        asset.Extension.Equals(
            ".material",
            StringComparison.OrdinalIgnoreCase);

    public MaterialAsset Load(
        AssetPath path,
        IContentLoadContext context)
    {
        // Пример: реальный loader сначала разбирает свой файл,
        // затем загружает указанный в нём зависимый image asset.
        var imagePath = new AssetPath("Textures/material_albedo.png");
        var albedo = context.Load<TextureData>(imagePath);

        return new MaterialAsset(albedo);
    }

    object IContentLoader.Load(
        AssetPath path,
        IContentLoadContext context) =>
        Load(path, context);
}
~~~

Пример показывает механизм зависимости; конкретный формат material-файла и выбор image path определяются пользовательским loader.

Content manager регистрирует зависимости, загруженные через активный load context. Ссылка зависимого ресурса удерживается пока удерживается ресурс-владелец и автоматически освобождается при удалении владельца.

Контекст предназначен для использования внутри активного `Load` или `LoadAsync` callback. Вызов dependency load вне выполняющегося loader завершается `InvalidOperationException`.

### Циклические зависимости

Менеджер отслеживает загрузку по паре «тип + путь». Повторная попытка загрузить уже загружающийся ключ обнаруживает цикл и завершается `InvalidOperationException`.

Не создавай циклические зависимости между loaders. Если два ресурса логически ссылаются друг на друга, вынеси общие данные в третий ресурс или сохрани внешние идентификаторы вместо рекурсивной загрузки.

## 8. Асинхронная загрузка

`LoadAsync<T>()` возвращает `ValueTask<T>`. Параллельные запросы одного типа и пути используют общую незавершённую операцию загрузки, а после её завершения получают один закэшированный объект.

~~~csharp
using Engine.Core.Assets;

var asset = await context.Content.LoadAsync<TextAsset>(
    new AssetPath("Data/intro.txt"),
    cancellationToken);
~~~

Если источник реализует асинхронное чтение, load context использует его асинхронную возможность. Иначе чтение байтов переносится в `Task.Run` с переданным токеном. Для реальной асинхронной обработки сам loader должен переопределить `LoadAsync`; базовая реализация интерфейса вызывает синхронный `Load`.

### Семантика CancellationToken

В текущей реализации `ContentManager` токен вызывающего кода используется при проверке до начала операции и при ожидании общей загрузки. Общая loader operation получает токен shutdown менеджера, а не токен отдельного потребителя.

Следовательно:

- отменённый до вызова токен предотвращает начало запроса;
- отмена во время ожидания может прекратить ожидание конкретного вызывающего кода;
- отмена ожидания одного клиента не отменяет общую операцию, которую могут ждать другие клиенты;
- loader, вызванный через текущий `ContentManager.LoadAsync`, не получает токен отдельного вызывающего кода для отмены общей операции.

Синхронный Load не блокируется в ожидании незавершённой общей загрузки: он отклоняет такой запрос; используй LoadAsync. При отсутствии владельцев и ожидающих потребителей результат освобождается. Межоперационные циклы ожидания отклоняются.

Не трактуй отмену `LoadAsync` как гарантию немедленной остановки чтения или декодирования ассета.

## 9. Reload и Hot Reload

### ContentManager.Reload<T>

`Reload<T>(path)` загружает новую версию ресурса и заменяет запись в кэше. Если ресурс ещё не был загружен, метод ведёт себя как обычный `Load<T>()`.

Для замены существующей записи действуют ограничения:

- должна существовать ровно одна внешняя ссылка;
- не должно быть ссылок-зависимостей от других ассетов;
- ресурс не должен иметь активной общей загрузки или ожидающих запросов;
- на время замены ключ резервируется; конкурентные Load, Unload и Reload отклоняются.

Если условия не соблюдены, метод выбрасывает `InvalidOperationException`. Новая версия сначала загружается отдельно; старая запись заменяется только после успешной загрузки и повторной проверки владения. Старый disposable-объект освобождается после успешной замены.

Сейчас `IContentManager` предоставляет синхронный `Reload<T>()`; отдельного `ReloadAsync<T>()` в публичном интерфейсе нет.

### ContentHotReloadService

`ContentHotReloadService` из `Engine.Content.HotReload` связывает `IContentCatalog` с `IContentManager`.

~~~csharp
using Engine.Content.HotReload;
using Engine.Core.Assets;

var hotReload = new ContentHotReloadService(
    catalog,
    content);

// Вызов из контролируемого update/polling места.
IReadOnlyList<AssetPath> changed = hotReload.Update();

foreach (var path in changed)
{
    if (content.IsLoaded<TextAsset>(path))
    {
        hotReload.Reload<TextAsset>(path);
    }
}
~~~

`Update()` обновляет каталог и возвращает пути новых или изменившихся ассетов. В текущей реализации изменение определяется по:

- размеру файла;
- `LastModifiedUtc`;
- расширению файла.

Сервис не перезагружает ресурсы автоматически: вызывающий код выбирает тип ресурса и вызывает `Reload<T>()` для нужных путей.

Новые файлы также попадают в список изменений. Удалённые файлы исключаются из внутреннего снимка, но не возвращаются как изменённые пути. `Reload<T>()` возвращает `false`, если путь отсутствует в каталоге или соответствующий тип не загружен в кэш; иначе делегирует замену в `IContentManager.Reload<T>()`.

Изменения содержимого с тем же размером и тем же временем изменения могут не обнаружиться текущим сравнением метаданных. Поэтому этот механизм не является надёжным content hash watcher.

`ContentHotReloadService` не создаётся автоматически в стандартной композиции `DesktopGameHost`; его polling и политика обновления остаются ответственностью приложения или tooling.

## 10. Content и DesktopGameHost

`DesktopGameHostOptions` предоставляет две важные настройки:

| Настройка | Назначение |
|---|---|
| `AssetsDirectory` | Корневой каталог ресурсов; по умолчанию `Assets` рядом с приложением |
| `ConfigureContentLoaders` | Регистрация пользовательских loaders до создания `ContentManager` |

`DesktopGameHostContext` предоставляет:

- `AssetSource` — прямое чтение исходных байтов;
- `Content` — типизированный content manager;
- `Graphics` — графическое устройство, через которое CPU-side данные при необходимости превращаются в GPU resources.

Host владеет созданными им source, catalog и content manager в течение времени работы приложения и освобождает content manager при завершении host lifecycle. Desktop Host синхронно ожидает DisposeAsync после освобождения Runtime и Audio. Пользовательские загрузчики не должны зависеть от заблокированного потока Hosting или его контекста синхронизации. В асинхронном Browser Hosting используй await using для менеджера перед освобождением source. Не создавай и не освобождай второй manager для тех же host-managed ресурсов без отдельной причины.

## 11. ContentHandle<T>

В проекте также присутствует `ContentHandle<T>` — readonly descriptor с целочисленным `Id` и проверкой `IsValid`.

Текущий публичный `IContentManager` использует path-based API `Load<T>`, `LoadAsync<T>`, `Unload<T>` и не предоставляет операции, работающие с `ContentHandle<T>`. Поэтому не следует считать handle-based lifecycle частью текущего контракта менеджера.

## 12. Практические правила

1. Используй относительный `AssetPath`, а не абсолютный путь к файлу.
2. Разделяй чтение байтов, каталог метаданных и типизированную загрузку.
3. Регистрируй loader для каждого запрашиваемого типа и однозначно определяй, какие файлы он принимает.
4. Освобождай каждую полученную внешнюю ссылку через соответствующий `Unload<T>()`.
5. Для зависимостей используй `IContentLoadContext`, а не создавай второй независимый `ContentManager`.
6. Не используй объект после освобождения последней ссылки или после `ClearCache()`.
7. Не считай `LoadAsync` автоматически отменяемым на уровне общей загрузки.
8. Вызывай `Reload<T>()` только при контролируемом владении ресурсом и известном отсутствии активных зависимостей.
9. Отделяй обнаружение изменения ассета от решения, какие типы ресурсов следует перезагрузить.
10. Помни, что GPU resources, созданные из content data, имеют собственный lifecycle и должны освобождаться через графический backend.

## 13. Связанные документы

- [Graphics API](Graphics.md) — графические ресурсы и преобразование CPU-side данных в ресурсы backend.
- [Graphics2D API](Graphics2D.md) — загрузка текстур, атласов, TileSet и Tilemap через Content.
- [Particles API](Particles.md) — формат эффектов .particle.json, его loader и путь разрешения texturePath в Runtime renderer.
- [Core API](Core.md) — `AssetPath`, базовая математика и общая инфраструктура.
- [API README](README.md) — индекс практической API-документации.
