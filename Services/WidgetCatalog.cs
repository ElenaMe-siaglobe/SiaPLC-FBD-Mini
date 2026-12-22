/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Каталог виджетов панели для холста: читает мастер-стандарт <c>Standards\widgets</c>
/// или фактическую папку файлов <c>Стандарт\widgets</c> (в поставке встречались обе).
/// (в каждой папке — widget.json, widget.html, widget.js, widget.css).
/// Стандарт — единственный источник: страница ничего не додумывает, а показывает
/// ровно то, что лежит в стандарте. Сами файлы виджетов программа не правит и не копирует.
/// </summary>
public static class WidgetCatalog
{
    /// <summary>Высота шапки карточки блока на холсте (совпадает с .fbd-head).</summary>
    public const int BlockHeadHeight = 50;

    /// <summary>Потолок карточки на холсте: огромные виджеты не должны съесть весь чертёж.</summary>
    private const int MaxBlockWidth = 900;

    private const int MaxBlockHeight = 620;

    /// <summary>
    /// Размеры по умолчанию в px — те же, что у карточки в редакторе интерфейса
    /// старшего брата (SiaPLC-AiStudio, WIDGET_TYPES). Здесь только ширина/высота
    /// рабочей области: высота шапки добавляется выше.
    /// Нет виджета в таблице — берётся запасной размер 320×200.
    /// </summary>
    private static readonly Dictionary<string, (int W, int H)> StandardSizes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["segclock_small"] = (340, 120),
        ["temperature_big"] = (200, 92),
        ["status_lamp"] = (170, 80),
        ["value_meter"] = (230, 96),
        ["info_value"] = (150, 70),
        ["firmware_version"] = (660, 78),
        ["json_view"] = (992, 520),
        ["bench_panel"] = (992, 520),
        ["programs_board"] = (992, 520),
        ["progress_bar"] = (360, 86),
        ["step_timeline"] = (520, 76),
        ["action_button"] = (160, 46),
        ["tab_menu"] = (520, 44),
        ["settings_menu"] = (220, 220),
        ["gauge_bar"] = (320, 96),
        ["thermometer"] = (180, 220),
        ["pressure_dial"] = (280, 320),
        ["pressure_led"] = (320, 180),
        ["pressure_arc"] = (280, 240),
        ["pressure_vacuum"] = (280, 340),
        ["autoclave_settings"] = (520, 360),
        ["hmi_list"] = (520, 360),
        ["hmi_table"] = (420, 240),
        ["hmi_form"] = (620, 480),
        ["mode_selector"] = (360, 200),
        ["slider_control"] = (360, 80),
        ["matrix_probe_settings"] = (720, 330),
        ["wifi_setup"] = (360, 300)
    };

    /// <summary>
    /// Канонический каталог виджетов принадлежит SiaPLC-HMI-Mini. Историческую
    /// локальную копию в FBD читаем только если она ещё есть у старой сборки;
    /// новые проекты берут виджеты из соседнего HMI-Mini без копирования в FBD.
    /// </summary>
    public static string Root(string baseDir)
    {
        var latin = Path.Combine(baseDir, "Standards", "widgets");
        var cyrillic = Path.Combine(baseDir, "Стандарт", "widgets");

        static bool HasWidgetFiles(string dir)
        {
            try
            {
                return Directory.Exists(dir)
                    && Directory.EnumerateFiles(dir, "widget.json", SearchOption.AllDirectories).Any();
            }
            catch
            {
                return false;
            }
        }

        if (HasWidgetFiles(latin)) return latin;
        if (HasWidgetFiles(cyrillic)) return cyrillic;
        try
        {
            var parent = Directory.GetParent(Path.GetFullPath(baseDir).TrimEnd(Path.DirectorySeparatorChar));
            if (parent is not null)
            {
                var hmi = Path.Combine(parent.FullName, "SiaPLC-HMI-Mini", "Standards", "widgets");
                if (HasWidgetFiles(hmi)) return hmi;
            }
        }
        catch
        {
            // Нет соседнего HMI-Mini — работает прежний путь «каталога нет».
        }
        return Directory.Exists(cyrillic) && !Directory.Exists(latin) ? cyrillic : latin;
    }

    /// <summary>Папка виджета по id в каноническом дереве HMI-Mini (в т.ч. вложенном).</summary>
    public static string? FindDir(string baseDir, string id)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Contains('/') || id.Contains('\\') || id.Contains("..")) return null;
        try
        {
            var root = Root(baseDir);
            var flat = Path.Combine(root, id);
            if (File.Exists(Path.Combine(flat, "widget.json"))) return flat;
            if (!Directory.Exists(root)) return null;
            return Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories)
                .FirstOrDefault(dir => Path.GetFileName(dir).Equals(id, StringComparison.OrdinalIgnoreCase)
                    && File.Exists(Path.Combine(dir, "widget.json")));
        }
        catch
        {
            return null;
        }
    }

    public static string? FindFile(string baseDir, string id, string name)
    {
        var dir = FindDir(baseDir, id);
        if (dir is null || string.IsNullOrWhiteSpace(name) || name.Contains('/') || name.Contains('\\') || name.Contains("..")) return null;
        var file = Path.Combine(dir, name);
        return File.Exists(file) ? file : null;
    }

    /// <summary>
    /// Список виджетов стандарта. Папка недоступна или записей нет — пустой список:
    /// холст работает как раньше, без виджетов, и не падает.
    /// </summary>
    public static List<Dictionary<string, object?>> Load(string baseDir)
    {
        var result = new List<Dictionary<string, object?>>();
        try
        {
            var root = Root(baseDir);
            if (!Directory.Exists(root))
            {
                Log.Write("каталог виджетов: нет папки " + root);
                return result;
            }

            foreach (var dir in Directory.GetDirectories(root, "*", SearchOption.AllDirectories)
                         .Where(dir => File.Exists(Path.Combine(dir, "widget.json")))
                         .OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
            {
                var id = Path.GetFileName(dir);
                var file = Path.Combine(dir, "widget.json");
                if (!File.Exists(file))
                {
                    continue;
                }

                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(file));
                    var element = doc.RootElement;
                    var (width, height) = DefaultSize(id);
                    object? parametersValue = element.TryGetProperty("params", out var parameters) && parameters.ValueKind == JsonValueKind.Object
                        ? JsonSerializer.SerializeToElement(parameters)
                        : null;
                    object? sizesValue = element.TryGetProperty("sizes", out var sizes)
                        ? JsonSerializer.SerializeToElement(sizes)
                        : null;
                    result.Add(new Dictionary<string, object?>
                    {
                        ["id"] = id,
                        ["name"] = Text(element, "name") ?? id,
                        ["category"] = Text(element, "category") ?? string.Empty,
                        ["purpose"] = Text(element, "purpose") ?? Text(element, "how") ?? string.Empty,
                        ["status"] = Text(element, "status") ?? string.Empty,
                        // Относительный адрес внутри стандарта: страница собирает из него URL.
                        ["dir"] = "widgets/" + id,
                        ["width"] = width,
                        ["height"] = height,
                        ["minWidth"] = 160,
                        ["minHeight"] = BlockHeadHeight + 70,
                        ["params"] = parametersValue,
                        ["sizes"] = sizesValue
                    });
                }
                catch (Exception ex)
                {
                    SessionLog.System("виджет не прочитан: " + id + " — " + ex.Message);
                }
            }
        }
        catch (Exception ex)
        {
            // Проблема с папкой стандарта не должна ронять редактор: холст
            // работает и без списка виджетов.
            Log.Write("каталог виджетов: " + ex);
            SessionLog.System("каталог виджетов не прочитан: " + ex.Message);
        }

        Log.Write("виджетов в каталоге: " + result.Count);
        return result
            .OrderBy(item => item["category"] as string, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item["name"] as string, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Размер карточки по умолчанию: рабочая область виджета плюс шапка.</summary>
    public static (int W, int H) DefaultSize(string id)
    {
        var (w, h) = StandardSizes.TryGetValue(id, out var size) ? size : (320, 200);
        return (Math.Clamp(w, 160, MaxBlockWidth), Math.Clamp(h + BlockHeadHeight, BlockHeadHeight + 70, MaxBlockHeight));
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
