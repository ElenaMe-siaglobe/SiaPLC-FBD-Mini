/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using SiaPLC.FbdMini.Services;

namespace SiaPLC.FbdMini.Controls;

/// Окно с кастомной панелью: системного заголовка нет, вся шапка — своя панель,
/// в ней сразу название, свой слот, тумблеры, кнопки программы и кнопки окна.
/// Панель — обычная часть окна, поэтому наведение и клики работают как у любых кнопок.
public class ChromeWindow : Window
{
    private readonly Grid _root = new() { RowDefinitions = new RowDefinitions("Auto,*") };
    private readonly ContentControl _bodyHost = new();
    private readonly Border _frame = new() { ClipToBounds = true };
    private readonly Border _innerFrame = new() { ClipToBounds = true };

    private readonly System.Collections.Generic.List<(ChromeSpinner Spinner, TextBlock Label)> _spinnerLabels = new();
    private Border? _panel;
    private bool _squareWindowFrame;

    /// <summary>
    /// Прямоугольная рамка основной формы: без скругления, с заметной акцентной
    /// обводкой. Нужна вместе с нативной рамкой окна, чтобы форму можно было
    /// тянуть за край, как стандартное окно Windows (как в SiaAI-Status).
    /// </summary>
    public bool SquareWindowFrame
    {
        get => _squareWindowFrame;
        set
        {
            if (_squareWindowFrame == value) return;
            _squareWindowFrame = value;
            UpdateFrameVisuals();
        }
    }

    /// <summary>Отступ внешней рамки от границ окна — место для тени у отдельных окон.</summary>
    public Thickness FrameMargin
    {
        get => _frame.Margin;
        set => _frame.Margin = value;
    }

    /// <summary>Тень внешней рамки; по умолчанию её нет, окна включают при необходимости.</summary>
    public BoxShadows FrameShadow
    {
        get => _frame.BoxShadow;
        set => _frame.BoxShadow = value;
    }

    /// <summary>Левый слот шапки: свой блок вместо стандартного «S + название». Пусто — стандартный.</summary>
    public static readonly StyledProperty<Control?> HeaderLeftProperty =
        AvaloniaProperty.Register<ChromeWindow, Control?>(nameof(HeaderLeft));

    /// <summary>Центральный слот: центрируется по всему окну, слои слева и справа его не сдвигают.</summary>
    public static readonly StyledProperty<Control?> HeaderCenterProperty =
        AvaloniaProperty.Register<ChromeWindow, Control?>(nameof(HeaderCenter));

    /// <summary>Правый слот: встаёт перед кнопками окна.</summary>
    public static readonly StyledProperty<Control?> HeaderRightProperty =
        AvaloniaProperty.Register<ChromeWindow, Control?>(nameof(HeaderRight));

    /// <summary>Цвет полосы этого окна. Пусто — цвет из настроек программы.</summary>
    public static readonly StyledProperty<IBrush?> PanelBackgroundProperty =
        AvaloniaProperty.Register<ChromeWindow, IBrush?>(nameof(PanelBackground));

    /// <summary>Фон левого слота — для демо и пресетов, когда надо видеть границы блоков.</summary>
    public static readonly StyledProperty<IBrush?> HeaderLeftBackgroundProperty =
        AvaloniaProperty.Register<ChromeWindow, IBrush?>(nameof(HeaderLeftBackground));

    /// <summary>Фон центрального слота.</summary>
    public static readonly StyledProperty<IBrush?> HeaderCenterBackgroundProperty =
        AvaloniaProperty.Register<ChromeWindow, IBrush?>(nameof(HeaderCenterBackground));

    /// <summary>Фон правого слота.</summary>
    public static readonly StyledProperty<IBrush?> HeaderRightBackgroundProperty =
        AvaloniaProperty.Register<ChromeWindow, IBrush?>(nameof(HeaderRightBackground));

    public IBrush? PanelBackground
    {
        get => GetValue(PanelBackgroundProperty);
        set => SetValue(PanelBackgroundProperty, value);
    }

    public IBrush? HeaderLeftBackground
    {
        get => GetValue(HeaderLeftBackgroundProperty);
        set => SetValue(HeaderLeftBackgroundProperty, value);
    }

    public IBrush? HeaderCenterBackground
    {
        get => GetValue(HeaderCenterBackgroundProperty);
        set => SetValue(HeaderCenterBackgroundProperty, value);
    }

    public IBrush? HeaderRightBackground
    {
        get => GetValue(HeaderRightBackgroundProperty);
        set => SetValue(HeaderRightBackgroundProperty, value);
    }

    public Control? HeaderLeft
    {
        get => GetValue(HeaderLeftProperty);
        set => SetValue(HeaderLeftProperty, value);
    }

    public Control? HeaderCenter
    {
        get => GetValue(HeaderCenterProperty);
        set => SetValue(HeaderCenterProperty, value);
    }

    public Control? HeaderRight
    {
        get => GetValue(HeaderRightProperty);
        set => SetValue(HeaderRightProperty, value);
    }

    /// <summary>Программа задала свои слоты — панель собирается слоями, а не колонками.</summary>
    public bool HasCustomHeader =>
        HeaderLeft is not null || HeaderCenter is not null || HeaderRight is not null;

    static ChromeWindow()
    {
        // Слоты поменяли — панель пересобираем, как и при смене настроек.
        HeaderLeftProperty.Changed.AddClassHandler<ChromeWindow>((w, _) => w.RebuildPanel());
        HeaderCenterProperty.Changed.AddClassHandler<ChromeWindow>((w, _) => w.RebuildPanel());
        HeaderRightProperty.Changed.AddClassHandler<ChromeWindow>((w, _) => w.RebuildPanel());

        // Фон полосы и подсветка зон — тоже повод пересобрать панель.
        PanelBackgroundProperty.Changed.AddClassHandler<ChromeWindow>((w, _) => w.RebuildPanel());
        HeaderLeftBackgroundProperty.Changed.AddClassHandler<ChromeWindow>((w, _) => w.RebuildPanel());
        HeaderCenterBackgroundProperty.Changed.AddClassHandler<ChromeWindow>((w, _) => w.RebuildPanel());
        HeaderRightBackgroundProperty.Changed.AddClassHandler<ChromeWindow>((w, _) => w.RebuildPanel());
    }

    private void RebuildPanel() => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    {
        if (_panel is null) return;

        try
        {
            _root.Children.Remove(_panel);
            _panel = null;
            BuildChrome();
        }
        catch (Exception e)
        {
            System.Diagnostics.Debug.WriteLine("chrome slots: " + e.Message);
        }
    }, Avalonia.Threading.DispatcherPriority.Background);

    public ChromeWindow()
    {
        // Своя рамка как в SiaBlank: внешнее кольцо цвета border_block и внутренний
        // фон с радиусом card_radius; у VECTRA-9 оба радиуса — 0 (строгий прямоугольник).
        WindowDecorations = Avalonia.Controls.WindowDecorations.None;
        TransparencyLevelHint = new[] { Avalonia.Controls.WindowTransparencyLevel.Transparent };
        Background = Brushes.Transparent;
        Foreground = ThemeManager.Br("ThTextBrush");
        FontFamily = new FontFamily("Segoe UI");
        MinWidth = 720;
        MinHeight = 460;

        _bodyHost.Background = ThemeManager.Br("ThBgBrush");
        Grid.SetRow(_bodyHost, 1);
        _root.Children.Add(_bodyHost);
        _innerFrame.Child = _root;
        _frame.Child = _innerFrame;
        Content = _frame;

        UiSettingsStore.ApplyToWindow(this);
        Background = Brushes.Transparent;
        UpdateFrameVisuals();

        // Настройки поменяли в окне настроек — применяем здесь же, сразу.
        // Выход из полноэкранного режима — панель снова показываем.
        PropertyChanged += (_, e) =>
        {
            if (e.Property != WindowStateProperty) return;
            // Панель прячем только в полноэкранном режиме; иначе — показываем.
            Avalonia.Threading.Dispatcher.UIThread.Post(WindowState == WindowState.FullScreen ? CollapseChrome : ExpandChrome);
        };

        ThemeManager.Changed += OnThemeChanged;
        Closed += (_, _) => ThemeManager.Changed -= OnThemeChanged;
    }

    private void OnThemeChanged() => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            UiSettingsStore.ApplyToWindow(this);
            Background = Brushes.Transparent;
            UpdateFrameVisuals();
            SettingsUpdated?.Invoke();

            // Цвета поменялись — панель перестраиваем, чтобы фон кнопок и панели взялись новые.
            // Перестройку откладываем: цвет меняется прямо в окне настроек,
            // нельзя выдёргивать панель из середины обновления интерфейса.
            if (_panel is not null)
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    try
                    {
                        if (_panel is null) return;
                        _root.Children.Remove(_panel);
                        _panel = null;
                        BuildChrome();
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine("chrome rebuild: " + ex.Message);
                    }
                }, Avalonia.Threading.DispatcherPriority.Background);
            }
        });

    /// <summary>Внешняя рамка и скругление окна — из токенов активной темы (как в SiaBlank).</summary>
    private void UpdateFrameVisuals()
    {
        Models.ThemeSpec t = ThemeManager.Current;
        bool square = _squareWindowFrame;
        _frame.Background = ThemeManager.Br(square ? "ThAccentBrush" : "ThBorderBrush");
        _frame.CornerRadius = new CornerRadius(square ? 0 : t.CardRadius);
        _frame.Padding = new Thickness(square
            ? Math.Max(1.5, t.WindowBorderThickness)
            : t.WindowBorderThickness);
        _innerFrame.Background = ThemeManager.Br("ThBgBrush");
        _innerFrame.CornerRadius = new CornerRadius(square
            ? 0
            : Math.Max(0, t.CardRadius - t.WindowBorderThickness));
    }

    /// Настройки изменились (шрифт, масштаб, цвета) — программа обновляет свою форму.
    public event Action? SettingsUpdated;

    /// Содержимое окна программы.
    public Control? Body
    {
        get => _bodyHost.Content as Control;
        set => _bodyHost.Content = value;
    }

    /// Собрать панель из данных ChromeOptions: название, подпись, слот, тумблеры, кнопки.
    public void BuildChrome()
    {
        // Цвета — из активной темы (Стандарт №2), а не из ui.json.
        var buttonColor = ParseColor(ThemeManager.Current.PrimaryBg, "#234C86");
        IBrush buttonBrush = ThemeManager.Br("ThPrimaryBgBrush");
        IBrush buttonHover = ThemeManager.Br("ThPrimaryHoverBgBrush");
        var panelColor = ParseColor(ThemeManager.Current.Header, "#3568B0");
        IBrush panelText = ThemeManager.Br("ThHeaderTextBrush");
        IBrush buttonText = ThemeManager.Br("ThPrimaryFgBrush");
        // Выключенный тумблер — светлее панели, включённый — цвет кнопок.
        var toggleOff = Lighten(panelColor, 0.32);

        _spinnerLabels.Clear();

        // Свои слоты шапки: панель собирается слоями — центр считается по всему окну
        // и не сдвигается от ширины названия — так шапка собрана во всех программах.
        if (HasCustomHeader)
        {
            BuildSlotChrome();
            return;
        }

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto,Auto"),
            Background = Brushes.Transparent,
            Height = ChromeOptions.PanelHeight
        };

        // 1. Значок, название, подпись — и это же зона перетаскивания окна.
        // Grid, а не StackPanel: StackPanel меряет детей бесконечной шириной, и TextTrimming
        // у названия не включается — при сужении окна текст уходит под тумблеры.
        var title = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0),
            Background = Brushes.Transparent
        };

        if (ChromeOptions.ShowIcon) title.Children.Add(new Border
        {
            Width = 24,
            Height = 24,
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Color.Parse("#E8EFFB")),
            Margin = new Thickness(0, 0, 10, 0),   // отступ до названия: раньше его давал Spacing у StackPanel
            Child = new TextBlock
            {
                Text = "S",
                FontWeight = FontWeight.Black,
                FontSize = 15,
                Foreground = new SolidColorBrush(Color.Parse("#173D6E")),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        });

        if (!string.IsNullOrWhiteSpace(ChromeOptions.Title))
        {
            var text = new TextBlock
            {
                Text = ChromeOptions.Title,
                FontSize = 17,
                FontWeight = FontWeight.Bold,
                Foreground = panelText,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(text, 1);
            title.Children.Add(text);
        }

        Grid.SetColumn(title, 0);
        grid.Children.Add(title);

        // 2. Свой слот: выбор города, поиск, что угодно.
        if (ChromeOptions.PanelContent is { } content)
        {
            // При перестройке панели контрол мог остаться в прежнем дереве — отвязываем.
            switch (content.Parent)
            {
                case Panel panelParent: panelParent.Children.Remove(content); break;
                case Decorator decorator: decorator.Child = null; break;
                case ContentControl contentParent: contentParent.Content = null; break;
            }

            content.VerticalAlignment = VerticalAlignment.Center;
            content.Width = ChromeOptions.PanelContentWidth;
            content.Margin = new Thickness(ChromeOptions.PanelContentLeftMargin, 0, 0, 0);   // отступ от названия
            Grid.SetColumn(content, 1);
            grid.Children.Add(content);
        }

        // 3. Тумблеры программы. Пустой колонки нет: иначе её Margin давал лишний отступ.
        if (ChromeOptions.Toggles.Count > 0)
        {
            var toggles = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0)
            };
            foreach (var toggle in ChromeOptions.Toggles)
            {
                var item = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    VerticalAlignment = VerticalAlignment.Center
                };

                item.Children.Add(new TextBlock
                {
                    Text = toggle.Text,
                    FontSize = 13,
                    FontWeight = FontWeight.Bold,
                    Foreground = panelText,
                    VerticalAlignment = VerticalAlignment.Center
                });

                var switchControl = new PanelSwitch(toggle.IsOn, buttonColor, toggleOff);
                var action = toggle.Changed;
                switchControl.Toggled += on => action?.Invoke(on);
                item.Children.Add(switchControl);

                toggles.Children.Add(item);
            }
            Grid.SetColumn(toggles, 2);
            toggles.HorizontalAlignment = HorizontalAlignment.Left;
            grid.Children.Add(toggles);
        }

        // 4. Кнопки программы.
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 0, 8, 0)
        };
        // Регуляторы с числом: «A− 20 A+», «− 100% +».
        foreach (var spinner in ChromeOptions.Spinners)
        {
            var box = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 4,
                VerticalAlignment = VerticalAlignment.Center
            };

            var value = new TextBlock
            {
                Text = spinner.Value,
                FontSize = 14,
                FontWeight = FontWeight.Bold,
                Foreground = panelText,
                MinWidth = 44,
                TextAlignment = TextAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            Border StepButton(string caption, bool up, string tip)
            {
                // Своя плашка вместо кнопки темы: тема подменяет фон при наведении.
                var label = new TextBlock
                {
                    Text = caption,
                    FontSize = 15,
                    FontWeight = FontWeight.Bold,
                    Foreground = buttonText,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };

                var b = new Border
                {
                    Width = 32,
                    Height = 32,
                    CornerRadius = new CornerRadius(8),
                    Background = buttonBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                    Cursor = new Cursor(StandardCursorType.Hand),
                    Child = label
                };
                b.PointerEntered += (_, _) => b.Background = buttonHover;
                b.PointerExited += (_, _) => b.Background = buttonBrush;
                if (!string.IsNullOrEmpty(tip)) ToolTip.SetTip(b, tip);
                b.PointerPressed += (_, e) =>
                {
                    e.Handled = true;
                    if (spinner.Step is null) return;
                    // Число в панели обновит подписка на настройки — чтобы не мигало двумя значениями.
                    spinner.Step(up);
                };
                return b;
            }

            if (!string.IsNullOrEmpty(spinner.Label))
            {
                box.Children.Add(new TextBlock
                {
                    Text = spinner.Label,
                    FontSize = 13,
                    FontWeight = FontWeight.Bold,
                    Foreground = panelText,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 2, 0)
                });
            }

            box.Children.Add(StepButton(spinner.Minus, false, spinner.Tip + " — меньше"));
            box.Children.Add(value);
            box.Children.Add(StepButton(spinner.Plus, true, spinner.Tip + " — больше"));

            _spinnerLabels.Add((spinner, value));
            buttons.Children.Add(box);
        }

        foreach (var item in ChromeOptions.Buttons)
        {
            // Значок — своя плашка, а не кнопка темы: у темы своя рамка при наведении.
            if (!string.IsNullOrEmpty(item.IconData) || !string.IsNullOrEmpty(item.Glyph))
            {
                var glyphText = new TextBlock
                {
                    Text = item.Glyph,
                    FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets, Segoe UI Symbol"),
                    FontSize = 17,
                    Foreground = panelText,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };

                var icon = new Border
                {
                    Width = 36,
                    Height = 32,
                    CornerRadius = new CornerRadius(8),
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Cursor = new Cursor(StandardCursorType.Hand),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = string.IsNullOrEmpty(item.IconData) ? (Control)glyphText : IconGlyph(item.IconData, panelText, 20)
                };

                if (!string.IsNullOrEmpty(item.Tip)) ToolTip.SetTip(icon, item.Tip);

                icon.PointerEntered += (_, _) => icon.Background = buttonHover;
                icon.PointerExited += (_, _) => icon.Background = Brushes.Transparent;

                var iconAction = item.Click;
                icon.PointerPressed += (_, e) =>
                {
                    e.Handled = true;
                    iconAction?.Invoke();
                };

                buttons.Children.Add(icon);
                continue;
            }

            var button = new Button
            {
                Content = item.Caption,
                Classes = { "panel-btn", "panel-icon" },
                VerticalAlignment = VerticalAlignment.Center
            };
            if (!string.IsNullOrEmpty(item.Glyph))
            {
                // Значки панели — крупные и ровные: шрифт значков, а не эмодзи.
                button.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets, Segoe UI Symbol");
                button.FontSize = 17;
            }
            if (!string.IsNullOrEmpty(item.Tip)) ToolTip.SetTip(button, item.Tip);
            button.Background = buttonBrush;
            button.PointerEntered += (_, _) => button.Background = buttonHover;
            button.PointerExited += (_, _) => button.Background = buttonBrush;
            button.Classes.Add(item.Style switch
            {
                ChromeButtonStyle.Primary => "primary",
                ChromeButtonStyle.Danger => "danger",
                ChromeButtonStyle.White => "white",
                _ => "soft"
            });
            var action = item.Click;
            button.Click += (_, _) => action?.Invoke();
            buttons.Children.Add(button);
        }
        // Плашка с именем программы — вплотную к кнопкам окна, как поле в панели.
        if (!string.IsNullOrWhiteSpace(ChromeOptions.BrandText))
        {
            buttons.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.Parse("#1FFFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse("#3DFFFFFF")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = ChromeOptions.BrandText,
                    FontSize = 13,
                    FontWeight = FontWeight.Bold,
                    Foreground = new SolidColorBrush(Color.Parse("#F2F6FC")),
                    VerticalAlignment = VerticalAlignment.Center
                }
            });
        }

        Grid.SetColumn(buttons, 3);
        grid.Children.Add(buttons);

        // 5. Кнопки окна.
        var windowButtons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        var minimize = WindowButton("M3,9 H15", false, panelText);
        minimize.PointerPressed += (_, e) => { e.Handled = true; WindowState = WindowState.Minimized; };

        var maximize = WindowButton("M3.5,3.5 H14.5 V14.5 H3.5 Z", false, panelText);
        maximize.PointerPressed += (_, e) => { e.Handled = true; WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; };

        var close = WindowButton("M4,4 L14,14 M14,4 L4,14", true, Brushes.White);
        close.PointerPressed += (_, e) => { e.Handled = true; Close(); };

        // Наведение: свои кнопки окна тоже чуть темнеют, крестик — темнее красный.
        var soft = new SolidColorBrush(Color.Parse("#00000022"));
        var closeHover = new SolidColorBrush(Color.Parse("#A32217"));
        var closeBase = new SolidColorBrush(Color.Parse("#C42B1C"));

        foreach (var plate in new[] { minimize, maximize })
        {
            plate.PointerEntered += (_, _) => plate.Background = soft;
            plate.PointerExited += (_, _) => plate.Background = Brushes.Transparent;
        }
        close.PointerEntered += (_, _) => close.Background = closeHover;
        close.PointerExited += (_, _) => close.Background = closeBase;

        windowButtons.Children.Add(minimize);
        windowButtons.Children.Add(maximize);
        windowButtons.Children.Add(close);
        Grid.SetColumn(windowButtons, 4);
        grid.Children.Add(windowButtons);

        // Цвета — из настроек программы («Оформление»), не из кода.
        // Своё значение окна (PanelBackground) важнее общего настроечного цвета.
        var panelBrush = PanelBackground ?? ThemeManager.Br("ThHeaderBrush");
        var panel = new Border
        {
            Background = panelBrush,
            Child = grid
        };

        // Вся панель — зона перетаскивания, кроме кнопок, тумблеров и списка.
        panel.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            if (e.Source is Control src && IsInteractive(src)) return;

            if (e.ClickCount == 2)
            {
                WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                return;
            }
            BeginMoveDrag(e);
        };

        Grid.SetRow(panel, 0);
        _root.Children.Insert(0, panel);
        _panel = panel;
    }

    /// <summary>
    /// Панель со слотами: центр лежит отдельным слоем и центрируется по всему окну,
    /// слева — свой блок или стандартный «S + название», справа — свои блоки и кнопки окна.
    /// Никакой арифметики: ширина названия центр не двигает.
    /// </summary>
    private void BuildSlotChrome()
    {
        // Панель пересобирается (настройки, смена слота) — контролы программы уже были
        // в прежней панели: отвязываем, иначе Avalonia не даст вставить их снова.
        static void Detach(Control? control)
        {
            switch (control?.Parent)
            {
                case Panel panel: panel.Children.Remove(control); break;
                case Decorator decorator when ReferenceEquals(decorator.Child, control): decorator.Child = null; break;
                case ContentControl contentControl when ReferenceEquals(contentControl.Content, control): contentControl.Content = null; break;
            }
        }

        Detach(HeaderLeft);
        Detach(HeaderCenter);
        Detach(HeaderRight);

        var header = new Grid
        {
            Background = Brushes.Transparent,
            Height = ChromeOptions.PanelHeight
        };

        // 1. Центр: по всей ширине окна, поэтому название и правые блоки его не сдвигают.
        if (HeaderCenter is not null)
        {
            header.Children.Add(new ContentControl
            {
                Content = HeaderCenter,
                Background = HeaderCenterBackground,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = HeaderCenterBackground is null ? new Thickness(0) : new Thickness(6, 0, 6, 0)
            });
        }

        // 2. Слева: свой блок или стандартный «S + название».
        var leftHost = new ContentControl
        {
            Content = HeaderLeft ?? BuildSlotDefaultLeft(),
            Background = HeaderLeftBackground,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            VerticalContentAlignment = VerticalAlignment.Center,
            // На уменьшенном окне длинное название не заезжает под правые кнопки.
            ClipToBounds = true
        };
        header.Children.Add(leftHost);

        // 3. Справа: свой блок и кнопки окна вплотную к краю.
        var rightBar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (HeaderRight is not null) rightBar.Children.Add(HeaderRight);

        var windowButtons = BuildSlotWindowButtons();
        rightBar.Children.Add(windowButtons);

        header.Children.Add(new ContentControl
        {
            Content = rightBar,
            Background = HeaderRightBackground,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Right,
            VerticalContentAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 2, 0)
        });

        // Левый блок не должен заезжать под правый: на узком окне подрезаем его.
        void FitLeft()
        {
            var reserve = rightBar.Bounds.Width + 220;
            leftHost.MaxWidth = Math.Max(140, Bounds.Width - reserve);
        }

        FitLeft();
        SizeChanged += (_, _) => { if (HasCustomHeader) FitLeft(); };

        var panel = new Border
        {
            Background = PanelBackground ?? ThemeManager.Br("ThHeaderBrush"),
            Child = header
        };

        panel.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            if (e.Source is Control src && IsInteractive(src)) return;

            if (e.ClickCount == 2)
            {
                WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                return;
            }

            BeginMoveDrag(e);
        };

        Grid.SetRow(panel, 0);
        _root.Children.Insert(0, panel);
        _panel = panel;
    }

    /// <summary>Стандартный левый блок полосы: круглый «S» и название программы.</summary>
    public Control CreateDefaultHeaderLeft() => BuildSlotDefaultLeft();

    /// <summary>Стандартный левый блок панели: круглый «S» и название программы.</summary>
    private Control BuildSlotDefaultLeft()
    {
        var panelText = ThemeManager.Br("ThHeaderTextBrush");
        // Grid, а не StackPanel: у названия работает многоточие, а программы могут
        // спрятать текст и оставить только значок (см. демо: MakeIconOnlyHeaderLeft).
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0)
        };

        if (ChromeOptions.ShowIcon)
        {
            row.Children.Add(new Border
            {
                Width = 24,
                Height = 24,
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.Parse("#E8EFFB")),
                Margin = new Thickness(0, 0, 10, 0),
                Child = new TextBlock
                {
                    Text = "S",
                    FontWeight = FontWeight.Black,
                    FontSize = 15,
                    Foreground = new SolidColorBrush(Color.Parse("#173D6E")),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            });
        }

        if (!string.IsNullOrWhiteSpace(ChromeOptions.Title))
        {
            var caption = new TextBlock
            {
                Text = ChromeOptions.Title,
                FontSize = 17,
                FontWeight = FontWeight.Bold,
                Foreground = panelText,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(caption, 1);
            row.Children.Add(caption);
        }

        return row;
    }

    /// <summary>Кнопки окна для панели со слотами (свернуть, развернуть, закрыть).</summary>
    private StackPanel BuildSlotWindowButtons()
    {
        var bar = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var panelText = ThemeManager.Br("ThHeaderTextBrush");

        var minimize = WindowButton("M3,9 H15", false, panelText);
        minimize.PointerPressed += (_, e) => { e.Handled = true; WindowState = WindowState.Minimized; };

        var maximize = WindowButton("M3.5,3.5 H14.5 V14.5 H3.5 Z", false, panelText);
        maximize.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        };

        var close = WindowButton("M4,4 L14,14 M14,4 L4,14", true, Brushes.White);
        close.PointerPressed += (_, e) => { e.Handled = true; Close(); };

        var soft = new SolidColorBrush(Color.Parse("#00000022"));
        var closeHover = new SolidColorBrush(Color.Parse("#A32217"));
        var closeBase = new SolidColorBrush(Color.Parse("#C42B1C"));

        foreach (var plate in new[] { minimize, maximize })
        {
            plate.PointerEntered += (_, _) => plate.Background = soft;
            plate.PointerExited += (_, _) => plate.Background = Brushes.Transparent;
        }

        close.PointerEntered += (_, _) => close.Background = closeHover;
        close.PointerExited += (_, _) => close.Background = closeBase;

        bar.Children.Add(minimize);
        bar.Children.Add(maximize);
        bar.Children.Add(close);
        return bar;
    }

    /// Клик по кнопке, тумблеру или списку не должен тащить окно.
    private static bool IsInteractive(Control source)
    {
        // Идём до самого верха: у ComboBox и кнопок внутри шаблона свои Grid/Border,
        // из-за ранней остановки клик по списку считался «пустой панелью» и окно тащилось.
        for (var c = source; c is not null; c = c.Parent as Control)
        {
            if (c is Button || c is ToggleButton || c is ComboBox || c is IChromeInteractive) return true;
        }
        return false;
    }

    /// Смешать цвет с белым: 0 — как есть, 1 — белый.
    private static Color Lighten(Color color, double amount)
    {
        byte Mix(byte channel) => (byte)Math.Round(channel + (255 - channel) * amount);
        return Color.FromArgb(color.A, Mix(color.R), Mix(color.G), Mix(color.B));
    }

    private static Color ParseColor(string value, string fallback)
    {
        try { return Color.Parse(value); } catch { return Color.Parse(fallback); }
    }

    private static Border WindowButton(string pathData, bool danger, IBrush stroke)
    {
        // Кнопки окна — векторные значки (линия / квадрат / крест), а не символы шрифта:
        // у «—», «□» и «✕» разная высота и базовая линия, поэтому они стояли криво.
        var glyph = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(pathData),
            Stroke = stroke,
            StrokeThickness = 1.5,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Stretch = Stretch.None,
            Width = 18,
            Height = 18,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        return new Border
        {
            Width = 46,
            Height = 46,
            Background = danger ? new SolidColorBrush(Color.Parse("#C42B1C")) : Brushes.Transparent,
            CornerRadius = new CornerRadius(0),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = glyph
        };
    }

    /// Свернуть панель в тонкий край (например, в подключении) — плавно.
    public void CollapseChrome()
    {
        if (_panel is null) return;
        PrepareTransition();
        if (_panel.Child is Control child) child.IsVisible = false;
        _panel.Height = 0;
        _panel.IsVisible = false;
    }

    /// Вернуть панель в полный вид.
    public void ExpandChrome()
    {
        if (_panel is null) return;
        PrepareTransition();
        _panel.IsVisible = true;
        if (_panel.Child is Control child) child.IsVisible = true;
        _panel.Height = ChromeOptions.PanelHeight;
    }

    private void PrepareTransition()
    {
        if (_panel is null || _panel.Transitions is not null) return;
        _panel.Transitions = new Avalonia.Animation.Transitions
        {
            new Avalonia.Animation.DoubleTransition
            {
                Property = Avalonia.Controls.Border.HeightProperty,
                Duration = TimeSpan.FromMilliseconds(180),
                Easing = new Avalonia.Animation.Easings.CubicEaseOut()
            }
        };
    }

    /// Обновить числа в регуляторах панели (после изменений в окне настроек).
    public void RefreshSpinnerValues(Func<ChromeSpinner, string> valueFor)
    {
        foreach (var (spinner, label) in _spinnerLabels)
        {
            var text = valueFor(spinner);
            if (!string.IsNullOrEmpty(text)) label.Text = text;
        }
    }

    /// Значок из геометрии (SVG-подобный путь) — когда в шрифте значка нет.
    private static Control IconGlyph(string path, IBrush fill, double size)
    {
        return new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(path),
            Stroke = fill,
            StrokeThickness = 2,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Stretch = Stretch.Uniform,
            Width = size,
            Height = size,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
    }
}
