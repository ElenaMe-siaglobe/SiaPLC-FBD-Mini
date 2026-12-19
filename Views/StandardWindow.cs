/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using SiaPLC.FbdMini.Services;

namespace SiaPLC.FbdMini.Views;

/// <summary>
/// Окно «Стандарт» — та же страница, что на сайте (siaplc.ru/standard): шапка,
/// кнопка «Получить стандарт» с прогрессом, семь групп-аккордеонов с путями
/// папок в заголовке и таблицы «Имя файла | Версия | Дата | Владелец | Размер».
///
/// Размеры не выдумываются: шрифт и масштаб приходят из кита настроек (ui.json),
/// K = шрифт / 20 — от него все отступы. Страница занимает всю ширину окна.
/// </summary>
public sealed class StandardWindow : Window
{
    private readonly string _root;
    private readonly Dictionary<string, TextBlock> _counts = new();
    private readonly Dictionary<string, TextBlock> _sizes = new();
    private readonly Dictionary<string, ListBox> _lists = new();
    private readonly Dictionary<string, Border> _bodies = new();
    private readonly Dictionary<string, TextBlock> _markers = new();

    private TextBlock? _versionText;
    private TextBlock? _metaText;
    private TextBlock? _statusText;
    private TextBlock? _archiveText;
    private Button? _getButton;
    private ProgressBar? _bar;

    private double _font = 20;
    private double _zoom = 1;

    private static StandardWindow? _open;

    private static readonly (string Key, string Title)[] PartOrder =
    {
        ("passports", "Паспорта блоков"),
        ("templates", "Шаблоны кода"),
        ("widgets", "Стандарт виджетов"),
        ("boards", "Платы, цели, панель"),
        ("images", "Картинки блоков"),
        ("images-widgets", "Картинки виджетов"),
        ("help", "Справка")
    };

    private static readonly IBrush Accent = new SolidColorBrush(Color.Parse("#0050FA"));
    private static readonly IBrush Orange = new SolidColorBrush(Color.Parse("#F97316"));
    private static readonly IBrush Ink = new SolidColorBrush(Color.Parse("#14181F"));
    private static readonly IBrush Muted = new SolidColorBrush(Color.Parse("#4D5568"));
    private static readonly IBrush PathInk = new SolidColorBrush(Color.Parse("#3D4658"));
    private static readonly IBrush Line = new SolidColorBrush(Color.Parse("#D7DDE6"));
    private static readonly IBrush Soft = new SolidColorBrush(Color.Parse("#F4F7FB"));
    private static readonly IBrush Page = Brushes.White;

    public static StandardWindow? Current => _open;

    public StandardWindow(string root)
    {
        _root = root;
        Title = "Стандарт";
        WindowDecorations = WindowDecorations.None;
        CanResize = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Page;
        WindowState = WindowState.Maximized;

        BuildUi();

        UiSettingsStore.Changed += OnSettingsChanged;
        Opened += (_, _) => Refresh();
        Closed += (_, _) =>
        {
            UiSettingsStore.Changed -= OnSettingsChanged;
            _open = null;
        };
    }

    private void OnSettingsChanged()
    {
        Dispatcher.UIThread.Post(() =>
        {
            BuildUi();
            Refresh();
        });
    }

    private void BuildUi()
    {
        var ui = UiSettingsStore.Current;
        UiSettingsStore.ApplyToWindow(this, ui);
        _font = Math.Max(14, ui.FontSize);
        _zoom = ui.Zoom <= 0.1 ? 1 : ui.Zoom;
        var k = _font / 20.0;

        _counts.Clear();
        _sizes.Clear();
        _lists.Clear();
        _bodies.Clear();
        _markers.Clear();

        // ── шапка страницы ─────────────────────────────────────────────────
        var head = new StackPanel { Spacing = 6 * k, HorizontalAlignment = HorizontalAlignment.Left };
        head.Children.Add(new TextBlock
        {
            Text = "SIAGLOBE · СТАНДАРТ",
            FontSize = _font * 0.6,
            FontWeight = FontWeight.Bold,
            Foreground = Accent,
            LetterSpacing = 1.4
        });
        head.Children.Add(new TextBlock
        {
            Text = "Стандарты SiaGlobe",
            FontSize = _font * 1.8,
            FontWeight = FontWeight.Black,
            Foreground = Ink,
            LetterSpacing = -0.6
        });
        head.Children.Add(new TextBlock
        {
            Text = "Один утверждённый набор данных, из которого работают программы: паспорта блоков, шаблоны кода, " +
                   "стандарт виджетов, платы и цели сборки, картинки и справка. Программа скачивает его одной " +
                   "кнопкой «Получить стандарт» — и дальше работает офлайн.",
            FontSize = _font * 0.9,
            LineHeight = _font * 1.35,
            Foreground = Ink,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 1200 * k,
            HorizontalAlignment = HorizontalAlignment.Left
        });

        // ── кнопка и прогресс ──────────────────────────────────────────────
        _archiveText = new TextBlock
        {
            Text = "пакет · —",
            FontSize = _font * 0.62,
            Foreground = new SolidColorBrush(Color.Parse("#D6E2FF")),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        _getButton = new Button
        {
            Background = Accent,
            Foreground = Brushes.White,
            CornerRadius = new CornerRadius(14 * k),
            Padding = new Thickness(22 * k, 16 * k),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Content = new StackPanel
            {
                Spacing = 2 * k,
                Children =
                {
                    new TextBlock
                    {
                        Text = "Получить стандарт",
                        FontSize = _font,
                        FontWeight = FontWeight.Bold,
                        Foreground = Brushes.White,
                        HorizontalAlignment = HorizontalAlignment.Center
                    },
                    _archiveText
                }
            }
        };
        AutomationProperties.SetAutomationId(_getButton, "StandardGet");
        AutomationProperties.SetName(_getButton, "Получить стандарт с сайта");
        _getButton.Click += async (_, _) => await InstallAsync();

        _versionText = new TextBlock { FontSize = _font * 0.95, Foreground = Accent, TextWrapping = TextWrapping.Wrap };
        _metaText = new TextBlock
        {
            FontSize = _font * 0.7,
            Foreground = Muted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4 * k, 0, 10 * k)
        };
        _bar = new ProgressBar
        {
            Minimum = 0,
            Maximum = 1,
            Value = 0,
            Height = 10 * k,
            Background = new SolidColorBrush(Color.Parse("#E6EBF3")),
            Foreground = Accent,
            CornerRadius = new CornerRadius(999)
        };
        _statusText = new TextBlock
        {
            Text = "Кнопка скачивает пакет целиком и ставит его рядом с программой.",
            FontSize = _font * 0.68,
            Foreground = Muted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8 * k, 0, 0)
        };

        var getRight = new StackPanel { Spacing = 0, VerticalAlignment = VerticalAlignment.Center };
        getRight.Children.Add(_versionText);
        getRight.Children.Add(_metaText);
        getRight.Children.Add(_bar);
        getRight.Children.Add(_statusText);

        var buttonBox = new Border { Child = _getButton, Width = 340 * k };
        var getGrid = new Grid { ColumnDefinitions = new ColumnDefinitions($"{340 * k},*"), ColumnSpacing = 22 * k };
        Grid.SetColumn(buttonBox, 0);
        Grid.SetColumn(getRight, 1);
        getGrid.Children.Add(buttonBox);
        getGrid.Children.Add(getRight);

        var getBlock = new Border
        {
            Background = Page,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18 * k),
            Padding = new Thickness(22 * k, 20 * k),
            Margin = new Thickness(0, 0, 0, 26 * k),
            Child = getGrid
        };

        // ── аккордеоны ─────────────────────────────────────────────────────
        var accords = new StackPanel { Spacing = 10 * k };
        foreach (var (key, title) in PartOrder)
        {
            var marker = new TextBlock
            {
                Text = "▸",
                FontSize = _font * 0.8,
                Foreground = Accent,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 2 * k, 0, 0),
                Width = 16 * k
            };
            var titleText = new TextBlock
            {
                Text = title,
                FontSize = _font,
                FontWeight = FontWeight.Bold,
                Foreground = Ink,
                VerticalAlignment = VerticalAlignment.Center
            };
            var count = new TextBlock
            {
                Text = "",
                FontSize = _font * 0.75,
                FontWeight = FontWeight.Bold,
                Foreground = Accent,
                VerticalAlignment = VerticalAlignment.Center
            };
            var size = new TextBlock
            {
                Text = "",
                FontSize = _font * 0.72,
                Foreground = Muted,
                VerticalAlignment = VerticalAlignment.Center,
                MinWidth = 80 * k,
                TextAlignment = TextAlignment.Right
            };

            // Пути части — в заголовке группы, как на сайте: папка в стандарте и на диске.
            var pathLine = new TextBlock
            {
                Text = PartPaths(key),
                FontSize = _font * 0.95,
                FontWeight = FontWeight.Medium,
                Foreground = PathInk,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3 * k, 0, 0)
            };

            var titleRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 14 * k };
            Grid.SetColumn(titleText, 0);
            Grid.SetColumn(count, 1);
            Grid.SetColumn(size, 2);
            titleRow.Children.Add(titleText);
            titleRow.Children.Add(count);
            titleRow.Children.Add(size);

            var headStack = new StackPanel { Spacing = 2 * k };
            headStack.Children.Add(titleRow);
            headStack.Children.Add(pathLine);

            var headGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 10 * k };
            Grid.SetColumn(marker, 0);
            Grid.SetColumn(headStack, 1);
            headGrid.Children.Add(marker);
            headGrid.Children.Add(headStack);

            var header = new Border
            {
                Background = Page,
                Padding = new Thickness(18 * k, 14 * k),
                Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
                Child = headGrid
            };

            var columns = new Grid { ColumnDefinitions = RowColumns(k), Background = Soft };
            foreach (var (index, caption) in new[] { "Имя файла", "Версия", "Дата", "Владелец", "Размер" }
                         .Select((caption, index) => (index, caption)))
            {
                var label = new TextBlock
                {
                    Text = caption.ToUpperInvariant(),
                    FontSize = _font * 0.6,
                    FontWeight = FontWeight.Bold,
                    Foreground = Muted,
                    Margin = new Thickness(14 * k, 8 * k, 14 * k, 8 * k),
                    LetterSpacing = 0.4
                };
                Grid.SetColumn(label, index);
                columns.Children.Add(label);
            }

            var list = new ListBox
            {
                Background = Page,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                MaxHeight = 520 * k,
                ItemTemplate = new FuncDataTemplate<StandardFile>(
                    (file, _) => file is null ? null : Row(file, _font, k, _root), true)
            };
            var body = new Border
            {
                IsVisible = false,
                BorderBrush = new SolidColorBrush(Color.Parse("#EEF2F8")),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Child = new StackPanel { Children = { columns, list } }
            };

            var card = new Border
            {
                Background = Page,
                BorderBrush = Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(16 * k),
                ClipToBounds = true,
                Child = new StackPanel { Children = { header, body } }
            };

            var capturedBody = body;
            var capturedMarker = marker;
            header.PointerReleased += (_, _) =>
            {
                var open = !capturedBody.IsVisible;
                capturedBody.IsVisible = open;
                capturedMarker.Text = open ? "▾" : "▸";
            };

            _counts[key] = count;
            _sizes[key] = size;
            _lists[key] = list;
            _bodies[key] = body;
            _markers[key] = marker;
            accords.Children.Add(card);
        }

        var sectionTitle = new TextBlock
        {
            Text = "Что в стандарте",
            FontSize = _font * 1.05,
            FontWeight = FontWeight.Bold,
            Foreground = Ink,
            Margin = new Thickness(0, 0, 0, 10 * k)
        };

        var note = new TextBlock
        {
            Text = "Имя файла — человеческое; папки части указаны в заголовке группы, полный путь каждого файла — " +
                   "в подсказке при наведении. Опись обновляется, когда стандарт утверждают: у каждого файла видно " +
                   "дату правки и дату фиксации.",
            FontSize = _font * 0.66,
            Foreground = Muted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 16 * k, 0, 0)
        };

        // Страница занимает всю ширину окна — как широкоформатный сайт.
        var page = new StackPanel
        {
            Spacing = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Children =
            {
                head,
                new Border { Height = 18 * k },
                getBlock,
                sectionTitle,
                accords,
                note
            }
        };

        var close = new Button
        {
            Content = "✕",
            FontSize = _font * 0.8,
            Width = 42 * k,
            Height = 42 * k,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            Foreground = Muted,
            HorizontalAlignment = HorizontalAlignment.Right,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetAutomationId(close, "StandardClose");
        AutomationProperties.SetName(close, "Закрыть стандарт");
        close.Click += (_, _) => Close();

        var closeRow = new Grid { Margin = new Thickness(0, 8 * k, 12 * k, 0) };
        closeRow.Children.Add(close);

        var scroller = new ScrollViewer
        {
            Content = page,
            Padding = new Thickness(28 * k, 12 * k, 28 * k, 28 * k),
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
        };

        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        Grid.SetRow(closeRow, 0);
        Grid.SetRow(scroller, 1);
        root.Children.Add(closeRow);
        root.Children.Add(scroller);

        Content = new LayoutTransformControl
        {
            LayoutTransform = new ScaleTransform(_zoom, _zoom),
            Child = root
        };
    }

    /// <summary>Пути части: папка в стандарте и папка на диске — как в заголовке группы на сайте.</summary>
    private string PartPaths(string key)
    {
        var folder = Path.Combine(_root, "Стандарт", key);
        return $"{key}/  ·  {folder}";
    }

    private static ColumnDefinitions RowColumns(double k) =>
        new($"*,{86 * k},{110 * k},{100 * k},{80 * k}");

    private static Control Row(StandardFile file, double font, double k, string root)
    {
        var grid = new Grid { ColumnDefinitions = RowColumns(k) };

        var thumb = LocalThumb(root, file);
        var text = new StackPanel { Spacing = 2 * k, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(file.Title) ? file.Path : file.Title,
            FontSize = font * 0.75,
            FontWeight = FontWeight.Bold,
            Foreground = Ink,
            TextTrimming = TextTrimming.CharacterEllipsis
        });

        if (!string.IsNullOrWhiteSpace(file.Comment))
        {
            text.Children.Add(new TextBlock
            {
                Text = file.Comment,
                FontSize = font * 0.68,
                Foreground = Muted,
                TextWrapping = TextWrapping.Wrap,
                MaxLines = 2,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
        }

        var nameCell = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 * k };
        if (thumb is not null)
        {
            nameCell.Children.Add(new Border
            {
                Width = 104 * k,
                Height = 58 * k,
                CornerRadius = new CornerRadius(6 * k),
                ClipToBounds = true,
                Background = new SolidColorBrush(Color.Parse("#0D192B")),
                Child = new Image { Source = thumb, Stretch = Stretch.UniformToFill }
            });
        }

        nameCell.Children.Add(text);
        ToolTip.SetTip(nameCell, file.Path);

        var version = new TextBlock
        {
            Text = file.Version,
            FontSize = font * 0.75,
            Foreground = Muted,
            Margin = new Thickness(14 * k, 7 * k, 14 * k, 7 * k)
        };
        var date = new TextBlock
        {
            Text = file.Modified,
            FontSize = font * 0.75,
            Foreground = Muted,
            Margin = new Thickness(14 * k, 7 * k, 14 * k, 7 * k)
        };
        ToolTip.SetTip(date, "зафиксирован " + file.Fixed);
        var owner = new TextBlock
        {
            Text = file.Owner,
            FontSize = font * 0.75,
            Foreground = Muted,
            Margin = new Thickness(14 * k, 7 * k, 14 * k, 7 * k)
        };
        var size = new TextBlock
        {
            Text = file.SizeText,
            FontSize = font * 0.75,
            Foreground = Muted,
            Margin = new Thickness(14 * k, 7 * k, 14 * k, 7 * k)
        };

        var cells = new Control[]
        {
            new Border { Child = nameCell, Padding = new Thickness(14 * k, 7 * k, 14 * k, 7 * k) },
            version,
            date,
            owner,
            size
        };
        for (var index = 0; index < cells.Length; index++)
        {
            Grid.SetColumn(cells[index], index);
            grid.Children.Add(cells[index]);
        }

        return new Border
        {
            BorderBrush = new SolidColorBrush(Color.Parse("#EEF2F8")),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = grid
        };
    }

    /// <summary>Превью из локальной папки «Стандарт»: у виджета — рядом с widget.json,
    /// у картинок виджетов — сам файл части.</summary>
    private static Bitmap? LocalThumb(string root, StandardFile file)
    {
        try
        {
            var standard = Path.Combine(root, "Стандарт");
            string? path = null;
            if (file.Path.StartsWith("images-widgets/", StringComparison.Ordinal))
            {
                path = Path.Combine(standard, file.Path.Replace('/', Path.DirectorySeparatorChar));
            }
            else if (file.Path.EndsWith("/widget.json", StringComparison.Ordinal))
            {
                // Превью виджета в пакете лежит отдельной частью «Картинки виджетов».
                var folder = file.Path[..file.Path.LastIndexOf('/')];
                var id = folder.Split('/')[^1];
                path = Path.Combine(standard, "images-widgets", id + ".png");
            }

            return path is not null && File.Exists(path) ? new Bitmap(path) : null;
        }
        catch
        {
            return null;
        }
    }

    public static StandardWindow ShowOrCreate(string root, Window? owner)
    {
        if (_open is { IsVisible: true })
        {
            _open.Activate();
            return _open;
        }

        _open = new StandardWindow(root);
        _open.Show(owner);
        _open.WindowState = WindowState.Maximized;
        return _open;
    }

    /// <summary>Раскрыть часть — нужно для проверки вида без мыши.</summary>
    public void OpenPart(string key)
    {
        if (!_bodies.TryGetValue(key, out var body)) return;
        body.IsVisible = true;
        if (_markers.TryGetValue(key, out var marker)) marker.Text = "▾";
    }

    /// <summary>Заполнить шапку, аккордеоны и таблицы по манифесту стандарта.</summary>
    public void Refresh()
    {
        var local = StandardService.Local(_root);
        var manifest = StandardService.LocalManifest(_root);

        var version = manifest?.Version ?? local.Version;
        var approved = manifest?.ApprovedAt ?? "";
        var files = manifest?.Files ?? new List<StandardFile>();

        if (_versionText is not null)
        {
            _versionText.Text = string.IsNullOrWhiteSpace(version)
                ? "Стандарт ещё не получен"
                : "Версия " + version + (string.IsNullOrWhiteSpace(approved) ? "" : " · утверждён " + approved);
        }

        if (_metaText is not null)
        {
            _metaText.Text = string.IsNullOrWhiteSpace(version)
                ? "Нажмите «Получить стандарт» — программа скачает паспорта, шаблоны, виджеты, платы, картинки и справку."
                : $"{files.Count} файлов · {PartOrder.Length} частей · суммарно {Human(files.Sum(f => f.Bytes))}";
        }

        if (_archiveText is not null)
        {
            _archiveText.Text = files.Count > 0 ? "пакет · " + Human(files.Sum(f => f.Bytes)) : "пакет · —";
        }

        foreach (var (key, _) in PartOrder)
        {
            var rows = files
                .Where(file => string.Equals(file.Part, key, StringComparison.Ordinal))
                .OrderBy(file => string.IsNullOrWhiteSpace(file.Title) ? file.Path : file.Title, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            if (_counts.TryGetValue(key, out var count))
            {
                count.Text = rows.Count > 0 ? Plural(rows.Count, "файл", "файла", "файлов") : "—";
            }

            if (_sizes.TryGetValue(key, out var size))
            {
                size.Text = rows.Count > 0 ? Human(rows.Sum(file => file.Bytes)) : "";
            }

            if (_lists.TryGetValue(key, out var list))
            {
                list.ItemsSource = rows;
            }
        }
    }

    private static string Plural(int count, string one, string few, string many)
    {
        var tail = count % 100;
        var word = tail is >= 11 and <= 14 ? many
            : tail % 10 == 1 ? one
            : tail % 10 is >= 2 and <= 4 ? few
            : many;
        return count + " " + word;
    }

    private static string Human(long bytes) => bytes >= 1024 * 1024
        ? (bytes / 1024.0 / 1024.0).ToString("0.0") + " МБ"
        : bytes >= 1024
            ? (bytes / 1024.0).ToString("0") + " КБ"
            : bytes + " Б";

    /// <summary>Скачать стандарт: одна полоса прогресса и текстовый статус по частям.</summary>
    public async Task<string?> InstallAsync()
    {
        if (_getButton is null || _bar is null || _statusText is null) return null;
        _getButton.IsEnabled = false;
        _bar.Value = 0;
        _bar.Maximum = 1;
        _statusText.Text = "Скачиваем стандарт…";
        try
        {
            var progress = new Progress<StandardProgress>(report =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (_bar is null || _statusText is null) return;
                    if (report.Part is "passports" or "templates" or "widgets" or "boards" or "images" or "images-widgets" or "help")
                    {
                        _statusText.Text = "Скачиваем " + StandardService.PartTitle(report.Part).ToLowerInvariant() +
                                           "… (" + report.Done + " из " + report.Total + ")";
                        _bar.Maximum = Math.Max(1, report.Total);
                        _bar.Value = report.Done;
                        return;
                    }

                    _statusText.Text = report.Line;
                });
            });

            var installed = await StandardService.InstallAsync(_root, progress);
            Refresh();
            if (_bar is not null)
            {
                _bar.Maximum = 1;
                _bar.Value = 1;
            }

            if (_statusText is not null)
            {
                _statusText.Text = "Готово: стандарт " + installed.Version + " от " + installed.Updated;
            }

            return installed.Version;
        }
        catch (Exception error)
        {
            if (_statusText is not null)
            {
                _statusText.Text = "Не скачалось: " + error.Message + ". Попробуйте ещё раз.";
            }

            return null;
        }
        finally
        {
            if (_getButton is not null) _getButton.IsEnabled = true;
        }
    }
}
