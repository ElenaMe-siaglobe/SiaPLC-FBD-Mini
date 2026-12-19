/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;
using SiaPLC.FbdMini.Controls;
using SiaPLC.FbdMini.Models;
using SiaPLC.FbdMini.Services;

namespace SiaPLC.FbdMini.Views;

/// <summary>Строки вкладки «Общие параметры» собственного окна настроек.</summary>
public sealed class SettingsContext
{
    public string ProgramId { get; init; } = "";
    public string ProgramName { get; init; } = "";
    public string Version { get; init; } = "";
    public string Mode { get; init; } = "debug";
    public string ProgramDir { get; init; } = "";
    public List<(string Label, string Value)> GeneralRows { get; init; } = new();
}

/// <summary>
/// Собственное немодальное окно настроек FBD-Mini по живой форме SiaBlank:
/// широкие ThemeCard, общие параметры → два Slider.aged в ряд → два CheckBox в ряд →
/// «О программе и разработчик». Открывается через Show(), без модальности и вкладок.
/// </summary>
public partial class SettingsWindow : Window
{
    private static SettingsWindow? _open;
    private const double TitleBarHeight = 56;

    private readonly SettingsContext _context;
    private readonly Action<string>? _setLanguage;
    private readonly double _heightAtScaleOne;
    private bool _loading = true;

    public SettingsWindow(SettingsContext context, Action<string>? setLanguage = null)
    {
        _context = context;
        _setLanguage = setLanguage;
        InitializeComponent();
        UiLocalizer.Attach(this);
        UiLocalizer.SetText(UpdateStatusText, "Обновления выпускает SiaPublish.");

        WindowChrome.ApplyWorkAreaFit(this, 940, 712, 760, 600);
        _heightAtScaleOne = Height;
        var titleBar = this.FindControl<Border>("TitleBar");
        if (titleBar is not null) WindowChrome.AttachDrag(this, titleBar);

        this.FindControl<TextBlock>("AboutVersionText")!.Text = $"v{AppConfig.Version} · debug";

        var cfg = UiSettingsStore.Current;
        FontSlider.Value = Math.Clamp(cfg.FontSize, 14, 32);
        ZoomSlider.Value = Math.Clamp(cfg.Zoom, 0.8, 1.4);
        StartInTrayCheck.IsChecked = cfg.StartInTray;
        OpenMaximizedCheck.IsChecked = cfg.OpenMaximized;
        ThemePicker.ItemsSource = ThemeManager.Themes.Select(t => t.DisplayName).ToList();

        ThemePicker.SelectionChanged += (_, _) => OnThemeSelected();
        FontSlider.ValueChanged += (_, _) => OnScaleChanged();
        ZoomSlider.ValueChanged += (_, _) => OnScaleChanged();
        StartInTrayCheck.PropertyChanged += (_, e) => { if (e.Property == ToggleButton.IsCheckedProperty && !_loading) OnOptionChanged(); };
        OpenMaximizedCheck.PropertyChanged += (_, e) => { if (e.Property == ToggleButton.IsCheckedProperty && !_loading) OnOptionChanged(); };
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty)
            {
                var glyph = this.FindControl<TextBlock>("SettingsMaximizeGlyph");
                if (glyph is not null) glyph.Text = WindowState == WindowState.Maximized ? "❐" : "□";
            }
        };

        UpdateLabels();
        UpdateActive();

        ThemeManager.Changed += OnAppearanceChanged;
        UiSettingsStore.Changed += OnSettingsChanged;
        Loc.Changed += OnLanguageChanged;
        Closed += (_, _) =>
        {
            ThemeManager.Changed -= OnAppearanceChanged;
            UiSettingsStore.Changed -= OnSettingsChanged;
            Loc.Changed -= OnLanguageChanged;
            if (ReferenceEquals(_open, this)) _open = null;
        };
        Opened += (_, _) => ApplyScale();
        _loading = false;
        ApplyScale();
    }

    /// <summary>Показать немодальную форму; вторую копию не открывать, а поднять существующую.</summary>
    public static void ShowSettings(Window owner, SettingsContext context, Action<string>? setLanguage = null)
    {
        if (_open is { IsVisible: true })
        {
            _open.Activate();
            return;
        }

        var window = new SettingsWindow(context, setLanguage);
        _open = window;
        window.Show();
    }

    private void OnThemeSelected()
    {
        if (_loading || ThemePicker.SelectedIndex < 0 || ThemePicker.SelectedIndex >= ThemeManager.Themes.Count) return;
        ThemeSpec chosen = ThemeManager.Themes[ThemePicker.SelectedIndex];
        if (!chosen.Id.Equals(ThemeManager.Current.Id, StringComparison.OrdinalIgnoreCase))
        {
            ThemeManager.Apply(chosen.Id, persist: true);
        }
    }

    private void OnAppearanceChanged() => Dispatcher.UIThread.Post(UpdateActive);

    private void OnLanguageChanged() => Dispatcher.UIThread.Post(UpdateActive);

    private void OnSettingsChanged() => Dispatcher.UIThread.Post(() =>
    {
        SyncControlsFromSettings();
        UpdateLabels();
        UpdateActive();
        ApplyScale();
    });

    private void SyncControlsFromSettings()
    {
        var cfg = UiSettingsStore.Current;
        bool previousLoading = _loading;
        _loading = true;
        try
        {
            if (Math.Abs(FontSlider.Value - cfg.FontSize) > 0.01) FontSlider.Value = cfg.FontSize;
            if (Math.Abs(ZoomSlider.Value - cfg.Zoom) > 0.001) ZoomSlider.Value = cfg.Zoom;
            if (StartInTrayCheck.IsChecked != cfg.StartInTray) StartInTrayCheck.IsChecked = cfg.StartInTray;
            if (OpenMaximizedCheck.IsChecked != cfg.OpenMaximized) OpenMaximizedCheck.IsChecked = cfg.OpenMaximized;
        }
        finally
        {
            _loading = previousLoading;
        }
    }

    private void UpdateActive()
    {
        string lang = Loc.Language;
        SettingsLangRuButton.Classes.Set("active", lang == "ru");
        SettingsLangEnButton.Classes.Set("active", lang == "en");
        SettingsLangZhButton.Classes.Set("active", lang == "zh");

        int index = ThemeManager.Themes.ToList().FindIndex(t => t.Id.Equals(ThemeManager.Current.Id, StringComparison.OrdinalIgnoreCase));
        bool previousLoading = _loading;
        _loading = true;
        try
        {
            if (ThemePicker.SelectedIndex != index) ThemePicker.SelectedIndex = Math.Max(0, index);
        }
        finally
        {
            _loading = previousLoading;
        }
    }

    private void UpdateLabels()
    {
        var cfg = UiSettingsStore.Current;
        FontValueText.Text = $"{Math.Round(cfg.FontSize):0} px";
        ZoomValueText.Text = $"{Math.Round(cfg.Zoom * 100):0}%";
    }

    private void OnScaleChanged()
    {
        if (_loading) return;
        int font = Math.Clamp((int)Math.Round(FontSlider.Value), 14, 32);
        double zoom = Math.Clamp(Math.Round(ZoomSlider.Value / 0.05) * 0.05, 0.8, 1.4);
        UiSettingsStore.Update(state =>
        {
            state.FontSize = font;
            state.Zoom = zoom;
        });
        UpdateLabels();
        ApplyScale();
    }

    private void OnOptionChanged()
    {
        UiSettingsStore.Update(state =>
        {
            state.StartInTray = StartInTrayCheck.IsChecked == true;
            state.OpenMaximized = OpenMaximizedCheck.IsChecked == true;
        });
    }

    private void ApplyScale()
    {
        double scale = Math.Clamp(UiSettingsStore.Current.Zoom, 0.8, 1.4);
        var host = this.FindControl<LayoutTransformControl>("SettingsScaleHost");
        if (host is not null)
            host.LayoutTransform = Math.Abs(scale - 1.0) < 0.001 ? null : new ScaleTransform(scale, scale);
        if (WindowState != WindowState.Normal || _loading) return;

        double contentAtScaleOne = Math.Max(0, _heightAtScaleOne - TitleBarHeight);
        double desired = TitleBarHeight + contentAtScaleOne * scale;
        double minHeight = Math.Max(1, MinHeight);
        double max = Math.Max(minHeight, WindowChrome.WorkAreaHeightLimit(this));
        double target = Math.Clamp(desired, minHeight, max);
        double oldHeight = Height;
        if (Math.Abs(target - oldHeight) <= 0.5) return;
        Height = target;
        if (IsVisible)
        {
            var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary ?? Screens.All.FirstOrDefault();
            double scaling = screen?.Scaling is > 0 ? screen.Scaling : 1.0;
            int shift = (int)Math.Round((target - oldHeight) * scaling / 2.0);
            Position = new PixelPoint(Position.X, Position.Y - shift);
        }
    }

    private void OnLanguageClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string code }) _setLanguage?.Invoke(code);
    }

    private void OnUpdateClick(object? sender, RoutedEventArgs e)
    {
        UpdateStatusText.Text = Loc.T("Обновления выпускает SiaPublish.");
    }

    private void OnMinimizeClick(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnMaximizeClick(object? sender, RoutedEventArgs e) => WindowChrome.ToggleMaximize(this);
    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
    private void OnOpenSiteClick(object? sender, RoutedEventArgs e) => OpenUrl(AppConfig.SiteUrl);
    private void OnOpenAuthorClick(object? sender, RoutedEventArgs e) => OpenUrl(AppConfig.AuthorUrl);

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { /* ссылка не критична для работы */ }
    }
}
