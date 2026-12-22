/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Постоянные значения программы в одном месте: имя, версия, порт локального API.
/// Порт — рабочая настройка, а не константа: читается из config.json рядом с exe
/// (минимум { "port": 48841 }). Нет файла или поле битое — берётся порт по умолчанию,
/// он же зарегистрирован в реестре программ.
/// </summary>
public static class AppConfig
{
    public const string ProgramId = "SiaPLC-FBD-Mini";

    public const string ProgramName = "SiaPLC-FBD-Mini";

    /// <summary>Версия — из метаданных собственного EXE, не дублируется в коде.</summary>
    public static string Version => BuildInfo.Semver;

    /// <summary>Порт по умолчанию — совпадает с записью реестра (48841).</summary>
    public const int DefaultApiPort = 48841;

    /// <summary>Действующий порт API: из config.json, иначе <see cref="DefaultApiPort"/>.</summary>
    public static int ApiPort { get; private set; } = DefaultApiPort;

    /// <summary>Порт SiaPLC-Atlas по умолчанию — совпадает с записью реестра (48812).</summary>
    public const int DefaultAtlasPort = 48812;

    /// <summary>Порт локального SiaPLC-Atlas: из config.json, иначе <see cref="DefaultAtlasPort"/>.</summary>
    public static int AtlasPort { get; private set; } = DefaultAtlasPort;

    /// <summary>
    /// Как показывать типы контактов на карточках блоков: "plain" — понятные
    /// подписи (Да/Нет, Целое, Дробное, Строка), "code" — машинные имена
    /// (bool, int, real, string). На паспорта и .tpl-кодогенерацию не влияет.
    /// </summary>
    public static string PortTypeMode { get; private set; } = "plain";

    public static string NormalizePortTypeMode(string? mode) =>
        string.Equals(mode, "code", StringComparison.OrdinalIgnoreCase) ? "code" : "plain";

    /// <summary>Виртуальный хост страницы редактора.</summary>
    public const string WebHostName = "fbd.local";

    /// <summary>
    /// Виртуальный хост мастер-стандарта виджетов: папка Standards рядом с exe.
    /// Отдельный хост, а не копия файлов в web\, — стандарт виджетов остаётся один
    /// и тот же для панели, стенда и холста схемы.
    /// </summary>
    public const string WidgetHostName = "fbdwidgets.local";

    /// <summary>Адрес стандарта виджетов для страницы холста (iframe виджета).</summary>
    public const string WidgetBaseUrl = "https://" + WidgetHostName + "/widgets/";

    public const string StartUrl = "https://fbd.local/index.html";

    /// <summary>
    /// Авторская строка для подвала окна по LICENSE_STYLE.md (раздел 3.1):
    /// продукт · SiaGlobe © год · сайт · разработчик · лицензия. Сайт и профиль — ссылки.
    /// </summary>
    public const string LicenseLine =
        ProgramName + " · SiaGlobe © 2026 · Сайт: https://siaplc.ru · Разработчик: Elena Me · https://vk.ru/siaplc · Лицензия: MIT";

    public const string SiteUrl = "https://siaplc.ru";

    public const string AuthorUrl = "https://vk.ru/siaplc";

    /// <summary>
    /// Прочитать порт из config.json рядом с exe. Файла нет или значение вне диапазона —
    /// остаётся порт по умолчанию; это не ошибка запуска.
    /// </summary>
    public static void LoadPort(string baseDir)
    {
        try
        {
            var path = Path.Combine(baseDir, "config.json");
            if (!File.Exists(path))
            {
                return;
            }

            if (JsonNode.Parse(File.ReadAllText(path)) is JsonObject config)
            {
                if (config["port"] is JsonValue value
                    && value.TryGetValue<int>(out var port)
                    && port is >= 1024 and <= 65535)
                {
                    ApiPort = port;
                }

                if (config["atlas_port"] is JsonValue atlasValue
                    && atlasValue.TryGetValue<int>(out var atlasPort)
                    && atlasPort is >= 1024 and <= 65535)
                {
                    AtlasPort = atlasPort;
                }

                if (config["port_type_mode"] is JsonValue modeValue
                    && modeValue.TryGetValue<string>(out var mode))
                {
                    PortTypeMode = NormalizePortTypeMode(mode);
                }
            }
        }
        catch
        {
            // битый config.json — работаем на порту по умолчанию
        }
    }

    /// <summary>Тема оформления из config.json; без записи — QUBIT-11 (текущий тёмно-синий вид).</summary>
    public static string ReadTheme(string baseDir)
    {
        try
        {
            var path = Path.Combine(baseDir, "config.json");
            if (File.Exists(path)
                && JsonNode.Parse(File.ReadAllText(path)) is JsonObject config
                && config["theme"] is JsonValue value
                && value.TryGetValue<string>(out var theme)
                && !string.IsNullOrWhiteSpace(theme))
            {
                return theme.Trim();
            }
        }
        catch
        {
            // битый конфиг — тема по умолчанию
        }
        return "qubit-11";
    }

    /// <summary>Запомнить выбранную тему в config.json рядом с exe (остальные ключи сохраняются).</summary>
    public static void SaveTheme(string id)
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "config.json");
            JsonObject obj = File.Exists(path)
                ? JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? new JsonObject()
                : new JsonObject();
            obj["theme"] = id;
            File.WriteAllText(path, obj.ToJsonString(new JsonSerializerOptions { WriteIndented = true }),
                new UTF8Encoding(false));
        }
        catch (Exception error)
        {
            Log.Write("тема не сохранена в config.json: " + error.Message);
        }
    }

    /// <summary>Запомнить режим подписей типов контактов в config.json рядом с exe.</summary>
    public static void SavePortTypeMode(string mode)
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "config.json");
            JsonObject obj = File.Exists(path)
                ? JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? new JsonObject()
                : new JsonObject();
            obj["port_type_mode"] = NormalizePortTypeMode(mode);
            File.WriteAllText(path, obj.ToJsonString(new JsonSerializerOptions { WriteIndented = true }),
                new UTF8Encoding(false));
            PortTypeMode = NormalizePortTypeMode(mode);
        }
        catch (Exception error)
        {
            Log.Write("режим подписей типов не сохранён в config.json: " + error.Message);
        }
    }
}
