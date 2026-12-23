/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;
using SiaPLC.FbdMini.Controls;
using SiaPLC.FbdMini.Models;
using SiaPLC.FbdMini.Services;
using SiaPLC.FbdMini.Services.UpdateCheck;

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
/// широкие ThemeCard, общие параметры в две колонки (слева язык/тема/обновление,
/// справа тумблер локального Атласа и пояснение) → два Slider.aged в ряд →
/// два CheckBox в ряд → «О программе и разработчик». Открывается через Show(),
/// без модальности и вкладок.
/// </summary>
public partial class SettingsWindow : Window
{
    private static SettingsWindow? _open;
    private const double TitleBarHeight = 56;
    private const string InitialUpdateStatus = "Проверьте, есть ли новая версия на сайте и в GitHub.";

    private readonly SettingsContext _context;
    private readonly Action<string>? _setLanguage;
    private readonly Action? _startUpdater;
    private readonly double _widthAtScaleOne;
    private readonly double _heightAtScaleOne;
    private bool _loading = true;
    private bool _updateCheckInFlight;
    private string _updateStatusSource = InitialUpdateStatus;
    private readonly Slider? _wireHitSlider;
    private readonly TextBlock? _wireHitValueText;
    private readonly Border? _wireHitPreviewZone;
    private readonly Slider? _fitExtraZoomSlider;
    private readonly TextBlock? _fitExtraZoomValueText;

    public SettingsWindow(SettingsContext context, Action<string>? setLanguage = null, Action? startUpdater = null)
    {
        _context = context;
        _setLanguage = setLanguage;
        _startUpdater = startUpdater;
        InitializeComponent();
        // Карточка попадания по проводу относится к холсту FBD; в общем окне HMI её нет.
        _wireHitSlider = this.FindControl<Slider>("WireHitSlider");
        _wireHitValueText = this.FindControl<TextBlock>("WireHitValueText");
        _wireHitPreviewZone = this.FindControl<Border>("WireHitPreviewZone");
        _fitExtraZoomSlider = this.FindControl<Slider>("FitExtraZoomSlider");
        _fitExtraZoomValueText = this.FindControl<TextBlock>("FitExtraZoomValueText");
        var wireHitCard = this.FindControl<ThemeCard>("WireHitCard");
        var shortcutTrayCard = this.FindControl<ThemeCard>("ShortcutTrayCard");
        if (wireHitCard is not null && !string.Equals(_context.ProgramId, "SiaPLC-FBD-Mini", StringComparison.OrdinalIgnoreCase))
        {
            wireHitCard.IsVisible = false;
            if (shortcutTrayCard is not null) Grid.SetColumnSpan(shortcutTrayCard, 2);
        }
        UiLocalizer.Attach(this);
        UiLocalizer.SetText(UpdateStatusText, _updateStatusSource);

        WindowChrome.ApplyWorkAreaFit(this, 1060, 800, 820, 640);
        _widthAtScaleOne = Width;
        _heightAtScaleOne = Height;
        var titleBar = this.FindControl<Border>("TitleBar");
        if (titleBar is not null) WindowChrome.AttachDrag(this, titleBar);

        // Версия — компактно в шапке рядом с названием окна; режим берём из метаданных EXE.
        string versionMode = BuildInfo.Full.EndsWith("+Release", StringComparison.OrdinalIgnoreCase)
            ? "release"
            : BuildInfo.Full.EndsWith("+Debug", StringComparison.OrdinalIgnoreCase) ? "debug" : "";
        SettingsVersionText.Text = $"v{AppConfig.Version}" + (versionMode.Length > 0 ? " · " + versionMode : "");

        var cfg = UiSettingsStore.Current;
        FontSlider.Value = Math.Clamp(cfg.FontSize, 14, 32);
        ZoomSlider.Value = Math.Clamp(cfg.Zoom, 0.8, 1.4);
        NoticeSlider.Value = Math.Clamp(cfg.NoticeSeconds, UiSettings.NoticeSecondsMin, UiSettings.NoticeSecondsMax);
        if (_wireHitSlider is not null)
            _wireHitSlider.Value = Math.Clamp(cfg.WireHitTolerance, UiSettings.WireHitToleranceMin, UiSettings.WireHitToleranceMax);
        if (_fitExtraZoomSlider is not null)
            _fitExtraZoomSlider.Value = Math.Clamp(cfg.FitExtraZoomPercent, UiSettings.FitExtraZoomMin, UiSettings.FitExtraZoomMax);
        StartInTrayCheck.IsChecked = cfg.StartInTray;
        OpenMaximizedCheck.IsChecked = cfg.OpenMaximized;
        LocalAtlasToggle.IsChecked = cfg.UseLocalAtlas;
        ThemePicker.ItemsSource = ThemeManager.Themes.Select(t => t.DisplayName).ToList();

        ThemePicker.SelectionChanged += (_, _) => OnThemeSelected();
        FontSlider.ValueChanged += (_, _) => OnScaleChanged();
        ZoomSlider.ValueChanged += (_, _) => OnScaleChanged();
        NoticeSlider.ValueChanged += (_, _) => OnNoticeSecondsChanged();
        if (_wireHitSlider is not null)
            _wireHitSlider.ValueChanged += (_, _) => OnWireHitToleranceChanged();
        if (_fitExtraZoomSlider is not null)
            _fitExtraZoomSlider.ValueChanged += (_, _) => OnFitExtraZoomChanged();
        StartInTrayCheck.PropertyChanged += (_, e) => { if (e.Property == ToggleButton.IsCheckedProperty && !_loading) OnOptionChanged(); };
        OpenMaximizedCheck.PropertyChanged += (_, e) => { if (e.Property == ToggleButton.IsCheckedProperty && !_loading) OnOptionChanged(); };
        LocalAtlasToggle.PropertyChanged += (_, e) => { if (e.Property == ToggleButton.IsCheckedProperty && !_loading) OnOptionChanged(); };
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
    public static void ShowSettings(Window owner, SettingsContext context, Action<string>? setLanguage = null,
        Action? startUpdater = null)
    {
        if (_open is { IsVisible: true })
        {
            _open.Activate();
            return;
        }

        var window = new SettingsWindow(context, setLanguage, startUpdater);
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

    private void OnLanguageChanged() => Dispatcher.UIThread.Post(() =>
    {
        // HMI не вызывает UiLocalizer.ReapplyAll при смене языка — обновляем свою строку сами.
        UiLocalizer.SetText(UpdateStatusText, _updateStatusSource);
        UpdateActive();
    });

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
            if (Math.Abs(NoticeSlider.Value - cfg.NoticeSeconds) > 0.01) NoticeSlider.Value = cfg.NoticeSeconds;
            if (_wireHitSlider is not null && Math.Abs(_wireHitSlider.Value - cfg.WireHitTolerance) > 0.01)
                _wireHitSlider.Value = cfg.WireHitTolerance;
            if (_fitExtraZoomSlider is not null && Math.Abs(_fitExtraZoomSlider.Value - cfg.FitExtraZoomPercent) > 0.01)
                _fitExtraZoomSlider.Value = cfg.FitExtraZoomPercent;
            if (StartInTrayCheck.IsChecked != cfg.StartInTray) StartInTrayCheck.IsChecked = cfg.StartInTray;
            if (OpenMaximizedCheck.IsChecked != cfg.OpenMaximized) OpenMaximizedCheck.IsChecked = cfg.OpenMaximized;
            if (LocalAtlasToggle.IsChecked != cfg.UseLocalAtlas) LocalAtlasToggle.IsChecked = cfg.UseLocalAtlas;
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
        UpdateAtlasModeText();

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
        string secondsUnit = Loc.Language == "en" ? "s" : Loc.Language == "zh" ? "秒" : "с";
        NoticeValueText.Text = $"{cfg.NoticeSeconds} {secondsUnit}";
        if (_wireHitValueText is not null) _wireHitValueText.Text = $"{cfg.WireHitTolerance} px";
        if (_fitExtraZoomValueText is not null) _fitExtraZoomValueText.Text = $"+{cfg.FitExtraZoomPercent}%";
        UpdateWireHitPreview(cfg.WireHitTolerance);
        UpdateAtlasModeText();
    }

    /// <summary>Мини-схема в карточке: зона захвата растёт вместе с допуском, линия остаётся тонкой.</summary>
    private void UpdateWireHitPreview(int tolerance)
    {
        int px = Math.Clamp(tolerance, UiSettings.WireHitToleranceMin, UiSettings.WireHitToleranceMax);
        // Линия в мини-схеме — 2 px; вокруг неё добавляется по px с каждой стороны.
        if (_wireHitPreviewZone is not null) _wireHitPreviewZone.Height = 2 + px * 2;
    }

    /// <summary>Подпись под тумблером и доступное имя переключателя следуют выбранному режиму и языку.</summary>
    private void UpdateAtlasModeText()
    {
        UiLocalizer.SetText(AtlasModeText, LocalAtlasToggle.IsChecked == true
            ? "Включено — справка открывается из локального SiaPLC-Atlas."
            : "Выключено — справка открывается онлайн: https://siaplc.ru/atlas");
        AutomationProperties.SetName(LocalAtlasToggle, Loc.T("Использовать Локальный Атлас"));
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

    private void OnNoticeSecondsChanged()
    {
        if (_loading) return;
        int seconds = Math.Clamp((int)Math.Round(NoticeSlider.Value), UiSettings.NoticeSecondsMin, UiSettings.NoticeSecondsMax);
        if (seconds != UiSettingsStore.Current.NoticeSeconds)
        {
            UiSettingsStore.Update(state => state.NoticeSeconds = seconds);
        }
        UpdateLabels();
    }

    private void OnWireHitToleranceChanged()
    {
        if (_loading || _wireHitSlider is null) return;
        int px = Math.Clamp((int)Math.Round(_wireHitSlider.Value), UiSettings.WireHitToleranceMin, UiSettings.WireHitToleranceMax);
        if (px != UiSettingsStore.Current.WireHitTolerance)
        {
            UiSettingsStore.Update(state => state.WireHitTolerance = px);
        }
        UpdateLabels();
    }

    private void OnFitExtraZoomChanged()
    {
        if (_loading || _fitExtraZoomSlider is null) return;
        int percent = Math.Clamp((int)Math.Round(_fitExtraZoomSlider.Value), UiSettings.FitExtraZoomMin, UiSettings.FitExtraZoomMax);
        if (percent != UiSettingsStore.Current.FitExtraZoomPercent)
        {
            UiSettingsStore.Update(state => state.FitExtraZoomPercent = percent);
        }
        UpdateLabels();
    }

    private void OnOptionChanged()
    {
        UiSettingsStore.Update(state =>
        {
            state.StartInTray = StartInTrayCheck.IsChecked == true;
            state.OpenMaximized = OpenMaximizedCheck.IsChecked == true;
            state.UseLocalAtlas = LocalAtlasToggle.IsChecked == true;
        });
        UpdateAtlasModeText();
    }

    private void ApplyScale()
    {
        double scale = Math.Clamp(UiSettingsStore.Current.Zoom, 0.8, 1.4);
        var host = this.FindControl<LayoutTransformControl>("SettingsScaleHost");
        if (host is not null)
            host.LayoutTransform = Math.Abs(scale - 1.0) < 0.001 ? null : new ScaleTransform(scale, scale);
        if (WindowState != WindowState.Normal || _loading) return;

        double contentWidthAtScaleOne = Math.Max(0, _widthAtScaleOne);
        double contentAtScaleOne = Math.Max(0, _heightAtScaleOne - TitleBarHeight);
        double desiredWidth = contentWidthAtScaleOne * scale;
        double desired = TitleBarHeight + contentAtScaleOne * scale;
        double minWidth = Math.Max(1, MinWidth);
        double minHeight = Math.Max(1, MinHeight);
        double maxWidth = Math.Max(minWidth, WindowChrome.WorkAreaWidthLimit(this));
        double max = Math.Max(minHeight, WindowChrome.WorkAreaHeightLimit(this));
        double targetWidth = Math.Clamp(desiredWidth, minWidth, maxWidth);
        double target = Math.Clamp(desired, minHeight, max);
        double oldWidth = Width;
        double oldHeight = Height;
        if (Math.Abs(target - oldHeight) <= 0.5 && Math.Abs(targetWidth - oldWidth) <= 0.5) return;
        Width = targetWidth;
        Height = target;
        if (IsVisible)
        {
            var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary ?? Screens.All.FirstOrDefault();
            double scaling = screen?.Scaling is > 0 ? screen.Scaling : 1.0;
            int shiftX = (int)Math.Round((targetWidth - oldWidth) * scaling / 2.0);
            int shiftY = (int)Math.Round((target - oldHeight) * scaling / 2.0);
            Position = new PixelPoint(Position.X - shiftX, Position.Y - shiftY);
        }
    }

    private void OnLanguageClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string code }) _setLanguage?.Invoke(code);
    }

    /// <summary>Ручной запуск SiaUpdater из окна настроек — по отдельной явной кнопке.</summary>
    private void OnRunUpdaterClick(object? sender, RoutedEventArgs e) => _startUpdater?.Invoke();

    private async void OnUpdateClick(object? sender, RoutedEventArgs e)
    {
        if (_updateCheckInFlight) return;
        _updateCheckInFlight = true;
        SetUpdateStatus("Проверяю обновления…");
        try
        {
            // Только чтение публичных источников и сравнение версий. Ни скачивания, ни установки.
            UpdateCheckResult result = await UpdateCheckService.CheckAsync(AppConfig.ProgramId, AppConfig.Version);
            if (!IsVisible) return;
            SetUpdateStatus(UpdateSummarySource(result));
            var dialog = new UpdateResultDialog(result);
            await dialog.ShowDialog(this);
        }
        catch (Exception error)
        {
            Log.Write("проверка обновлений в окне настроек: " + error.GetType().Name + ": " + error.Message);
            if (IsVisible) SetUpdateStatus("Не удалось проверить обновления.");
        }
        finally
        {
            _updateCheckInFlight = false;
        }
    }

    private void SetUpdateStatus(string russianSource)
    {
        _updateStatusSource = russianSource;
        UiLocalizer.SetText(UpdateStatusText, russianSource);
    }

    private static string UpdateSummarySource(UpdateCheckResult result) => result.Outcome switch
    {
        UpdateCheckOutcome.UpdateAvailable => "Есть новая версия.",
        UpdateCheckOutcome.UpToDate => "У вас последняя версия.",
        UpdateCheckOutcome.NoPublicRelease => "Публичного обновления нет.",
        _ => "Не удалось проверить обновления."
    };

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

/// <summary>
/// Программное окно результата проверки обновлений (владелец — SettingsWindow).
/// Только показывает версию и кнопки перехода в браузер; сама ничего не скачивает и не устанавливает.
/// </summary>
internal sealed class UpdateResultDialog : Window
{
    private const string TitleSource = "Проверка обновлений";
    private const string SiteButtonSource = "Скачать с сайта";
    private const string GitHubButtonSource = "Скачать с GitHub";
    private const string CloseButtonSource = "Закрыть";
    private const string PartialNoteSource = "Не удалось проверить часть источников. Показаны только доступные варианты.";

    private readonly UpdateCheckResult _result;
    private readonly string _headingSource;
    private readonly string _detailsSource;
    private readonly string? _noteSource;
    private readonly Border _outerFrame;
    private readonly Border _innerFrame;
    private readonly TextBlock _title;
    private readonly TextBlock _heading;
    private readonly TextBlock _details;
    private readonly TextBlock? _note;
    private readonly Button? _siteButton;
    private readonly Button? _gitHubButton;
    private readonly Button _closeButton;

    public UpdateResultDialog(UpdateCheckResult result)
    {
        _result = result;
        (_headingSource, _detailsSource, _noteSource) = DescribeSources(result);

        Title = TitleSource;
        WindowDecorations = WindowDecorations.None;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        CanResize = false;
        CanMinimize = false;
        CanMaximize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SizeToContent = SizeToContent.Height;
        Width = 640;
        AutomationProperties.SetAutomationId(this, "UpdateCheckDialog");

        _title = new TextBlock
        {
            Text = TitleSource,
            FontWeight = FontWeight.Bold,
            TextWrapping = TextWrapping.Wrap
        };
        _heading = new TextBlock
        {
            FontWeight = FontWeight.Bold,
            TextWrapping = TextWrapping.Wrap
        };
        AutomationProperties.SetAutomationId(_heading, "UpdateCheckHeading");

        _details = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap
        };
        AutomationProperties.SetAutomationId(_details, "UpdateCheckDetails");

        var body = new StackPanel
        {
            Margin = new Thickness(24, 20, 24, 22),
            Spacing = 12
        };
        body.Children.Add(_title);
        body.Children.Add(_heading);
        body.Children.Add(_details);

        if (_noteSource is not null)
        {
            _note = new TextBlock { TextWrapping = TextWrapping.Wrap };
            AutomationProperties.SetAutomationId(_note, "UpdateCheckNote");
            body.Children.Add(_note);
        }

        if (result.HasNewVersion)
        {
            var links = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            if (!string.IsNullOrWhiteSpace(result.SiteDownloadUrl))
            {
                _siteButton = MakeButton(SiteButtonSource, "UpdateCheckSite", "primary", result.SiteDownloadUrl!);
                _siteButton.Margin = new Thickness(0, 0, 10, 8);
                links.Children.Add(_siteButton);
            }

            if (!string.IsNullOrWhiteSpace(result.GitHubDownloadUrl))
            {
                _gitHubButton = MakeButton(GitHubButtonSource, "UpdateCheckGitHub", "soft", result.GitHubDownloadUrl!);
                _gitHubButton.Margin = new Thickness(0, 0, 10, 8);
                links.Children.Add(_gitHubButton);
            }

            if (links.Children.Count > 0) body.Children.Add(links);
        }

        _closeButton = MakeButton(CloseButtonSource, "UpdateCheckClose", "soft", null);
        _closeButton.IsDefault = true;
        _closeButton.Click += (_, _) => Close();
        var closeRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 4, 0, 0)
        };
        closeRow.Children.Add(_closeButton);
        body.Children.Add(closeRow);

        _innerFrame = new Border { Child = body };
        _outerFrame = new Border
        {
            BorderThickness = new Thickness(1.5),
            Child = _innerFrame
        };
        Content = _outerFrame;

        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            Close();
        };

        Loc.Changed += OnLanguageChanged;
        ThemeManager.Changed += ApplyLook;
        UiSettingsStore.Changed += ApplyLook;
        Closed += (_, _) =>
        {
            Loc.Changed -= OnLanguageChanged;
            ThemeManager.Changed -= ApplyLook;
            UiSettingsStore.Changed -= ApplyLook;
        };

        ApplyLanguage();
        ApplyLook();
    }

    private static (string Heading, string Details, string? Note) DescribeSources(UpdateCheckResult result)
    {
        return result.Outcome switch
        {
            UpdateCheckOutcome.UpdateAvailable => (
                "Доступна новая версия {version}",
                "Текущая версия: {version}. Скачайте новую версию по доступной ссылке.",
                result.HasUnavailableSources ? PartialNoteSource : null),
            UpdateCheckOutcome.UpToDate => (
                "У вас последняя версия {version}",
                "Обновление не требуется.",
                null),
            UpdateCheckOutcome.NoPublicRelease => (
                "Публичного обновления нет",
                "Публичная версия программы пока не опубликована. Установленная версия: {version}.",
                null),
            _ => (
                "Не удалось проверить обновления",
                "Проверьте подключение к интернету и попробуйте ещё раз.",
                null)
        };
    }

    private Button MakeButton(string source, string automationId, string styleClass, string? url)
    {
        var button = new Button
        {
            Content = source,
            Classes = { styleClass },
            MinWidth = 140,
            MinHeight = 44,
            Padding = new Thickness(18, 9),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        AutomationProperties.SetAutomationId(button, automationId);
        if (url is not null)
        {
            button.Click += (_, _) => OpenInBrowser(url);
        }

        return button;
    }

    private void OnLanguageChanged() => Dispatcher.UIThread.Post(ApplyLanguage);

    private void ApplyLanguage()
    {
        Title = Loc.T(TitleSource);
        AutomationProperties.SetName(this, Loc.T(TitleSource));
        string targetVersion = _result.HasNewVersion
            ? _result.LatestVersion ?? _result.CurrentVersion
            : _result.CurrentVersion;
        _title.Text = Loc.T(TitleSource);
        _heading.Text = Loc.T(_headingSource).Replace("{version}", targetVersion);
        _details.Text = Loc.T(_detailsSource).Replace("{version}", _result.CurrentVersion);
        AutomationProperties.SetName(_heading, _heading.Text);
        AutomationProperties.SetName(_details, _details.Text);
        if (_note is not null && _noteSource is not null)
        {
            _note.Text = Loc.T(_noteSource);
            AutomationProperties.SetName(_note, _note.Text);
        }

        if (_siteButton is not null)
        {
            _siteButton.Content = Loc.T(SiteButtonSource);
            AutomationProperties.SetName(_siteButton, Loc.T(SiteButtonSource));
        }

        if (_gitHubButton is not null)
        {
            _gitHubButton.Content = Loc.T(GitHubButtonSource);
            AutomationProperties.SetName(_gitHubButton, Loc.T(GitHubButtonSource));
        }

        _closeButton.Content = Loc.T(CloseButtonSource);
        AutomationProperties.SetName(_closeButton, Loc.T(CloseButtonSource));
    }

    private void ApplyLook()
    {
        ThemeSpec theme = ThemeManager.Current;
        double radius = Math.Max(0, theme.CardRadius);
        double border = Math.Max(1.0, theme.WindowBorderThickness);
        FontFamily = new FontFamily(theme.UiFont);
        _outerFrame.BorderBrush = ThemeManager.Br("ThBorderBrush");
        _outerFrame.BorderThickness = new Thickness(border);
        _outerFrame.CornerRadius = new CornerRadius(radius);
        _outerFrame.Padding = new Thickness(border);
        _innerFrame.Background = ThemeManager.Br("ThPanelBrush");
        _innerFrame.CornerRadius = new CornerRadius(Math.Max(0, radius - border));
        _title.Foreground = ThemeManager.Br("ThTextBrush");
        _details.Foreground = ThemeManager.Br("ThTextBrush");
        _heading.Foreground = _result.Outcome switch
        {
            UpdateCheckOutcome.UpdateAvailable => ThemeManager.Br("ThAccentBrush"),
            UpdateCheckOutcome.UpToDate => ThemeManager.Br("ThGreenBrush"),
            UpdateCheckOutcome.NoPublicRelease => ThemeManager.Br("ThTextBrush"),
            _ => ThemeManager.Br("ThAlarmBrush")
        };

        double size = Math.Clamp(UiSettingsStore.Current.FontSize, 16, 22);
        _title.FontSize = Math.Max(17, size * 0.96);
        _heading.FontSize = Math.Max(22, size * 1.32);
        _heading.LineHeight = Math.Max(28, size * 1.55);
        _details.FontSize = Math.Max(18, size);
        _details.LineHeight = Math.Max(25, size * 1.38);
        if (_note is not null)
        {
            _note.Foreground = ThemeManager.Br("ThTextBrush");
            _note.FontSize = Math.Max(15, size * 0.86);
            _note.LineHeight = Math.Max(21, size * 1.22);
        }

        foreach (Button? button in new[] { _siteButton, _gitHubButton, _closeButton })
        {
            if (button is not null) button.FontSize = Math.Max(15, size * 0.9);
        }
    }

    private static void OpenInBrowser(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
            || !uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception error)
        {
            Log.Write("не удалось открыть ссылку обновления: " + error.Message);
        }
    }
}
