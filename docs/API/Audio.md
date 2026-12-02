# Engine.Audio — Audio API

Практическое руководство по загрузке звуковых ресурсов, воспроизведению, управлению источниками и слушателем, а также интеграции аудио с ECS и Runtime.

## 1. Модель аудиосистемы

Аудиоподсистема разделена на три уровня:

| Проект / слой | Ответственность |
|---|---|
| `Engine.Audio` | Общие контракты устройства, буфера, источника, слушателя и менеджера; аудиоданные, WAV-загрузка и ECS-компоненты |
| `Engine.Audio.OpenAL` | Реализация общих контрактов через OpenAL |
| `Engine.Runtime` | `AudioEcsSystem`: обновление источников и слушателя из ECS-компонентов |

Игровой код, которому достаточно стандартного desktop-host, обычно работает через `IAudioManager`. Это сохраняет независимость от конкретной реализации аудиоустройства.

Основные пространства имён:

- `Engine.Audio` — `IAudioManager`, `IAudioDevice`, `IAudioBuffer`, `IAudioSource`, `IAudioListener`, `AudioManager`;
- `Engine.Audio.Data` — `AudioData`, `AudioFormat`;
- `Engine.Audio.Loading` — `AudioLoader`;
- `Engine.Audio.Resources` — `AudioResourceManager`, `IAudioResourceManager`;
- `Engine.Audio.Components` — `AudioSourceComponent`, `AudioListenerComponent`;
- `Engine.Audio.OpenAL` — OpenAL device, buffers, sources и listener;
- `Engine.Runtime` — `AudioEcsSystem`.

## 2. Доступ через DesktopGameHost

В приложении, созданном через `DesktopGameHost`, менеджер доступен через `DesktopGameHostContext.Audio`:

~~~csharp
using Engine.Core.Assets;

var sound = context.Audio.Load(
    new AssetPath("Audio/click.wav"));
~~~

Свойство имеет тип `IAudioManager`. Оно предоставляет загрузку буферов, создание источников, упрощённый запуск воспроизведения и создание слушателя.

Host использует общий `IAssetSource` для звуковых и других файлов. При этом аудио-загрузка не проходит через типизированные loaders проекта `Engine.Content`: `AudioManager` использует собственный `AudioLoader` и кэш аудиобуферов.

## 3. Загрузка аудио

### IAudioManager.Load

`Load(AssetPath)` читает ассет, декодирует аудиоданные, создаёт буфер через текущее устройство и возвращает `IAudioBuffer`.

~~~csharp
using Engine.Core.Assets;

IAudioBuffer sound = context.Audio.Load(
    new AssetPath("Audio/click.wav"));
~~~

Путь задаётся относительно корня ассетов и передаётся через `AssetPath`, а не как абсолютный путь файловой системы.

### Кэширование

`AudioManager` кэширует загруженные буферы по `AssetPath`. Повторная загрузка того же пути возвращает тот же объект и не создаёт второй буфер:

~~~csharp
var first = context.Audio.Load(
    new AssetPath("Audio/click.wav"));

var second = context.Audio.Load(
    new AssetPath("Audio/click.wav"));

bool sameBuffer = ReferenceEquals(first, second);
~~~

Кэш принадлежит `AudioManager`. В контракте `IAudioManager` нет метода выгрузки отдельного буфера. В стандартной композиции Desktop Host буферы освобождаются при освобождении менеджера.

Не вызывай `Dispose()` у буфера, полученного через `context.Audio.Load()`, пока он остаётся в кэше менеджера: следующая загрузка этого пути вернёт тот же объект.

### Форматы файлов

Текущий `AudioLoader` поддерживает только файлы с расширением `.wav`. Декодер принимает RIFF/WAVE с несжатым PCM:

| Параметр | Поддерживаемые значения |
|---|---|
| Код формата WAV | PCM (`1`) |
| Количество каналов | 1 или 2 |
| Разрядность | 8 или 16 бит на сэмпл |
| Частота дискретизации | Положительное значение |

Декодер проверяет структуру RIFF, наличие чанков `fmt ` и `data`, размер чанков, block alignment и byte rate. Пустые файлы, повреждённые структуры, другие WAV-кодеки, иное число каналов или разрядность отклоняются. Расширения, отличные от `.wav`, не поддерживаются.

Загрузка выполняется целиком в память: текущий API не предоставляет потокового чтения аудиофайлов.

## 4. Создание и управление источником

`IAudioBuffer` содержит загруженный аудиоресурс. `IAudioSource` представляет отдельный источник воспроизведения и управляет использованием буфера.

Один буфер может быть назначен нескольким источникам. Для одновременного независимого воспроизведения одного звука создавай отдельный `IAudioSource` для каждого экземпляра.

~~~csharp
var sound = context.Audio.Load(
    new AssetPath("Audio/click.wav"));

using var source = context.Audio.CreateSource(sound);

source.SetGain(0.75f);
source.SetPitch(1.0f);
source.SetLooping(false);
source.Play();
~~~

Основные методы `IAudioSource`:

| Метод | Назначение |
|---|---|
| `Play()` | Запустить или продолжить воспроизведение |
| `Pause()` | Приостановить |
| `Stop()` | Остановить |
| `Rewind()` | Перейти к началу |
| `SetGain(float)` | Установить усиление источника |
| `SetPitch(float)` | Установить высоту тона и скорость воспроизведения |
| `SetLooping(bool)` | Включить или отключить повтор |
| `SetPosition(Vector3)` | Задать пространственную позицию |
| `SetVelocity(Vector3)` | Задать скорость источника |

Значения `gain` и `pitch` — параметры источника, а не глобальная громкость игры. В OpenAL backend усиление должно быть конечным и неотрицательным, а высота тона — конечной и строго положительной. Позиция и скорость также должны содержать конечные координаты.

### Упрощённый запуск

`IAudioManager.Play(buffer)` создаёт источник, немедленно вызывает `Play()` и возвращает созданный `IAudioSource`:

~~~csharp
var sound = context.Audio.Load(
    new AssetPath("Audio/click.wav"));

var source = context.Audio.Play(sound);
~~~

Возвращённый источник остаётся ресурсом вызывающего кода. Его нужно сохранить, пока требуется управлять воспроизведением, а затем освободить.

### Владение источниками и буферами

Разделяй время жизни трёх объектов:

- `IAudioBuffer` — кэшируется и освобождается менеджером аудио;
- `IAudioSource` — создаётся для конкретного воспроизведения и освобождается вызывающим кодом;
- `IAudioManager` — владеет ресурсным менеджером и аудиоустройством.

`AudioManager` не ведёт список созданных игровых источников и не освобождает их вместо вызывающего кода. Освобождай источники при завершении воспроизведения или жизненного цикла соответствующего игрового объекта и обязательно до освобождения менеджера/устройства.

У `IAudioSource` нет общего свойства состояния воспроизведения, события завершения или метода получения позиции проигрывания. Если игровой логике нужно отслеживать завершение одноразового звука, текущий общий контракт не предоставляет для этого отдельного сигнала.

## 5. Audio Listener

`IAudioListener` задаёт положение и параметры точки прослушивания. Он предоставляет:

- `SetPosition(Vector3)` — позицию;
- `SetVelocity(Vector3)` — скорость;
- `SetGain(float)` — общее усиление слушателя;
- `SetOrientation(Vector3 forward, Vector3 up)` — направление взгляда и направление вверх.

~~~csharp
using Engine.Audio;
using Engine.Core.Math;

IAudioListener listener = context.Audio.CreateListener();

listener.SetPosition(Vector3.Zero);
listener.SetVelocity(Vector3.Zero);
listener.SetOrientation(
    new Vector3(0.0f, 0.0f, -1.0f),
    new Vector3(0.0f, 1.0f, 0.0f));
listener.SetGain(1.0f);

// Когда слушатель больше не нужен:
listener.Dispose();
~~~

Для пространственного звука позиции источника и слушателя должны использовать согласованную систему координат. Менеджер не связывает слушателя с `Camera2D` автоматически.

В текущем OpenAL backend параметры listener относятся к состоянию устройства. Создание нескольких объектов `IAudioListener` не создаёт несколько независимых одновременно работающих точек прослушивания.

## 6. ECS-компоненты

Для привязки звука к сущностям доступны два компонента из `Engine.Audio.Components`.

### AudioSourceComponent

Компонент задаёт звуковой ресурс и параметры создаваемого источника:

| Свойство | Назначение |
|---|---|
| `AudioPath` | Путь к аудиофайлу относительно корня ассетов |
| `Gain` | Усиление источника, по умолчанию 1 |
| `Pitch` | Высота тона, по умолчанию 1 |
| `Looping` | Повтор воспроизведения, по умолчанию выключен |
| `PlayOnStart` | Запуск при создании источника, по умолчанию включён |

~~~csharp
using Engine.Audio.Components;

world.Add(
    entity,
    new AudioSourceComponent(
        "Audio/engine.wav",
        gain: 0.6f,
        pitch: 1.0f,
        looping: true,
        playOnStart: true));
~~~

Для создания источника сущность также должна иметь `WorldTransform2D`: Runtime выбирает сущности запросом по паре `AudioSourceComponent, WorldTransform2D`.

Пустой или состоящий из пробелов `AudioPath` не создаёт активный источник. Если путь уже активного компонента меняется, Runtime создаёт новый источник для нового ресурса и освобождает старый.

`PlayOnStart` применяется при создании источника. Изменение этого свойства у уже созданного компонента само по себе не запускает и не останавливает воспроизведение. Параметры `Gain`, `Pitch`, `Looping` и пространственные координаты обновляются при последующих обновлениях Runtime.

### AudioListenerComponent

Компонент обозначает ECS-сущность, которая управляет listener:

| Свойство | Назначение |
|---|---|
| `Gain` | Усиление слушателя, по умолчанию 1 |
| `Enabled` | Участие в выборе активного слушателя, по умолчанию включено |

~~~csharp
using Engine.Audio.Components;

world.Add(
    listenerEntity,
    new AudioListenerComponent(
        gain: 1.0f,
        enabled: true));
~~~

Для участия в аудио-обновлении сущность должна также иметь `WorldTransform2D`.

Одновременно может быть активен только один включённый listener с `WorldTransform2D`. Если Runtime обнаружит несколько таких компонентов, обновление завершится с `InvalidOperationException`. Отключённый компонент не выбирается.

## 7. AudioEcsSystem и обновление Runtime

`Engine.Runtime.AudioEcsSystem` обслуживает аудиокомпоненты автоматически. Вручную создавать эту систему в обычной игре на основе `EngineRuntime` не требуется.

Во время `EngineRuntime.Update()` Runtime проверяет наличие аудиокомпонентов. При их наличии он лениво создаёт `AudioEcsSystem` и вызывает его `Update(deltaSeconds)`. Система не добавляется в обычный `SystemScheduler`; вызов выполняется самим `EngineRuntime`.

Поведение источников:

1. Для сущности с `AudioSourceComponent` и `WorldTransform2D` загружается буфер по `AudioPath`.
2. Создаётся отдельный `IAudioSource`.
3. Применяются `Gain`, `Pitch`, `Looping`, позиция и скорость.
4. Если `PlayOnStart` включён, источник запускается.
5. При следующих обновлениях изменившиеся параметры и трансформация передаются существующему источнику.
6. При смене пути источник пересоздаётся; при исчезновении активного компонента или трансформации источник освобождается.
7. При уничтожении сущности её источник освобождается через событие уничтожения ECS-сущности.

Поведение listener:

- система выбирает единственный включённый `AudioListenerComponent` вместе с `WorldTransform2D`;
- создаёт объект listener при первом активном компоненте;
- обновляет усиление, позицию и вычисленную скорость;
- при отсутствии активного listener сбрасывает параметры listener и освобождает объект;
- при уничтожении сущности активного listener сбрасывает его состояние.

### Преобразование координат

Текущая ECS-интеграция рассчитана на 2D-трансформации. Позиция из плоскости игры XY преобразуется в плоскость аудио XZ:

`(x, y) → (x, 0, -y)`

Скорость вычисляется по изменению позиции между обновлениями и `deltaSeconds`. При нулевом или отрицательном интервале возвращается нулевая скорость.

Ориентация listener в `AudioEcsSystem` пока задаётся фиксированными векторами:

- `forward = (0, 0, -1)`;
- `up = (0, 1, 0)`.

Поворот `WorldTransform2D` не используется для ориентации источника или listener. Автоматической привязки к камере также нет: положение listener определяется ECS-сущностью с `AudioListenerComponent`.

## 8. Низкоуровневые аудиоданные и собственный backend

### AudioData и AudioFormat

`AudioData` из `Engine.Audio.Data` содержит:

- `SampleRate` — частоту дискретизации;
- `Format` — один из форматов `Mono8`, `Stereo8`, `Mono16`, `Stereo16`;
- `Samples` — аудиоданные в виде `ReadOnlyMemory<byte>`.

Конструктор проверяет положительную частоту, непустой массив данных и соответствие длины данных размеру полного аудиокадра.

### IAudioDevice

Для реализации другого backend используется `IAudioDevice`:

~~~csharp
public interface IAudioDevice : IDisposable
{
    IAudioBuffer CreateBuffer(AudioData data);
    IAudioSource CreateSource(IAudioBuffer buffer);
    IAudioListener CreateListener();
}
~~~

Реализация устройства отвечает за создание собственных буферов, источников и listener. Все эти объекты должны реализовывать соответствующие общие контракты и корректно освобождать принадлежащие backend ресурсы.

OpenAL дополнительно проверяет, что буфер, переданный при создании источника, создан тем же экземпляром `OpenALAudioDevice`. Буфер из другого устройства или другого backend не подходит.

### AudioResourceManager

`Engine.Audio.Resources.AudioResourceManager` — отдельный публичный низкоуровневый менеджер буферов с интерфейсом `IAudioResourceManager`. Он предоставляет:

- `Load(path)`;
- `IsLoaded(path)`;
- `TryGet(path, out buffer)`;
- `Unload(path)`;
- `UnloadAll()`;
- `Dispose()`.

В отличие от `IAudioManager`, этот контракт содержит явную выгрузку ресурсов. Однако `AudioManager` держит свой экземпляр ресурсного менеджера приватно и не предоставляет его через `IAudioManager` или `DesktopGameHostContext`.

У `AudioResourceManager` нет счётчика внешних ссылок. `Unload(path)` немедленно освобождает буфер; вызывающий код должен заранее убедиться, что ни один источник или игровой объект больше не использует его.

## 9. OpenAL backend и Desktop Host

Стандартный desktop-host в `Engine.Hosting.Desktop.DesktopGameHost` создаёт:

~~~csharp
using var audio = new AudioManager(
    assetSource,
    new OpenALAudioDevice());
~~~

`OpenALAudioDevice` открывает устройство OpenAL по умолчанию. В текущем `DesktopGameHostOptions` нет настройки выбора устройства или регистрации альтернативного аудиобэкенда: стандартная композиция host напрямую связана с OpenAL.

Время жизни сервисов организовано host. Runtime получает `IAudioManager` через `EngineRuntimeServices.Audio`, но не владеет им и не освобождает его при своём завершении. Поэтому аудиосистема Runtime сначала освобождает принадлежащие ей ECS-источники и listener, а сам менеджер и устройство освобождает host.

При ручном создании `EngineRuntime` необходимо передать настроенный `IAudioManager` через `EngineRuntimeServices`. Пустой `EngineRuntimeServices` не создаёт аудиоустройство; headless-конструктор `EngineRuntime(options)` использует именно такой контейнер сервисов. Если в ECS присутствуют аудиокомпоненты, но сервис Audio не настроен, Runtime не сможет создать `AudioEcsSystem` и обращение к `Services.Audio` завершится `InvalidOperationException`.

Для пользовательской композиции можно создать собственную реализацию `IAudioDevice` и передать её в `AudioManager`, либо предоставить собственный `IAudioManager` через `EngineRuntimeServices`. Замена backend внутри стандартного Desktop Host без изменения его композиции сейчас не предусмотрена.

## 10. Практические правила и текущие ограничения

- Используй `context.Audio` и `IAudioManager`, если игровой код не должен зависеть от OpenAL.
- Держи ассеты звука относительно корня `Assets` и загружай их по `AssetPath`.
- Переиспользуй загруженный `IAudioBuffer`; создавай отдельный источник для каждого независимого воспроизведения.
- Освобождай вручную созданные `IAudioSource` до освобождения `IAudioManager`.
- Не освобождай вручную буферы из кэша `AudioManager`.
- Для ECS-аудио добавляй к аудиокомпонентам `WorldTransform2D`; оставляй не более одного активного listener.
- Не рассчитывай на автоматическое следование listener за камерой или на учёт поворота 2D-трансформации.
- Для текущего загрузчика используй PCM WAV: mono/stereo, 8/16 бит.
- Потоковая загрузка, дополнительные аудиоформаты, переключение устройства через Desktop Host, несколько активных listener и универсальное событие окончания воспроизведения в текущем API отсутствуют.

## 11. Связанные документы

- [Core API](Core.md) — игровой цикл, ресурсы и `AssetPath`.
- [Content API](Content.md) — общий источник ассетов и типизированная загрузка ресурсов; аудио в текущей реализации использует отдельный загрузчик.
- [ECS API](ECS/README.md) — сущности, компоненты и запросы.
- [Индекс проектов](../PROJECT_INDEX.md) — проекты `Engine.Audio`, `Engine.Audio.OpenAL`, `Engine.Runtime` и `Engine.Hosting.Desktop`.
- [Матрица поддержки](../SUPPORT_MATRIX.md) — подтверждённые ограничения форматов, времени жизни и стандартной desktop-композиции.
