# Engine.Audio — Audio API

Практическое руководство по загрузке звуковых ресурсов, воспроизведению, управлению источниками и слушателем, а также интеграции аудио с ECS и Runtime.

## 1. Модель аудиосистемы

Аудиоподсистема разделена по ответственности:

| Проект / слой | Ответственность |
|---|---|
| `Engine.Audio` | Общие контракты устройства, буфера, источника, слушателя и менеджера; аудиоданные, WAV-загрузка и ECS-компоненты |
| `Engine.Audio.OpenAL` | Реализация общих контрактов через OpenAL |
| `Engine.Audio.Null` | Беззвучный backend с логическим воспроизведением |
| `Engine.Hosting.Desktop` / `Engine.Hosting.Desktop.SilkNet` | Выбор и владение аудиокомпозицией; SilkNet задаёт OpenAL по умолчанию |
| `Engine.Runtime` | `AudioEcsSystem`: обновление источников и слушателя из ECS-компонентов |

Игровой код, которому достаточно стандартного desktop-host, обычно работает через `IAudioManager`. Это сохраняет независимость от конкретной реализации аудиоустройства.

Основные пространства имён:

- `Engine.Audio` — `IAudioManager`, `IAudioDevice`, `IAudioBuffer`, `IAudioSource`, `IAudioListener`, `AudioManager`;
- `Engine.Audio.Data` — `AudioData`, `AudioFormat`;
- `Engine.Audio.Loading` — `AudioLoader`, `IAudioDecoder`, `IAudioDataProvider`, `AssetAudioDataProvider`;
- `Engine.Audio.Resources` — `AudioResourceManager`, `IAudioResourceManager`;
- `Engine.Audio.Components` — `AudioSourceComponent`, `AudioListenerComponent`;
- `Engine.Audio.OpenAL` — OpenAL device, buffers, sources и listener;
- `Engine.Audio.Null` — `NullAudioDevice`;
- `Engine.Hosting.Desktop` — `DesktopAudioOptions`, `AudioAvailabilityMode`, `DesktopAudioDataMode`;
- `Engine.Runtime` — `AudioEcsSystem`; `Engine.Runtime.Audio.Content` — `AudioDataContentLoader`, `ContentAudioDataProvider`, `RegisterAudioLoaders()`.

## 2. Доступ через DesktopGameHost

В приложении, созданном через `DesktopGameHost`, менеджер доступен через `DesktopGameHostContext.Audio`:

~~~csharp
using Engine.Core.Assets;

var sound = context.Audio.Load(
    new AssetPath("Audio/click.wav"));
~~~

Перед обращением проверяй `context.HasAudio`, если приложение допускает отсутствие аудиосервиса. Свойство `Audio` выбрасывает `InvalidOperationException`, если сервис отсутствует.

Свойство имеет тип `IAudioManager`. Оно предоставляет загрузку буферов, создание источников, ручное и управляемое воспроизведение, обновление управляемых источников и создание слушателя.

Host использует общий `IAssetSource`. `DesktopAudioOptions.DataMode` выбирает `Standalone` (по умолчанию) или `ContentPipeline`. Во втором режиме host регистрирует AudioData loader, а адаптер Runtime получает AudioData через ContentManager и освобождает свою ссылку после получения данных. Backend-буферы остаются в отдельном кеше Audio. SilkNet сохраняет выбранный DataMode. Disabled не требует аудиозагрузчика или устройства.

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

Кэш принадлежит `AudioManager`. `IsLoaded(path)` и `TryGet(path, out buffer)` не инициируют загрузку; ожидающая загрузка не считается загруженной. `Unload(path)` отменяет ожидающую загрузку и освобождает буфер, `UnloadAll()` обрабатывает весь кеш. Буферы с активными ссылками источников не освобождаются; неудачные записи остаются для повторной попытки. Внешние ссылки игрового кода не учитываются.

Не вызывай `Dispose()` у буфера, полученного через `context.Audio.Load()`, пока он остаётся в кэше менеджера: следующая загрузка этого пути вернёт тот же объект.

### Асинхронная загрузка

`LoadAsync(path, cancellationToken)` и `PreloadAsync(path, cancellationToken)` разделяют совместимые ожидающие запросы по AssetPath. Отмена отдельного ожидания не отменяет остальных; оставшаяся без потребителей подготовка отменяется при Update или следующем запросе. Создание backend-буфера выполняется в контексте устройства при Update. Не блокируй этот поток ожиданием незакешированной загрузки. Синхронный Load может использовать готовые данные или выполнить собственное декодирование, не ожидая фоновой подготовки. Кеш backend-буферов остаётся единым.

`IAudioDataProvider` отделяет получение AudioData от устройства. Автономный provider использует AudioLoader и IAssetSource; асинхронное чтение требует IAsyncAssetSource. Пользовательские декодеры реализуют IAudioDecoder; AudioLoader выбирает подходящий декодер и отклоняет неоднозначный выбор. Декодирование не гарантирует перенос CPU-работы в отдельный поток.

### Форматы файлов

Встроенный декодер `AudioLoader` поддерживает файлы с расширением `.wav`. Декодер принимает RIFF/WAVE с несжатым PCM:

| Параметр | Поддерживаемые значения |
|---|---|
| Код формата WAV | PCM (`1`) |
| Количество каналов | 1 или 2 |
| Разрядность | 8 или 16 бит на сэмпл |
| Частота дискретизации | Положительное значение |

Декодер проверяет структуру RIFF, наличие чанков `fmt ` и `data`, размер чанков, block alignment и byte rate. Пустые файлы, повреждённые структуры, другие WAV-кодеки, иное число каналов или разрядность отклоняются. Другие расширения требуют пользовательского декодера.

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
| `State` | Текущее состояние `AudioPlaybackState` |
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

using var source = context.Audio.Play(sound);
~~~

Возвращённый источник остаётся ресурсом вызывающего кода. Его нужно сохранить, пока требуется управлять воспроизведением, а затем освободить.

### Состояние и управляемое воспроизведение

`IAudioSource.State` возвращает `AudioPlaybackState`: Ready, Playing, Paused, Stopped или Completed. Естественное окончание незацикленного звука соответствует Completed, явная остановка — Stopped, Rewind возвращает Ready. Play продолжает приостановленный источник; освобождённый источник не является отдельным состоянием. Общего события завершения и позиции проигрывания пока нет.

Для одноразовых звуков без ручного управления:

~~~csharp
var sound = context.Audio.Load(
    new AssetPath("Audio/click.wav"));

context.Audio.PlayOneShot(sound);
~~~

Менеджер владеет таким источником и освобождает его при Completed или Stopped во время Update(). При ошибке очистки остальные источники обрабатываются, неосвобождённые остаются для повторной попытки; ошибки агрегируются. При самостоятельном использовании менеджера вызывай Update() регулярно.

### Владение источниками и буферами

- Буфер из Load принадлежит кешу менеджера; не освобождай его вручную.
- CreateSource и Play возвращают источники, принадлежащие вызывающему коду; освобождай их явно.
- PlayOneShot передаёт владение источником менеджеру.
- OpenAL отслеживает созданные ресурсы и ссылки источников на буферы. Освобождение буфера с назначенными источниками отклоняется, даже если воспроизведение остановлено.
- При shutdown менеджер освобождает оставшиеся источники через устройство, затем кеш буферов и устройство. Неудавшиеся зависимые этапы shutdown допускают повторную попытку; обычные операции после начала shutdown запрещены.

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

Во время `EngineRuntime.Update()` при наличии аудиосервиса сначала вызывается `Services.Audio.Update()` независимо от ECS. Затем Runtime проверяет наличие аудиокомпонентов. При их наличии он лениво создаёт `AudioEcsSystem` и вызывает его `Update(deltaSeconds)`. Система не добавляется в обычный `SystemScheduler`; вызов выполняется самим `EngineRuntime`.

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
- `Samples` — аудиоданные в виде `ReadOnlyMemory<byte>`;
- `FrameCount` — число аудиокадров;
- `Duration` — длительность (`TimeSpan`).

Конструктор проверяет положительную частоту, непустой массив данных и соответствие длины данных размеру полного аудиокадра.

### IAudioDevice

Для реализации другого backend используется `IAudioDevice`:

~~~csharp
public interface IAudioDevice : IDisposable
{
    AudioCapabilities Capabilities => AudioCapabilities.None;
    IAudioBuffer CreateBuffer(AudioData data);
    IAudioSource CreateSource(IAudioBuffer buffer);
    IAudioListener CreateListener();
    void ReleaseSources();
    void ValidateExecutionContext() { }
}
~~~

Реализация устройства отвечает за создание собственных буферов, источников и listener. Все эти объекты должны реализовывать соответствующие общие контракты и корректно освобождать принадлежащие backend ресурсы.

OpenAL и Null проверяют, что буфер, переданный при создании источника, создан тем же экземпляром устройства. Буфер из другого устройства или другого backend не подходит.

### AudioResourceManager

`Engine.Audio.Resources.AudioResourceManager` — отдельный публичный низкоуровневый менеджер буферов с интерфейсом `IAudioResourceManager`. Он предоставляет:

- `Load(path)`, `LoadAsync(path, cancellationToken)`, `PreloadAsync(path, cancellationToken)`;
- `PrepareAsync(path, cancellationToken)` — подготовка AudioData без создания буфера;
- `LoadPrepared(path, data)` — создание или получение кешированного буфера в контексте устройства;
- `IsLoaded(path)`;
- `TryGet(path, out buffer)`;
- `Unload(path)`;
- `UnloadAll()`;
- `Dispose()` и `ShutdownAsync()`.

 `AudioManager` держит свой экземпляр ресурсного менеджера приватно и не предоставляет его через `IAudioManager` или `DesktopGameHostContext`.

У `AudioResourceManager` нет счётчика внешних ссылок игрового кода. OpenAL отклоняет освобождение буфера, пока к нему привязан источник. При неудачном освобождении запись сохраняется в кеше для повторной попытки. Вызывающий код по-прежнему отвечает за использование полученных ссылок.

## 9. Backend composition, capabilities и жизненный цикл

`SilkNetDesktopHost` по умолчанию передаёт фабрику OpenAL в общий `DesktopGameHost`. Общий host не зависит от OpenAL и выбирает устройство через `DesktopGameHostOptions.Audio` (`DesktopAudioOptions`).

| AudioAvailabilityMode | Поведение |
|---|---|
| Required (по умолчанию) | Ошибка создания устройства прерывает запуск |
| Optional | При `AudioDeviceUnavailableException` используется Null Audio |
| Disabled | Аудиосервис отсутствует, фабрика не вызывается |

~~~csharp
using Engine.Hosting.Desktop;
using Engine.Audio.Null;

var options = new DesktopGameHostOptions
{
    Audio = new DesktopAudioOptions
    {
        Mode = AudioAvailabilityMode.Optional,
        DeviceFactory = () => new NullAudioDevice()
    }
};
~~~

Пример явно выбирает Null Audio. Для стандартного OpenAL с fallback достаточно Optional без собственной фабрики при запуске через SilkNetDesktopHost. Прямой вызов DesktopGameHost в Required/Optional требует явной фабрики. Фабрика должна возвращать новый ненулевой экземпляр устройства и самостоятельно очищать частично созданные ресурсы при исключении. После успешного возврата владение переходит к композиции, затем к AudioManager.

Optional не скрывает произвольные ошибки, включая отсутствие native-библиотек, ошибки создания контекста и ошибки очистки. OpenAL классифицирует невозможность открыть устройство по умолчанию как AudioDeviceUnavailableException.

### Capabilities

`IAudioDevice.Capabilities` и `IAudioManager.Capabilities` возвращают флаги `AudioCapabilities`. Базовые операции воспроизведения доступны независимо от дополнительных флагов.

| Backend | Capabilities |
|---|---|
| OpenAL | AudioOutput, SpatialAudio |
| Null | None |

Null Audio моделирует состояния, естественное завершение, pause/resume, pitch и looping через TimeProvider без физического вывода. Буферы хранят длительность, а не PCM; пространственные параметры не обрабатываются. Нет фонового потока. Null сохраняет проверки владения и потока владельца.

### Жизненный цикл

OpenAL требует выполнения операций в потоке владельца устройства. Менеджер проверяет контекст исполнения, включая попадания в кеш. Нативные операции защищены общей блокировкой контекста OpenAL и проверками AL/ALC ошибок. Пауза fixed simulation не останавливает аудио; при полной остановке Update очистка завершённых one-shot откладывается до возобновления или shutdown.

Runtime не владеет переданным AudioManager: сначала освобождаются ECS-источники и listener, затем host освобождает менеджер и устройство. При отсутствии сервиса (`HasAudio == false`) Runtime пропускает аудио-обновление; прямой доступ к Audio выбрасывает InvalidOperationException. Null Audio, напротив, является полноценным логическим сервисом (`HasAudio == true`).

`ShutdownAsync()` у IAudioManager и IAudioResourceManager инициируется в контексте устройства: отменяет операции, синхронно освобождает backend-ресурсы и ожидает завершения подготовки. AudioResourceManager не владеет внешними устройством и provider. Синхронный Dispose не ожидает фоновые операции; при необходимости дождаться их используй ShutdownAsync. Desktop Host завершает Audio перед ContentManager. Поставщик, игнорирующий отмену, может задержать shutdown неопределённо долго; при синхронном завершении host подготовка не должна зависеть от заблокированного потока владельца. Ошибки backend не отменяют ожидание уже отслеживаемой подготовки; повторная попытка освобождения возможна в контексте устройства.

После Dispose можно создать новый экземпляр устройства и менеджера. Старые ресурсы не переносятся. Автоматическое восстановление потерянного устройства и горячая замена backend не реализованы. При ручной композиции можно передать собственный IAudioDevice в AudioManager или IAudioManager в EngineRuntimeServices.

## 10. Практические правила и текущие ограничения

- Используй `context.Audio` и `IAudioManager`, если игровой код не должен зависеть от OpenAL.
- Держи ассеты звука относительно корня `Assets` и загружай их по `AssetPath`.
- Переиспользуй загруженный `IAudioBuffer`; создавай отдельный источник для каждого независимого воспроизведения.
- Освобождай вручную созданные `IAudioSource` до освобождения `IAudioManager`.
- Не освобождай вручную буферы из кэша `AudioManager`.
- Для ECS-аудио добавляй к аудиокомпонентам `WorldTransform2D`; оставляй не более одного активного listener.
- Не рассчитывай на автоматическое следование listener за камерой или на учёт поворота 2D-трансформации.
- Для текущего загрузчика используй PCM WAV: mono/stereo, 8/16 бит.
- Потоковая загрузка, дополнительные аудиоформаты, горячее переключение устройства, несколько активных listener и универсальное событие окончания воспроизведения в текущем API отсутствуют.

## 11. Связанные документы

- [Core API](Core.md) — игровой цикл, ресурсы и `AssetPath`.
- [Content API](Content.md) — общий источник ассетов и типизированная загрузка ресурсов; опциональная интеграция аудиоданных через ContentPipeline.
- [ECS API](ECS/README.md) — сущности, компоненты и запросы.
- [Индекс проектов](../PROJECT_INDEX.md) — проекты `Engine.Audio`, `Engine.Audio.OpenAL`, `Engine.Audio.Null`, `Engine.Runtime` и `Engine.Hosting.Desktop`.
- [Матрица поддержки](../SUPPORT_MATRIX.md) — подтверждённые ограничения форматов, времени жизни и стандартной desktop-композиции.
