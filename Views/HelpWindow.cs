/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.IO;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using SiaPLC.FbdMini.Services;

namespace SiaPLC.FbdMini.Views;

/// <summary>
/// Окно справки: слева дерево разделов, справа статья — текст слева, место
/// для картинок справа. Живёт отдельным окном, как форма «Доп. настройки»:
/// WebView2 — родное окно Windows, и перекрыть холст можно только своим окном.
/// Содержимое читается из папки <c>Справка</c> рядом с EXE (help.json), поэтому
/// справку можно дополнять текстом и картинками без пересборки программы.
/// </summary>
public sealed class HelpWindow : Window
{
    private HelpDocument _document;
    private readonly string _baseDir;
    private readonly Dictionary<string, HelpNode> _byId = new();
    private readonly Dictionary<string, TreeViewItem> _itemsById = new();
    private readonly string _fallbackId;

    private string _selectedId;
    private double _font = 20;
    private bool _allowClose;
    private bool _styleDirty;

    private TreeView? _tree;
    private StackPanel? _article;

    // Справка приходит с сайта: какая копия у человека и кнопка проверки.
    private TextBlock? _helpStatus;

    /// <summary>Человек закрыл справку: главное окно снимает подсветку кнопки.</summary>
    public event Action? Dismissed;

    /// <summary>Программа правда закрывается (выход из трея), а не прячется в трей.</summary>
    public Func<bool>? IsProgramClosing { get; set; }

    public HelpWindow(HelpDocument document, string baseDir)
    {
        _document = document;
        _baseDir = baseDir;

        WindowDecorations = WindowDecorations.None;
        ShowInTaskbar = false;
        ShowActivated = true;
        CanResize = false;
        CanMinimize = false;
        CanMaximize = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Title = document.Title;
        FontFamily = new FontFamily("Segoe UI");

        Flatten(document.Sections, null);
        _fallbackId = document.Sections.Count > 0 ? document.Sections[0].Id : "missing";
        _selectedId = _fallbackId;

        BuildUi();

        // Кит настроек поменяли — перестраиваем окно с новыми шрифтом, цветами и масштабом.
        UiSettingsStore.Changed += OnSettingsChanged;

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Dismiss();
            }
        };

        // Alt+F4 и системное закрытие прибирают окно, а не уничтожают его:
        // иначе повторное открытие справки показало бы закрытое окно.
        // Click «крестик» у окна программы закрывает и вложенную справку — но это
        // не «человек закрыл справку», а уход в трей: тогда прячемся молча и
        // возвращаемся вместе с окном. Настоящий выход отличаем по просьбе окна.
        Closing += (_, e) =>
        {
            if (_allowClose)
            {
                return;
            }

            e.Cancel = true;
            Hide();
            if (e.IsProgrammatic && IsProgramClosing?.Invoke() != true)
            {
                return;
            }

            Dismissed?.Invoke();
        };

        UiLocalizer.Attach(this);
        Closed += (_, _) => UiSettingsStore.Changed -= OnSettingsChanged;
    }

    /// <summary>Закрыть по-настоящему — только когда закрывается вся программа.</summary>
    public void CloseForExit()
    {
        _allowClose = true;
        Close();
    }

    /// <summary>Прибрать справку: окно остаётся жить, чтобы открыться мгновенно.</summary>
    public void Dismiss()
    {
        Hide();
        Dismissed?.Invoke();
    }

    /// <summary>
    /// Спрятать справку вместе с окном программы, ушедшим в трей. Это не закрытие:
    /// подсветка кнопки «?» и выбранная статья сохраняются, окно вернётся тем же.
    /// </summary>
    public void HideForTray()
    {
        Hide();
    }

    /// <summary>Показать справку поверх окна программы (в том числе после трея).</summary>
    public void Reveal(Window owner)
    {
        if (!IsVisible)
        {
            Show(owner);
        }
    }

    /// <summary>Открыть раздел по id (например, первый при показе).</summary>
    public void ShowSection(string id)
    {
        if (!_byId.ContainsKey(id))
        {
            return;
        }

        _selectedId = id;
        var node = _byId[id];
        if (_itemsById.TryGetValue(id, out var item) && _tree is not null)
        {
            _tree.SelectedItem = item;
        }

        ShowArticle(node);
    }

    private void OnSettingsChanged()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (!IsVisible)
            {
                // Окно справки может быть спрятано в трей: перестроим при показе,
                // иначе человек увидит старые шрифт и цвета.
                _styleDirty = true;
                return;
            }

            BuildUi();
        });
    }

    /// <summary>Окно показали заново: применяем оформление, если его меняли, пока справка была скрыта.</summary>
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (!_styleDirty)
        {
            return;
        }

        _styleDirty = false;
        BuildUi();
    }

    // ── построение окна ────────────────────────────────────────────────────

    private void BuildUi()
    {
        var ui = UiSettingsStore.Current;
        UiSettingsStore.ApplyToWindow(this, ui);
        _font = Math.Max(14, ui.FontSize);

        var text = BrushOf("TextBrush", "#0F2340");
        var heading = BrushOf("HeadingBrush", "#1A56DB");
        var muted = BrushOf("MutedBrush", "#64748B");
        var accent = BrushOf("AccentBrush", "#1A56DB");
        var cardBg = BrushOf("CardBg", "#FFFFFF");
        var cardLine = BrushOf("CardLine", "#D7E2F2");
        var cardStroke = ResourceThickness("CardStroke", 2);
        var cardRadius = ResourceRadius("CardRadius", 16);

        var root = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*"),
            Margin = new Thickness(10)
        };

        // ── шапка ──────────────────────────────────────────────────────────
        var badge = new Border
        {
            Width = 36,
            Height = 36,
            CornerRadius = new CornerRadius(18),
            Background = accent,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = "?",
                FontSize = _font * 0.95,
                FontWeight = FontWeight.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };

        var title = new TextBlock
        {
            Text = _document.Title,
            FontSize = _font * 1.35,
            FontWeight = FontWeight.Black,
            Foreground = heading,
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        var subtitle = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(_document.Program)
                ? "F1 — открыть · Esc — закрыть"
                : _document.Program + " · F1 — открыть · Esc — закрыть",
            FontSize = _font * 0.72,
            Foreground = muted,
            Margin = new Thickness(0, 2, 0, 0)
        };

        var titleStack = new StackPanel
        {
            Spacing = 1,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 12, 0)
        };
        titleStack.Children.Add(title);
        titleStack.Children.Add(subtitle);

        var close = new Button
        {
            Content = "✕",
            Classes = { "close" },
            FontSize = _font * 0.85,
            Width = 42,
            Height = 42,
            Padding = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetAutomationId(close, "HelpClose");
        AutomationProperties.SetName(close, "Закрыть справку");
        ToolTip.SetTip(close, "Закрыть справку (Esc)");
        close.Click += (_, _) => Dismiss();

        // Справка приходит со стандартом целиком: здесь только видно, какая копия
        // у человека. Своей кнопки скачивания у справки нет — она одна на программу
        // (окно «Стандарт»): «Получить стандарт» качает паспорта, справку и картинки.
        var local = HelpService.Local(_baseDir);
        _helpStatus = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(local.Version)
                ? "Справка из папки программы"
                : "Справка от " + local.Updated + " · версия " + local.Version,
            FontSize = _font * 0.68,
            Foreground = muted,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0),
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        var headGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto") };
        Grid.SetColumn(badge, 0);
        Grid.SetColumn(titleStack, 1);
        Grid.SetColumn(_helpStatus, 2);
        Grid.SetColumn(close, 3);
        headGrid.Children.Add(badge);
        headGrid.Children.Add(titleStack);
        headGrid.Children.Add(_helpStatus);
        headGrid.Children.Add(close);

        var head = new Border
        {
            Background = cardBg,
            BorderBrush = cardLine,
            BorderThickness = cardStroke,
            CornerRadius = cardRadius,
            Padding = new Thickness(14, 8),
            Child = headGrid
        };
        Grid.SetRow(head, 0);
        root.Children.Add(head);

        // ── дерево и статья ────────────────────────────────────────────────
        var tree = new TreeView
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(2, 4),
            SelectionMode = SelectionMode.Single,
            FontSize = _font * 0.82
        };
        _tree = tree;
        _itemsById.Clear();
        foreach (var section in _document.Sections)
        {
            tree.Items.Add(MakeTreeItem(section, 0, text));
        }

        tree.SelectionChanged += (_, _) =>
        {
            if (tree.SelectedItem is TreeViewItem item && item.Tag is HelpNode node)
            {
                _selectedId = node.Id;
                ShowArticle(node);
            }
        };

        var treeTitle = new TextBlock
        {
            Text = "СОДЕРЖАНИЕ",
            FontSize = _font * 0.62,
            FontWeight = FontWeight.SemiBold,
            Foreground = muted,
            Margin = new Thickness(8, 8, 8, 4)
        };

        var treeScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = tree
        };

        var treeStack = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(treeTitle, Dock.Top);
        treeStack.Children.Add(treeTitle);
        treeStack.Children.Add(treeScroll);

        var left = new Border
        {
            Background = cardBg,
            BorderBrush = cardLine,
            BorderThickness = cardStroke,
            CornerRadius = cardRadius,
            Padding = new Thickness(6, 2, 6, 6),
            Child = treeStack,
            MinWidth = Math.Max(280, _font * 14)
        };

        _article = new StackPanel { Spacing = 4 };
        var articleScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(0, 0, 14, 0),
            Content = _article
        };

        var right = new Border
        {
            Background = cardBg,
            BorderBrush = cardLine,
            BorderThickness = cardStroke,
            CornerRadius = cardRadius,
            Padding = new Thickness(22, 16, 22, 20),
            Child = articleScroll
        };

        var body = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,12,*"),
            Margin = new Thickness(0, 10, 0, 0)
        };
        Grid.SetColumn(left, 0);
        Grid.SetColumn(right, 2);
        body.Children.Add(left);
        body.Children.Add(right);
        Grid.SetRow(body, 1);
        root.Children.Add(body);

        var zoomed = new LayoutTransformControl
        {
            LayoutTransform = new ScaleTransform(ui.Zoom <= 0.1 ? 1 : ui.Zoom, ui.Zoom <= 0.1 ? 1 : ui.Zoom),
            Child = root
        };

        Content = zoomed;

        // Восстанавливаем выбор: при смене оформления человек не должен потерять место.
        ShowSection(_selectedId);
    }

    private TreeViewItem MakeTreeItem(HelpNode node, int depth, IBrush text)
    {
        var wrapper = new StackPanel { Spacing = 1 };
        wrapper.Children.Add(new TextBlock
        {
            Text = node.Title,
            FontSize = _font * (depth == 0 ? 0.86 : 0.82),
            FontWeight = depth == 0 ? FontWeight.SemiBold : FontWeight.Normal,
            Foreground = text,
            TextWrapping = TextWrapping.NoWrap
        });

        var item = new TreeViewItem
        {
            Header = wrapper,
            Tag = node,
            IsExpanded = true,
            Padding = new Thickness(depth == 0 ? 4 : 2, 5, 6, 5)
        };

        _itemsById[node.Id] = item;
        foreach (var child in node.Children)
        {
            item.Items.Add(MakeTreeItem(child, depth + 1, text));
        }

        return item;
    }

    // ── статья ─────────────────────────────────────────────────────────────

    private void ShowArticle(HelpNode node)
    {
        if (_article is null)
        {
            return;
        }

        var text = BrushOf("TextBrush", "#0F2340");
        var heading = BrushOf("HeadingBrush", "#1A56DB");
        var muted = BrushOf("MutedBrush", "#64748B");
        var accent = BrushOf("AccentBrush", "#1A56DB");
        var cardBg = BrushOf("CardBg", "#FFFFFF");
        var cardLine = BrushOf("CardLine", "#D7E2F2");
        var cardStroke = ResourceThickness("CardStroke", 2);
        var cardRadius = ResourceRadius("CardRadius", 16);

        _article.Children.Clear();

        _article.Children.Add(new TextBlock
        {
            Text = node.Title,
            FontSize = _font * 1.5,
            FontWeight = FontWeight.Black,
            Foreground = heading,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12)
        });

        var body = new Grid
        {
            ColumnDefinitions = node.Figures.Count > 0
                ? new ColumnDefinitions("3*,2*")
                : new ColumnDefinitions("*")
        };

        // Левая колонка — текст.
        var textStack = new StackPanel
        {
            Spacing = 0,
            Margin = new Thickness(0, 0, node.Figures.Count > 0 ? 22 : 0, 0)
        };

        foreach (var paragraph in node.Text)
        {
            textStack.Children.Add(MakeParagraph(paragraph, text, muted, accent));
        }

        // Родительский раздел без текста: показываем его подразделы кнопками.
        if (node.Text.Count == 0 && node.Children.Count > 0)
        {
            textStack.Children.Add(new TextBlock
            {
                Text = "В этом разделе:",
                FontSize = _font * 0.86,
                Foreground = muted,
                Margin = new Thickness(0, 0, 0, 10)
            });

            foreach (var child in node.Children)
            {
                var target = child;
                var link = new Button
                {
                    Content = "•  " + child.Title,
                    Classes = { "soft" },
                    FontSize = _font * 0.84,
                    Padding = new Thickness(14, 8),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Margin = new Thickness(0, 0, 0, 6)
                };
                link.Click += (_, _) => ShowSection(target.Id);
                textStack.Children.Add(link);
            }
        }

        Grid.SetColumn(textStack, 0);
        body.Children.Add(textStack);

        // Правая колонка — картинки с подписями. Файла нет — рамка-заполнитель,
        // но подпись есть всегда: справку можно готовить по частям.
        if (node.Figures.Count > 0)
        {
            var figures = new StackPanel { Spacing = 0 };
            for (var i = 0; i < node.Figures.Count; i++)
            {
                figures.Children.Add(MakeFigure(node.Figures[i], i + 1, muted, cardBg, cardLine,
                    cardStroke, cardRadius));
            }

            Grid.SetColumn(figures, 1);
            body.Children.Add(figures);
        }

        _article.Children.Add(body);
    }

    private Control MakeParagraph(string paragraph, IBrush text, IBrush muted, IBrush accent)
    {
        var body = paragraph.Trim();

        // Предупреждение: заметная плашка, чтобы не проскочить мимо.
        if (body.StartsWith("!", StringComparison.Ordinal))
        {
            var accentColor = (accent as ISolidColorBrush)?.Color ?? Color.Parse("#1A56DB");
            var callout = new Border
            {
                Background = new SolidColorBrush(accentColor, 0.10),
                BorderBrush = new SolidColorBrush(accentColor, 0.45),
                BorderThickness = new Thickness(3, 0, 0, 0),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 10),
                Margin = new Thickness(0, 4, 0, 12),
                Child = new TextBlock
                {
                    Text = body.TrimStart('!', ' '),
                    FontSize = _font * 0.84,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = text,
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = _font * 1.35
                }
            };
            return callout;
        }

        // Пункт списка: точка слева, текст с висячим отступом.
        if (body.StartsWith("• ", StringComparison.Ordinal))
        {
            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("18,*"),
                Margin = new Thickness(0, 0, 0, _font * 0.42)
            };

            var dot = new TextBlock
            {
                Text = "•",
                FontSize = _font * 0.9,
                Foreground = accent,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 0, 0, 0)
            };

            var line = new TextBlock
            {
                Text = body[2..],
                FontSize = _font * 0.84,
                Foreground = text,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = _font * 1.38
            };

            Grid.SetColumn(dot, 0);
            Grid.SetColumn(line, 1);
            row.Children.Add(dot);
            row.Children.Add(line);
            return row;
        }

        return new TextBlock
        {
            Text = body,
            FontSize = _font * 0.84,
            Foreground = text,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = _font * 1.38,
            Margin = new Thickness(0, 0, 0, _font * 0.48)
        };
    }

    private Control MakeFigure(HelpFigure figure, int number, IBrush muted, IBrush cardBg,
        IBrush cardLine, Thickness cardStroke, CornerRadius cardRadius)
    {
        Control content;
        var bitmap = LoadBitmap(figure.Image);
        if (bitmap is not null)
        {
            content = new Image
            {
                Source = bitmap,
                Stretch = Stretch.Uniform,
                MaxHeight = 340,
                HorizontalAlignment = HorizontalAlignment.Center
            };
        }
        else
        {
            var placeholder = new StackPanel
            {
                Spacing = 6,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            placeholder.Children.Add(new TextBlock
            {
                Text = "🖼",
                FontSize = _font * 1.6,
                Foreground = muted,
                Opacity = 0.55,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            placeholder.Children.Add(new TextBlock
            {
                Text = "Место для картинки",
                FontSize = _font * 0.76,
                Foreground = muted,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            content = placeholder;
        }

        var frame = new Border
        {
            Background = cardBg,
            BorderBrush = cardLine,
            BorderThickness = cardStroke,
            CornerRadius = cardRadius,
            Padding = new Thickness(10),
            MinHeight = 150,
            Child = content
        };

        var caption = new TextBlock
        {
            Text = "Рис. " + number + ". " + (string.IsNullOrWhiteSpace(figure.Caption)
                ? "Подпись к картинке"
                : figure.Caption),
            FontSize = _font * 0.72,
            Foreground = muted,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = _font * 1.2,
            Margin = new Thickness(2, 6, 0, 16)
        };

        var stack = new StackPanel { Spacing = 0 };
        stack.Children.Add(frame);
        stack.Children.Add(caption);
        return stack;
    }

    private Bitmap? LoadBitmap(string relative)
    {
        if (string.IsNullOrWhiteSpace(relative))
        {
            return null;
        }

        try
        {
            var path = Path.Combine(_baseDir, HelpCatalog.FolderName,
                relative.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path))
            {
                return null;
            }

            return new Bitmap(path);
        }
        catch
        {
            // Битый файл — остаётся рамка с подписью, справка не падает.
            return null;
        }
    }

    // ── доступ к токенам кита ──────────────────────────────────────────────

    private IBrush BrushOf(string key, string fallback) =>
        Resources.TryGetResource(key, ThemeVariant.Default, out var value) && value is IBrush brush
            ? brush
            : Brush.Parse(fallback);

    private Thickness ResourceThickness(string key, double fallback) =>
        Resources.TryGetResource(key, ThemeVariant.Default, out var value) && value is Thickness thickness
            ? thickness
            : new Thickness(fallback);

    private CornerRadius ResourceRadius(string key, double fallback) =>
        Resources.TryGetResource(key, ThemeVariant.Default, out var value) && value is CornerRadius radius
            ? radius
            : new CornerRadius(fallback);

    // ── плоский список разделов ────────────────────────────────────────────

    private void Flatten(List<HelpNode> nodes, string? parent)
    {
        foreach (var node in nodes)
        {
            if (string.IsNullOrWhiteSpace(node.Id))
            {
                node.Id = "section-" + _byId.Count;
            }

            _byId[node.Id] = node;
            Flatten(node.Children, node.Id);
        }
    }
}
