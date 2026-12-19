/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.Text.Json;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Экран устройства как данные: одна запись справочника <c>Standards\screen_presets.json</c>.
/// Размеры, прокрутка и шапка — свойства экрана, а не числа в коде окна.
/// </summary>
public sealed class ScreenPreset
{
    public ScreenPreset(string id, string label, int width, int height, bool noScroll)
    {
        Id = id;
        Label = label;
        Width = width;
        Height = height;
        NoScroll = noScroll;
    }

    public string Id { get; }

    public string Label { get; }

    public int Width { get; }

    public int Height { get; }

    /// <summary>Экран без прокрутки: всё видно сразу (встроенный дисплей 480×480).</summary>
    public bool NoScroll { get; }
}

/// <summary>
/// Справочник экранов. Пульт показывает в своей полосе те же экраны, что редактор
/// и Веб-шапка: новый пресет в данных — новая кнопка в окне, без правок кода.
/// </summary>
public static class ScreenPresets
{
    private const string FileName = "screen_presets.json";

    /// <summary>Все экраны из справочника. Нет файла или он битый — пустой список.</summary>
    public static IReadOnlyList<ScreenPreset> Load(string root)
    {
        var list = new List<ScreenPreset>();
        try
        {
            var file = Path.Combine(root, "Standards", FileName);
            if (!File.Exists(file))
            {
                return list;
            }

            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            if (!doc.RootElement.TryGetProperty("presets", out var presets) || presets.ValueKind != JsonValueKind.Array)
            {
                return list;
            }

            foreach (var item in presets.EnumerateArray())
            {
                var id = Text(item, "id");
                if (id.Length == 0)
                {
                    continue;
                }

                var label = Text(item, "label");
                list.Add(new ScreenPreset(
                    id,
                    label.Length > 0 ? label : id,
                    Number(item, "width"),
                    Number(item, "height"),
                    Flag(item, "noScroll")));
            }
        }
        catch
        {
            // Битый справочник не должен ломать пульт: показываем панель как есть.
        }

        return list;
    }

    /// <summary>
    /// Форма экрана, объявленная панелью проекта (<c>panel.mode</c>). Пусто — панель
    /// форму не называет, и страница решает сама (по ширине окна или по выбору человека).
    /// </summary>
    public static string DeclaredPanelMode(string? schemePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(schemePath))
            {
                return string.Empty;
            }

            var dir = Path.GetDirectoryName(schemePath);
            if (string.IsNullOrWhiteSpace(dir))
            {
                return string.Empty;
            }

            var panel = Path.Combine(dir, "panel.json");
            if (!File.Exists(panel))
            {
                return string.Empty;
            }

            using var doc = JsonDocument.Parse(File.ReadAllText(panel));
            return doc.RootElement.TryGetProperty("mode", out var mode) && mode.ValueKind == JsonValueKind.String
                ? (mode.GetString() ?? string.Empty).Trim()
                : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? (value.GetString() ?? string.Empty).Trim()
            : string.Empty;

    private static int Number(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.TryGetInt32(out var number) ? number : 0;

    private static bool Flag(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
}
