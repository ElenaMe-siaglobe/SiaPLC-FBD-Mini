/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using SiaPLC.FbdMini.Services;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Локальные настройки оболочки SiaPLC-FBD-Mini: шрифт, масштаб и поведение при старте.
/// Цвета и тема здесь не хранятся — их единственный источник web/themes/*.json (ThemeManager).
/// Файл ui.json остаётся совместимым с прежним форматом, поэтому размеры шрифта,
/// масштаб и «Запускать свёрнуто в трей», выбранные человеком ранее, сохраняются.
/// </summary>
public sealed class UiSettings
{
    public const int NoticeSecondsMin = 1;
    public const int NoticeSecondsMax = 30;
    public const int NoticeSecondsDefault = 10;
    public const int WireHitToleranceMin = 0;
    public const int WireHitToleranceMax = 10;
    public const int WireHitToleranceDefault = 5;
    public const int FitExtraZoomMin = 0;
    public const int FitExtraZoomMax = 10;
    public const int FitExtraZoomDefault = 0;

    public double FontSize { get; set; } = 20;
    public double Zoom { get; set; } = 1.0;
    public bool StartInTray { get; set; } = true;
    public bool OpenMaximized { get; set; } = true;
    /// <summary>Локальный SiaPLC-Atlas по кнопке «?». По умолчанию выключено — открывается онлайн-Атлас.</summary>
    public bool UseLocalAtlas { get; set; }
    /// <summary>Сколько секунд показывается стартовое окно сообщения (бета: от 1 до 30, не отключается).</summary>
    public int NoticeSeconds { get; set; } = NoticeSecondsDefault;
    /// <summary>Невидимая зона захвата вокруг провода на холсте, px в каждую сторону (0…10).</summary>
    public int WireHitTolerance { get; set; } = WireHitToleranceDefault;
    /// <summary>Дополнительное приближение после «Вписать», проценты (0…10) от базового масштаба.</summary>
    public int FitExtraZoomPercent { get; set; } = FitExtraZoomDefault;
}

/// <summary>
/// Своё хранилище локальных настроек вместо внешний кит настроек: читает/пишет ui.json,
/// сообщает об изменениях и применяет их к шрифту окна. Палитру окна ставит ThemeManager.
/// </summary>
public static class UiSettingsStore
{
    private static readonly object Gate = new();
    private static UiSettings _current = new();
    private static string _directory = AppContext.BaseDirectory;

    public static UiSettings Current => _current;

    /// <summary>Изменены шрифт/масштаб/поведение окна. Подписчики применяют оформление.</summary>
    public static event Action? Changed;

    public static void Load(string? directory = null)
    {
        _directory = string.IsNullOrWhiteSpace(directory) ? AppContext.BaseDirectory : directory;
        string path = Path.Combine(_directory, "ui.json");
        var settings = new UiSettings();
        try
        {
            if (File.Exists(path))
            {
                using var document = JsonDocument.Parse(File.ReadAllText(path));
                JsonElement root = document.RootElement;
                if (root.TryGetProperty("font_size", out var font) && font.TryGetDouble(out double size) && size > 4)
                    settings.FontSize = size;
                if (root.TryGetProperty("zoom", out var zoom) && zoom.TryGetDouble(out double scale) && scale > 0.1)
                    settings.Zoom = scale;
                if (root.TryGetProperty("window", out var window) && window.ValueKind == JsonValueKind.Object)
                {
                    if (window.TryGetProperty("start_in_tray", out var tray) && (tray.ValueKind == JsonValueKind.True || tray.ValueKind == JsonValueKind.False))
                        settings.StartInTray = tray.GetBoolean();
                    if (window.TryGetProperty("open_maximized", out var max) && (max.ValueKind == JsonValueKind.True || max.ValueKind == JsonValueKind.False))
                        settings.OpenMaximized = max.GetBoolean();
                }
                if (root.TryGetProperty("use_local_atlas", out var localAtlas)
                    && (localAtlas.ValueKind == JsonValueKind.True || localAtlas.ValueKind == JsonValueKind.False))
                    settings.UseLocalAtlas = localAtlas.GetBoolean();
                if (root.TryGetProperty("notice_seconds", out var notice) && notice.TryGetDouble(out double noticeSeconds)
                    && double.IsFinite(noticeSeconds))
                    settings.NoticeSeconds = Math.Clamp((int)Math.Round(noticeSeconds), UiSettings.NoticeSecondsMin, UiSettings.NoticeSecondsMax);
                if (root.TryGetProperty("wire_hit_tolerance", out var wireHit) && wireHit.TryGetDouble(out double wireHitPx)
                    && double.IsFinite(wireHitPx))
                    settings.WireHitTolerance = Math.Clamp((int)Math.Round(wireHitPx), UiSettings.WireHitToleranceMin, UiSettings.WireHitToleranceMax);
                if (root.TryGetProperty("fit_extra_zoom_percent", out var fitExtra) && fitExtra.TryGetDouble(out double fitExtraPct)
                    && double.IsFinite(fitExtraPct))
                    settings.FitExtraZoomPercent = Math.Clamp((int)Math.Round(fitExtraPct), UiSettings.FitExtraZoomMin, UiSettings.FitExtraZoomMax);
            }
        }
        catch (Exception error)
        {
            Log.Write("ui.json: настройки не прочитаны — " + error.Message);
        }

        _current = settings;
    }

    /// <summary>Сохранить текущие значения в ui.json, не теряя чужие/старые ключи файла.</summary>
    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(_directory);
            string path = Path.Combine(_directory, "ui.json");
            JsonObject root;
            try
            {
                root = File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? new JsonObject() : new JsonObject();
            }
            catch
            {
                root = new JsonObject();
            }

            root["font_size"] = Math.Round(_current.FontSize, 2);
            root["zoom"] = Math.Round(_current.Zoom, 3);
            var window = root["window"] as JsonObject ?? new JsonObject();
            window["start_in_tray"] = _current.StartInTray;
            window["open_maximized"] = _current.OpenMaximized;
            root["window"] = window;
            root["use_local_atlas"] = _current.UseLocalAtlas;
            root["notice_seconds"] = Math.Clamp(_current.NoticeSeconds, UiSettings.NoticeSecondsMin, UiSettings.NoticeSecondsMax);
            root["wire_hit_tolerance"] = Math.Clamp(_current.WireHitTolerance, UiSettings.WireHitToleranceMin, UiSettings.WireHitToleranceMax);
            root["fit_extra_zoom_percent"] = Math.Clamp(_current.FitExtraZoomPercent, UiSettings.FitExtraZoomMin, UiSettings.FitExtraZoomMax);

            if (File.Exists(path))
            {
                try { File.Copy(path, path + ".bak", overwrite: true); } catch { /* резервная копия не критична */ }
            }

            var options = new JsonSerializerOptions { WriteIndented = true };
            File.WriteAllText(path, root.ToJsonString(options), new UTF8Encoding(false));
            Changed?.Invoke();
        }
        catch (Exception error)
        {
            Log.Write("ui.json: настройки не сохранены — " + error.Message);
        }
    }

    /// <summary>Изменить локальные настройки и сразу сохранить их.</summary>
    public static void Update(Action<UiSettings> mutate)
    {
        lock (Gate)
        {
            mutate(_current);
            Save();
        }
    }

    public static void RaiseChanged() => Changed?.Invoke();

    /// <summary>
    /// Применить к окну тему (ресурсы TextBrush/CardBg/… — их читают старые диалоги)
    /// и размер шрифта из локальных настроек.
    /// </summary>
    public static void ApplyToWindow(Window window, UiSettings? ui = null)
    {
        ui ??= _current;
        window.FontSize = ui.FontSize;
        ThemeManager.ApplyWindow(window);
    }
}
