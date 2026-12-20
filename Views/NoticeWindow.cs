/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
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
    private const string BetaHeading = "Программа в бета-тестировании";
    private const string BetaFirst =
        "Идёт проверка и стандартизация всех блоков и виджетов. Мы приводим их к единому стандарту: некоторые блоки могут получить новые названия, быть разделены на части или изменить набор портов и параметров.";
    private const string BetaSecond =
        "Поэтому схема, собранная в бета-версии, после обновления может потребоваться проверить и поправить. Это не значит, что изменится всё — затронуты будут только блоки, которых коснулась стандартизация.";
    private const string BetaHintHeading = "Как двигать схему";
    private const string BetaHint =
        "Колесо мыши — масштаб. Чтобы сдвинуть схему, нажмите на колесо мыши (среднюю кнопку), удерживайте его и потяните холст в нужную сторону.";
    private const string ShotSavedBody =
        "Файл сохранён в папке проекта «Скриншоты». Путь к файлу:";
    private const string AtlasMissingHeading = "SiaPLC-Atlas не запущен";
    private const string AtlasMissingBody =
        "Чтобы открыть атлас, запустите локальный SiaPLC-Atlas на этом компьютере и повторите попытку.";

    private readonly Border _card;
    private readonly TextBlock _heading;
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

    private NoticeWindow(
        string titleSource,
        string headingSource,
        string[] paragraphSources,
        string okSource,
        string? detail = null,
        string? actionSource = null,
        Action? action = null,
        string? hintHeadingSource = null,
        string? hintSource = null)
    {
        _titleSource = titleSource;
        _headingSource = headingSource;
        _paragraphSources.AddRange(paragraphSources);
        _actionSource = actionSource;
        _actionHandler = action;
        _hintHeadingSource = hintHeadingSource;
        _hintSource = hintSource;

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
        Width = 760;
        AutomationProperties.SetAutomationId(this, "Notice");

        _heading = new TextBlock
        {
            FontWeight = FontWeight.Bold,
            TextWrapping = TextWrapping.Wrap,
            Foreground = ThemeManager.Br("ThAccentBrush")
        };

        var text = new StackPanel { Spacing = 12 };
        text.Children.Add(_heading);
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
                Classes = { "soft" }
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
            Classes = { "primary" }
        };
        AutomationProperties.SetAutomationId(_ok, "NoticeOk");
        _ok.Click += (_, _) => Close();
        buttons.Children.Add(_ok);
        text.Children.Add(buttons);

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

    /// <summary>Стартовое уведомление о бете — крупным текстом, до «Понятно».</summary>
    public static NoticeWindow ForBeta()
    {
        return new NoticeWindow(
            "SiaPLC-FBD-Mini — бета-тестирование",
            BetaHeading,
            new[] { BetaFirst, BetaSecond },
            "Понятно",
            hintHeadingSource: BetaHintHeading,
            hintSource: BetaHint);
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
    public static NoticeWindow ForSnapshot(string path, bool isScheme, Action revealInExplorer)
    {
        var heading = isScheme ? "Снимок схемы сохранён" : "Снимок программы сохранён";
        var title = isScheme ? "SiaPLC-FBD-Mini — снимок схемы" : "SiaPLC-FBD-Mini — снимок программы";
        return new NoticeWindow(
            title,
            heading,
            new[] { ShotSavedBody },
            "Понятно",
            path,
            "Показать в Проводнике",
            revealInExplorer);
    }

    private void ApplyLanguage()
    {
        Title = Loc.T(_titleSource);
        _heading.Text = Loc.T(_headingSource);
        for (var i = 0; i < _paragraphs.Count && i < _paragraphSources.Count; i++)
        {
            _paragraphs[i].Text = Loc.T(_paragraphSources[i]);
        }
        if (_hintHeading is not null) _hintHeading.Text = Loc.T(_hintHeadingSource);
        if (_hintBody is not null) _hintBody.Text = Loc.T(_hintSource);

        if (_action is not null && _actionSource is not null)
        {
            _action.Content = Loc.T(_actionSource);
            AutomationProperties.SetName(_action, Loc.T(_actionSource));
        }

        AutomationProperties.SetName(_ok, Loc.T("Понятно"));
    }

    private void ApplyLook()
    {
        _card.CornerRadius = new CornerRadius(Math.Max(0, ThemeManager.Current.CardRadius));
        FontFamily = new FontFamily(ThemeManager.Current.UiFont);
        var size = Math.Clamp(UiSettingsStore.Current.FontSize, 16, 28);
        _heading.FontSize = size * 1.18;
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
}
