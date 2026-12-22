/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using SiaPLC.FbdMini.Models;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Единый источник оформления SiaPLC-FBD-Mini: читает web/themes/*.json (LUMA-1, VECTRA-9,
/// KIBER-7 и дополнительная QUBIT-11) и применяет выбранную тему к нативному окну,
/// диалогам и — через мост — к холсту WebView2. Цвета, скругления и толщины — из данных темы.
/// </summary>
public static class ThemeManager
{
    public const string DefaultThemeId = "qubit-11";

    private static readonly List<ThemeSpec> _themes = new();
    private static bool _initialized;
    private static readonly Dictionary<string, IBrush> _brushes = new(StringComparer.Ordinal);

    public static IReadOnlyList<ThemeSpec> Themes => _themes;
    public static ThemeSpec Current { get; private set; } = new();
    public static bool IsInitialized => _initialized;

    /// <summary>Активная тема сменилась: окна перекрашивают свои локальные кисти и холст.</summary>
    public static event Action? Changed;

    public static void Initialize(string directory)
    {
        _themes.Clear();
        if (Directory.Exists(directory))
        {
            foreach (string file in Directory.GetFiles(directory, "*.json").OrderBy(Path.GetFileName))
            {
                try
                {
                    using var document = JsonDocument.Parse(File.ReadAllText(file));
                    JsonElement r = document.RootElement;
                    JsonElement c = r.GetProperty("colors");
                    JsonElement g = r.TryGetProperty("geometry", out var gg) ? gg : default;
                    JsonElement f = r.TryGetProperty("fonts", out var ff) ? ff : default;
                    string Color(string key, string fallback) =>
                        c.TryGetProperty(key, out var value) ? value.GetString() ?? fallback : fallback;
                    double Geo(string key, double fallback) =>
                        g.ValueKind == JsonValueKind.Object && g.TryGetProperty(key, out var value) && value.TryGetDouble(out double d) ? d : fallback;
                    string Font(string key, string fallback) =>
                        f.ValueKind == JsonValueKind.Object && f.TryGetProperty(key, out var value) ? value.GetString() ?? fallback : fallback;

                    var aliases = new List<string>();
                    if (r.TryGetProperty("aliases", out var aliasNode) && aliasNode.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in aliasNode.EnumerateArray())
                        {
                            string? alias = item.GetString();
                            if (!string.IsNullOrWhiteSpace(alias)) aliases.Add(alias.Trim());
                        }
                    }

                    string id = r.GetProperty("id").GetString() ?? "";
                    _themes.Add(new ThemeSpec
                    {
                        Id = id,
                        DisplayName = r.GetProperty("display_name").GetString() ?? id,
                        Order = r.TryGetProperty("order", out var order) && order.TryGetInt32(out int o) ? o : 100,
                        IsHud = r.TryGetProperty("hud", out var hud) && hud.ValueKind == JsonValueKind.True,
                        Aliases = aliases,
                        Bg = Color("bg", "#FFFFFF"),
                        Panel = Color("panel", "#FFFFFF"),
                        PanelAlt = Color("panel_alt", "#F2F5F9"),
                        SliderTrack = Color("slider_track", "#E5EBF3"),
                        Line = Color("line", "#D8E1EC"),
                        LineStrong = Color("line_strong", "#BCC8D6"),
                        BorderBlock = Color("border_block", "#8A9BAE"),
                        Text = Color("text", "#16202A"),
                        Muted = Color("muted", "#536273"),
                        Accent = Color("accent", "#2563EB"),
                        AccentHover = Color("accent_hover", "#1D4ED8"),
                        AccentSoft = Color("accent_soft", "#E8F0FF"),
                        AccentText = Color("accent_text", "#FFFFFF"),
                        Blue = Color("blue", "#2563EB"),
                        Green = Color("green", "#15803D"),
                        GreenSoft = Color("green_soft", "#E7F6EC"),
                        Warn = Color("warn", "#A16207"),
                        Alarm = Color("alarm", "#DC2626"),
                        AlarmSoft = Color("alarm_soft", "#FDE8E8"),
                        Header = Color("header", "#FFFFFF"),
                        HeaderText = Color("header_text", "#16202A"),
                        InputBg = Color("input_bg", "#F8FAFC"),
                        Selection = Color("selection", "#552563EB"),
                        PrimaryBg = Color("primary_bg", "#2563EB"),
                        PrimaryFg = Color("primary_fg", "#FFFFFF"),
                        PrimaryBorder = Color("primary_border", "#2563EB"),
                        PrimaryHoverBg = Color("primary_hover_bg", "#1D4ED8"),
                        PrimaryHoverBorder = Color("primary_hover_border", "#1D4ED8"),
                        LogoFg = Color("logo_fg", "#FFFFFF"),
                        CardShadow = Color("card_shadow", ""),
                        GridLine = Color("grid_line", "#13263F"),
                        ChannelLocalBg = Color("channel_local_bg", "#34D399"),
                        ChannelLocalFg = Color("channel_local_fg", "#052E22"),
                        ChannelPaidBg = Color("channel_paid_bg", "#F5B73D"),
                        ChannelPaidFg = Color("channel_paid_fg", "#332100"),
                        ChannelIdleBg = Color("channel_idle_bg", "#263C5A"),
                        ChannelIdleFg = Color("channel_idle_fg", "#C7D8EF"),
                        Monospace = Font("monospace", "Cascadia Mono, Consolas, Segoe UI"),
                        UiFont = Font("ui", "Segoe UI"),
                        CardRadius = Geo("card_radius", 12),
                        ButtonRadius = Geo("button_radius", 10),
                        CardBorderThickness = Geo("card_border_thickness", 1.5),
                        WindowBorderThickness = Math.Max(1.0, Geo("window_border_thickness", 1.5)),
                        SliderTrackThickness = Geo("slider_track_thickness", 12),
                        SliderThumbSize = Geo("slider_thumb_size", 24),
                    });
                }
                catch (Exception error)
                {
                    Log.Write("тема не загружена: " + Path.GetFileName(file) + " — " + error.Message);
                }
            }
        }

        if (_themes.Count == 0)
        {
            _themes.Add(new ThemeSpec { Id = "luma-1", DisplayName = "LUMA-1" });
        }

        _themes.Sort((a, b) => a.Order.CompareTo(b.Order));
        Current = Find(DefaultThemeId) ?? _themes[0];
        _initialized = true;
    }

    public static ThemeSpec? Find(string? idOrAlias)
    {
        string key = (idOrAlias ?? "").Trim();
        if (key.Length == 0) return null;
        return _themes.FirstOrDefault(t => t.Id.Equals(key, StringComparison.OrdinalIgnoreCase))
            ?? _themes.FirstOrDefault(t => t.DisplayName.Equals(key, StringComparison.OrdinalIgnoreCase))
            ?? _themes.FirstOrDefault(t => t.Aliases.Any(a => a.Equals(key, StringComparison.OrdinalIgnoreCase)));
    }

    public static bool Has(string? idOrAlias) => Find(idOrAlias) is not null;

    public static ThemeSpec Resolve(string? idOrAlias) => Find(idOrAlias) ?? _themes[0];

    private static bool IsDarkBackground(string hex)
    {
        try
        {
            var color = Color.Parse(hex);
            double luminance = (0.2126 * color.R + 0.7152 * color.G + 0.0722 * color.B) / 255.0;
            return luminance < 0.5;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Применить тему: ресурсы приложения (Th*) и вариант Fluent. После этого
    /// поднимается Changed — окна обновляют свои ресурсы и перестраивают шапки.
    /// </summary>
    public static void Apply(string? idOrAlias, bool persist = false)
    {
        ThemeSpec t = Resolve(idOrAlias);
        Current = t;
        ApplyResources(t);

        if (persist)
        {
            AppConfig.SaveTheme(t.Id);
        }

        Changed?.Invoke();
    }

    private static void ApplyResources(ThemeSpec t)
    {
        if (Application.Current is not { } app)
        {
            return;
        }

        var r = app.Resources;
        SolidColorBrush B(string hex) => new(Color.Parse(hex));
        void Put(string key, SolidColorBrush b)
        {
            // Переиспользуем объект кисти: код, однажды назначивший ThemeManager.Br("Th…")
            // локальному свойству (логотип, подвал, кнопки), увидит новую тему сразу же.
            if (_brushes.TryGetValue(key, out IBrush? old) && old is SolidColorBrush reusable)
            {
                reusable.Color = b.Color;
                r[key] = reusable;
                _brushes[key] = reusable;
            }
            else
            {
                r[key] = b;
                _brushes[key] = b;
            }
        }

        Put("ThBgBrush", B(t.Bg));
        Put("ThPanelBrush", B(t.Panel));
        Put("ThPanelAltBrush", B(t.PanelAlt));
        Put("ThSliderTrackBrush", B(t.SliderTrack));
        Put("ThLineBrush", B(t.Line));
        Put("ThLineStrongBrush", B(t.LineStrong));
        Put("ThBorderBlockBrush", B(t.BorderBlock));
        Put("ThTextBrush", B(t.Text));
        Put("ThMutedBrush", B(t.Muted));
        Put("ThAccentBrush", B(t.Accent));
        Put("ThAccentHoverBrush", B(t.AccentHover));
        Put("ThAccentSoftBrush", B(string.IsNullOrWhiteSpace(t.AccentSoft) ? t.PanelAlt : t.AccentSoft));
        Put("ThAccentTextBrush", B(t.AccentText));
        Put("ThBlueBrush", B(t.Blue));
        Put("ThGreenBrush", B(t.Green));
        Put("ThGreenSoftBrush", B(t.GreenSoft));
        Put("ThWarnBrush", B(t.Warn));
        Put("ThAlarmBrush", B(t.Alarm));
        Put("ThAlarmSoftBrush", B(t.AlarmSoft));
        // Статус наложения: на светлом фоне — контрастная красная капсула,
        // в тёмных темах сохраняется прежний янтарный текст без подложки.
        bool lightSurface = !IsDarkBackground(t.Bg);
        Put("ThOverlapBackgroundBrush", B(lightSurface ? "#FEE2E2" : "#00000000"));
        Put("ThOverlapBorderBrush", B(lightSurface ? "#EF4444" : "#00000000"));
        Put("ThOverlapTextBrush", B(lightSurface ? "#991B1B" : t.Warn));
        Put("ThHeaderBrush", B(t.Header));
        Put("ThHeaderTextBrush", B(t.HeaderText));
        Put("ThInputBgBrush", B(t.InputBg));
        Put("ThPrimaryBgBrush", B(t.PrimaryBg));
        Put("ThPrimaryFgBrush", B(t.PrimaryFg));
        Put("ThPrimaryBorderBrush", B(t.PrimaryBorder));
        Put("ThPrimaryHoverBgBrush", B(t.PrimaryHoverBg));
        Put("ThPrimaryHoverBorderBrush", B(t.PrimaryHoverBorder));
        Put("ThLogoFgBrush", B(t.LogoFg));
        Put("ThGridLineBrush", B(t.GridLine));
        Put("ThChannelLocalBgBrush", B(t.ChannelLocalBg));
        Put("ThChannelIdleBgBrush", B(t.ChannelIdleBg));
        Put("ThChannelIdleFgBrush", B(t.ChannelIdleFg));
        try { r["ThSelectionBrush"] = B(t.Selection); } catch { /* битый ARGB — без выделения */ }

        r["ThCardRadius"] = new CornerRadius(t.CardRadius);
        r["ThButtonRadius"] = new CornerRadius(t.ButtonRadius);
        r["ThCardBorderThickness"] = t.CardBorderThickness;
        r["ThWindowBorderThickness"] = new Thickness(t.WindowBorderThickness);
        r["ThSliderTrackThick"] = t.SliderTrackThickness;
        r["ThSliderThumbSize"] = t.SliderThumbSize;
        r["ThHudMode"] = t.IsHud;
        r["ThBorderBrush"] = B(t.BorderBlock);
        r["ThWindowInnerRadius"] = new CornerRadius(Math.Max(0, t.CardRadius - t.WindowBorderThickness));
        r["ThUiFont"] = new FontFamily(t.UiFont);
        r["ThMonoFont"] = new FontFamily(t.Monospace);

        // Флажковые контролы Fluent (ToggleSwitch, RadioButton) берут цвета из этих
        // стандартных ключей. Подменяем их кистями темы — системного синего не остаётся.
        r["ToggleSwitchFillOn"] = Br("ThAccentBrush");
        r["ToggleSwitchFillOnPointerOver"] = Br("ThAccentHoverBrush");
        r["ToggleSwitchFillOnPressed"] = Br("ThAccentHoverBrush");
        r["ToggleSwitchFillOnDisabled"] = Br("ThMutedBrush");
        r["ToggleSwitchStrokeOn"] = Br("ThAccentBrush");
        r["ToggleSwitchStrokeOnPointerOver"] = Br("ThAccentHoverBrush");
        r["ToggleSwitchStrokeOnPressed"] = Br("ThAccentHoverBrush");
        r["ToggleSwitchStrokeOnDisabled"] = Br("ThMutedBrush");
        r["ToggleSwitchKnobFillOn"] = Br("ThLogoFgBrush");
        r["ToggleSwitchKnobFillOnPressed"] = Br("ThLogoFgBrush");
        r["ToggleSwitchKnobFillOnDisabled"] = Br("ThPanelBrush");
        r["ToggleSwitchFillOff"] = Br("ThInputBgBrush");
        r["ToggleSwitchFillOffPointerOver"] = Br("ThPanelAltBrush");
        r["ToggleSwitchFillOffPressed"] = Br("ThPanelAltBrush");
        r["ToggleSwitchStrokeOff"] = Br("ThLineStrongBrush");
        r["ToggleSwitchStrokeOffPointerOver"] = Br("ThAccentBrush");
        r["ToggleSwitchStrokeOffPressed"] = Br("ThAccentBrush");
        r["ToggleSwitchStrokeOffDisabled"] = Br("ThMutedBrush");
        r["ToggleSwitchKnobFillOff"] = Br("ThTextBrush");
        r["ToggleSwitchKnobFillOffPressed"] = Br("ThTextBrush");
        r["ToggleSwitchKnobFillOffDisabled"] = Br("ThMutedBrush");
        r["ToggleSwitchContentForeground"] = Br("ThTextBrush");
        r["ToggleSwitchContainerBackground"] = Brushes.Transparent;
        r["RadioButtonForeground"] = Br("ThTextBrush");
        r["RadioButtonForegroundPressed"] = Br("ThTextBrush");
        r["RadioButtonForegroundDisabled"] = Br("ThMutedBrush");
        r["RadioButtonBackground"] = Brushes.Transparent;
        r["RadioButtonBackgroundPressed"] = Br("ThAccentSoftBrush");
        r["RadioButtonBackgroundDisabled"] = Brushes.Transparent;
        r["RadioButtonBorderBrush"] = Br("ThLineStrongBrush");
        r["RadioButtonBorderBrushPressed"] = Br("ThAccentBrush");
        r["RadioButtonBorderBrushDisabled"] = Br("ThMutedBrush");
        r["RadioButtonOuterEllipseStroke"] = Br("ThAccentBrush");
        r["RadioButtonOuterEllipseFill"] = Br("ThInputBgBrush");
        r["RadioButtonOuterEllipseCheckedFill"] = Br("ThAccentBrush");
        r["RadioButtonOuterEllipseCheckedFillPointerOver"] = Br("ThAccentHoverBrush");
        r["RadioButtonOuterEllipseCheckedFillPressed"] = Br("ThAccentHoverBrush");
        r["RadioButtonCheckGlyphFill"] = Br("ThLogoFgBrush");
        r["RadioButtonCheckGlyphStroke"] = Br("ThLogoFgBrush");

        app.RequestedThemeVariant = t.IsHud || IsDarkBackground(t.Bg) ? ThemeVariant.Dark : ThemeVariant.Light;
    }

    /// <summary>
    /// Роли окна для диалогов, которые строят контролы по именам TextBrush/CardBg/ButtonBrush.
    /// Все значения — из активной темы; цвета больше не дублируются в ui.json.
    /// </summary>
    public static void ApplyWindow(Window window)
    {
        ThemeSpec t = Current;
        var r = window.Resources;

        r["TextBrush"] = Br("ThTextBrush");
        r["HeadingBrush"] = Br("ThAccentBrush");
        r["AccentBrush"] = Br("ThAccentBrush");
        r["MutedBrush"] = Br("ThMutedBrush");
        r["BgBrush"] = Br("ThBgBrush");
        r["PanelBrush"] = Br("ThHeaderBrush");
        r["CardBg"] = Br("ThPanelBrush");
        r["CardBorder"] = Br("ThLineBrush");
        r["CardLine"] = Br("ThLineBrush");
        r["ButtonBrush"] = Br("ThPrimaryBgBrush");
        r["ButtonBrushHover"] = Br("ThPrimaryHoverBgBrush");
        r["ButtonBrushPressed"] = Br("ThAccentHoverBrush");
        r["ButtonTextBrush"] = Br("ThPrimaryFgBrush");
        r["ButtonSoft"] = AlphaBrush("ThAccentBrush", 26);
        r["ButtonSoftHover"] = AlphaBrush("ThAccentBrush", 48);
        r["ButtonSoftPressed"] = AlphaBrush("ThAccentBrush", 74);
        r["DangerTextBrush"] = Br("ThAlarmBrush");
        r["DangerSoft"] = Br("ThAlarmSoftBrush");
        r["DangerSoftPressed"] = Br("ThAlarmSoftBrush");

        r["CardStroke"] = new Thickness(t.CardBorderThickness);
        r["CardRadius"] = new CornerRadius(t.CardRadius);
        r["CardGap"] = 12.0;
        r["CardMargin"] = new Thickness(14);

        r["TrackBrush"] = Br("ThSliderTrackBrush");
        r["TrackThick"] = t.SliderTrackThickness;
        r["ThumbW"] = t.SliderThumbSize;
        r["ThumbH"] = t.SliderThumbSize;
        r["ThumbBrush"] = Br("ThAccentBrush");
        r["ThumbBrushHover"] = Br("ThAccentHoverBrush");
        r["ThumbBrushPressed"] = Br("ThAccentHoverBrush");
        r["ThumbBorderBrush"] = Br("ThPanelBrush");

        window.Background = Br("ThBgBrush");
        window.Foreground = Br("ThTextBrush");
    }

    /// <summary>Полупрозрачная кисть из цветной роли темы (для «мягких» кнопок диалогов).</summary>
    private static IBrush AlphaBrush(string resourceKey, byte alpha)
    {
        if (_brushes.TryGetValue(resourceKey, out IBrush? brush) && brush is ISolidColorBrush solid)
        {
            return new SolidColorBrush(Color.FromArgb(alpha, solid.Color.R, solid.Color.G, solid.Color.B));
        }

        return Br(resourceKey);
    }

    /// <summary>Кисть по имени ресурса Th* для кода, который строит контролы вручную.</summary>
    public static IBrush Br(string resourceKey)
    {
        return _brushes.TryGetValue(resourceKey, out var brush) ? brush : Brushes.White;
    }

    public static SolidColorBrush FromHex(string hex)
    {
        try { return new SolidColorBrush(Color.Parse(hex)); }
        catch { return new SolidColorBrush(Color.Parse("#FFFFFF")); }
    }
}
