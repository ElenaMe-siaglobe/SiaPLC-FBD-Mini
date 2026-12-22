/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using SiaPLC.FbdMini.Services;

namespace SiaPLC.FbdMini.Views;

/// <summary>
/// Крупное немодальное уведомление: стартовая панель о бета-версии и сообщение
/// о сохранённом снимке. Отдельное окно, потому что WebView2 рисуется поверх
/// управляющих элементов главного окна; панель не забирает фокус и закрывается
/// кнопкой «Понятно» (или Esc).
/// </summary>
public sealed class NoticeWindow : Window
{
    private const string BetaHeading = "Проект развивается · Следите за обновлениями";
    private const string BetaStartUpdater = "Запустить SiaUpdater";
    private const string ShotSavedBody =
        "Файл сохранён в папке проекта «Скриншоты». Путь к файлу:";
    private const string FbdShotSavedBody =
        "Файл сохранён в папке проекта «Скриншот FBD». Путь к файлу:";
    private const string AtlasMissingHeading = "SiaPLC-Atlas не запущен";
    private const string AtlasMissingBody =
        "Чтобы открыть атлас, запустите локальный SiaPLC-Atlas на этом компьютере и повторите попытку.";

    private readonly Border _card;
    private readonly TextBlock _heading;
    private readonly Border _updateCard;
    private readonly TextBlock _updateText;
    private readonly List<TextBlock> _paragraphs = new();
    private readonly List<string> _paragraphSources = new();
    private readonly TextBlock? _hintHeading;
    private readonly TextBlock? _hintBody;
    private readonly string? _hintHeadingSource;
    private readonly string? _hintSource;
    private readonly TextBlock? _detail;
    private readonly Button _ok;
    private readonly Button? _action;
    private readonly string _titleSource;
    private readonly string _headingSource;
    private readonly string? _actionSource;
    private readonly Action? _actionHandler;
    private readonly bool _largeHeading;
    private string? _storeAvailableVersion;
    private readonly TimeSpan _autoHideAfter;
    private readonly Border? _autoHideTrack;
    private readonly Border? _autoHideFill;
    private readonly DispatcherTimer? _autoHideTimer;
    private DateTime _autoHideStartedUtc;

    private NoticeWindow(
        string titleSource,
        string headingSource,
        string[] paragraphSources,
        string okSource,
        string? detail = null,
        string? actionSource = null,
        Action? action = null,
        string? hintHeadingSource = null,
        string? hintSource = null,
        bool primaryAction = false,
        double? autoHideSeconds = null,
        bool largeHeading = false)
    {
        _titleSource = titleSource;
        _headingSource = headingSource;
        _paragraphSources.AddRange(paragraphSources);
        _actionSource = actionSource;
        _actionHandler = action;
        _largeHeading = largeHeading;
        _hintHeadingSource = hintHeadingSource;
        _hintSource = hintSource;
        _autoHideAfter = autoHideSeconds is double seconds && seconds > 0
            ? TimeSpan.FromSeconds(Math.Clamp(seconds, UiSettings.NoticeSecondsMin, UiSettings.NoticeSecondsMax))
            : TimeSpan.Zero;

        WindowDecorations = WindowDecorations.None;
        TransparencyLevelHint = new[] { Avalonia.Controls.WindowTransparencyLevel.Transparent };
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        CanResize = false;
        CanMinimize = false;
        CanMaximize = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        SizeToContent = SizeToContent.Height;
        Width = largeHeading ? 1000 : 880;
        AutomationProperties.SetAutomationId(this, "Notice");

        _heading = new TextBlock
        {
            FontWeight = FontWeight.Bold,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = largeHeading ? TextAlignment.Center : TextAlignment.Left,
            Foreground = ThemeManager.Br("ThAccentBrush")
        };

        var text = new StackPanel { Spacing = 12 };
        text.Children.Add(_heading);
        _updateText = new TextBlock
        {
            FontWeight = FontWeight.Bold,
            TextWrapping = TextWrapping.Wrap,
            Foreground = ThemeManager.Br("ThAccentBrush")
        };
        AutomationProperties.SetAutomationId(_updateText, "NoticeUpdateAvailable");
        _updateCard = new Border
        {
            Background = ThemeManager.Br("ThAccentSoftBrush"),
            BorderBrush = ThemeManager.Br("ThAccentBrush"),
            BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 10, 14, 12),
            IsVisible = false,
            Child = _updateText
        };
        text.Children.Add(_updateCard);
        if (!string.IsNullOrWhiteSpace(hintSource))
        {
            // Подсказка об управлении — отдельной акцентной карточкой под заголовком,
            // чтобы её было видно до длинного текста о бета-версии.
            var hint = new StackPanel { Spacing = 6 };
            if (!string.IsNullOrWhiteSpace(hintHeadingSource))
            {
                _hintHeading = new TextBlock
                {
                    FontWeight = FontWeight.Bold,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = ThemeManager.Br("ThTextBrush")
                };
                hint.Children.Add(_hintHeading);
            }

            _hintBody = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Foreground = ThemeManager.Br("ThTextBrush")
            };
            hint.Children.Add(_hintBody);
            text.Children.Add(new Border
            {
                Background = ThemeManager.Br("ThAccentSoftBrush"),
                BorderBrush = ThemeManager.Br("ThAccentBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 10, 14, 12),
                Child = hint
            });
        }

        foreach (var source in paragraphSources)
        {
            var paragraph = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Foreground = ThemeManager.Br("ThTextBrush")
            };
            _paragraphs.Add(paragraph);
            text.Children.Add(paragraph);
        }

        if (!string.IsNullOrWhiteSpace(detail))
        {
            _detail = new TextBlock
            {
                Text = detail,
                TextWrapping = TextWrapping.Wrap,
                Foreground = ThemeManager.Br("ThTextBrush")
            };
            text.Children.Add(_detail);
        }

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 4, 0, 0)
        };

        if (!string.IsNullOrWhiteSpace(actionSource))
        {
            _action = new Button
            {
                Content = Loc.T(actionSource),
                MinWidth = 180,
                Height = 42,
                Padding = new Thickness(16, 0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Classes = { primaryAction ? "primary" : "soft" }
            };
            AutomationProperties.SetAutomationId(_action, "NoticeAction");
            _action.Click += (_, _) =>
            {
                try
                {
                    _actionHandler?.Invoke();
                }
                finally
                {
                    Close();
                }
            };
            buttons.Children.Add(_action);
        }

        _ok = new Button
        {
            Content = Loc.T(okSource),
            MinWidth = 130,
            Height = 42,
            Padding = new Thickness(18, 0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Classes = { primaryAction ? "soft" : "primary" }
        };
        AutomationProperties.SetAutomationId(_ok, "NoticeOk");
        _ok.Click += (_, _) => Close();
        buttons.Children.Add(_ok);
        text.Children.Add(buttons);

        if (_autoHideAfter > TimeSpan.Zero)
        {
            // Тонкая полоса под кнопками: заполняется ровно за время показа
            // стартового сообщения, после чего окно закрывается само.
            _autoHideFill = new Border
            {
                Background = ThemeManager.Br("ThAccentBrush"),
                HorizontalAlignment = HorizontalAlignment.Left,
                CornerRadius = new CornerRadius(2),
                Width = 0
            };
            _autoHideTrack = new Border
            {
                Height = 4,
                Margin = new Thickness(0, 4, 0, 0),
                Background = ThemeManager.Br("ThAccentSoftBrush"),
                CornerRadius = new CornerRadius(2),
                ClipToBounds = true,
                Child = _autoHideFill
            };
            AutomationProperties.SetAutomationId(_autoHideTrack, "NoticeProgress");
            text.Children.Add(_autoHideTrack);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            _autoHideTimer = timer;
            timer.Tick += (_, _) => UpdateAutoHideProgress();
            Opened += (_, _) =>
            {
                _autoHideStartedUtc = DateTime.UtcNow;
                timer.Start();
                UpdateAutoHideProgress();
            };
            Closed += (_, _) => timer.Stop();
        }

        _card = new Border
        {
            Background = ThemeManager.Br("ThPanelBrush"),
            BorderBrush = ThemeManager.Br("ThAccentBrush"),
            BorderThickness = new Thickness(1.5),
            Padding = new Thickness(28, 24, 24, 20),
            Child = text
        };
        Content = _card;

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close();
            }
        };

        ThemeManager.Changed += ApplyLook;
        UiSettingsStore.Changed += ApplyLook;
        Loc.Changed += ApplyLanguage;
        Closed += (_, _) =>
        {
            ThemeManager.Changed -= ApplyLook;
            UiSettingsStore.Changed -= ApplyLook;
            Loc.Changed -= ApplyLanguage;
        };
        ApplyLanguage();
        ApplyLook();
    }

    /// <summary>Стартовое уведомление о бете — одна короткая строка крупным шрифтом.</summary>
    public static NoticeWindow ForBeta(Action startUpdater)
    {
        return new NoticeWindow(
            "SiaPLC-FBD-Mini — проект развивается",
            BetaHeading,
            Array.Empty<string>(),
            "Понятно",
            actionSource: BetaStartUpdater,
            action: startUpdater,
            primaryAction: true,
            autoHideSeconds: UiSettingsStore.Current.NoticeSeconds,
            largeHeading: true);
    }

    /// <summary>Предупреждение по кнопке «?», если локальный SiaPLC-Atlas не отвечает.</summary>
    public static NoticeWindow ForAtlasUnavailable()
    {
        return new NoticeWindow(
            "SiaPLC-FBD-Mini — SiaPLC-Atlas не запущен",
            AtlasMissingHeading,
            new[] { AtlasMissingBody },
            "Понятно");
    }

    /// <summary>Подтверждение снимка: заголовок, полный путь и кнопка показа в Проводнике.</summary>
    public static NoticeWindow ForSnapshot(string path, bool isFbd, Action revealInExplorer)
    {
        var heading = isFbd ? "Скриншот FBD сохранён" : "Снимок программы сохранён";
        var title = isFbd ? "SiaPLC-FBD-Mini — скриншот FBD" : "SiaPLC-FBD-Mini — снимок программы";
        return new NoticeWindow(
            title,
            heading,
            new[] { isFbd ? FbdShotSavedBody : ShotSavedBody },
            "Понятно",
            path,
            "Показать в Проводнике",
            revealInExplorer);
    }

    private void ApplyLanguage()
    {
        Title = Loc.T(_titleSource);
        _heading.Text = Loc.T(_headingSource);
        if (_largeHeading)
        {
            // Стартовая фраза всегда ровно в две строки: первая заканчивается разделительной точкой.
            _heading.Text = _heading.Text.Replace(" · ", " ·\n");
        }
        for (var i = 0; i < _paragraphs.Count && i < _paragraphSources.Count; i++)
        {
            _paragraphs[i].Text = Loc.T(_paragraphSources[i]);
        }
        if (_hintHeading is not null) _hintHeading.Text = Loc.T(_hintHeadingSource);
        if (_hintBody is not null) _hintBody.Text = Loc.T(_hintSource);
        if (_storeAvailableVersion is not null)
        {
            _updateText.Text = Loc.T("Доступна новая версия {version}")
                .Replace("{version}", _storeAvailableVersion);
            AutomationProperties.SetName(_updateText, _updateText.Text);
        }

        if (_action is not null && _actionSource is not null)
        {
            _action.Content = Loc.T(_actionSource);
            AutomationProperties.SetName(_action, Loc.T(_actionSource));
        }

        AutomationProperties.SetName(_ok, Loc.T("Понятно"));
    }

    private void UpdateAutoHideProgress()
    {
        if (_autoHideTrack is null || _autoHideFill is null || _autoHideAfter <= TimeSpan.Zero)
        {
            return;
        }

        double elapsed = Math.Max(0, (DateTime.UtcNow - _autoHideStartedUtc).TotalMilliseconds);
        double progress = Math.Clamp(elapsed / _autoHideAfter.TotalMilliseconds, 0, 1);
        double width = _autoHideTrack.Bounds.Width;
        if (width > 0)
        {
            _autoHideFill.Width = width * progress;
        }
        if (progress >= 1)
        {
            _autoHideTimer?.Stop();
            Close();
        }
    }

    private void ApplyLook()
    {
        _card.CornerRadius = new CornerRadius(Math.Max(0, ThemeManager.Current.CardRadius));
        FontFamily = new FontFamily(ThemeManager.Current.UiFont);
        var size = Math.Clamp(UiSettingsStore.Current.FontSize, 16, 28);
        _heading.FontSize = _largeHeading ? size * 2.36 : size * 1.18;
        if (_largeHeading)
        {
            _heading.LineHeight = _heading.FontSize * 1.16;
        }
        _updateCard.CornerRadius = new CornerRadius(Math.Max(0, ThemeManager.Current.CardRadius));
        _updateText.FontSize = size;
        _updateText.LineHeight = size * 1.4;
        foreach (var paragraph in _paragraphs)
        {
            paragraph.FontSize = size;
            paragraph.LineHeight = size * 1.46;
        }
        if (_hintHeading is not null)
        {
            _hintHeading.FontSize = Math.Max(14, size * 0.95);
            _hintHeading.LineHeight = size * 1.3;
        }
        if (_hintBody is not null)
        {
            _hintBody.FontSize = size;
            _hintBody.LineHeight = size * 1.46;
        }

        if (_detail is not null)
        {
            _detail.FontSize = Math.Max(13, size * 0.82);
            _detail.LineHeight = size * 1.28;
            _detail.FontFamily = new FontFamily(ThemeManager.Current.Monospace);
        }

        _ok.FontSize = Math.Max(14, size * 0.8);
        if (_action is not null)
        {
            _action.FontSize = Math.Max(14, size * 0.8);
        }
    }

    /// <summary>Проверка Store нашла более новую версию — показать строку в стартовом уведомлении.</summary>
    public void ShowStoreUpdateAvailable(string? version)
    {
        string clean = (version ?? string.Empty).Trim();
        if (clean.Length == 0)
        {
            return;
        }

        _storeAvailableVersion = clean;
        _updateCard.IsVisible = true;
        ApplyLanguage();
    }
}
