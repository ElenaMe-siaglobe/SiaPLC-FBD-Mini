/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Threading;
using SiaPLC.FbdMini.Controls;
using SiaPLC.FbdMini.Services;

namespace SiaPLC.FbdMini.Views;

/// <summary>
/// Библиотеки проекта — отдельная форма на весь экран, светлая и крупная.
///
/// Цвета взяты с сайта siaplc.ru/siaplc: синий #0050FA для названий и главной кнопки,
/// тёмный текст #14181F на белом, светлые плашки для состояний. Серого «на сером» нет:
/// форма читается с расстояния и при плохом зрении.
///
/// Слева — объяснение, шкала и кнопка закачки; справа отдельной колонкой — список
/// библиотек: название синим, описание обычным текстом, версия и состояние, а у той
/// библиотеки, которая качается сейчас, — своя полоска прогресса под описанием.
/// </summary>
public sealed class LibrariesWindow : ChromeWindow
{
    // Палитра сайта siaplc.ru/siaplc.
    private const string Brand = "#0050FA";
    private const string BrandSoft = "#E8EFFF";
    private const string Ink = "#14181F";
    private const string Muted = "#4D5568";
    private const string Line = "#D7DDE6";
    private const string Card = "#FFFFFF";
    private const string Panel = "#F4F7FB";
    private const string OkText = "#15803D";
    private const string OkBg = "#DCFCE7";
    private const string BadText = "#B91C1C";
    private const string BadBg = "#FEE2E2";
    private const string WarnText = "#B45309";
    private const string WarnBg = "#FEF3C7";

    private readonly UiSettings _ui;
    private readonly double _font;

    private readonly TextBlock _summary = new();
    private readonly StackPanel _list = new();
    private readonly ProgressBar _stepBar = new();
    private readonly TextBlock _stepText = new();
    private readonly TextBlock _currentText = new();
    private readonly TextBlock _detailText = new();
    private Button? _download;
    private Button? _stop;
    private Button? _refresh;
    private readonly Dictionary<string, LibraryRow> _rows = new(StringComparer.OrdinalIgnoreCase);

    private IReadOnlyList<LibraryInfo> _items = Array.Empty<LibraryInfo>();
    private bool _wasBusy;
    private bool _busy;

    /// <summary>Строка списка, у которой своя полоска прогресса.</summary>
    private sealed record LibraryRow(Border Card, ProgressBar Bar, Border State, TextBlock StateText);

    public LibrariesWindow()
    {
        _ui = UiSettingsStore.Current;
        UiSettingsStore.ApplyToWindow(this, _ui);
        _font = Math.Max(16, _ui.FontSize);

        Title = Loc.T("Библиотеки") + " — " + AppConfig.ProgramName;
        AutomationProperties.SetAutomationId(this, "LibrariesWindow");
        AutomationProperties.SetName(this, Loc.T("Библиотеки"));
        Width = 1280;
        Height = 840;
        MinWidth = 980;
        MinHeight = 620;
        CanResize = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowState = WindowState.Maximized;

        Styles.Add(new StyleInclude(new Uri("avares://SiaPLC-FBD-Mini/"))
        {
            Source = new Uri("avares://SiaPLC-FBD-Mini/Views/FormStyles.axaml")
        });

        HeaderLeft = new TextBlock
        {
            Text = Loc.T("Библиотеки"),
            FontSize = _font,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(14, 0, 12, 0)
        };

        Body = BuildBody();
        BuildChrome();

        // Одна правда о закачке: состояние ведёт сервис, форма только рисует.
        UiLocalizer.Attach(this);
        LibraryService.Changed += OnRunChanged;
        Current = this;
        Closed += (_, _) =>
        {
            LibraryService.Changed -= OnRunChanged;
            if (ReferenceEquals(Current, this))
            {
                Current = null;
            }
        };

        Opened += async (_, _) =>
        {
            WindowState = WindowState.Maximized;
            ApplyStatus(LibraryService.Status);
            await ReloadAsync();
        };
    }

    /// <summary>Открытая форма: по ней API делает снимок окна, не трогая мышь.</summary>
    public static LibrariesWindow? Current { get; private set; }

    /// <summary>Родной дескриптор окна для снимка (PrintWindow).</summary>
    public IntPtr ShotHandle => TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;

    /// <summary>Модальный показ из главного окна.</summary>
    public static Task ShowAsync(Window owner) => new LibrariesWindow().ShowDialog(owner);

    private Control BuildBody()
    {
        var root = new Border
        {
            Background = Brush.Parse(Panel),
            Padding = new Thickness(26, 18, 26, 20)
        };

        var grid = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*"),
            ColumnDefinitions = new ColumnDefinitions("420,*"),
            RowSpacing = 14,
            ColumnSpacing = 18
        };

        // ── заголовок и сводка на всю ширину ───────────────────────────────────
        var head = new StackPanel { Spacing = 4 };
        head.Children.Add(new TextBlock
        {
            Text = Loc.T("Библиотеки проекта"),
            FontSize = _font + 8,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse(Brand)
        });
        _summary.FontSize = _font;
        _summary.Foreground = Brush.Parse(Ink);
        _summary.TextWrapping = TextWrapping.Wrap;
        head.Children.Add(_summary);

        // Путь к папке библиотек — отдельной строкой, рядом кнопка «Открыть папку».
        var path = LibraryService.LibsPath(AppContext.BaseDirectory);
        var pathRow = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            Margin = new Thickness(0, 6, 0, 0)
        };
        pathRow.Children.Add(new TextBlock
        {
            Text = Loc.T("Папка библиотек") + ":",
            FontSize = _font,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse(Ink),
            VerticalAlignment = VerticalAlignment.Center
        });

        var pathText = new TextBlock
        {
            Text = path,
            FontSize = _font - 1,
            Foreground = Brush.Parse(Muted),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(8, 0, 12, 0)
        };
        ToolTip.SetTip(pathText, path);
        Grid.SetColumn(pathText, 1);
        pathRow.Children.Add(pathText);

        var openFolder = new Button
        {
            Content = Loc.T("Открыть папку"),
            FontSize = _font,
            FontWeight = FontWeight.SemiBold,
            Height = 34,
            Padding = new Thickness(16, 0),
            CornerRadius = new CornerRadius(8),
            Background = Brush.Parse(Card),
            Foreground = Brush.Parse(Brand),
            BorderBrush = Brush.Parse(Brand),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetAutomationId(openFolder, "LibrariesFolder");
        openFolder.Click += (_, _) => OpenLibsFolder();
        Grid.SetColumn(openFolder, 2);
        pathRow.Children.Add(openFolder);

        head.Children.Add(pathRow);
        Grid.SetColumnSpan(head, 2);
        grid.Children.Add(head);

        // ── левая колонка: объяснение, шкала, кнопки ────────────────────────────
        var left = new Border
        {
            Background = Brush.Parse(Card),
            BorderBrush = Brush.Parse(Line),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(20, 18, 20, 18),
            VerticalAlignment = VerticalAlignment.Stretch
        };
        var leftStack = new StackPanel { Spacing = 12 };
        leftStack.Children.Add(Section("Зачем это"));

        foreach (var text in new[]
                 {
                     "Паспорт каждого блока объявляет внешние библиотеки — драйвер датчика, экрана, реле. " +
                     "Программа держит их копии в папке libs рядом с собой.",
                     "Без интернета тоже работает. Библиотека скачивается один раз и остаётся в libs — " +
                     "дальше компилятор читает её с диска, и сеть для сборки больше не нужна.",
                     "Кнопка «Закачка библиотек» качает недостающие по очереди. Слева идёт шкала, " +
                     "а у качающейся библиотеки в списке справа видна своя полоска."
                 })
        {
            leftStack.Children.Add(new TextBlock
            {
                Text = Loc.T(text),
                FontSize = _font,
                Foreground = Brush.Parse(Ink),
                TextWrapping = TextWrapping.Wrap
            });
        }

        leftStack.Children.Add(new Border
        {
            Height = 1,
            Background = Brush.Parse(Line),
            Margin = new Thickness(0, 6, 0, 6)
        });

        leftStack.Children.Add(Section("Закачка"));
        _stepText.FontSize = _font + 2;
        _stepText.FontWeight = FontWeight.SemiBold;
        _stepText.Foreground = Brush.Parse(Ink);
        _stepText.TextWrapping = TextWrapping.Wrap;
        leftStack.Children.Add(_stepText);

        _currentText.FontSize = _font + 2;
        _currentText.FontWeight = FontWeight.Bold;
        _currentText.Foreground = Brush.Parse(Brand);
        _currentText.TextWrapping = TextWrapping.Wrap;
        leftStack.Children.Add(_currentText);

        _stepBar.Minimum = 0;
        _stepBar.Maximum = 1;
        _stepBar.Value = 0;
        _stepBar.Height = 18;
        _stepBar.Foreground = Brush.Parse(Brand);
        _stepBar.Background = Brush.Parse(BrandSoft);
        AutomationProperties.SetAutomationId(_stepBar, "LibrariesProgress");
        leftStack.Children.Add(_stepBar);

        _detailText.FontSize = _font;
        _detailText.Foreground = Brush.Parse(Muted);
        _detailText.TextWrapping = TextWrapping.Wrap;
        leftStack.Children.Add(_detailText);

        var buttons = new StackPanel { Spacing = 10, Margin = new Thickness(0, 8, 0, 0) };
        _download = BigButton(Loc.T("Закачка библиотек"), primary: true);
        AutomationProperties.SetAutomationId(_download, "LibrariesDownload");
        _download.Click += (_, _) => StartDownload();
        buttons.Children.Add(_download);

        _stop = BigButton(Loc.T("Остановить"), primary: false);
        AutomationProperties.SetAutomationId(_stop, "LibrariesStop");
        _stop.IsVisible = false;
        _stop.Click += (_, _) => Cancel();
        buttons.Children.Add(_stop);

        var refresh = BigButton(Loc.T("Обновить список"), primary: false);
        AutomationProperties.SetAutomationId(refresh, "LibrariesRefresh");
        refresh.Click += async (_, _) => await ReloadAsync();
        _refresh = refresh;
        buttons.Children.Add(refresh);

        var close = BigButton(Loc.T("Закрыть"), primary: false);
        AutomationProperties.SetAutomationId(close, "LibrariesClose");
        close.Click += (_, _) => Close();
        buttons.Children.Add(close);

        leftStack.Children.Add(buttons);
        left.Child = leftStack;
        Grid.SetRow(left, 1);
        Grid.SetColumn(left, 0);
        grid.Children.Add(left);

        // ── правая колонка: только библиотеки ──────────────────────────────────
        var right = new Border
        {
            Background = Brush.Parse(Card),
            BorderBrush = Brush.Parse(Line),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(16, 14, 8, 14)
        };
        var rightStack = new StackPanel { Spacing = 10 };
        rightStack.Children.Add(new TextBlock
        {
            Text = Loc.T("Библиотеки в программе"),
            FontSize = _font + 4,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse(Brand),
            Margin = new Thickness(4, 0, 0, 2)
        });

        var scroller = new ScrollViewer
        {
            Content = _list,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Padding = new Thickness(0, 0, 8, 0)
        };
        AutomationProperties.SetAutomationId(scroller, "LibrariesList");
        rightStack.Children.Add(scroller);
        right.Child = rightStack;
        Grid.SetRow(right, 1);
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);

        root.Child = grid;
        return root;
    }

    private TextBlock Section(string title) => new()
    {
        Text = Loc.T(title),
        FontSize = _font + 3,
        FontWeight = FontWeight.Bold,
        Foreground = Brush.Parse(Brand),
        TextWrapping = TextWrapping.Wrap
    };

    private Button BigButton(string text, bool primary) => new()
    {
        Content = text,
        FontSize = _font + 2,
        FontWeight = FontWeight.SemiBold,
        Height = 46,
        CornerRadius = new CornerRadius(10),
        HorizontalAlignment = HorizontalAlignment.Stretch,
        HorizontalContentAlignment = HorizontalAlignment.Center,
        Background = Brush.Parse(primary ? Brand : Card),
        Foreground = Brush.Parse(primary ? "#FFFFFF" : Ink),
        BorderBrush = Brush.Parse(primary ? Brand : Line),
        BorderThickness = new Thickness(primary ? 0 : 1)
    };

    /// <summary>Перечитать паспорта и libs\ и перерисовать список.</summary>
    private async Task ReloadAsync()
    {
        if (_busy)
        {
            return;
        }

        ShowStage("Читаю паспорта и папку libs…", string.Empty);
        _stepBar.Value = 0;

        try
        {
            var root = AppContext.BaseDirectory;
            _items = await Task.Run(() => LibraryService.Scan(root));
        }
        catch (Exception ex)
        {
            ShowStage("Не удалось прочитать библиотеки", ex.Message);
            SessionLog.System("библиотеки: скан — " + ex.Message);
            return;
        }

        RenderList();
        UpdateSummary();
        if (!LibraryService.Status.Busy)
        {
            ShowStage(_items.Count == 0 ? "Паспорта не объявляют ни одной библиотеки" : "Готово", string.Empty);
        }
    }

    private void UpdateSummary()
    {
        var needed = _items.Count(item => item.Needed);
        var ready = _items.Count(item => item.Needed && item.Installed && !item.Outdated);
        var missing = _items.Count(item => item.Needed && (!item.Installed || item.Outdated));
        var pio = LibraryService.PioDisplay;
        var parts = new List<string>
        {
            needed + " " + Loc.T("библиотек в паспортах"),
            ready + " " + Loc.T("в кэше")
        };
        if (missing > 0)
        {
            parts.Add(missing + " " + Loc.T("закачать"));
        }
        else if (needed > 0)
        {
            parts.Add(Loc.T("всё готово"));
        }

        parts.Add(pio is null ? Loc.T("PlatformIO не найден") : "PlatformIO: " + pio);
        _summary.Text = string.Join(" · ", parts);

        if (_download is not null)
        {
            _download.IsEnabled = !_busy;
            _download.Content = missing > 0
                ? Loc.T("Закачка библиотек") + " (" + missing + ")"
                : Loc.T("Закачка библиотек");
        }
    }

    private void RenderList()
    {
        _list.Children.Clear();
        _rows.Clear();
        foreach (var item in _items)
        {
            var row = BuildRow(item);
            _rows[item.Name] = row;
            _list.Children.Add(row.Card);
        }

        if (_items.Count == 0)
        {
            _list.Children.Add(new TextBlock
            {
                Text = Loc.T("Паспорта не объявляют внешних библиотек — закачивать нечего."),
                FontSize = _font,
                Foreground = Brush.Parse(Muted),
                Margin = new Thickness(6, 8, 0, 0)
            });
        }
    }

    /// <summary>Карточка библиотеки: название синим, описание, версия, состояние, своя полоска.</summary>
    private LibraryRow BuildRow(LibraryInfo item)
    {
        var colour = !item.Needed
            ? Muted
            : !item.Installed
                ? BadText
                : item.Outdated
                    ? WarnText
                    : OkText;
        var background = !item.Needed
            ? "#F1F4F9"
            : !item.Installed
                ? BadBg
                : item.Outdated
                    ? WarnBg
                    : OkBg;
        var stateText = !item.Needed
            ? Loc.T("в кэше, паспортам не нужна")
            : !item.Installed
                ? Loc.T("нет в кэше")
                : item.Outdated
                    ? Loc.T("версия ниже требуемой")
                    : Loc.T("в кэше");

        var stack = new StackPanel { Spacing = 4 };

        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        head.Children.Add(new TextBlock
        {
            Text = item.Name,
            FontSize = _font + 2,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse(item.Installed ? Brand : BadText),
            TextTrimming = TextTrimming.CharacterEllipsis
        });

        var stateTextBlock = new TextBlock
        {
            Text = stateText,
            FontSize = _font - 1,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse(colour)
        };
        var state = new Border
        {
            Background = Brush.Parse(background),
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(10, 3),
            VerticalAlignment = VerticalAlignment.Center,
            Child = stateTextBlock
        };
        Grid.SetColumn(state, 1);
        head.Children.Add(state);
        stack.Children.Add(head);

        stack.Children.Add(new TextBlock
        {
            Text = item.Description,
            FontSize = _font,
            Foreground = Brush.Parse(Ink),
            TextWrapping = TextWrapping.Wrap
        });

        var meta = new List<string>();
        if (item.Installed)
        {
            meta.Add(Loc.T("версия") + " " + item.Version);
        }

        if (item.Required.Length > 0)
        {
            meta.Add(Loc.T("требует") + " " + item.Required);
        }

        if (item.Blocks.Count > 0)
        {
            meta.Add(Loc.T("нужна блокам") + ": " + string.Join(", ", item.Blocks.Select(block => block.Name)));
        }

        if (meta.Count > 0)
        {
            stack.Children.Add(new TextBlock
            {
                Text = string.Join(" · ", meta),
                FontSize = _font - 1,
                Foreground = Brush.Parse(Muted),
                TextWrapping = TextWrapping.Wrap
            });
        }

        var bar = new ProgressBar
        {
            Minimum = 0,
            Maximum = 1,
            Value = 0,
            Height = 10,
            Foreground = Brush.Parse(Brand),
            Background = Brush.Parse(BrandSoft),
            IsVisible = false,
            Margin = new Thickness(0, 4, 0, 0)
        };
        stack.Children.Add(bar);

        var card = new Border
        {
            Background = Brush.Parse(Card),
            BorderBrush = Brush.Parse(Line),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 10),
            Margin = new Thickness(2, 0, 4, 8),
            Child = stack
        };
        return new LibraryRow(card, bar, state, stateTextBlock);
    }

    /// <summary>Закачка недостающих библиотек: запускает общий прогон, шкалу ведёт состояние.</summary>
    private void StartDownload()
    {
        if (_busy)
        {
            return;
        }

        var missing = _items
            .Where(item => item.Needed && (!item.Installed || item.Outdated))
            .ToList();
        if (missing.Count == 0)
        {
            ShowStage(Loc.T("Все библиотеки уже в кэше — закачивать нечего."), string.Empty);
            return;
        }

        var root = AppContext.BaseDirectory;
        if (!LibraryService.StartInstall(root, missing))
        {
            return; // уже идёт: вторую закачку не запускаем
        }

        SessionLog.Build("библиотеки: старт закачки, " + missing.Count);
    }

    private void Cancel() => LibraryService.CancelInstall();

    /// <summary>Состояние прогона пришло из сервиса: обновляем шкалу, имя и полоску у библиотеки.</summary>
    private void OnRunChanged(LibraryRunStatus status) => Dispatcher.UIThread.Post(() => ApplyStatus(status));

    private void ApplyStatus(LibraryRunStatus status)
    {
        SetBusy(status.Busy);

        if (status.Busy)
        {
            var total = Math.Max(1, status.Total);
            _stepBar.Maximum = total;
            _stepBar.Value = Math.Clamp(status.Step - 1 + status.Percent, 0, total);
            _stepText.Text = Loc.T("Шаг") + " " + status.Step + " " + Loc.T("из") + " " + status.Total;
            _currentText.Text = status.Current;
            _detailText.Text = status.Stage.Length > 0
                ? status.Stage
                : status.Percent > 0 ? Math.Round(100 * status.Percent) + " %" : string.Empty;

            if (_rows.TryGetValue(status.Current, out var row))
            {
                row.Bar.IsVisible = true;
                row.Bar.Value = Math.Clamp(status.Percent, 0, 1);
                row.StateText.Text = Loc.T("качается");
                row.StateText.Foreground = Brush.Parse(Brand);
                row.State.Background = Brush.Parse(BrandSoft);
            }

            _wasBusy = true;
            return;
        }

        if (!_wasBusy)
        {
            return;
        }

        _wasBusy = false;
        HideRowBars();
        _stepBar.Value = _stepBar.Maximum;
        var errors = status.Errors.Count > 0 ? " · " + string.Join(" · ", status.Errors) : string.Empty;
        ShowStage(status.Message, errors);
        SessionLog.Build("библиотеки: " + status.Message);
        _ = ReloadAsync();
    }

    private void HideRowBars()
    {
        foreach (var row in _rows.Values)
        {
            row.Bar.IsVisible = false;
            row.Bar.Value = 0;
        }
    }

    private void ShowStage(string head, string detail)
    {
        _stepText.Text = head;
        _currentText.Text = string.Empty;
        _detailText.Text = detail;
    }
    /// <summary>Открыть папку libs в Проводнике — по кнопке «Открыть папку».</summary>
    private void OpenLibsFolder()
    {
        try
        {
            var path = LibraryService.LibsPath(AppContext.BaseDirectory);
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowStage("Не удалось открыть папку", ex.Message);
        }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        if (_download is not null)
        {
            _download.IsVisible = !busy;
        }

        if (_stop is not null)
        {
            _stop.IsVisible = busy;
        }

        if (_refresh is not null)
        {
            _refresh.IsEnabled = !busy;
        }
    }
}
