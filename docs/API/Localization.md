# Engine.Localization — Localization API

Практическое руководство по локалям, ключам переводов, таблицам строк и поиску текста через LocalizationManager.

## 1. Границы подсистемы

Проект Engine.Localization не имеет прямых зависимостей от других проектов VibeEngine2. Он предоставляет небольшую in-memory модель локализации:

| Тип | Назначение |
|---|---|
| Locale | Код языка и необязательного региона |
| LocalizationKey | Непустой строковый ключ перевода |
| LocalizationEntry | Пара ключа и текста |
| LocalizationTable | Набор строк для одной Locale |
| LocalizationManager | Активная локаль, fallback и поиск строк |

Подсистема не отвечает за чтение файлов, импорт переводов, сериализацию, хранение языковых ресурсов, связывание строк с UI или автоматическое обновление представлений. Приложение само создаёт или загружает таблицы, добавляет их в manager и вызывает API локализации.

## 2. Locale

Locale — readonly record struct с Language, Region и Code.

~~~csharp
using Engine.Localization;

var locale = new Locale("ru_ru");

Console.WriteLine(locale.Language); // ru
Console.WriteLine(locale.Region);   // RU
Console.WriteLine(locale.Code);     // ru-RU
~~~

Конструктор выполняет нормализацию:

1. Обрезает пробелы по краям.
2. Заменяет символ подчёркивания на дефис.
3. Разделяет строку на языковую и необязательную региональную части.
4. Приводит язык к нижнему регистру, регион — к верхнему.

Проверки текущей реализации:

- код не может быть пустым или состоять только из пробелов;
- после разделения должна остаться хотя бы одна часть;
- допускается не более двух частей: язык и регион;
- длина языка должна быть от 2 до 8 символов.

Это упрощённая модель language/region, а не полноценная реализация BCP 47 или CultureInfo. Регион приводится к верхнему регистру, но его формат не проходит отдельную проверку по справочнику регионов.

Locale без региона имеет Code, равный Language. Например, Locale("en-US") и Locale("en") — разные значения и используются как отдельные ключи таблиц.

## 3. LocalizationKey и LocalizationEntry

### LocalizationKey

LocalizationKey — readonly record struct, представляющий ключ перевода.

~~~csharp
var key = new LocalizationKey("menu.play");
~~~

Конструктор отклоняет null, пустую строку и строку из пробелов, затем обрезает пробелы по краям. Также есть неявное преобразование из string, поэтому строковый литерал можно передавать напрямую методам, ожидающим LocalizationKey:

~~~csharp
table.Set("menu.play", "Play");
var text = manager.Get("menu.play");
~~~

Ключи не переводятся и не нормализуются по регистру; сравнение строкового Value чувствительно к регистру (menu.play и Menu.Play — разные ключи). Используй стабильные идентификаторы вроде menu.play или inventory.empty, а не исходный текст на одном из языков.

### LocalizationEntry

LocalizationEntry — readonly record struct с двумя полями данных:

- Key — LocalizationKey;
- Text — строка перевода.

Это пассивная модель пары «ключ — текст». LocalizationTable в текущем API работает напрямую с LocalizationKey и string; отдельного API перечисления LocalizationEntry из таблицы нет.

## 4. LocalizationTable

Каждая LocalizationTable привязана к одной неизменяемой Locale и хранит соответствия LocalizationKey -> string.

Основные члены:

| Член | Поведение |
|---|---|
| Locale | Локаль таблицы |
| Count | Количество строк |
| Set(key, text) | Добавить или заменить перевод |
| Remove(key) | Удалить ключ, вернуть результат |
| Contains(key) | Проверить наличие ключа |
| TryGet(key, out text) | Получить текст без исключения |
| Clear() | Удалить все строки |

Set отклоняет null, пустой текст и строку из пробелов. Повторный Set для того же ключа заменяет прежний текст. Таблица не выполняет поиск по fallback — это ответственность LocalizationManager.

~~~csharp
var english = new LocalizationTable(new Locale("en"));

english.Set("menu.play", "Play");
english.Set("menu.quit", "Quit");

if (english.TryGet("menu.play", out var text))
{
    Console.WriteLine(text);
}
~~~

LocalizationTable — изменяемый набор строк. AddTable в manager регистрирует таблицу по её Locale; добавление другой таблицы с той же Locale заменяет предыдущую запись целиком, а не объединяет строки.

## 5. LocalizationManager

LocalizationManager управляет активной локалью и таблицами.

~~~csharp
var localization = new LocalizationManager(new Locale("en-US"));

localization.SetLocale(new Locale("ru-RU"));
localization.SetFallbackLocale(new Locale("en-US"));

localization.AddTable(englishTable);
localization.AddTable(russianTable);
~~~

Основные свойства и методы:

- CurrentLocale — активная Locale; изменяется через SetLocale.
- FallbackLocale — необязательная дополнительная Locale; задаётся через SetFallbackLocale(Locale?).
- AddTable(table) — добавить или заменить таблицу для её Locale.
- RemoveTable(locale) — удалить таблицу.
- TryGetTable(locale, out table) — получить таблицу по точной Locale.
- TryGet(key, out text) — выполнить поиск с fallback, вернуть false при отсутствии текста.
- Get(key) — вернуть найденный текст или сам ключ, если перевод не найден.
- Format(key, arguments) — отформатировать найденный текст или ключ.

### Порядок поиска

LocalizationManager.TryGet использует строгую последовательность:

1. Точная таблица CurrentLocale.
2. Если у CurrentLocale есть Region — таблица только по Language без региона.
3. Точная таблица FallbackLocale, если она задана.
4. Если у FallbackLocale есть Region — таблица по Language без региона.

Поиск прекращается на первом найденном ключе. Автоматического поиска по другим регионам, системному языку ОС или списку нескольких fallback-локалей нет.

Пример: активна ru-RU, fallback задан en-US.

- Сначала проверяется ru-RU.
- Затем ru.
- Затем en-US.
- Затем en.

Таким образом, региональная таблица имеет приоритет над языковой таблицей в рамках одной и той же ступени поиска.

~~~csharp
var localization = new LocalizationManager(new Locale("ru-RU"));
localization.SetFallbackLocale(new Locale("en-US"));

var russian = new LocalizationTable(new Locale("ru"));
russian.Set("menu.play", "Играть");

var englishUs = new LocalizationTable(new Locale("en-US"));
englishUs.Set("menu.play", "Play");

localization.AddTable(russian);
localization.AddTable(englishUs);

string play = localization.Get("menu.play"); // Играть
~~~

Get возвращает LocalizationKey.Value, когда перевод отсутствует. Это позволяет не получать null в обычном UI-вызове, но также означает, что забытый или отсутствующий перевод может отображаться как технический ключ.

## 6. Форматирование строк

Format использует стандартный composite formatting .NET через string.Format:

~~~csharp
var table = new LocalizationTable(new Locale("en"));
table.Set("welcome", "Hello, {0}!");

var localization = new LocalizationManager(new Locale("en"));
localization.AddTable(table);

string greeting = localization.Format("welcome", "Player");
// Hello, Player!
~~~

Форматирование выполняется после обычного поиска с fallback. Если аргументы не переданы, метод возвращает текст без вызова string.Format.

Важно: Locale управляет выбором таблицы, но не устанавливает CultureInfo.CurrentCulture. Числовые, денежные и датовые значения форматируются по текущей культуре .NET-потока, а не автоматически по Locale.Code. При необходимости приложение должно отдельно управлять культурой форматирования или передавать уже подготовленные значения.

Для некорректных composite format placeholders или несовместимых аргументов стандартный string.Format может выбросить FormatException. Отдельного валидатора шаблонов в LocalizationManager нет.

## 7. Загрузка данных и интеграция с приложением

В Engine.Localization сейчас нет:

- Content loader или встроенного файлового формата таблиц;
- JSON/CSV/RESX serializer или importer;
- автоматической регистрации таблиц в DesktopGameHost или EngineRuntime;
- события изменения CurrentLocale или уведомления подписчиков;
- автоматического обновления UI bindings;
- pluralization rules, ICU message formatting или именованных аргументов.

Таблицы создаются приложением или заполняются внешним загрузчиком. После регистрации manager выполняет поиск только по уже добавленным таблицам. При смене локали UI-код должен самостоятельно запросить значения повторно и обновить отображение.

Подсистема не зависит от Engine.Content, поэтому загрузку файлов локализации следует проектировать на уровне приложения или отдельной интеграции, не приписывая её текущему API.

## 8. Проверки реализации

В Engine.Tests/Localization находятся:

- LocaleTests — нормализация language/region, локаль без региона и отклонение кода более чем с двумя частями;
- LocalizationManagerTests — поиск по точной локали, fallback, возврат ключа при отсутствии перевода, Format, переход от региональной таблицы к языковой и приоритет точной fallback-локали над fallback-языком.

Документ описывает существующий контракт. Наличие этих проверок не следует трактовать как подтверждение поддержки полного стандарта BCP 47, правил множественного числа или форматирования по locale culture.

## 9. Связанные документы

- [Content API](Content.md) — общая инфраструктура ресурсов; встроенной загрузки LocalizationTable в текущей подсистеме нет.
- [Core API](Core.md) — базовая инфраструктура движка.
- [API README](README.md) — индекс практической API-документации.
