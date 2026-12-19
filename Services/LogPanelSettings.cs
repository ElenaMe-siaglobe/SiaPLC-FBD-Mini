/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Наши настройки в ui.json: высота журнала и состояние дополнительных панелей.
/// Файл принадлежит внешний кит настроек, поэтому трогаем только свои ключи и не переписываем чужие.
/// внешний кит настроек при сохранении пересобирает ui.json из своей модели и наши ключи теряет —
/// поэтому значения переписываются при каждом изменении и при закрытии окна.
/// </summary>
public static class LogPanelSettings
{
    public const double Default = 170;
    public const double Min = 90;
    public const double Max = 420;

    private const string Section = "log_panel";
    private const string HeightKey = "height";
    private const string FormOpenKey = "form_open";
    private const string StartMaximizedKey = "start_maximized";
    private const string PanelIconsKey = "panel_icons";

    public static double Load(string root) =>
        Math.Clamp(Read(root)[Section]?[HeightKey]?.GetValue<double>() ?? Default, Min, Max);

    /// <summary>Записать высоту, сохранив все остальные настройки кита как есть.</summary>
    public static void Save(string root, double height) =>
        Write(root, node => node[Section] = Ensure(node[Section], HeightKey, Math.Round(Math.Clamp(height, Min, Max), 0)));

    /// <summary>Открыта ли панель «Форма» — по умолчанию закрыта.</summary>
    public static bool LoadFormOpen(string root) =>
        Read(root)[Section]?[FormOpenKey]?.GetValue<bool>() ?? false;

    public static void SaveFormOpen(string root, bool open) =>
        Write(root, node => node[Section] = Ensure(node[Section], FormOpenKey, open));

    /// <summary>Разворачивать окно при запуске — по умолчанию нет.</summary>
    public static bool LoadStartMaximized(string root) =>
        Read(root)[Section]?[StartMaximizedKey]?.GetValue<bool>() ?? false;

    public static void SaveStartMaximized(string root, bool on) =>
        Write(root, node => node[Section] = Ensure(node[Section], StartMaximizedKey, on));

    /// <summary>«Блоки» и «Свойства» иконками вместо текста — по умолчанию текст.</summary>
    public static bool LoadPanelIcons(string root) =>
        Read(root)[Section]?[PanelIconsKey]?.GetValue<bool>() ?? false;

    public static void SavePanelIcons(string root, bool on) =>
        Write(root, node => node[Section] = Ensure(node[Section], PanelIconsKey, on));

    /// <summary>Копия секции с заменой одного ключа: чужие ключи внутри секции сохраняются.</summary>
    private static JsonObject Ensure(JsonNode? section, string key, JsonNode? value)
    {
        var copy = section is JsonObject existing
            ? (JsonObject)existing.DeepClone()
            : new JsonObject();
        copy[key] = value;
        return copy;
    }

    private static JsonObject Read(string root)
    {
        try
        {
            var path = Path.Combine(root, "ui.json");
            if (!File.Exists(path))
            {
                return new JsonObject();
            }

            return JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? new JsonObject();
        }
        catch
        {
            return new JsonObject();
        }
    }

    private static void Write(string root, Action<JsonObject> change)
    {
        try
        {
            var path = Path.Combine(root, "ui.json");
            var node = Read(root);
            change(node);
            File.WriteAllText(path, node.ToJsonString(new JsonSerializerOptions { WriteIndented = true }),
                new System.Text.UTF8Encoding(false));
        }
        catch
        {
            // Настройки — не повод падать: значение просто вернётся к умолчанию.
        }
    }
}
