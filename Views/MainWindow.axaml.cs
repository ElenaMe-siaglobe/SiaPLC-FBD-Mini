/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SiaPLC.FbdMini.Controls;
using SiaPLC.FbdMini.Models;
using SiaPLC.FbdMini.Services;
using SiaPLC.FbdMini.Services.UpdateCheck;
using SiaPLC.FbdMini.ViewModels;

namespace SiaPLC.FbdMini.Views;

/// <summary>
/// Окно редактора: своя панель ChromeWindow, внутри WebView2 со страницей редактора
/// и статус-бар на контролах C#. Логика файлов — в ProjectService, состояние окна —
/// в MainViewModel; здесь только связка.
/// </summary>
public partial class MainWindow : ChromeWindow
{
    private readonly MainViewModel _vm = new();
    private readonly ProjectService _projects = new();
    private readonly SerialMonitor _serial = new();
    private readonly SerialPortDiscovery _portDiscovery = new();
    private readonly IdeaService _ideas;

    private ApiService? _api;
    private PanelEditorApi? _panelApi;
    private BoardProxy? _board;
    private HmiSimulator? _hmi;
    private PultWindow? _hmiWindow;
    private ComboBox? _portBox;
    private Border? _serialStateBadge;
    private Avalonia.Controls.Shapes.Ellipse? _serialStateDot;
    private DispatcherTimer? _portsTimer;
    private string _savedSerialPort = string.Empty;
    private int _monitorBaud = SerialSettingsStore.DefaultBaud;
    private string _serialUiMode = string.Empty;
    private string _serialUiSignature = string.Empty;
    private Button? _buildButton;
    private Button? _flashButton;
    private Button? _pageButton;
    private Button? _updateButton;
    private string _chromeTitle = string.Empty;
    private TextBlock? _chromeTitleBlock;
    private Button? _bottomButton;
    private bool _toBottom;
    private Size _launchSize;
    private PixelPoint _launchPosition;
    private WindowPlacement.Bounds? _launchOuter;
    private ComboBox? _gridBox;

    /// <summary>Прямоугольник у кнопки «Фон»: показывает выбранный цвет холста.</summary>
    private ColorPicker? _bgPicker;

    /// <summary>Цвет фона холста. Пусто — фон по умолчанию, как задумано.</summary>
    private string _bgColor = string.Empty;

    private const string BgFallback = "#0B1526";

    private readonly PanelState _panels = new();
    private ToggleButton? _snapToggle;
    private ToggleButton? _leftToggle;
    private ToggleButton? _rightToggle;

    /// Подписи «Блоки» и «Свойства»: в режиме «Панели без текста» скрываются,
    /// а иконки сайдбаров остаются на месте.
    private TextBlock? _leftToggleText;
    private TextBlock? _rightToggleText;
    private ToggleButton? _panelsIconsBox;
    private bool _panelsNoText;
    private ToggleButton? _serialToggle;
    private ToggleButton? _monitorToggle;
    private ToggleButton? _plainTypeModeToggle;
    private ToggleButton? _codeTypeModeToggle;
    private bool _suppressTypeModeEvent;
    private TextBlock? _monitorStatus;
    private Button? _undoButton;
    private Button? _redoButton;

    /// <summary>Схема отличается от последнего сохранения (сообщает страница).</summary>
    private bool _schemeDirty;

    /// <summary>Закрытие уже подтверждено в диалоге — не спрашиваем второй раз.</summary>
    private bool _closeConfirmed;

    /// <summary>Главное окно действительно закрыто; события порта больше не трогают UI.</summary>
    private bool _windowClosed;

    /// <summary>Человек вышел по-настоящему (меню трея): крестик больше не прячет окно.</summary>
    private bool _reallyExit;

    /// <summary>Ожидание сохранения, запрошенного перед закрытием или переходом.</summary>
    private TaskCompletionSource<bool>? _saveWait;

    /// <summary>Страница ответила ready: можно посылать ей команды.</summary>
    private bool _pageReady;

    /// <summary>В WebView сейчас редактируется поле: окно не перехватывает F1–F4, Ctrl+L/M, Ctrl+Z/Y.</summary>
    private bool _webTextInputFocused;

    /// <summary>Выбор монитора, сделанный во время загрузки страницы: применим после ready.</summary>
    private bool? _monitorPending;
    private Button? _logButton;
    private Button? _formButton;
    private Button? _projectsButton;
    private Button? _ideaButton;
    private bool _projectsOpen;
    private bool _ideasOpen;
    private Button? _hotkeysButton;
    private Button? _helpButton;
    private bool _helpOpen;
    private HelpWindow? _helpWindow;
    private NoticeWindow? _betaNoticeWindow;
    private NoticeWindow? _snapshotNoticeWindow;
    private NoticeWindow? _atlasNoticeWindow;
    private bool _betaNoticeDismissed;
    private bool _betaStoreCheckStarted;
    private bool _logOpen;
    private bool _formOpen;
    private readonly Dictionary<string, Button> _langButtons = new();
    private ComboBox? _themeBox;
    private bool _suppressThemeEvent;
    private bool _suppressUi;

    /// <summary>Лёгкий сдвиг контента формы: выезжает из-под панели, а не просто раскрывается.</summary>
    private Avalonia.Media.TranslateTransform? _formSlide;

    // Форма «Доп. настройки» — отдельное окно над холстом, а не строка раскладки.
    // WebView2 — родное окно Windows, и любая картинка Avalonia оказывается под ним;
    // значит «поверх холста» можно только своим окном. Зато схема под формой стоит
    // на месте: её не сдвигает и не пересчитывает, холст не сужается.
    private Window? _formWindow;
    private Border? _formShell;
    private Grid? _formHost;
    private LayoutTransformControl? _formScaleHost;
    private DispatcherTimer? _formHideTimer;

    // Журнал — тоже своё окно поверх холста: панелью он сдвигал схему и сужал вебвью,
    // а журнал нужен поверх. Содержимое и ручка высоты переезжают сюда из раскладки
    // главного окна при первом открытии (см. EnsureLogWindow).
    private Window? _logWindow;
    private Border? _logShell;
    private LayoutTransformControl? _logScaleHost;
    private Avalonia.Media.TranslateTransform? _logSlide;
    private DispatcherTimer? _logHideTimer;

    /// <summary>Высота ручки журнала — она же запас под окном (окно выше панели на неё).</summary>
    private const double LogSplitterHeight = 7;

    // Журнал: два канала, каждый со своим списком и признаком «держаться низа».
    private readonly ObservableCollection<LogRow> _systemRows = new();
    private readonly ObservableCollection<LogRow> _buildRows = new();
    private readonly int[] _logShown = new int[2];
    private readonly int[] _logRevision = { -1, -1 };
    private DispatcherTimer? _logTimer;
    private bool _buildErrorsOnly;
    private bool _stickSystem = true;
    private bool _stickBuild = true;

    // Состояние последней сборки — для API: сборка по кнопке должна быть видна снаружи.
    private volatile bool _buildRunning;
    private string _buildMessage = "сборок ещё не было";

    // Программно меняем список/выбор порта — не считаем это действием человека.
    private bool _suppressPortEvent;

    // Высота журнала: живёт в ui.json (ключ log_panel.height), тянется ручкой-сплиттером.
    private double _logHeight = LogPanelSettings.Default;

    // Итоговые метрики сборки для шапки правой колонки.
    private static readonly Regex RamRx = new(
        @"RAM:\s*\[[^\]]*\]\s*([0-9.,]+)%.*?used\s+(\d+)\s+bytes\s+from\s+(\d+)\s+bytes",
        RegexOptions.IgnoreCase);

    private static readonly Regex FlashRx = new(
        @"Flash:\s*\[[^\]]*\]\s*([0-9.,]+)%.*?used\s+(\d+)\s+bytes\s+from\s+(\d+)\s+bytes",
        RegexOptions.IgnoreCase);

    private static readonly Regex TookRx = new(@"Took\s+([0-9.,]+)\s+seconds", RegexOptions.IgnoreCase);
    private string? _ramText;
    private string? _flashText;
    private string? _tookText;

    public MainWindow()
    {
        _ideas = new IdeaService(AppContext.BaseDirectory);

        InitializeComponent();

        // Основная форма — прямоугольная и с заметной акцентной рамкой.
        // Нативная рамка BorderOnly + ExtendClientArea даёт виндовое изменение
        // размера за любой край/угол, как у SiaAI-Status; прозрачность отключаем,
        // чтобы системная рамка не превращалась в popup без зоны ресайза.
        WindowDecorations = Avalonia.Controls.WindowDecorations.BorderOnly;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaTitleBarHeightHint = 46;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.None };
        SquareWindowFrame = true;

        // Язык — до сборки окна: подписи кнопок сразу берутся из пакета.
        Loc.Init(AppContext.BaseDirectory);

        // Сохранённый выбор монитора (COM-порт и скорость). Он только подставляется
        // в список; сам порт при запуске не открывается.
        var serialSettings = SerialSettingsStore.Load(AppContext.BaseDirectory);
        _savedSerialPort = serialSettings.Port;
        _monitorBaud = serialSettings.Baud;

        _formOpen = false;
        // «Блоки» и «Свойства» — иконками или текстом: по умолчанию текст.
        _panelsNoText = LogPanelSettings.LoadPanelIcons(AppContext.BaseDirectory);

        // Имя пользователя — одно на программу и на сайт. Первый запуск подставляет
        // ElenaMe; пустое имя остаётся пустым и включает блокировку работы.
        UserProfile.EnsureDefault(AppContext.BaseDirectory, _projects.ProjectsDir);

        DataContext = _vm;

        ApplyWindowSize();

        // Стартовые размер и положение — их и возвращает кнопка «на весь экран».
        // Запоминаем сразу: при старте в трей окно показывается уже развёрнутым,
        // и в Opened этих значений уже не будет.
        _launchSize = new Size(Width, Height);
        _launchPosition = Position;

        Opened += (_, _) =>
        {
            var handle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (handle != IntPtr.Zero)
            {
                _launchOuter = WindowPlacement.Outer(handle);
            }

            Log.Write("окно: стартовые размеры " + Math.Round(_launchSize.Width) + "x" + Math.Round(_launchSize.Height) +
                      ", положение " + _launchPosition.X + "," + _launchPosition.Y);
            Dispatcher.UIThread.Post(() => UiLocalizer.Apply(this), DispatcherPriority.Background);
            Dispatcher.UIThread.Post(() => ApplyChromeTitle(TargetNameOfCurrentProject()), DispatcherPriority.Background);
            // Окно может стартовать скрытым в трее: подпись ставим и при первом показе.
            Activated += (_, _) => ApplyChromeTitle(TargetNameOfCurrentProject());
            SizeChanged += (_, _) => ApplyChromeTitleFit();
        };

        BuildFooter();

        // Окна под переводом: главное окно и окно кита «Настройки». Кит не знает
        // про словари — он только сообщает, что окно создано; перевод навешиваем мы.
        // Справка: адрес пакета из config.json (help_url), иначе сайт siaplc.ru.
        HelpService.Init(AppContext.BaseDirectory);
        StandardService.Init(AppContext.BaseDirectory);
        // Открытая папка пользователя рядом с Standards: нестандартные паспорта и .tpl.
        UserStandard.Ensure(AppContext.BaseDirectory);

        UiLocalizer.Attach(this, watchContent: false);

        WireLogPanel();

        // Веб-часть программы — свои файлы рядом с EXE. WebView2 держит их в кэше,
        // и после обновления человек видел бы старый холст, поэтому кэш чистим на старте.
        ClearWebViewCache();

        ConfigurePanel();
        WireWebHost();
        WireProjectService();

        // Проект при старте: --project из ярлыка, иначе тот, что открывали в прошлый раз.
        // Прописанного «проекта по умолчанию» нет: программа показывает работу человека,
        // а не чужую схему из настроек.
        var startup = StartupArgs.ProjectPath;
        if (startup is { Length: > 0 } startupProject && File.Exists(startupProject))
        {
            _projects.LoadProject(startupProject);
            _projects.RememberProject(startupProject);
            SessionLog.System("проект из аргумента: " + startupProject);
        }
        else
        {
            _projects.LoadLastProject();
        }

        _vm.SetProject(_projects.CurrentProjectName);
        UpdateProjectPath();
        // Название платы — в панели окна: «SiaPLC-FBD-Mini — ESP32-S3».
        ApplyChromeTitle(TargetNameOfCurrentProject());

        _api = new ApiService(_projects, HandleExtraRequest);
        _api.SerialState = SerialStateForApi;

        // Просьба второй копии «покажи окно» приходит в нити API, а окно живёт
        // в нити интерфейса — потому через Dispatcher.
        _api.ShowWindow = ShowFromSecondCopy;
        _api.ShowProjects = () => Dispatcher.UIThread.Post(
            () =>
            {
                ShowFromSecondCopy();
                ShowProjects();
            },
            DispatcherPriority.Background);

        // Вторая копия без аргументов: убрать диспетчер и показать схему.
        _api.ShowScheme = () => Dispatcher.UIThread.Post(
            () =>
            {
                ShowFromSecondCopy();
                PostJson("{\"type\":\"close-projects\"}");
            },
            DispatcherPriority.Background);

        // «Схема FBD» из Студии: даже если FBD уже открыта с диспетчером,
        // переключаем её на выбранную схему, а не показываем старое окно.
        _api.OpenProject = path => Dispatcher.UIThread.Post(
            () =>
            {
                ShowFromSecondCopy();
                PostJson("{\"type\":\"close-projects\"}");
                _ = GuardThen(() => _projects.LoadProject(path), "Открыть другой проект?");
            },
            DispatcherPriority.Background);

        // Симулятор устройства на ПК: один на программу, его же поля идут в /api/state.
        _hmi = new HmiSimulator(AppContext.BaseDirectory, ActiveProjectId, () => _projects.CurrentProjectLabel);
        _api.ExtraState = () => _hmi?.StateFragmentJson();
        if (!_api.Start())
        {
            _vm.ShowFlash(
                "API не поднят: порт " + AppConfig.ApiPort + " уже занят — похоже, программа уже запущена",
                MainViewModel.MessageKind.Error);
        }

        _panelApi = new PanelEditorApi(
            AppContext.BaseDirectory,
            _projects.ProjectsDir,
            ActiveProjectId,
            message => Log.Write(message));

        // Прокси к плате: браузер редактора не может сам сходить на 192.168.x.x.
        _board = new BoardProxy(_projects.ProjectsDir, ActiveProjectId, message => SessionLog.System(message));

        _ = Task.Run(_ideas.FlushOutbox);

        _serial.Data += OnSerialData;
        _serial.StateChanged += OnSerialStateChanged;

        // COM-порт при запуске не занимаем: только перечисляем доступные порты
        // и подставляем сохранённый (или первый) в список. Открывает монитор
        // только явная команда человека.
        RefreshPorts(initial: true);

        // Раз в 2.5 с перечисляем порты без открытия. Если выбранный кабель
        // выдернули, список это заметит и монитор синхронно закроется.
        _portsTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
        _portsTimer.Tick += (_, _) =>
        {
            if (!_buildRunning)
            {
                RefreshPorts(initial: false);
            }
        };
        _portsTimer.Start();

        KeyDown += OnWindowKeyDown;
    }

    /// <summary>Адрес из строки журнала платы: «FBD:IP=192.168.100.17».</summary>
    private static string? BoardIpFromSerial(string text)
    {
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            const string marker = "FBD:IP=";
            var index = line.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
            {
                continue;
            }

            var ip = line[(index + marker.Length)..].Trim();
            var end = ip.IndexOfAny(new[] { ' ', '\t', '\r' });
            if (end >= 0)
            {
                ip = ip[..end];
            }

            if (System.Net.IPAddress.TryParse(ip, out var address)
                && address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
            {
                return ip;
            }
        }

        return null;
    }

    private void OnSerialData(string text)
    {
        // Плата сама называет адрес в порту: «FBD:IP=192.168.100.125».
        // Запоминаем его, чтобы монитор находил плату без правки файлов.
        var namedIp = BoardIpFromSerial(text);
        if (namedIp is not null)
        {
            _board.RememberHost(namedIp);
            SessionLog.System("плата назвала адрес: " + SerialPrivacy.Mask(namedIp));
            // Если пульт уже открыт на старой плате — переводим его на новый адрес.
            Dispatcher.UIThread.Post(() => _hmiWindow?.UseBoardHost(namedIp));
        }

        // В журнал и окно уходят только замаскированные сетевые данные:
        // IP → 192.168.***.***, MAC/SSID/пароли → звёздочки.
        var safeText = SerialPrivacy.Mask(text, AppContext.BaseDirectory);
        PostJson(JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["type"] = "serial-data",
            ["text"] = safeText
        }));
    }

    private void OnSerialStateChanged(bool open, string message)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_windowClosed)
            {
                return;
            }

            // Устаревшее событие старого читателя после Close/Open не должно
            // вернуть интерфейс в «Монитор» или показать чужой COM-порт.
            if (open != _serial.IsOpen)
            {
                return;
            }

            _vm.SetSerialState(open, message);
            UpdateSerialUiState();
        });
    }

    /// <summary>Режим порта для индикатора: свободен / монитор / прошивка.</summary>
    private string SerialUiMode()
    {
        if (_buildRunning)
        {
            return "flashing";
        }

        return _serial.IsOpen ? "monitor" : "idle";
    }

    private static string SerialUiModeCaption(string mode) => mode switch
    {
        "flashing" => "Прошивка",
        "monitor" => "Монитор",
        _ => "Свободен",
    };

    /// <summary>
    /// Один источник правды для подписи/точки в верхней панели и сообщения WebView.
    /// Подпись и состояние переводятся через UiLocalizer, чтобы после смены языка
    /// не застыли на старом значении.
    /// </summary>
    private void UpdateSerialUiState(bool force = false)
    {
        var mode = SerialUiMode();
        if (_serialUiMode != mode)
        {
            _serialUiMode = mode;
            if (_serialStateDot is not null)
            {
                _serialStateDot.Fill = mode switch
                {
                    "monitor" => ThemeManager.Br("ThGreenBrush"),
                    "flashing" => ThemeManager.Br("ThBlueBrush"),
                    _ => ThemeManager.Br("ThMutedBrush"),
                };
            }
        }

        if (_serialStateBadge is not null)
        {
            var status = mode switch
            {
                "monitor" => "COM-порт занят монитором",
                "flashing" => "COM-порт занят прошивкой",
                _ => "COM-порт свободен",
            };
            var tip = status;
            if (!string.IsNullOrWhiteSpace(_vm.SelectedPort))
            {
                tip += " · порт " + _vm.SelectedPort;
            }

            if (mode is "monitor" or "flashing")
            {
                tip += " · " + _monitorBaud + " бод";
            }

            ToolTip.SetTip(_serialStateBadge, tip);
        }

        var signature = mode + "|" + (_serial.IsOpen ? "1" : "0") + "|" +
                        (_vm.SelectedPort ?? string.Empty) + "|" + _monitorBaud;
        if (!force && signature == _serialUiSignature)
        {
            return;
        }

        _serialUiSignature = signature;
        // Страница ещё грузится — отдадим актуальное состояние по её ready.
        if (!_pageReady)
        {
            return;
        }

        PostJson(JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["type"] = "serial-state",
            ["open"] = _serial.IsOpen,
            ["state"] = mode,
            ["port"] = _vm.SelectedPort ?? string.Empty,
            ["baud"] = _monitorBaud,
            ["message"] = _vm.SerialState
        }));
    }

    /// <summary>Состояние для /api/state, читается и из HTTP-нити без обращения к UI-контролам.</summary>
    private object SerialStateForApi()
    {
        var open = _serial.IsOpen;
        return new Dictionary<string, object?>
        {
            ["open"] = open,
            ["port"] = open ? _serial.PortName : null,
            ["baud"] = open && _serial.Baud > 0 ? _serial.Baud : _monitorBaud,
            ["state"] = _buildRunning ? "flashing" : open ? "monitor" : "idle",
            ["selected_port"] = _vm.SelectedPort ?? string.Empty,
        };
    }

    // ── глобальные параметры кита настроек ─────────────────────────────────
    /// <summary>
    /// Размер шрифта и масштаб формы приходят из ui.json кита настроек.
    /// Шрифт задаём окну (наследуется всеми контролами), масштаб — общим
    /// LayoutTransform, странице редактора — тем же коэффициентом шрифта.
    /// </summary>
    private void ApplyKitLook(UiSettings ui)
    {
        var font = ui.FontSize > 4 ? ui.FontSize : 14;
        var zoom = ui.Zoom > 0 ? ui.Zoom : 1.0;

        FontSize = font;

        // Форма «Доп. настройки» живёт в своём окне: шрифт кита ей передаём вручную,
        // иначе после смены размера шрифта она осталась бы мелкой.
        if (_formWindow is not null)
        {
            _formWindow.FontSize = font;
        }
        if (_logWindow is not null)
        {
            _logWindow.FontSize = font;
        }

        // Текст кнопок панели — цвет шапки активной темы (Стандарт №2: LUMA-1 светлая,
        // VECTRA-9 и QUBIT-11 тёмные, KIBER-7 светлая). Вариант Fluent уже выставлен ThemeManager.
        Resources["PanelButtonText"] = ThemeManager.Br("ThHeaderTextBrush");

        if (GlobalScale is not null)
        {
            GlobalScale.LayoutTransform = new Avalonia.Media.ScaleTransform(zoom, zoom);
            GlobalScale.InvalidateMeasure();
        }

        // Форма «Доп. настройки» и журнал — отдельные окна поверх холста.
        // Масштаб интерфейса должен сразу менять и их содержимое, и размеры окон.
        if (_formScaleHost is not null && _formShell is not null && _formWindow is not null)
        {
            // Новый LayoutTransformControl пересобирает меру вложенного ScrollViewer
            // с нуля: при возврате масштаба вниз старый контейнер мог сохранить
            // ширину увеличенного листа и показать лишнюю горизонтальную прокрутку.
            _formScaleHost.Child = null;
            _formScaleHost = new LayoutTransformControl
            {
                LayoutTransform = new Avalonia.Media.ScaleTransform(zoom, zoom),
                Child = _formShell
            };
            _formWindow.Content = _formScaleHost;
        }

        if (_logScaleHost is not null && _logShell is not null && _logWindow is not null)
        {
            _logScaleHost.Child = null;
            _logScaleHost = new LayoutTransformControl
            {
                LayoutTransform = new Avalonia.Media.ScaleTransform(zoom, zoom),
                Child = _logShell
            };
            _logWindow.Content = _logScaleHost;
        }

        // Страница редактора масштабируется тем же отношением: 14 px — база.
        if (WebHost is not null)
        {
            WebHost.ZoomFactor = font / 14.0;
        }

        // Масштаб меняет доступную ширину панели команд — бейдж цели пересчитываем после раскладки.
        Dispatcher.UIThread.Post(LayoutTargetBadge);
        Dispatcher.UIThread.Post(RelayoutScaledChildren, DispatcherPriority.Background);
        PaintBackgroundSwatch();

        Log.Write($"оболочка: шрифт {font:0.#}, масштаб формы {zoom:0.##}, тема {ThemeManager.Current.Id}");
    }

    private static double UiZoomFactor
    {
        get
        {
            var zoom = UiSettingsStore.Current.Zoom;
            return zoom > 0.1 ? zoom : 1.0;
        }
    }

    private void RelayoutScaledChildren()
    {
        PlaceFormWindow();
        PlaceLogWindow();
        PlaceHelpWindow();
    }
    // ── размер окна: как в прежней сборке ──────────────────────────────────
    /// <summary>
    /// Окно подходит под экран при любом масштабе Windows (100 %, 125 %, 150 %):
    /// база 1500x950, минимум 1100x700, но не больше 94 % рабочей области.
    /// </summary>
    private void ApplyWindowSize()
    {
        const double designWidth = 1500;
        const double designHeight = 950;
        const double minWidth = 1100;
        const double minHeight = 700;

        double logicalWidth = designWidth;
        double logicalHeight = designHeight;

        var screen = Screens.Primary ?? Screens.All.FirstOrDefault();
        if (screen != null && screen.Scaling > 0)
        {
            double workWidth = screen.WorkingArea.Width / screen.Scaling;
            double workHeight = screen.WorkingArea.Height / screen.Scaling;

            // 94 % рабочей области: остаётся место по краям, окно не упирается в панель задач.
            logicalWidth = Math.Min(designWidth, Math.Floor(workWidth * 0.94));
            logicalHeight = Math.Min(designHeight, Math.Floor(workHeight * 0.94));

            MinWidth = Math.Min(minWidth, Math.Floor(workWidth * 0.72));
            MinHeight = Math.Min(minHeight, Math.Floor(workHeight * 0.66));
        }
        else
        {
            MinWidth = minWidth;
            MinHeight = minHeight;
        }

        Width = Math.Max(logicalWidth, MinWidth);
        Height = Math.Max(logicalHeight, MinHeight);
        Log.Write($"окно: {Width}x{Height} (мин. {MinWidth}x{MinHeight}), экран {screen?.WorkingArea.Width}x{screen?.WorkingArea.Height}, масштаб {screen?.Scaling}");
    }
    // ── список проектов ────────────────────────────────────────────────────
    /// <summary>
    /// Открыть форму проектов. Форму рисует страница редактора (модалка #projectsModal):
    /// ждёт сообщение {"type":"projects","projects":[...]}. Поэтому C# собирает список
    /// и присылает его в WebView2 — ровно как это делала прежняя сборка в ответ на
    /// open-project от HTML-кнопки.
    /// </summary>
    private void ShowProjects()
    {
        try
        {
            Log.Write("ShowProjects: собираю каталог");
            // Список проектов открыли — значит папки могли измениться: обновляем
            // каталог для сайта, чтобы он показывал то же, что видит программа.
            RefreshUserCatalog();
            PostProjectsMessage();
            _projectsOpen = true;
            ApplyOverlayButtons();
            SessionLog.System("проекты: отдано в редактор");
        }
        catch (Exception ex)
        {
            _vm.ShowFlash("Список проектов: " + ex.Message);
            SessionLog.System("проекты: " + ex);
        }
    }

    /// <summary>Открыть/закрыть «Проекты» одной и той же кнопкой шапки.</summary>
    private void ToggleProjects()
    {
        if (_projectsOpen)
        {
            PostJson("{\"type\":\"close-projects\"}");
            _projectsOpen = false;
            ApplyOverlayButtons();
            return;
        }
        if (_ideasOpen)
        {
            CloseIdeas();
        }
        ShowProjects();
    }

    private void CloseIdeas()
    {
        PostJson("{\"type\":\"cmd:idea-close\"}");
        _ideasOpen = false;
        ApplyOverlayButtons();
    }

    /// <summary>«Идея» — переключатель: второй клик закрывает форму и ленту идей.</summary>
    private void ToggleIdeas()
    {
        if (_ideasOpen)
        {
            CloseIdeas();
            return;
        }
        if (_projectsOpen)
        {
            PostJson("{\"type\":\"close-projects\"}");
            _projectsOpen = false;
        }
        _ideasOpen = true;
        ApplyOverlayButtons();
        PostJson("{\"type\":\"cmd:idea\"}");
    }

    /// <summary>Подсветка выбранного раздела — тот же мягкий фон, что у открытой «Доп. формы».</summary>
    private void ApplyOverlayButtons()
    {
        if (_projectsButton is not null)
        {
            _projectsButton.Background = ThemeManager.Br(_projectsOpen ? "ThGreenSoftBrush" : "ThPanelAltBrush");
        }
        if (_ideaButton is not null)
        {
            _ideaButton.Background = ThemeManager.Br(_ideasOpen ? "ThGreenSoftBrush" : "ThPanelAltBrush");
        }
    }
    // ── подвал окна: авторская строка по LICENSE_STYLE.md ──────────────────
    /// <summary>
    /// «Продукт · SiaGlobe © год · Сайт · Разработчик · Лицензия: MIT».
    /// Сайт и профиль автора — кликабельные ссылки, открываются системным браузером.
    /// Технические маркеры (MANIFEST-FOOTER-MIT) в видимый текст не попадают.
    /// </summary>
    private void BuildFooter()
    {
        if (FooterCenter is null)
        {
            return;
        }

        FooterCenter.Children.Clear();

        void Text(string value, bool bold = false) => FooterCenter.Children.Add(new TextBlock
        {
            Text = value,
            FontSize = 13,
            FontWeight = bold ? Avalonia.Media.FontWeight.Bold : Avalonia.Media.FontWeight.Normal,
            Foreground = ThemeManager.Br("ThHeaderTextBrush"),
            VerticalAlignment = VerticalAlignment.Center
        });

        void Link(string caption, string url)
        {
            var link = new Button
            {
                Content = caption,
                FontSize = 14,
                FontWeight = Avalonia.Media.FontWeight.Bold,
                Padding = new Avalonia.Thickness(0),
                Background = Avalonia.Media.Brushes.Transparent,
                BorderThickness = new Avalonia.Thickness(0),
                Foreground = ThemeManager.Br("ThAccentBrush"),
                Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
                VerticalAlignment = VerticalAlignment.Center
            };
            ToolTip.SetTip(link, "Открыть в браузере: " + url);
            link.Click += (_, _) =>
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = url,
                        UseShellExecute = true
                    });
                }
                catch (Exception ex)
                {
                    Log.Write("ссылка " + url + ": " + ex.Message);
                }
            };
            FooterCenter.Children.Add(link);
        }

        // Как в подвале SiaBlank: обычный текст — цвет шапки, ссылки — акцент темы.
        Text("SiaGlobe © 2026", bold: true);
        Link("Сайт: " + AppConfig.SiteUrl, AppConfig.SiteUrl);
        Text("Разработчик: Elena Me");
        Link(AppConfig.AuthorUrl, AppConfig.AuthorUrl);
        Text("Лицензия: MIT");
    }
    // ── панель окна ────────────────────────────────────────────────────────
    private void ConfigurePanel()
    {
        ChromeOptions.Title = AppConfig.ProgramName;
        _chromeTitle = AppConfig.ProgramName;
        ChromeOptions.Subtitle = "мини-редактор FBD";
        ChromeOptions.PanelHeight = 46;

        // Тема уже загружена в App; ui.json читает UiSettingsStore.
        if (!ThemeManager.IsInitialized)
        {
            ThemeManager.Initialize(System.IO.Path.Combine(AppContext.BaseDirectory, "web", "themes"));
        }
        ThemeManager.Apply(ThemeManager.Current.Id);
        UiSettingsStore.ApplyToWindow(this, UiSettingsStore.Current);
        ApplyKitLook(UiSettingsStore.Current);
        UiSettingsStore.Changed += OnUiSettingsChanged;
        ThemeManager.Changed += OnThemeChanged;
        _vm.SetZoom(1.0);

        // Панель кита собирается из своих слотов: название проекта — слева,
        // кнопки программы — справа. Так длинные названия проектов читаются
        // (обрезаются многоточием) и не уезжают в середину панели.
        ChromeOptions.SetButtons();

        // Левая часть панели: значок «S», название программы и плашка проекта.
        // Сетка с колонкой «*» — плашка сжимается вместе с окном и обрезает текст,
        // поэтому название программы и значок остаются на месте при любой ширине.
        var leftBar = new Grid
        {
            // Колонка «*» — чтобы имя программы ужималось многоточием на узком окне,
            // а не обрезалось по краю шапки посреди слова.
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Margin = new Avalonia.Thickness(6, 0, 0, 0)
        };

        var icon = new Border
        {
            Width = 24,
            Height = 24,
            CornerRadius = new Avalonia.CornerRadius(12),
            Background = ThemeManager.Br("ThAccentBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Avalonia.Thickness(0, 0, 8, 0),
            Child = new TextBlock
            {
                Text = "S",
                FontSize = 15,
                FontWeight = Avalonia.Media.FontWeight.Black,
                Foreground = ThemeManager.Br("ThLogoFgBrush"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        leftBar.Children.Add(icon);

        var programName = new TextBlock
        {
            Text = AppConfig.ProgramName,
            FontSize = 15,
            FontWeight = Avalonia.Media.FontWeight.Bold,
            Foreground = ThemeManager.Br("ThHeaderTextBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Avalonia.Thickness(0, 0, 10, 0),
            // На узком окне имя программы уступает кнопкам: обрезаем многоточием,
            // а не рвём слово на середине.
            TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis
        };
        // На уменьшенном окне длинное название аккуратно заканчивается многоточием,
        // чтобы не заезжать под правую группу кнопок (теперь окно можно ресайзить).
        programName.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis;
        _chromeTitleBlock = programName;
        Grid.SetColumn(programName, 1);
        leftBar.Children.Add(programName);
        HeaderLeft = leftBar;

        // Название проекта живёт на третьей панели, а не в шапке: в шапке оно
        // было кнопкой-плашкой и отнимало место у рабочих кнопок программы.

        // Кнопки программы — справа от названия, как было на панели кита.
        var rightBar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center
        };
        // Сначала сохранение, затем «Проекты»: кнопки файла стоят перед каталогом проектов.
        // У «Сохранить» — контурная иконка дискеты, у «Сохранить как» — квадратная кнопка
        // с дискетой и плюсом; подписи, подсказки и обработчики прежние.
        rightBar.Children.Add(PanelButton("Сохранить", "Сохранить (Ctrl+S)",
            () => PostJson("{\"type\":\"cmd:save\"}"), iconPath: PanelSaveIcon));
        var saveAs = PanelButton("Сохранить как", "Сохранить как (Ctrl+Shift+S)",
            () => PostJson("{\"type\":\"cmd:save-as\"}"), icon: true, iconPath: PanelSaveAsIcon);
        AutomationProperties.SetAutomationId(saveAs, "SaveAs");
        AutomationProperties.SetName(saveAs, "Сохранить как");
        rightBar.Children.Add(saveAs);
        _projectsButton = PanelButton("Проекты", "Список проектов (Ctrl+O) — нажмите ещё раз, чтобы закрыть", ToggleProjects, bold: true);
        rightBar.Children.Add(_projectsButton);
        // «Идея» — на виду: сюда приходят предложения по блокам и программе.
        _ideaButton = PanelButton("Идея", "Прислать идею (форма и лента) — нажмите ещё раз, чтобы закрыть", ToggleIdeas);
        rightBar.Children.Add(_ideaButton);
        // «Панель HMI» — про проект целиком, поэтому её место в шапке рядом
        // с сохранением, а не в рабочей полосе, где жмут сборку и порт.
        // Панель редактирует отдельная программа SiaPLC-HMI-Mini: здесь только
        // передаём ей проект, чтобы у одной работы была одна программа.
        var panelHmi = PanelButton("Панель HMI",
            "Открыть панель проекта в отдельной программе SiaPLC-HMI-Mini", OpenPanelEditor);
        rightBar.Children.Add(panelHmi);
        // «Пульт» — сразу справа от «Панель HMI»: открывает панель проекта на ПК.
        var pult = PanelButton("Пульт", "Пульт на ПК: панель проекта с симулятором устройства", OpenHmi);
        AutomationProperties.SetAutomationId(pult, "HmiPult");
        rightBar.Children.Add(pult);
        // Слева от шестерёнки: растянуть окно до низа монитора (поверх панели задач) и обратно.
        _bottomButton = PanelButton("\uE740", "Развернуть до низа монитора (поверх панели задач)",
            ToggleBottomEdge, icon: true);
        rightBar.Children.Add(_bottomButton);
        BuildLanguageSwitcher(rightBar);
        BuildThemePicker(rightBar);
        // «Доп. настройки» — слева от шестерёнки и без текста: значок ползунков.
        _formButton = CreateFormButton();
        rightBar.Children.Add(_formButton);
        _updateButton = PanelButton("Обновление", Loc.T("Запустить SiaUpdater"), StartManualSiaUpdater,
            icon: true, iconPath: PanelUpdateIcon);
        AutomationProperties.SetAutomationId(_updateButton, "Update");
        AutomationProperties.SetName(_updateButton, Loc.T("Обновление"));
        rightBar.Children.Add(_updateButton);
        rightBar.Children.Add(PanelButton("\uE713", "Настройки", ShowSettings, icon: true));
        // Справочник клавиш — строго слева от «?»: две соседние кнопки помощи.
        _hotkeysButton = CreateHotkeysButton();
        rightBar.Children.Add(_hotkeysButton);
        // «?» — вход в SiaPLC-Atlas: справка теперь живёт в локальном атласе,
        // а не в отдельном окне внутри программы. Открывается и клавишей F1.
        _helpButton = CreateHelpButton();
        rightBar.Children.Add(_helpButton);
        HeaderRight = rightBar;
        BuildChrome();
        BuildSecondaryBar();
        BuildThirdBar();
        ApplyPanelButtonStyle(_panelsNoText);
    }

    // ── язык интерфейса ────────────────────────────────────────────────────
    private static readonly Dictionary<string, Bitmap?> FlagCache = new();

    private void BuildLanguageSwitcher(StackPanel host)
    {
        foreach (var code in Loc.Codes)
        {
            var flag = LoadFlag(code);
            var content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                VerticalAlignment = VerticalAlignment.Center
            };
            if (flag is not null)
            {
                content.Children.Add(new Image
                {
                    Source = flag,
                    Width = 22,
                    Height = 15,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
            else
            {
                content.Children.Add(new TextBlock
                {
                    Text = ShortLanguage(code),
                    FontWeight = Avalonia.Media.FontWeight.Bold,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }

            var button = new Button
            {
                Content = content,
                MinWidth = 34,
                Height = 28,
                Padding = new Avalonia.Thickness(5, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Classes = { "panelbar" }
            };
            ToolTip.SetTip(button, NativeLanguage(code));
            button.Click += (_, _) => ChangeLanguage(code);
            host.Children.Add(button);
            _langButtons[code] = button;
        }
        RefreshLanguageButtons();
    }

    private void RefreshLanguageButtons()
    {
        foreach (var pair in _langButtons)
        {
            pair.Value.Classes.Set("active", pair.Key == Loc.Language);
        }
    }

    // ── тема оформления: выбор из списка (Стандарт №2) ─────────────────────
    /// <summary>Выпадающий список тем: LUMA-1, VECTRA-9, KIBER-7, QUBIT-11 (а не ряд кнопок).</summary>
    private void BuildThemePicker(StackPanel host)
    {
        var names = ThemeManager.Themes.Select(t => t.DisplayName).ToList();
        _themeBox = new ComboBox
        {
            MinWidth = 126,
            MaxWidth = 148,
            Height = 30,
            FontSize = 13,
            Classes = { "tool" },
            ItemsSource = names,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
        };
        _themeBox.SelectionChanged += (_, _) =>
        {
            if (_suppressThemeEvent || _themeBox is null) return;
            int index = _themeBox.SelectedIndex;
            if (index < 0 || index >= ThemeManager.Themes.Count) return;
            SetAppTheme(ThemeManager.Themes[index].Id);
        };
        ToolTip.SetTip(_themeBox, "Тема оформления");
        AutomationProperties.SetAutomationId(_themeBox, "ThemePicker");
        AutomationProperties.SetName(_themeBox, "Тема");
        host.Children.Add(_themeBox);
        RefreshThemePicker();
    }

    private void RefreshThemePicker()
    {
        if (_themeBox is null) return;
        _suppressThemeEvent = true;
        try
        {
            var theme = ThemeManager.Current;
            _themeBox.SelectedIndex = Math.Max(0, ThemeManager.Themes.ToList().FindIndex(t => t.Id == theme.Id));
        }
        finally
        {
            _suppressThemeEvent = false;
        }
    }

    private void SetAppTheme(string id)
    {
        ThemeSpec? target = ThemeManager.Find(id);
        if (target is null) return;
        if (target.Id.Equals(ThemeManager.Current.Id, StringComparison.OrdinalIgnoreCase))
        {
            RefreshThemePicker();
            return;
        }
        ThemeManager.Apply(target.Id, persist: true);
        SessionLog.System("тема: " + target.DisplayName);
    }

    private void OnUiSettingsChanged() => Dispatcher.UIThread.Post(() =>
    {
        ApplyKitLook(UiSettingsStore.Current);
        RefreshHelpButtonMode();
        SendWireHitToleranceToWeb();
        SendFitExtraZoomToWeb();
        if (!UiSettingsStore.Current.UseLocalAtlas)
        {
            _atlasNoticeWindow?.Close();
        }
    });

    private void OnThemeChanged() => Dispatcher.UIThread.Post(() =>
    {
        try
        {
            UiSettingsStore.ApplyToWindow(this, UiSettingsStore.Current);
            ApplyKitLook(UiSettingsStore.Current);
            RefreshThemePicker();
            RefreshThemeDecorations();
            SendThemeToWeb();
        }
        catch (Exception ex)
        {
            Log.Write("тема окна: " + ex.Message);
        }
    });

    /// <summary>Обновить кисти, которые выставлены кодом локально (не DynamicResource).</summary>
    private void RefreshThemeDecorations()
    {
        if (_chromeTitleBlock is not null)
        {
            _chromeTitleBlock.Foreground = ThemeManager.Br("ThHeaderTextBrush");
        }
        RefreshLanguageButtons();
        RefreshHelpButtonMode();
        ApplyLogState();
        ApplyFormState();
        ApplyHelpState();
        _serialUiMode = string.Empty;
        UpdateSerialUiState();
        PaintBackgroundSwatch();
        BuildFooter();
    }

    private void SendThemeToWeb()
    {
        if (!_pageReady) return;
        PostJson("{\"type\":\"cmd:theme\",\"id\":" + JsonSerializer.Serialize(ThemeManager.Current.Id) + "}");
    }

    private void ChangeLanguage(string code)
    {
        if (string.IsNullOrWhiteSpace(code) || code == Loc.Language) return;
        Loc.SetLanguage(AppContext.BaseDirectory, code);

        // Переводим все открытые окна сразу: главное, форма, журнал, кит «Настройки»,
        // диалоги. Новое окно подключится само через UiLocalizer.Attach.
        UiLocalizer.ReapplyAll();
        UpdateMonitorGlyph();
        _vm.RefreshLanguageFooter();
        RefreshLanguageButtons();
        if (_hotkeysButton is not null)
        {
            AutomationProperties.SetName(_hotkeysButton, Loc.T("Горячие клавиши"));
        }
        PostJson("{\"type\":\"cmd:language\",\"code\":\"" + code + "\"}");
        try
        {
            var blocks = PaletteService.Load(AppContext.BaseDirectory);
            PostJson("{\"type\":\"palette\",\"blocks\":" + JsonSerializer.Serialize(blocks) + "}");
        }
        catch
        {
            // палитра не переслалась — останется прежняя; язык уже применён
        }
    }

    private static string NativeLanguage(string code) => code switch
    {
        "en" => "English",
        "zh" => "中文",
        _ => "Русский"
    };

    private static string ShortLanguage(string code) => code switch
    {
        "en" => "EN",
        "zh" => "中文",
        _ => "RU"
    };

    private static Bitmap? LoadFlag(string code)
    {
        if (FlagCache.TryGetValue(code, out var cached)) return cached;
        Bitmap? bitmap = null;
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "web", "flags", code + ".png");
            if (File.Exists(path)) bitmap = new Bitmap(path);
        }
        catch
        {
            // без картинки останется только код языка
        }
        FlagCache[code] = bitmap;
        return bitmap;
    }

    // Контуры значков — по Стандарту №1 (сетка 24×24, штрих 1.75, круглые концы),
    // как в наборе SiaButtonKit.Icons: шрифтовые глифы не дублируем.
    private const string PanelSaveIcon =
        "M5 3h9l6 6v11a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1z " +
        "M7 3v5h7V3 M7 21v-7h10v7";

    private const string PanelSaveAsIcon =
        "M4 5h8l5 5v9a1 1 0 0 1-1 1H4a1 1 0 0 1-1-1V6a1 1 0 0 1 1-1z " +
        "M6 5v4h5V5 M6 20v-5h8v5 M19 3v6 M16 6h6";

    // Стандарт №1, вариант 01: круг с одной стрелкой — иконка обновления.
    private const string PanelUpdateIcon = "M21 12a9 9 0 1 1-2.64-6.36L21 8 M21 3v5h-5";

    /// <summary>Кнопка панели кита: белый текст, мягкая подложка при наведении.</summary>
    private static Button PanelButton(string caption, string tip, Action click, bool bold = false, bool icon = false,
        string? iconPath = null)
    {
        var button = new Button
        {
            MinHeight = 32,
            Padding = new Avalonia.Thickness(12, 0),
            VerticalAlignment = VerticalAlignment.Center,
            FontWeight = bold ? Avalonia.Media.FontWeight.Bold : Avalonia.Media.FontWeight.SemiBold,
            Classes = { "panelbar" }
        };

        if (iconPath is not null)
        {
            var glyph = PanelIcon(iconPath);
            glyph.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty,
                button.GetObservable(TemplatedControl.ForegroundProperty));
            button.Content = icon
                ? glyph
                : new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 7,
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        glyph,
                        new TextBlock
                        {
                            Text = caption,
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    }
                };
        }
        else
        {
            button.Content = caption;
        }

        if (icon)
        {
            if (iconPath is null)
            {
                button.FontFamily = new Avalonia.Media.FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets, Segoe UI Symbol");
                button.FontSize = 17;
            }
            button.Padding = new Avalonia.Thickness(0);
            button.MinWidth = 34;
        }

        ToolTip.SetTip(button, tip);
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>Контурный значок панели по сетке Стандарта №1 (24×24, штрих 1.75).</summary>
    private static Control PanelIcon(string pathData) => new Avalonia.Controls.Shapes.Path
    {
        Data = Avalonia.Media.Geometry.Parse(pathData),
        Width = 18,
        Height = 18,
        Stretch = Avalonia.Media.Stretch.Uniform,
        StrokeThickness = 1.75,
        StrokeLineCap = Avalonia.Media.PenLineCap.Round,
        StrokeJoin = Avalonia.Media.PenLineJoin.Round,
        VerticalAlignment = VerticalAlignment.Center
    };
    // ── вторая панель: то, что не помещается на панели кита ────────────────
    private void BuildSecondaryBar()
    {
        var host = ToolBarHost;
        if (host is null)
        {
            return;
        }

        // «Блоки», «Свойства» и «Вписать» живут на третьей панели, под этой:
        // там вид схемы, а здесь — работа с проектом, портом и сборкой.
        _undoButton = ToolButton("↶", "Отменить действие (Ctrl+Z)", () => PostJson("{\"type\":\"cmd:undo\"}"));
        _undoButton.IsEnabled = false;
        host.Children.Add(_undoButton);
        _redoButton = ToolButton("↷", "Опять вернуть (Ctrl+Y / Ctrl+Shift+Z)", () => PostJson("{\"type\":\"cmd:redo\"}"));
        _redoButton.IsEnabled = false;
        host.Children.Add(_redoButton);

        // «Снимок» на рабочей полосе — снимок всего окна программы и путь к файлу.
        host.Children.Add(ToolButton("📷", "Снимок программы в папку проекта",
            () => _ = SaveProgramShotWithNoticeAsync("кнопка")));

        // Рядом с камерой — отдельная съёмка FBD. Только холст схемы, без панелей окна:
        // свежий файл из папки «Скриншот FBD» диспетчер проектов показывает вторым превью.
        var shotFbdQuick = ToolButton("▦",
            "Скриншот FBD — только холст схемы в папку проекта «Скриншот FBD»",
            () => _ = SaveFbdShotAsync("кнопка Скриншот FBD на главной форме"));
        AutomationProperties.SetAutomationId(shotFbdQuick, "FbdShotQuick");
        AutomationProperties.SetName(shotFbdQuick, "Скриншот FBD");
        host.Children.Add(shotFbdQuick);

        // Подписи типов и выбор страницы — сразу справа от левой группы (после
        // «Скриншот FBD»), через стандартный разделитель. Центральная колонка
        // больше не держит их посреди панели: свободное место уходит вправо.
        host.Children.Add(ToolSeparator());
        host.Children.Add(BuildPortTypeModeSwitch());
        // Спецификация — перед переключателем страниц: компактная контурная
        // иконка таблицы, без подписи, подсказка переводится UiLocalizer.
        var specButton = ToolIconButton(
            "Спецификация блоков схемы: таблица, фильтр, экспорт XLSX и TXT",
            SpecificationIconGeometry,
            () => PostJson("{\"type\":\"cmd:specification\"}"),
            glyphSize: 24);
        AutomationProperties.SetAutomationId(specButton, "BlockSpecification");
        AutomationProperties.SetName(specButton, Loc.T("Спецификация блоков схемы"));
        host.Children.Add(specButton);
        _pageButton = ToolButton("Страница 1 ▾", "Страницы схемы: выбрать, создать, переименовать или перенести выбранные блоки",
            () => PostJson("{\"type\":\"cmd:pages-panel\"}"));
        AutomationProperties.SetAutomationId(_pageButton, "PagesSwitch");
        host.Children.Add(_pageButton);

        // С «Вписать» и до «Симуляции» — правая группа: прижата к правому краю панели.
        var right = ToolBarHostRight ?? host;

        // «Вписать» — компактная контурная иконка по Стандарту №1 (как «Вписать по ширине»
        // в SiaDeskClient): вертикальные стенки, стрелки в обе стороны и центральная линия.
        var fit = ToolIconButton("Вписать схему в окно (F4)", FitIconGeometry,
            () => PostJson("{\"type\":\"cmd:fit\"}"));
        fit.Classes.Add("accent-tool");
        AutomationProperties.SetAutomationId(fit, "FitCanvas");
        AutomationProperties.SetName(fit, "Вписать схему в окно");
        right.Children.Add(fit);

        // Тонкий разделитель между «Вписать» и группой журнала/прошивки.
        right.Children.Add(ToolSeparator());

        // «Лог» — журнал раскрывается под полосой сообщений.
        _logButton = CreateLogButton();
        right.Children.Add(_logButton);

        right.Children.Add(ToolSeparator());

        // «Панель HMI» уехала в шапку программы: это настройка проекта целиком.

        right.Children.Add(ToolLabel("Порт"));

        _portBox = new ComboBox
        {
            // Ровно под COM125: текст + стрелка + отступы, без пустой ширины.
            MinWidth = 104,
            MaxWidth = 104,
            Classes = { "tool" },
            PlaceholderText = "порт не выбран"
        };
        ToolTip.SetTip(_portBox, "COM-порт для прошивки и Serial-монитора");
        _portBox.SelectionChanged += (_, _) =>
        {
            if (_suppressPortEvent)
            {
                return;
            }

            SelectSerialPort((_portBox?.SelectedItem as SerialPortInfo)?.PortName);
        };
        right.Children.Add(_portBox);
        AutomationProperties.SetAutomationId(_portBox, "Port");

        var refreshPorts = ToolButton("⟳", "Обновить список COM-портов", () => RefreshPorts(initial: false));
        AutomationProperties.SetAutomationId(refreshPorts, "PortRefresh");
        right.Children.Add(refreshPorts);

        _serialStateDot = new Avalonia.Controls.Shapes.Ellipse
        {
            Width = 9,
            Height = 9,
            Fill = ThemeManager.Br("ThMutedBrush"),
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
        };
        _serialStateBadge = new Border
        {
            Padding = new Avalonia.Thickness(4),
            Background = Avalonia.Media.Brushes.Transparent,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Child = _serialStateDot
        };
        ToolTip.SetTip(_serialStateBadge, "COM-порт свободен");
        AutomationProperties.SetAutomationId(_serialStateBadge, "SerialStateDot");
        right.Children.Add(_serialStateBadge);

        right.Children.Add(ToolSeparator());

        // «Сборка» — нейтральная кнопка: только компиляция и проверка ошибок.
        // Плата не нужна, поэтому кнопка работает всегда и никогда не меняет текст.
        _buildButton = ToolButton("Сборка", "Собрать схему и проверить ошибки (плата не нужна)",
            () => PostJson("{\"type\":\"cmd:build\",\"port\":\"\"}"));
        right.Children.Add(_buildButton);
        AutomationProperties.SetAutomationId(_buildButton, "Build");

        // «Прошить» — главная синяя кнопка: собрать и залить в выбранную плату.
        // Порт не выбран — кнопка остаётся на месте, но приглушена и объясняет, чего ждёт.
        _flashButton = ToolButton("Прошить", "Собрать и залить прошивку в выбранную плату",
            () => PostJson("{\"type\":\"cmd:build\",\"port\":" + JsonSerializer.Serialize(_vm.SelectedPort ?? string.Empty) + "}"),
            "primary");
        right.Children.Add(_flashButton);
        AutomationProperties.SetAutomationId(_flashButton, "Flash");

        // PlatformIO: где лежит и куда ставить — переехало в «Доп. настройки»:
        // это настройка, а не ежедневная кнопка рядом со сборкой.

        // Симуляция схемы: крупная плеерная иконка ▶ / ■ без текста, подсказка — в tooltip.
        _monitorToggle = ToolToggle(string.Empty, false, MonitorHint(false), ToggleMonitor);
        _monitorToggle.MinWidth = 40;
        _monitorToggle.Padding = new Thickness(0);
        _monitorToggle.HorizontalContentAlignment = HorizontalAlignment.Center;
        _monitorToggle.VerticalContentAlignment = VerticalAlignment.Center;
        _monitorToggle.IsCheckedChanged += (_, _) => UpdateMonitorGlyph();
        AutomationProperties.SetAutomationId(_monitorToggle, "Simulation");
        AutomationProperties.SetName(_monitorToggle, "Симуляция схемы");
        _monitorToggle.PointerEntered += (_, _) =>
            _vm.ShowFlash(MonitorHint(_monitorToggle?.IsChecked == true));
        UpdateMonitorGlyph();
        right.Children.Add(_monitorToggle);

        // Статус рядом с кнопкой: подключение, IP и число сигналов либо ошибка связи.
        // Это IP платы, а не выбранный COM-порт.
        _monitorStatus = new TextBlock
        {
            Text = string.Empty,
            IsVisible = false,
            MaxWidth = 230,
            TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Classes = { "monitor-status" }
        };
        right.Children.Add(_monitorStatus);

        BuildForm();

        // Бейдж цели сборки у правого края: пересчитываем видимость при изменении
        // ширины панели (свернули панели, развернули окно, сменили масштаб).
        AutomationProperties.SetAutomationId(TargetBadge, "TargetBadge");
        SecondaryBar.SizeChanged += (_, _) => LayoutTargetBadge();
        UpdateTargetBadge();
    }

    /// <summary>
    /// Переключатель «Понятно / Код» для типов контактов на карточках блоков.
    /// Меняет только подписи в web-редакторе; типы в паспортах и .tpl-кодогенерации
    /// остаются машинными. Выбор хранится в config.json → port_type_mode.
    /// </summary>
    private Control BuildPortTypeModeSwitch()
    {
        _plainTypeModeToggle = TypeModeOption("Да/Нет", "plain", "PortTypePlain",
            "Понятные подписи типов: Да/Нет, Целое, Дробное, Строка",
            "Да/Нет");
        _codeTypeModeToggle = TypeModeOption("bool", "code", "PortTypeCode",
            "Машинные типы как в паспортах: bool, int, real, string",
            "bool");

        var current = AppConfig.NormalizePortTypeMode(AppConfig.PortTypeMode);
        _suppressTypeModeEvent = true;
        _plainTypeModeToggle.IsChecked = current == "plain";
        _codeTypeModeToggle.IsChecked = current == "code";
        _suppressTypeModeEvent = false;

        var stack = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Spacing = 1,
            Children = { _plainTypeModeToggle, _codeTypeModeToggle }
        };
        var box = new Border
        {
            Classes = { "ptype-switch" },
            Child = stack
        };
        ToolTip.SetTip(box, "Подписи типов контактов: Да/Нет, Целое, Дробное, Строка ↔ bool, int, real, string. Переключение меняет только подписи на карточках.");
        AutomationProperties.SetAutomationId(box, "PortTypeSwitch");
        return box;
    }

    /// <summary>
    /// Кнопка активного листа рядом с «Понятно | Код». Название и счётчик
    /// приходят из web-слоя: страницы — UI-метаданные схемы, не логика.
    /// </summary>
    private void UpdateActivePageButton(string name, string comment, int count, int index)
    {
        if (_pageButton is null)
        {
            return;
        }

        var full = string.IsNullOrWhiteSpace(name) ? "Страница 1" : name.Trim();
        var shown = full.Length > 28 ? full[..27] + "…" : full;
        _pageButton.Content = shown + " ▾";
        var total = Math.Max(1, count);
        var ordinal = Math.Max(1, Math.Min(index, total));
        var tip = "Страница " + ordinal + " из " + total;
        if (!string.IsNullOrWhiteSpace(comment))
        {
            tip += " — " + comment.Trim();
        }

        ToolTip.SetTip(_pageButton, tip);
    }

    private ToggleButton TypeModeOption(string text, string mode, string automationId, string tip, string name)
    {
        var toggle = new ToggleButton
        {
            Content = text,
            Classes = { "ptype-option" }
        };
        AutomationProperties.SetAutomationId(toggle, automationId);
        AutomationProperties.SetName(toggle, name);
        ToolTip.SetTip(toggle, tip);
        toggle.IsCheckedChanged += (_, _) =>
        {
            if (_suppressTypeModeEvent)
            {
                return;
            }

            if (toggle.IsChecked == true)
            {
                SetPortTypeMode(mode, persist: true);
            }
            else
            {
                // Второй щелчок по уже выбранной половине не оставляет переключатель
                // без выбора: возвращаем галочку на место.
                _suppressTypeModeEvent = true;
                toggle.IsChecked = true;
                _suppressTypeModeEvent = false;
            }
        };
        return toggle;
    }

    private void SetPortTypeMode(string mode, bool persist)
    {
        var normalized = AppConfig.NormalizePortTypeMode(mode);
        _suppressTypeModeEvent = true;
        if (_plainTypeModeToggle is not null)
        {
            _plainTypeModeToggle.IsChecked = normalized == "plain";
        }

        if (_codeTypeModeToggle is not null)
        {
            _codeTypeModeToggle.IsChecked = normalized == "code";
        }

        _suppressTypeModeEvent = false;
        if (persist)
        {
            AppConfig.SavePortTypeMode(normalized);
        }

        SendPortTypeModeToWeb();
    }

    private void SendPortTypeModeToWeb()
    {
        if (!_pageReady)
        {
            return;
        }

        PostJson("{\"type\":\"cmd:port-type-mode\",\"mode\":\"" +
                 AppConfig.NormalizePortTypeMode(AppConfig.PortTypeMode) + "\"}");
    }

    /// <summary>Допуск невидимой зоны захвата проводов на холсте, px в каждую сторону.</summary>
    private void SendWireHitToleranceToWeb()
    {
        if (!_pageReady)
        {
            return;
        }

        int tolerance = Math.Clamp(UiSettingsStore.Current.WireHitTolerance,
            UiSettings.WireHitToleranceMin, UiSettings.WireHitToleranceMax);
        PostJson("{\"type\":\"cmd:wire-hit\",\"tolerance\":" + tolerance + "}");
    }

    /// <summary>Дополнительный зум после «Вписать», проценты от базового масштаба.</summary>
    private void SendFitExtraZoomToWeb()
    {
        if (!_pageReady)
        {
            return;
        }

        int percent = Math.Clamp(UiSettingsStore.Current.FitExtraZoomPercent,
            UiSettings.FitExtraZoomMin, UiSettings.FitExtraZoomMax);
        PostJson("{\"type\":\"cmd:fit-extra-zoom\",\"percent\":" + percent + "}");
    }


    /// <summary>
    /// Чистим дисковый кэш WebView2: файлы холста обновляются вместе с программой,
    /// а браузер иначе держит старую копию и правки не видны до ручного сброса.
    /// </summary>
    private static void ClearWebViewCache()
    {
        try
        {
            var root = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SiaPLC", "WebView2", "EBWebView", "Default");
            foreach (var name in new[] { "Cache", "Code Cache", "GPUCache", "Service Worker" })
            {
                var dir = Path.Combine(root, name);
                if (Directory.Exists(dir))
                {
                    Directory.Delete(dir, true);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Write("кэш WebView2 не очищен: " + ex.Message);
        }
    }

    /// <summary>
    /// «Блоки» и «Свойства»: иконка сайдбара видна всегда, подпись — по выбору.
    /// Режим «Панели без текста» только прячет подписи, tooltip остаётся у кнопки.
    /// </summary>
    private void ApplyPanelButtonStyle(bool hideText)
    {
        if (_leftToggleText is not null)
        {
            _leftToggleText.IsVisible = !hideText;
        }

        if (_rightToggleText is not null)
        {
            _rightToggleText.IsVisible = !hideText;
        }
    }

    /// <summary>
    /// Третья панель — вид схемы: палитра блоков, свойства и «Вписать». Стоит
    /// сразу под второй панелью тонкой полосой, потому что эти кнопки жмут часто,
    /// и прятать их в форму «Доп. настройки» было бы неудобно.
    /// </summary>
    private void BuildThirdBar()    {
        var host = MiniBarHost;
        if (host is null)
        {
            return;
        }

        _leftToggle = PanelToggle("Блоки", true, !_panels.left, "Показать/скрыть палитру блоков (F2)",
            on => SendPanelState("left", !on), out _leftToggleText);
        AutomationProperties.SetAutomationId(_leftToggle, "PanelBlocks");
        _rightToggle = PanelToggle("Свойства", false, !_panels.right, "Показать/скрыть панель свойств (F3)",
            on => SendPanelState("right", !on), out _rightToggleText);
        AutomationProperties.SetAutomationId(_rightToggle, "PanelProps");
        // «Блоки» — в верхнюю панель, левее кнопки отмены (↶);
        // «Свойства» — справа от названия платы (бейджа цели сборки).
        ToolBarHost?.Children.Insert(0, _leftToggle);
        PropertiesHost?.Children.Add(_rightToggle);

        // Название проекта — текстовое поле, а не кнопка: клик ничего не открывает.
        // Enter записывает новое имя в настройки проекта, Esc возвращает прежнее.
        if (ProjectNameBox is not null)
        {
            AutomationProperties.SetAutomationId(ProjectNameBox, "ProjectName");
            AutomationProperties.SetName(ProjectNameBox, "Название проекта");
            ProjectNameBox.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    RenameProject();
                }
                else if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    ProjectNameBox.Text = _projects.CurrentProjectLabel;
                    ProjectNameBox.ClearSelection();
                    MiniBar?.Focus();
                }
            };

            // Ушли из поля — возвращаем настоящее имя: недопечатанное не должно
            // висеть в панели как «почти проект».
            ProjectNameBox.LostFocus += (_, _) =>
            {
                if (!ProjectNameBox.IsFocused)
                {
                    ProjectNameBox.Text = _projects.CurrentProjectLabel;
                }
            };
        }

        AutomationProperties.SetAutomationId(MiniBar, "ViewBar");
    }

    /// <summary>
    /// Переименование проекта из поля на третьей панели. Меняется только
    /// заголовок в settings.json: папка проекта остаётся на месте, иначе
    /// поехали бы снимки, панель устройства и путь последнего проекта.
    /// </summary>
    private void RenameProject()
    {
        if (ProjectNameBox is null)
        {
            return;
        }

        var wanted = (ProjectNameBox.Text ?? string.Empty).Trim();
        var current = _projects.CurrentProjectLabel;

        if (current == "проект не открыт")
        {
            _vm.ShowFlash("проект не открыт: переименовывать нечего");
            ProjectNameBox.Text = string.Empty;
            return;
        }

        if (wanted.Length == 0)
        {
            ProjectNameBox.Text = current;
            _vm.ShowFlash("пустое имя не сохраняю — оставила прежнее");
            return;
        }

        if (wanted == current)
        {
            ProjectNameBox.Text = current;
            return;
        }

        if (!_projects.SaveTitle(wanted))
        {
            ProjectNameBox.Text = current;
            _vm.ShowFlash("не удалось переименовать проект: смотрите журнал");
            return;
        }

        UpdateBadge();
        ProjectNameBox.Text = wanted;
        _vm.ShowFlash("проект переименован: " + wanted);
        Log.Write("проект переименован: " + wanted);
    }

    /// <summary>Подсказка для полосы сообщений: что делает кнопка симуляции сейчас.</summary>
    private static string MonitorHint(bool running) => running
        ? Loc.T("Остановить симуляцию · Ctrl+M")
        : Loc.T("Запустить симуляцию · Ctrl+M");

    /// <summary>
    /// Переключение режима «Симуляция». Человек проходит два барьера безопасности
    /// (силовая линия обесточена, повторное подтверждение), затем флаг simActive
    /// поднимается на самой плате. Остановка — сразу, без переспросов.
    /// </summary>
    private async void ToggleMonitor(bool on)
    {
        if (!_pageReady)
        {
            SetMonitorCheckedSilently(false);
            _vm.ShowFlash("симуляция: дождитесь загрузки страницы");
            return;
        }

        if (on)
        {
            var first = await SimulationDialog.AskAsync(this,
                "Симуляция",
                "Симуляция запускается только на обесточенной силовой линии.\n\n" +
                "Насосы, ТЭНы, клапаны и приводы физически отключены от питания?",
                confirmText: "Обесточено, дальше");
            if (!first.Ok)
            {
                SetMonitorCheckedSilently(false);
                _vm.ShowFlash("симуляция отменена");
                return;
            }

            var second = await SimulationDialog.AskAsync(this,
                "Симуляция",
                "Подтвердите ещё раз: включить режим симуляции?\n\n" +
                "Плата продолжит работать, но на экранах появится прозрачность схемы.",
                confirmText: "Включить симуляцию");
            if (!second.Ok)
            {
                SetMonitorCheckedSilently(false);
                _vm.ShowFlash("симуляция отменена");
                return;
            }

            var result = await SendSimulationAsync(true, string.Empty);
            if (!result.Ok && result.PinRequired)
            {
                var pin = await SimulationDialog.AskAsync(this,
                    "ПИН-код симуляции",
                    "В проекте задан ПИН-код. Введите его, чтобы включить симуляцию.",
                    askPin: true,
                    confirmText: "Включить");
                if (!pin.Ok || pin.Pin.Length == 0)
                {
                    SetMonitorCheckedSilently(false);
                    _vm.ShowFlash("симуляция отменена");
                    return;
                }

                result = await SendSimulationAsync(true, pin.Pin);
            }

            if (!result.Ok)
            {
                SetMonitorCheckedSilently(false);
                _vm.ShowFlash("симуляция: плата не ответила" + (result.PinRequired ? " (нужен ПИН)" : string.Empty),
                    MainViewModel.MessageKind.Error);
                return;
            }
        }
        else
        {
            await SendSimulationAsync(false, string.Empty);
        }

        PostJson("{\"type\":\"cmd:monitor\",\"on\":" + (on ? "true" : "false") + "}");
        _vm.ShowFlash(on ? "симуляция: плата в режиме симуляции" : "симуляция остановлена");
        if (!on)
        {
            SetMonitorStatus("off", string.Empty, 0, string.Empty);
        }
        else
        {
            SetMonitorStatus("connecting", string.Empty, 0, string.Empty);
        }

        UpdateSimulationBadge(on);
    }

    private void SetMonitorCheckedSilently(bool value)
    {
        if (_monitorToggle is null)
        {
            return;
        }

        _suppressUi = true;
        _monitorToggle.IsChecked = value;
        _suppressUi = false;
        UpdateSimulationBadge(value);
    }

    /// <summary>Симуляция идёт — метка в строке состояния под панелью кнопок.</summary>
    private void UpdateSimulationBadge(bool on)
    {
        if (SimBadge is not null)
        {
            SimBadge.IsVisible = on;
        }
    }

    /// <summary>
    /// Полный путь к файлу проекта — в информационную строку над статус-баром.
    /// Длинный путь обрезается многоточием, полный лежит во всплывающей подсказке.
    /// </summary>
    private void UpdateProjectPath()
    {
        if (ProjectPathText is null)
        {
            return;
        }

        var path = _projects.CurrentProjectPath ?? string.Empty;
        ProjectPathText.Text = path;
        ToolTip.SetTip(ProjectPathText, path.Length == 0 ? "Проект не открыт" : path);
    }

    private async Task<(bool Ok, bool PinRequired, string Body)> SendSimulationAsync(bool on, string pin)
    {
        if (_board is null)
        {
            return (false, false, string.Empty);
        }

        var body = JsonSerializer.Serialize(new { on, source = "human", pin });
        var response = await Task.Run(() => _board.Handle("POST", "/api/board/simulation", string.Empty, body));
        if (response is null)
        {
            return (false, false, string.Empty);
        }

        var text = Encoding.UTF8.GetString(response.Body);
        var ok = response.Status == 200 && text.Contains("\"ok\":true", StringComparison.OrdinalIgnoreCase);
        var pinRequired = text.Contains("\"error\":\"pin\"", StringComparison.OrdinalIgnoreCase);
        return (ok, pinRequired, text);
    }

    /// <summary>
    /// После ready: если пользователь щёлкал монитор во время загрузки, применяем его
    /// выбор; иначе оставляем монитор выключенным — страница после перезагрузки его
    /// не держит, и кнопка не должна врать.
    /// </summary>
    private void ApplyMonitorAfterReady()
    {
        var pending = _monitorPending;
        _monitorPending = null;
        if (_monitorToggle is null)
        {
            return;
        }

        if (pending is null)
        {
            if (_monitorToggle.IsChecked == true)
            {
                _suppressUi = true;
                _monitorToggle.IsChecked = false;
                _suppressUi = false;
            }

            SetMonitorStatus("off", string.Empty, 0, string.Empty);
            return;
        }

        _suppressUi = true;
        _monitorToggle.IsChecked = pending.Value;
        _suppressUi = false;

        if (pending.Value)
        {
            PostJson("{\"type\":\"cmd:monitor\",\"on\":true}");
            SetMonitorStatus("connecting", string.Empty, 0, string.Empty);
            _vm.ShowFlash("монитор: включён, как вы просили до загрузки страницы");
        }
        else
        {
            SetMonitorStatus("off", string.Empty, 0, string.Empty);
        }
    }

    /// <summary>
    /// Статус монитора в панели команд. Состояния: off, connecting, live, error.
    /// Живое состояние — зелёным, ошибка — красным, ожидание — серым.
    /// </summary>
    private void SetMonitorStatus(string state, string host, int count, string text)
    {
        if (_monitorStatus is null)
        {
            return;
        }

        string message;
        string hint;
        Avalonia.Media.IBrush brush;
        switch (state)
        {
            case "live":
                // Коротко, чтобы влезало в панель на узком окне: IP и число сигналов.
                // Полная фраза — в подсказке при наведении.
                message = host.Length > 0 ? host + " · " + count : count + " сигналов";
                hint = (host.Length > 0 ? host + " · " : string.Empty) + count + " сигналов платы";
                brush = ThemeManager.Br("ThGreenBrush");
                break;
            case "connecting":
                message = "подключение…";
                hint = "монитор: подключаюсь к плате";
                brush = ThemeManager.Br("ThMutedBrush");
                break;
            case "error":
                message = text.Length > 0 ? text : "нет связи с платой";
                hint = message;
                brush = ThemeManager.Br("ThAlarmBrush");
                break;
            default:
                message = string.Empty;
                hint = string.Empty;
                brush = ThemeManager.Br("ThMutedBrush");
                break;
        }

        _monitorStatus.Text = message;
        _monitorStatus.IsVisible = message.Length > 0;
        _monitorStatus.Foreground = brush;
        ToolTip.SetTip(_monitorStatus, hint);

        // Статус монитора меняет ширину панели команд — бейдж цели пересчитываем.
        LayoutTargetBadge();
    }

    private static TextBlock ToolLabel(string text) => new()
    {
        Text = text,
        Classes = { "toolbar-label" },
        VerticalAlignment = VerticalAlignment.Center
    };

    private static Control ToolSeparator() => new Border
    {
        Width = 1,
        Height = 22,
        Margin = new Avalonia.Thickness(4, 0),
            Background = ThemeManager.Br("ThLineBrush"),
        VerticalAlignment = VerticalAlignment.Center
    };

    // Контурные значки тулбара по Стандарту №1: сетка 24×24, штрих 1.75, круглые концы.
    private const string FitIconGeometry =
        "M2,4 L2,20 M22,4 L22,20 M17,8 L21,12 L17,16 M7,8 L3,12 L7,16 M3,12 L21,12";
    private const string SpecificationIconGeometry =
        "M3 5 H21 V19 H3 Z M3 9 H21 M9 5 V19 M15 5 V19";
    // Клавиатура: контур корпуса, два ряда клавиш и длинный пробел.
    private const string HotkeysIconGeometry =
        "M4 4 H20 C21.1 4 22 4.9 22 6 V18 C22 19.1 21.1 20 20 20 H4 C2.9 20 2 19.1 2 18 V6 C2 4.9 2.9 4 4 4 Z " +
        "M6 8 H6.01 M10 8 H10.01 M14 8 H14.01 M18 8 H18.01 " +
        "M8 12 H8.01 M12 12 H12.01 M16 12 H16.01 M7 16 H17";
    private const string PlayIconGeometry = "M8 5 L19 12 L8 19 Z";
    private const string StopIconGeometry = "M7 7 H17 V17 H7 Z";

    private static Button ToolButton(string text, string tip, Action click, string? extraClass = null)
    {
        var button = new Button { Content = text, Classes = { "tool" } };
        if (!string.IsNullOrEmpty(extraClass))
        {
            button.Classes.Add(extraClass);
        }

        ToolTip.SetTip(button, tip);
        button.Click += (_, _) => click();
        return button;
    }

    private static Button ToolIconButton(string tip, string geometry, Action click, bool filled = false, double glyphSize = 18)
    {
        var glyph = new Avalonia.Controls.Shapes.Path
        {
            Data = Avalonia.Media.Geometry.Parse(geometry),
            Width = glyphSize,
            Height = glyphSize,
            Stretch = Avalonia.Media.Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (!filled)
        {
            glyph.StrokeThickness = 1.75;
            glyph.StrokeLineCap = Avalonia.Media.PenLineCap.Round;
            glyph.StrokeJoin = Avalonia.Media.PenLineJoin.Round;
        }

        var button = new Button
        {
            Content = glyph,
            Classes = { "tool" },
            MinWidth = 38,
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        if (filled)
            glyph.Bind(Avalonia.Controls.Shapes.Shape.FillProperty,
                button.GetObservable(TemplatedControl.ForegroundProperty));
        else
            glyph.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty,
                button.GetObservable(TemplatedControl.ForegroundProperty));
        ToolTip.SetTip(button, tip);
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>Плеерная иконка симуляции: ▶ запуск, ■ стоп; подсказка меняется вместе с ней.</summary>
    private void UpdateMonitorGlyph()
    {
        if (_monitorToggle is null)
        {
            return;
        }

        bool running = _monitorToggle.IsChecked == true;
        var glyph = new Avalonia.Controls.Shapes.Path
        {
            Data = Avalonia.Media.Geometry.Parse(running ? StopIconGeometry : PlayIconGeometry),
            Width = running ? 16 : 20,
            Height = running ? 16 : 20,
            Stretch = Avalonia.Media.Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            // Треугольник ▶ оптически сдвигаем на 1 px влево, чтобы его остриё
            // не казалось прижатым к правому краю кнопки. Квадрат ■ — по центру.
            RenderTransform = new Avalonia.Media.TranslateTransform(running ? 0 : -1, 0)
        };
        glyph.Bind(Avalonia.Controls.Shapes.Shape.FillProperty,
            _monitorToggle.GetObservable(TemplatedControl.ForegroundProperty));
        _monitorToggle.Content = glyph;
        ToolTip.SetTip(_monitorToggle, MonitorHint(running));
    }

    private ToggleButton ToolToggle(string text, bool isChecked, string tip, Action<bool> changed)
    {
        var toggle = new ToggleButton { Content = text, IsChecked = isChecked, Classes = { "tool" } };
        ToolTip.SetTip(toggle, tip);
        toggle.IsCheckedChanged += (_, _) =>
        {
            if (_suppressUi)
            {
                return;
            }

            changed(toggle.IsChecked == true);
        };
        return toggle;
    }

    /// <summary>
    /// Кнопка панели: контурная иконка сайдбара + подпись. Иконка одна и та же
    /// в обоих режимах — «без текста» прячет только подпись, tooltip остаётся.
    /// </summary>
    private ToggleButton PanelToggle(string label, bool lineOnLeft, bool isChecked, string tip,
        Action<bool> changed, out TextBlock caption)
    {
        var text = new TextBlock
        {
            Text = label,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Avalonia.Thickness(6, 0, 0, 0)
        };
        caption = text;

        var content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
        content.Children.Add(SidebarIcon(lineOnLeft));
        content.Children.Add(text);

        var toggle = new ToggleButton { Content = content, IsChecked = isChecked, Classes = { "tool" } };
        // Имя для чтения с экрана и смоук-проверок: в режиме без текста подпись скрыта,
        // но кнопка обязана называться «Блоки»/«Свойства».
        AutomationProperties.SetName(toggle, label);
        // Значок наследует цвет текста кнопки, иначе на светлой теме он пропадёт.
        content.Children[0].Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty,
            toggle.GetObservable(TemplatedControl.ForegroundProperty));
        ToolTip.SetTip(toggle, tip);
        toggle.IsCheckedChanged += (_, _) =>
        {
            if (_suppressUi)
            {
                return;
            }

            changed(toggle.IsChecked == true);
        };
        return toggle;
    }

    /// <summary>
    /// Классическая иконка сайдбара: скруглённый прямоугольник и вертикальная
    /// линия у нужного края — слева для «Блоков», справа для «Свойств».
    /// </summary>
    private static Control SidebarIcon(bool lineOnLeft)
    {
        var divider = lineOnLeft ? "M8 3 V21" : "M16 3 V21";
        var data = Avalonia.Media.Geometry.Parse(
            "M5.4 3 H18.6 A2.4 2.4 0 0 1 21 5.4 V18.6 A2.4 2.4 0 0 1 18.6 21 " +
            "H5.4 A2.4 2.4 0 0 1 3 18.6 V5.4 A2.4 2.4 0 0 1 5.4 3 Z " + divider);

        return new Avalonia.Controls.Shapes.Path
        {
            Data = data,
            StrokeThickness = 1.7,
            Stretch = Avalonia.Media.Stretch.Uniform,
            Width = 18,
            Height = 18,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    // ── журнал (эксперимент: форма панели и выезд по кнопке) ───────────────

    /// <summary>
    /// Кнопка «Лог» на второй панели: иконка из трёх строк и подпись. Клик открывает
    /// и закрывает панель журнала под полосой сообщений.
    /// </summary>
    private Button CreateLogButton()
    {
        var button = new Button
        {
            Content = LogIcon(),
            Classes = { "tool" },
            MinWidth = 38,
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(button, "Лог");
        // AutomationId — латиницей: по нему кнопку находят смоук-скрипты без кириллицы.
        AutomationProperties.SetAutomationId(button, "Log");
        ToolTip.SetTip(button, "Журнал: показать или скрыть вывод сборки (Ctrl+L)");
        button.Click += (_, _) => ToggleLog();
        return button;
    }

    /// <summary>Иконка журнала: три линии разной длины — как строки вывода.</summary>
    private static Control LogIcon()
    {
        var lines = new StackPanel { Spacing = 2.5, VerticalAlignment = VerticalAlignment.Center };
        foreach (var width in new[] { 13.0, 9.0, 11.0 })
        {
            lines.Children.Add(new Border
            {
                Width = width,
                Height = 2,
                CornerRadius = new CornerRadius(1),
                Background = ThemeManager.Br("ThTextBrush"),
                HorizontalAlignment = HorizontalAlignment.Left
            });
        }

        return lines;
    }

    /// <summary>Показать или прибрать журнал: он висит поверх холста, схему не двигает.</summary>
    private void ToggleLog()
    {
        _logOpen = !_logOpen;
        ApplyLogState();
        Log.Write(_logOpen ? "журнал: открыт поверх холста" : "журнал: прибран");
    }

    /// <summary>
    /// Показать/спрятать окно журнала. Механика та же, что у формы «Доп. настройки»:
    /// WebView2 — родное окно Windows, поэтому «поверх холста» можно только своим окном.
    /// Схема при этом не сдвигается и не пересчитывается.
    /// </summary>
    private void ApplyLogState()
    {
        if (_logButton is not null)
        {
        _logButton.Background = ThemeManager.Br(_logOpen ? "ThGreenSoftBrush" : "ThPanelAltBrush");
        }

        if (!_logOpen)
        {
            if (_logShell is not null)
            {
                _logShell.Opacity = 0;
            }

            if (_logSlide is not null)
            {
                _logSlide.Y = -12;
            }

            HideLogWindowSoon();
            return;
        }

        var shell = EnsureLogWindow();
        _logHideTimer?.Stop();

        // Вид готовим сразу: журнал мог быть показан системой вместе с главным окном.
        shell.Opacity = 1;
        if (_logSlide is not null)
        {
            _logSlide.Y = 0;
        }

        // Поверх живого главного окна: при старте в трей журнал не должен висеть один.
        if (!IsVisible)
        {
            return;
        }

        PlaceLogWindow();
        if (_logWindow is not null && !_logWindow.IsVisible)
        {
            _logWindow.Show(this);
        }

        PlaceLogWindow();

        UiLocalizer.Apply(_logWindow);

        RaisePanel(_logWindow);
    }

    /// <summary>
    /// Окно журнала: панель и её ручка высоты переезжают туда из раскладки главного окна
    /// один раз. Высота задаётся окном, поэтому панель внутри растягивается строкой «*».
    /// </summary>
    private Border EnsureLogWindow()
    {
        if (_logShell is not null)
        {
            return _logShell;
        }

        DetachFromLayout(LogPanel);
        DetachFromLayout(LogSplitter);

        // В своём окне высота панели — по строке «*»: анимировать Height здесь нечем.
        LogPanel.Height = double.NaN;
        LogPanel.Transitions = null;
        LogSplitter.IsVisible = true;
        Grid.SetRow(LogPanel, 0);
        Grid.SetRow(LogSplitter, 1);

        var stack = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        stack.Children.Add(LogPanel);
        stack.Children.Add(LogSplitter);

        // Тот же мягкий сдвиг, что у формы: контент «доезжает» из-под панели.
        _logSlide = new Avalonia.Media.TranslateTransform(0, -12);
        _logSlide.Transitions = new Transitions
        {
            new DoubleTransition
            {
                Property = Avalonia.Media.TranslateTransform.YProperty,
                Duration = TimeSpan.FromMilliseconds(200),
                Easing = new Avalonia.Animation.Easings.CubicEaseOut()
            }
        };
        stack.RenderTransform = _logSlide;

        _logShell = new Border
        {
            Background = ThemeManager.Br("ThBgBrush"),
            BorderBrush = ThemeManager.Br("ThLineBrush"),
            BorderThickness = new Avalonia.Thickness(0, 0, 0, 1),
            ClipToBounds = true,
            Opacity = 0,
            Child = stack
        };
        _logShell.Transitions = new Transitions
        {
            new DoubleTransition
            {
                Property = Visual.OpacityProperty,
                Duration = TimeSpan.FromMilliseconds(180),
                Easing = new Avalonia.Animation.Easings.CubicEaseOut()
            }
        };
        _logScaleHost = new LayoutTransformControl
        {
            LayoutTransform = new Avalonia.Media.ScaleTransform(UiZoomFactor, UiZoomFactor),
            Child = _logShell
        };

        _logWindow = new Window
        {
            WindowDecorations = WindowDecorations.None,
            ShowInTaskbar = false,
            ShowActivated = false,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            SizeToContent = SizeToContent.Manual,
            Width = Math.Max(320, MiniBar.Bounds.Width),
            Height = _logHeight + LogSplitterHeight,
            Background = ThemeManager.Br("ThBgBrush"),
            Title = "Журнал",
            FontSize = UiSettingsStore.Current.FontSize,
            Content = _logScaleHost
        };
        UiLocalizer.Attach(_logWindow, watchContent: false);
        _logWindow.Styles.Add(new Avalonia.Markup.Xaml.Styling.StyleInclude(
            new Uri("avares://SiaPLC-FBD-Mini/"))
        {
            Source = new Uri("avares://SiaPLC-FBD-Mini/Views/FormStyles.axaml")
        });

        // Главное окно сдвинули, растянули или развернули — журнал едет вместе с панелью.
        PositionChanged += (_, _) => PlaceLogWindow();
        SizeChanged += (_, _) => PlaceLogWindow();
        MiniBar.SizeChanged += (_, _) => PlaceLogWindow();

        return _logShell;
    }

    /// <summary>Убрать контрол из раскладки главного окна: он переезжает в своё окно.</summary>
    private static void DetachFromLayout(Control control)
    {
        if (control.Parent is Panel panel)
        {
            panel.Children.Remove(control);
        }
        else if (control.Parent is Decorator decorator)
        {
            decorator.Child = null;
        }
    }

    /// <summary>
    /// Поставить окно журнала под кастомной панелью: слева по краю окна, сверху по нижнему
    /// краю третьей полосы, шириной во всё окно и высотой из настроек. Схема под журналом
    /// не двигается — журнал просто висит над ней.
    /// </summary>
    private void PlaceLogWindow()
    {
        if (_logWindow is null || !IsVisible || MiniBar.Bounds.Width <= 0)
        {
            return;
        }

        var scale = RenderScaling > 0.1 ? RenderScaling : 1.0;
        var left = MiniBar.PointToScreen(new Point(0, 0)).X;
        var top = MiniBar.PointToScreen(new Point(0, Math.Max(1, MiniBar.Bounds.Height))).Y;
        var right = MiniBar.PointToScreen(new Point(Math.Max(1, MiniBar.Bounds.Width), 0)).X;

        // Форма «Доп. настройки» — тонкая полоса в том же месте. Если она открыта,
        // журнал встаёт под ней, а не поверх: два окна не должны спорить за одну полосу.
        if (_formOpen && _formWindow is not null && _formWindow.IsVisible &&
            !double.IsNaN(_formWindow.Height))
        {
            top = _formWindow.Position.Y + (int)Math.Round(_formWindow.Height * scale);
        }

        _logWindow.Position = new PixelPoint(left, top);
        var fullWidth = Math.Max(320.0, (right - left) / scale);
        var zoom = UiZoomFactor;
        // Журнал, как и форма, — полоса во всю ширину главного окна.
        var width = fullWidth;
        if (Math.Abs(_logWindow.Width - width) > 0.5)
        {
            _logWindow.Width = width;
        }

        var height = (Math.Clamp(_logHeight, LogPanelSettings.Min, LogPanelSettings.Max) + LogSplitterHeight) * zoom;
        if (Math.Abs(_logWindow.Height - height) > 0.5)
        {
            _logWindow.Height = height;
        }
    }

    /// <summary>Спрятать окно журнала, когда анимация доиграла.</summary>
    private void HideLogWindowSoon()
    {
        if (_logWindow is null || !_logWindow.IsVisible)
        {
            return;
        }

        if (_logHideTimer is null)
        {
            _logHideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(240) };
            _logHideTimer.Tick += (_, _) =>
            {
                _logHideTimer?.Stop();
                if (!_logOpen)
                {
                    _logWindow?.Hide();
                }
            };
        }

        _logHideTimer.Stop();
        _logHideTimer.Start();
    }

    /// <summary>
    /// Демо-строки журнала: смотрим, как читается вывод сборки в такой форме.
    /// Настоящий вывод подключим к Build, когда определимся с видом панели.
    /// </summary>
    private void WireLogPanel()
    {
        LogSysList.ItemsSource = _systemRows;
        LogBuildList.ItemsSource = _buildRows;

        ToolTip.SetTip(LogSysCopy, "Копировать системный журнал в буфер обмена");
        ToolTip.SetTip(LogSysClear, "Очистить системный журнал");
        ToolTip.SetTip(LogBuildCopy, "Копировать журнал сборки в буфер обмена");
        ToolTip.SetTip(LogBuildClear, "Очистить журнал сборки");
        ToolTip.SetTip(LogBuildErrors, "Показывать только предупреждения и ошибки");

        // AutomationId — латиницей: по ним кнопки находят смоук-скрипты.
        AutomationProperties.SetAutomationId(LogSysCopy, "LogSysCopy");
        AutomationProperties.SetAutomationId(LogSysClear, "LogSysClear");
        AutomationProperties.SetAutomationId(LogBuildCopy, "LogBuildCopy");
        AutomationProperties.SetAutomationId(LogBuildClear, "LogBuildClear");
        AutomationProperties.SetAutomationId(LogBuildErrors, "LogBuildErrors");

        LogSysCopy.Click += async (_, _) => await CopyLog(LogChannel.System);
        LogSysClear.Click += (_, _) => ClearLog(LogChannel.System);
        LogBuildCopy.Click += async (_, _) => await CopyLog(LogChannel.Build);
        LogBuildClear.Click += (_, _) => ClearLog(LogChannel.Build);
        LogBuildErrors.Click += (_, _) => ToggleBuildErrors();

        // Прилипание к низу: пока человек не прокрутил вверх, новые строки видны сразу.
        LogSysScroll.ScrollChanged += (_, _) => _stickSystem = AtBottom(LogSysScroll);
        LogBuildScroll.ScrollChanged += (_, _) => _stickBuild = AtBottom(LogBuildScroll);

        _logTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _logTimer.Tick += (_, _) => FlushLog();
        _logTimer.Start();

        _logHeight = LogPanelSettings.Load(AppContext.BaseDirectory);
        WireLogSplitter();
        Closed += (_, _) => LogPanelSettings.Save(AppContext.BaseDirectory, _logHeight);

        SessionLog.System("журнал: панель готова");
        FlushLog();
    }

    /// <summary>
    /// «Фон» справа от «Формы»: то же самое поле выбора цвета, что и в настройках программы.
    /// Холст под сеткой — личное дело: у кого-то глаза устают от тёмного, и решает человек.
    /// </summary>
    private Control CreateBackgroundControl()
    {
        _bgPicker = new ColorPicker
        {
            Color = Avalonia.Media.Color.Parse(ThemeManager.Current.Bg),
            IsAlphaEnabled = false,
            Width = 96,
            Height = 32,
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(_bgPicker, "Фон");
        AutomationProperties.SetAutomationId(_bgPicker, "CanvasBackground");
        ToolTip.SetTip(_bgPicker, "Цвет фона холста — выбирается так же, как цвет в настройках программы");
        _bgPicker.ColorChanged += (_, e) =>
        {
            if (_suppressUi)
            {
                return;
            }

            var color = e.NewColor;
            SetBackground("#" + color.R.ToString("X2") + color.G.ToString("X2") + color.B.ToString("X2"));
        };

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 7,
            VerticalAlignment = VerticalAlignment.Center
        };
        row.Children.Add(new TextBlock { Text = "Фон", VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(_bgPicker);
        var reset = ToolButton("Сброс", "Сбросить цвет холста к фону темы",
            () =>
            {
                SetBackground(ThemeManager.Current.Bg);
                PaintBackgroundSwatch();
            });
        AutomationProperties.SetAutomationId(reset, "CanvasBackgroundReset");
        row.Children.Add(reset);
        return row;
    }

    /// <summary>Запомнить выбранный фон и отдать его холсту; страница сохранит выбор у себя.</summary>
    private void SetBackground(string hex)
    {
        var picked = (hex ?? string.Empty).Trim();
        // Тот же тон, что и фон программы, — значит «как было»: пусть холст живёт по теме.
        _bgColor = picked.Equals(ThemeManager.Current.Bg, StringComparison.OrdinalIgnoreCase) ? string.Empty : picked;
        PostJson("{\"type\":\"cmd:bg\",\"color\":" + JsonSerializer.Serialize(_bgColor) + "}");
        _vm.ShowFlash(string.IsNullOrEmpty(_bgColor) ? "Фон холста: как было" : "Фон холста выбран");
    }

    /// <summary>Поле выбора показывает тот цвет, который сейчас на холсте.</summary>
    private void PaintBackgroundSwatch()
    {
        if (_bgPicker is null)
        {
            return;
        }

        var color = Avalonia.Media.Color.Parse(string.IsNullOrEmpty(_bgColor) ? ThemeManager.Current.Bg : _bgColor);
        if (_bgPicker.Color == color)
        {
            return;
        }

        _suppressUi = true;
        _bgPicker.Color = color;
        _suppressUi = false;
    }

    /// <summary>
    /// Снимок ВСЕГО окна программы (с панелями и шапкой) в папку проекта:
    /// &lt;проект&gt;\shots\&lt;имя&gt;-&lt;дата-время&gt;.png. Снимки копятся сами.
    /// </summary>
    private Task SaveSchemeShotAsync(string reason)
    {
        // Открытие учебного примера не должно оставлять пользовательские снимки в каноне.
        if (_projects.IsCurrentReadOnly)
        {
            return Task.CompletedTask;
        }

        var saved = SaveWindowShot(reason);
        if (saved is not null)
        {
            // Новый кадр в папке проекта — обновляем каталог, чтобы сайт увидел его сразу.
            RefreshUserCatalog();
        }

        return Task.CompletedTask;
    }

    /// <summary>Кнопка «Снимок программы»: весь кадр окна плюс сообщение с путём к файлу.</summary>
    private Task SaveProgramShotWithNoticeAsync(string reason)
    {
        if (_projects.IsCurrentReadOnly)
        {
            _vm.ShowFlash(SystemExamples.ReadOnlyMessage, MainViewModel.MessageKind.Error);
            return Task.CompletedTask;
        }

        var saved = SaveWindowShot(reason);
        if (saved is null)
        {
            _vm.ShowFlash("Снимок программы не получился", MainViewModel.MessageKind.Error);
            return Task.CompletedTask;
        }

        RefreshUserCatalog();
        ShowSnapshotNotice(saved.File, isFbd: false);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Скриншот FBD: только холст схемы — без панелей и оформления окна программы.
    /// Файл ложится в «Скриншот FBD» папки проекта и сразу доступен диспетчеру проектов.
    /// </summary>
    private async Task SaveFbdShotAsync(string reason)
    {
        try
        {
            if (_projects.IsCurrentReadOnly)
            {
                _vm.ShowFlash(SystemExamples.ReadOnlyMessage, MainViewModel.MessageKind.Error);
                return;
            }

            // Кадр схемы — без открытой Доп. панели: она живёт отдельным окном
            // и не должна попадать в кадр или мешать «Вписать» по центру окна.
            if (_formOpen)
            {
                ToggleForm();
            }

            var folder = ShotStore.FolderFor(_projects.CurrentProjectPath, ShotStore.FbdFolderName);
            var file = ShotStore.Unique(Path.Combine(folder, ShotStore.NameFor(_projects.CurrentProjectName, "схема")));
            var savedFile = await WebHost.CaptureCanvasPngAsync(file);
            if (savedFile is null)
            {
                SessionLog.System("скриншот FBD не сохранён (" + reason + ")");
                _vm.ShowFlash("Скриншот FBD не получился", MainViewModel.MessageKind.Error);
                return;
            }

            var saved = ShotStore.Finish(savedFile, reason);
            if (saved is null)
            {
                _vm.ShowFlash("Скриншот FBD не получился", MainViewModel.MessageKind.Error);
                return;
            }

            RefreshUserCatalog();
            ShowSnapshotNotice(saved.File, isFbd: true);
        }
        catch (Exception ex)
        {
            SessionLog.System("скриншот FBD: " + ex.Message);
            _vm.ShowFlash("Скриншот FBD не получился", MainViewModel.MessageKind.Error);
        }
    }

    /// <summary>Наше всплывающее окно: показать пользователю, куда лёг снимок, и дать открыть его в Проводнике.</summary>
    private void ShowSnapshotNotice(string file, bool isFbd)
    {
        try
        {
            // Стартовая бета-панель и предыдущее подтверждение уступают место новому сообщению.
            _betaNoticeWindow?.Close();
            _snapshotNoticeWindow?.Close();

            var window = NoticeWindow.ForSnapshot(file, isFbd,
                () => RevealInFileExplorer(file));
            _snapshotNoticeWindow = window;
            window.Closed += (_, _) =>
            {
                if (ReferenceEquals(_snapshotNoticeWindow, window))
                {
                    _snapshotNoticeWindow = null;
                }
            };
            PositionChanged += (_, _) => PlaceNoticeWindow(_snapshotNoticeWindow);
            SizeChanged += (_, _) => PlaceNoticeWindow(_snapshotNoticeWindow);
            window.Show(this);
            PlaceNoticeWindow(window);
        }
        catch (Exception ex)
        {
            Log.Write("снимок: окно-подтверждение не показано — " + ex.Message);
            _vm.ShowStatus("Снимок сохранён: " + file);
        }
    }

    private static void RevealInFileExplorer(string file)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = "/select,\"" + file + "\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Log.Write("снимок: не удалось открыть Проводник — " + ex.Message);
        }
    }

    /// <summary>
    /// Снимок живой страницы платы после прошивки. Плата перезагружается не мгновенно,
    /// поэтому ждём десять секунд, открываем пульт на её адресе и снимаем то, что видит
    /// оператор. Если плата не ответила — в журнале и в полосе сообщений будет честная строка.
    /// </summary>
    private void ScheduleBoardShot(Task? afterFlashProbe = null)
    {
        _ = Task.Run(async () =>
        {
            if (afterFlashProbe is not null)
            {
                try
                {
                    await afterFlashProbe;
                }
                catch
                {
                    // предупреждение уже записано в журнал; снимок всё равно пробуем
                }
            }

            await Task.Delay(TimeSpan.FromSeconds(10));

            var saved = OnUi(async () =>
            {
                var pult = EnsurePultOpen();
                if (pult is null)
                {
                    return null;
                }

                pult.SetMode("board");
                return await pult.ShotAsync("после прошивки", 12000);
            }, 60000);

            Dispatcher.UIThread.Post(() =>
            {
                _vm.ShowFlash(
                    saved is null || saved.Count == 0
                        ? "плата после прошивки не ответила — снимок не сделан"
                        : "плата после прошивки: снимков " + saved.Count + " (смартфон и планшет)",
                    saved is null || saved.Count == 0 ? MainViewModel.MessageKind.Error : MainViewModel.MessageKind.Success);
                RefreshUserCatalog();
            });
        });
    }

    /// <summary>
    /// После успешной прошивки — как в SiaPLC-Flasher: ненадолго открываем
    /// выбранный COM-порт, сбрасываем плату импульсом RTS и ловим из её журнала
    /// загрузки строку FBD:IP=. Адрес сразу становится текущим для пульта и API
    /// (board-ip.txt), затем Serial-монитор снова закрывается.
    /// </summary>
    private async Task ProbeBoardIpAfterFlashAsync(string port)
    {
        const int attempts = 14;
        const int waitAfterResetMs = 20000;
        try
        {
            // Даём finally рабочего потока сборки опустить _buildRunning.
            for (var i = 0; i < 20 && _buildRunning; i++)
            {
                await Task.Delay(100);
            }

            port = (port ?? string.Empty).Trim();
            if (port.Length == 0 || port.Equals("None", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (_serial.IsOpen)
            {
                SessionLog.System("плата: после прошивки Serial-монитор уже открыт — жду IP в нём");
                return;
            }

            var found = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnProbeLine(string text)
            {
                var ip = BoardIpFromSerial(text);
                if (ip is not null)
                {
                    found.TrySetResult(ip);
                }
            }

            _serial.Data += OnProbeLine;
            var openedByProbe = false;
            try
            {
                for (var attempt = 0; attempt < attempts && !found.Task.IsCompleted; attempt++)
                {
                    if (attempt > 0)
                    {
                        await Task.Delay(500);
                    }

                    if (_serial.IsOpen)
                    {
                        break; // монитор открыл человек — не забираем у него порт
                    }

                    // DTR/RTS отпущены на открытии, чтобы импульс сброса в PulseReset сработал.
                    openedByProbe = _serial.Open(port, _monitorBaud, false, false);
                    if (openedByProbe)
                    {
                        break;
                    }
                }

                if (!openedByProbe)
                {
                    if (_serial.IsOpen)
                    {
                        SessionLog.System("плата: после прошивки COM " + port + " уже слушает открытый монитор");
                    }
                    else
                    {
                        SessionLog.System("плата: после прошивки COM " + port + " не открылся для поиска IP");
                        _vm.ShowFlash("COM " + port + " не открылся для поиска IP платы",
                            MainViewModel.MessageKind.Error);
                        return;
                    }
                }
                else
                {
                    SessionLog.System("плата: после прошивки слушаю " + port + " · " + _monitorBaud + " бод");
                    UpdateSerialUiState();
                    await Task.Run(() => _serial.PulseReset());
                }

                var completed = await Task.WhenAny(found.Task, Task.Delay(waitAfterResetMs)) == found.Task;
                if (completed)
                {
                    var ip = await found.Task;
                    if (!string.IsNullOrEmpty(ip))
                    {
                        _vm.ShowFlash("Плата назвала IP: " + ip, MainViewModel.MessageKind.Success);
                        SessionLog.System("плата: IP после прошивки найден — порт освобождён");
                    }
                }
                else
                {
                    SessionLog.System("плата: после прошивки IP не найден за " + (waitAfterResetMs / 1000) + " с");
                    _vm.ShowFlash("Плата не назвала IP — откройте Serial-монитор и нажмите «Сброс»",
                        MainViewModel.MessageKind.Error);
                }
            }
            finally
            {
                _serial.Data -= OnProbeLine;
                if (openedByProbe && _serial.IsOpen)
                {
                    _serial.Close();
                    UpdateSerialUiState();
                    SessionLog.System("плата: Serial-монитор закрыт после поиска IP");
                }
            }
        }
        catch (Exception ex)
        {
            SessionLog.System("плата: поиск IP после прошивки не удался — " + ex.Message);
            try
            {
                if (_serial.IsOpen)
                {
                    _serial.Close();
                }
                UpdateSerialUiState();
            }
            catch
            {
                // порт мог уже закрыться
            }
        }
    }

    /// <summary>
    /// Снимок окна здесь и сейчас: путь к файлу или null. Одна точка на кнопку «📷»,
    /// на авто-снимки и на API — правило имени и папки живёт в ShotStore.
    /// </summary>
    private ShotResult? SaveWindowShot(string reason)
    {
        try
        {
            if (_projects.IsCurrentReadOnly)
            {
                return null;
            }

            var folder = ShotStore.FolderFor(_projects.CurrentProjectPath);
            var file = ShotStore.Unique(Path.Combine(folder, ShotStore.NameFor(_projects.CurrentProjectName, string.Empty)));

            var hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            var saved = WindowShot.Capture(hwnd, file);
            if (saved is null)
            {
                SessionLog.System("снимок окна не сохранён (" + reason + ")");
                return null;
            }

            return ShotStore.Finish(saved, reason.Length > 0 ? reason : "окно");
        }
        catch (Exception ex)
        {
            SessionLog.System("снимок окна: " + ex.Message);
            return null;
        }
    }

    /// <summary>Кнопка «Доп. настройки» на панели программы, слева от шестерёнки: только значок.</summary>
    private Button CreateFormButton()
    {
        var button = new Button
        {
            Content = FormIcon(),
            MinWidth = 34,
            Height = 32,
            Padding = new Avalonia.Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Classes = { "panelbar" }
        };
        AutomationProperties.SetName(button, "Доп. настройки");
        AutomationProperties.SetAutomationId(button, "ExtraSettings");
        ToolTip.SetTip(button, "Доп. настройки: холст, окно, инструменты");
        button.Click += (_, _) => ToggleForm();
        return button;
    }

    /// <summary>
    /// Каталог для сайта: пользователи (головные папки) и вся иерархия проектов.
    /// Пишет его программа — сайт только читает.
    /// </summary>
    private void RefreshUserCatalog()
    {
        try
        {
            UserProfile.EnsureDefault(AppContext.BaseDirectory, _projects.ProjectsDir);
            UserProfile.Publish(UserProfile.LoadName(AppContext.BaseDirectory), _projects.ProjectsDir);
        }
        catch (Exception ex)
        {
            Log.Write("каталог проектов: " + ex.Message);
        }
    }

    /// <summary>Иконка «Форма»: две линии с ползунками, как у панели настроек.</summary>
    private static Control FormIcon()
    {
        var rows = new StackPanel { Spacing = 3.5, VerticalAlignment = VerticalAlignment.Center };
        var offsets = new[] { 3.0, 8.0 };
        foreach (var offset in offsets)
        {
            var row = new Canvas { Width = 14, Height = 6 };
            var track = new Border
            {
                Width = 14,
                Height = 2,
                CornerRadius = new CornerRadius(1),
                Background = ThemeManager.Br("ThTextBrush"),
                Margin = new Avalonia.Thickness(0, 2, 0, 0)
            };
            var knob = new Border
            {
                Width = 5,
                Height = 5,
                CornerRadius = new CornerRadius(2),
                Background = ThemeManager.Br("ThTextBrush"),
                Margin = new Avalonia.Thickness(offset, 0, 0, 0)
            };
            row.Children.Add(track);
            row.Children.Add(knob);
            rows.Children.Add(row);
        }

        return rows;
    }

    /// <summary>
    /// Форма «Доп. настройки» целиком собирается здесь, на C#: четыре карточки
    /// (пользователь, холст, окно, инструменты) и заголовок с крестиком. В XAML
    /// остался только выезжающий контейнер — форма живёт кодом, как и просил Капитан.
    /// </summary>
    private void BuildForm()
    {
        // Сетка холста переехала сюда же: меняют её редко, а место в панели дорого.
        _gridBox = new ComboBox
        {
            ItemsSource = new[] { "8", "12", "16", "24", "32", "48" },
            SelectedItem = "8",
            Classes = { "tool" },
            MinWidth = 74
        };
        AutomationProperties.SetAutomationId(_gridBox, "GridSize");
        ToolTip.SetTip(_gridBox, "Размер сетки холста, px");
        _gridBox.SelectionChanged += (_, _) =>
        {
            if (_suppressUi || _gridBox?.SelectedItem is not string size)
            {
                return;
            }

            PostJson("{\"type\":\"cmd:grid\",\"size\":" + size + "}");
        };

        _snapToggle = ToolToggle("Привязка к сетке", true,
            "Блоки встают ровно по клеткам. Выключите — блоки можно ставить куда угодно (или держите Shift)",
            on => PostJson("{\"type\":\"cmd:snap\",\"on\":" + (on ? "true" : "false") + "}"));

        // «Блоки» и «Свойства» живут на третьей панели, «Serial-монитор» — редкий,
        // ему место здесь, в форме.
        _serialToggle = ToolToggle("Serial-монитор", !_panels.serial, "Показать/скрыть Serial-монитор",
            on => SendPanelState("serial", !on));

        // «Блоки» и «Свойства»: иконка сайдбара есть всегда, подпись можно скрыть.
        // По умолчанию подписи на месте: слова понятнее, иконки — для экономии места.
        _panelsIconsBox = ToolToggle("Панели без текста", _panelsNoText,
            "Скрыть подписи «Блоки» и «Свойства» — иконки сайдбаров останутся",
            on =>
            {
                _panelsNoText = on;
                ApplyPanelButtonStyle(on);
                LogPanelSettings.SavePanelIcons(AppContext.BaseDirectory, on);
            });
        AutomationProperties.SetAutomationId(_panelsIconsBox, "PanelIcons");

        // «Фон» переехал сюда из верхней панели: цвет холста меняют редко,
        // а место в панели кнопок дороже.
        var background = CreateBackgroundControl();

        // «PlatformIO» переехал сюда из рабочей полосы: где лежит комплект и куда его
        // ставить — это настройка, а не ежедневная кнопка рядом со сборкой.
        var platformIo = ToolButton("PlatformIO",
            "Папка PlatformIO: выбор, проверка записи, места и длины пути",
            OpenPlatformIoDialog);
        AutomationProperties.SetAutomationId(platformIo, "PlatformIo");
        AutomationProperties.SetName(platformIo, "PlatformIO");

        // «Очистить» — необратимое действие без отмены: стоит последним, в стороне
        // от рабочих кнопок, случайно не нажмётся.
        var clear = ToolButton("Очистить схему", "Очистить схему (отмены нет)",
            () => PostJson("{\"type\":\"cmd:clear\"}"), "danger");
        AutomationProperties.SetAutomationId(clear, "ClearScheme");
        AutomationProperties.SetName(clear, "Очистить схему");

        // Полоса в одну линию. Крестика здесь нет: форму показывает и прячет та же
        // кнопка «Доп. настройки» на верхней панели. «PlatformIO» и «Очистить схему»
        // стоят у правого края, между группами тянется пустой столбец.
        var strip = new Grid
        {
            VerticalAlignment = VerticalAlignment.Center
        };
        var leftCells = new Control[]
        {
            _gridBox, _snapToggle, _serialToggle, _panelsIconsBox,
            ToolSeparator(),
            background
        };
        var rightCells = new Control[]
        {
            platformIo,
            ToolSeparator(),
            clear
        };
        for (var i = 0; i < leftCells.Length; i++)
        {
            strip.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        }

        strip.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
        for (var i = 0; i < rightCells.Length; i++)
        {
            strip.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        }

        for (var i = 0; i < leftCells.Length; i++)
        {
            var cell = leftCells[i];
            Grid.SetColumn(cell, i);
            cell.Margin = new Avalonia.Thickness(i == 0 ? 0 : 5, 0, 0, 0);
            strip.Children.Add(cell);
        }

        for (var i = 0; i < rightCells.Length; i++)
        {
            var cell = rightCells[i];
            Grid.SetColumn(cell, leftCells.Length + 1 + i);
            cell.Margin = new Avalonia.Thickness(i == 0 ? 0 : 5, 0, 0, 0);
            strip.Children.Add(cell);
        }

        // Лёгкий сдвиг: контент «доезжает» из-под панели и встаёт на место.
        _formSlide = new Avalonia.Media.TranslateTransform(0, -14);
        _formSlide.Transitions = new Transitions
        {
            new DoubleTransition
            {
                Property = Avalonia.Media.TranslateTransform.YProperty,
                Duration = TimeSpan.FromMilliseconds(220),
                Easing = new Avalonia.Animation.Easings.CubicEaseOut()
            }
        };

        var host = FormSurface();
        host.RenderTransform = _formSlide;

        host.Children.Clear();
        host.Children.Add(strip);

        ApplyFormState();
    }

    private void ApplyFormState()
    {
        if (_formButton is not null)
        {
        _formButton.Background = ThemeManager.Br(_formOpen ? "ThGreenSoftBrush" : "ThPanelAltBrush");
        }

        if (!_formOpen)
        {
            // Прибираем так же мягко: контент уезжает вверх и гаснет,
            // окно прячется после анимации.
            if (_formShell is not null)
            {
                _formShell.Opacity = 0;
            }

            if (_formSlide is not null)
            {
                _formSlide.Y = -14;
            }

            HideFormWindowSoon();
            PlaceLogWindow();
            return;
        }

        var shell = EnsureFormWindow();
        _formHideTimer?.Stop();

        // Вид готовим сразу: окно формы могло быть показано системой вместе с
        // главным (владелец), и тогда оно не должно остаться погашенным.
        shell.Opacity = 1;
        if (_formSlide is not null)
        {
            _formSlide.Y = 0;
        }

        // Окно формы показываем только поверх живого главного окна: при старте
        // в трей форма не должна висеть одна.
        if (!IsVisible)
        {
            return;
        }

        PlaceFormWindow();
        if (_formWindow is not null && !_formWindow.IsVisible)
        {
            _formWindow.Show(this);
        }

        // После показа — ещё раз к холсту: окно могло открыться по привычке Windows.
        PlaceFormWindow();

        // Журнал, если открыт, уступает форме место и встаёт под ней.
        PlaceLogWindow();

        // Словарь языка живёт в окнах: форму переводим отдельно, она в своём окне.
        UiLocalizer.Apply(_formWindow);

        RaisePanel(_formWindow);
    }

    /// <summary>
    /// Поднять окно формы или журнала над главным. После ухода в трей и возврата
    /// Windows может опустить принадлежащее окно под владельца: полоса видна
    /// в PrintWindow, но на экране её закрывает холст.
    /// </summary>
    private void RaisePanel(Window? window)
    {
        if (window is null || !window.IsVisible)
        {
            return;
        }

        try
        {
            if (window.TryGetPlatformHandle() is { } handle && handle.Handle != IntPtr.Zero)
            {
                WindowPlacement.RaiseAboveAll(handle.Handle);
            }
        }
        catch (Exception ex)
        {
            Log.Write("окно панели: не удалось поднять — " + ex.Message);
        }
    }

    /// <summary>
    /// Поверхность формы: заголовок и карточки. Живёт в окне формы, а не в главном
    /// окне, — поэтому раскладка холста о ней ничего не знает и не меняется.
    /// </summary>
    private Grid FormSurface()
    {
        _formHost ??= new Grid
        {
            Margin = new Avalonia.Thickness(12, 8, 12, 8),
            RowDefinitions = new RowDefinitions("Auto")
        };

        return _formHost;
    }

    /// <summary>
    /// Своё окно под форму «Доп. настройки». Причина простая: WebView2 — родное окно
    /// Windows, и всё, что Avalonia рисует в главном окне, оказывается под ним.
    /// Отдельное окно висит над холстом, а сам холст при этом не двигается и не сужается.
    /// Стили окна в Avalonia не наследуются, поэтому виды кнопок и полей подключаются
    /// тем же файлом, что и в главном окне.
    /// </summary>
    private Border EnsureFormWindow()
    {
        if (_formShell is not null)
        {
            return _formShell;
        }

        _formShell = new Border
        {
            Background = ThemeManager.Br("ThPanelAltBrush"),
            BorderBrush = ThemeManager.Br("ThLineBrush"),
            BorderThickness = new Avalonia.Thickness(0, 0, 0, 1),
            ClipToBounds = true,
            Opacity = 0,
            Child = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = FormSurface()
            }
        };
        _formScaleHost = new LayoutTransformControl
        {
            LayoutTransform = new Avalonia.Media.ScaleTransform(UiZoomFactor, UiZoomFactor),
            Child = _formShell
        };
        _formShell.Transitions = new Transitions
        {
            new DoubleTransition
            {
                Property = Visual.OpacityProperty,
                Duration = TimeSpan.FromMilliseconds(180),
                Easing = new Avalonia.Animation.Easings.CubicEaseOut()
            }
        };

        _formWindow = new Window
        {
            WindowDecorations = WindowDecorations.None,
            ShowInTaskbar = false,
            ShowActivated = false,
            CanResize = false,
            CanMinimize = false,
            CanMaximize = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            SizeToContent = SizeToContent.Height,
            Width = Math.Max(320, WebHost.Bounds.Width),
            Background = ThemeManager.Br("ThPanelAltBrush"),
            Title = "Доп. настройки",
            FontSize = UiSettingsStore.Current.FontSize,
            Content = _formScaleHost
        };
        UiLocalizer.Attach(_formWindow, watchContent: false);
        _formWindow.Styles.Add(new Avalonia.Markup.Xaml.Styling.StyleInclude(
            new Uri("avares://SiaPLC-FBD-Mini/"))
        {
            Source = new Uri("avares://SiaPLC-FBD-Mini/Views/FormStyles.axaml")
        });

        // Главное окно сдвинули, растянули или развернули — форма едет вместе с панелью.
        PositionChanged += (_, _) => PlaceFormWindow();
        SizeChanged += (_, _) => PlaceFormWindow();
        MiniBar.SizeChanged += (_, _) => PlaceFormWindow();

        // Форма выросла/ужалась — журнал, если открыт, переезжает под неё.
        _formWindow.SizeChanged += (_, _) => PlaceLogWindow();

        return _formShell;
    }

    /// <summary>
    /// Поставить окно формы ровно под кастомной панелью: слева по краю окна, сверху
    /// по нижнему краю третьей полосы, шириной во всё окно. Схема под формой не меняет
    /// ни размера, ни масштаба — форма просто висит над ней.
    /// </summary>
    private void PlaceFormWindow()
    {
        if (_formWindow is null || !IsVisible || MiniBar.Bounds.Width <= 0)
        {
            return;
        }

        // Форма начинается от нижнего края кастомной панели (третья полоса), а не от
        // верха холста: журнал, если он открыт, оказывается под формой, схема не
        // дёргается, и панель видна целиком.
        var scale = RenderScaling > 0.1 ? RenderScaling : 1.0;
        var left = MiniBar.PointToScreen(new Point(0, 0)).X;
        var top = MiniBar.PointToScreen(new Point(0, Math.Max(1, MiniBar.Bounds.Height))).Y;
        var right = MiniBar.PointToScreen(new Point(Math.Max(1, MiniBar.Bounds.Width), 0)).X;

        // Точки уже в физических пикселях экрана: PixelPoint по ним и ставим.
        _formWindow.Position = new PixelPoint(left, top);
        var fullWidth = Math.Max(320.0, (right - left) / scale);
        // Форма «Доп. настройки» всегда занимает всю ширину окна, независимо
        // от масштаба интерфейса: масштабируется только её содержимое/высота.
        var width = fullWidth;
        if (Math.Abs(_formWindow.Width - width) > 0.5)
        {
            _formWindow.Width = width;
        }
    }

    /// <summary>Спрятать окно формы, когда анимация высоты доиграла.</summary>
    private void HideFormWindowSoon()
    {
        if (_formWindow is null || !_formWindow.IsVisible)
        {
            return;
        }

        if (_formHideTimer is null)
        {
            _formHideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
            _formHideTimer.Tick += (_, _) =>
            {
                _formHideTimer?.Stop();
                if (!_formOpen)
                {
                    _formWindow?.Hide();
                    PlaceLogWindow();
                }
            };
        }

        _formHideTimer.Stop();
        _formHideTimer.Start();
    }

    private void ToggleForm()
    {
        _formOpen = !_formOpen;
        ApplyFormState();
        LogPanelSettings.SaveFormOpen(AppContext.BaseDirectory, _formOpen);
        Log.Write(_formOpen ? "доп. настройки: открыты" : "доп. настройки: закрыты");
    }

    // ── справка (вопрос на верхней панели) ────────────────────────────────

    /// <summary>
    /// Кнопка «?» на верхней панели: по умолчанию открывает онлайн-Атлас,
    /// а при включённом тумблере — локальный SiaPLC-Atlas по адресу этой сети.
    /// </summary>
    private Button CreateHelpButton()
    {
        var button = new Button
        {
            Content = new TextBlock
            {
                Text = "?",
                FontSize = 18,
                FontWeight = Avalonia.Media.FontWeight.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            },
            MinWidth = 34,
            Height = 32,
            Padding = new Avalonia.Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Classes = { "panelbar" }
        };
        AutomationProperties.SetName(button, "Открыть SiaPLC-Atlas");
        AutomationProperties.SetAutomationId(button, "Atlas");
        ApplyHelpButtonMode(button);
        button.Click += (_, _) => OpenAtlasInBrowser();
        return button;
    }

    /// <summary>
    /// Кнопка «Горячие клавиши» в верхней шапке: только контурная клавиатура
    /// 24×24 со штрихом 1.75, без подписи. Справочник рисует WebView по команде,
    /// поэтому он сразу получает активную тему окна и все три языка.
    /// </summary>
    private Button CreateHotkeysButton()
    {
        var glyph = new Avalonia.Controls.Shapes.Path
        {
            Data = Avalonia.Media.Geometry.Parse(HotkeysIconGeometry),
            Width = 24,
            Height = 24,
            Stretch = Avalonia.Media.Stretch.Uniform,
            StrokeThickness = 1.75,
            StrokeLineCap = Avalonia.Media.PenLineCap.Round,
            StrokeJoin = Avalonia.Media.PenLineJoin.Round,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var button = new Button
        {
            Content = glyph,
            MinWidth = 34,
            Height = 32,
            Padding = new Avalonia.Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Classes = { "panelbar" }
        };
        glyph.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty,
            button.GetObservable(TemplatedControl.ForegroundProperty));
        AutomationProperties.SetAutomationId(button, "Hotkeys");
        AutomationProperties.SetName(button, Loc.T("Горячие клавиши"));
        UiLocalizer.SetTip(button, "Горячие клавиши");
        button.Click += (_, _) => PostJson("{\"type\":\"cmd:hotkeys\"}");
        return button;
    }

    /// <summary>Подсказка кнопки «?» и её доступное имя соответствуют выбранному режиму Атласа.</summary>
    private void RefreshHelpButtonMode()
    {
        if (_helpButton is not null)
        {
            ApplyHelpButtonMode(_helpButton);
        }
    }

    private static void ApplyHelpButtonMode(Button button)
    {
        bool local = UiSettingsStore.Current.UseLocalAtlas;
        UiLocalizer.SetTip(button, local
            ? "Открыть SiaPLC-Atlas в браузере — локальный адрес этой сети (F1)"
            : "Открыть онлайн-Атлас в браузере: https://siaplc.ru/atlas (F1)");
        AutomationProperties.SetName(button, Loc.T(local ? "Открыть SiaPLC-Atlas" : "Открыть онлайн-Атлас"));
    }

    /// <summary>
    /// Кнопка «?»: по умолчанию открывает онлайн-Атлас https://siaplc.ru/atlas.
    /// Локальный Атлас используется только при включённом тумблере в настройках;
    /// если он не запущен, показываем предупреждение, а не мёртвую ссылку.
    /// </summary>
    private async void OpenAtlasInBrowser()
    {
        try
        {
            if (!UiSettingsStore.Current.UseLocalAtlas)
            {
                if (!AtlasLink.TryOpenInBrowser(AtlasLink.OnlineUrl, out var onlineError))
                {
                    Log.Write("атлас: онлайн-браузер не открылся — " + onlineError);
                    _vm.ShowFlash("Не удалось открыть браузер для SiaPLC-Atlas", MainViewModel.MessageKind.Error);
                    return;
                }

                Log.Write("атлас: онлайн открыт в браузере — " + AtlasLink.OnlineUrl);
                return;
            }

            var url = await AtlasLink.ResolveAsync(AppConfig.AtlasPort);
            if (string.IsNullOrWhiteSpace(url))
            {
                Log.Write("атлас: локальный SiaPLC-Atlas не отвечает — предупреждение");
                ShowAtlasUnavailableNotice();
                return;
            }

            if (!AtlasLink.TryOpenInBrowser(url, out var error))
            {
                Log.Write("атлас: браузер не открылся — " + error);
                _vm.ShowFlash("Не удалось открыть браузер для SiaPLC-Atlas", MainViewModel.MessageKind.Error);
                return;
            }

            Log.Write("атлас: локальный открыт в браузере — " + url);
        }
        catch (Exception error)
        {
            Log.Write("атлас: не удалось открыть — " + error.Message);
            _vm.ShowFlash("Не удалось открыть браузер для SiaPLC-Atlas", MainViewModel.MessageKind.Error);
        }
    }

    /// <summary>Предупредить, что локальный Атлас не запущен, вместо открытия мёртвой ссылки.</summary>
    private void ShowAtlasUnavailableNotice()
    {
        try
        {
            _betaNoticeWindow?.Close();
            _snapshotNoticeWindow?.Close();
            _atlasNoticeWindow?.Close();

            var window = NoticeWindow.ForAtlasUnavailable();
            _atlasNoticeWindow = window;
            window.Closed += (_, _) =>
            {
                if (ReferenceEquals(_atlasNoticeWindow, window))
                {
                    _atlasNoticeWindow = null;
                }
            };
            PositionChanged += (_, _) => PlaceNoticeWindow(_atlasNoticeWindow);
            SizeChanged += (_, _) => PlaceNoticeWindow(_atlasNoticeWindow);
            window.Show(this);
            PlaceNoticeWindow(window);
        }
        catch (Exception ex)
        {
            Log.Write("атлас: предупреждение не показано — " + ex.Message);
            _vm.ShowFlash("SiaPLC-Atlas не запущен — запустите локальный атлас", MainViewModel.MessageKind.Error);
        }
    }

    /// <summary>Показать один раз за запуск крупное уведомление о бета-версии.</summary>
    private void ShowBetaNoticeOnce()
    {
        if (_betaNoticeDismissed || !IsVisible)
        {
            return;
        }

        if (_betaNoticeWindow is null)
        {
            var notice = NoticeWindow.ForBeta(StartManualSiaUpdater);
            _betaNoticeWindow = notice;
            notice.Closed += (_, _) =>
            {
                _betaNoticeWindow = null;
                _betaNoticeDismissed = true;
                Log.Write("бета-уведомление: закрыто");
            };
            PositionChanged += (_, _) => PlaceNoticeWindow(_betaNoticeWindow);
            SizeChanged += (_, _) => PlaceNoticeWindow(_betaNoticeWindow);
            MiniBar.SizeChanged += (_, _) => PlaceNoticeWindow(_betaNoticeWindow);
            if (!_betaStoreCheckStarted)
            {
                _betaStoreCheckStarted = true;
                _ = CheckBetaStoreUpdateAsync(notice);
            }
        }

        if (!_betaNoticeWindow.IsVisible)
        {
            _betaNoticeWindow.Show(this);
            Log.Write("бета-уведомление: показано");
        }

        Dispatcher.UIThread.Post(() => PlaceNoticeWindow(_betaNoticeWindow), DispatcherPriority.Loaded);
    }

    /// <summary>Тихо спросить Store, нет ли версии новее установленной; только подсказка в стартовом окне.</summary>
    private async Task CheckBetaStoreUpdateAsync(NoticeWindow notice)
    {
        try
        {
            UpdateCheckResult result = await UpdateCheckService.CheckStoreAsync(AppConfig.ProgramId, AppConfig.Version);
            if (!result.HasNewVersion || string.IsNullOrWhiteSpace(result.LatestVersion)) return;
            if (!ReferenceEquals(notice, _betaNoticeWindow)) return;
            notice.ShowStoreUpdateAvailable(result.LatestVersion);
            Log.Write("бета-уведомление: в Store доступна новая версия " + result.LatestVersion);
        }
        catch (Exception error)
        {
            Log.Write("бета-уведомление: проверка Store не удалась — " + error.GetType().Name + ": " + error.Message);
        }
    }

    /// <summary>Явный ручной запуск SiaUpdater из папки программы — только по кнопке в стартовом окне.</summary>
    private void StartManualSiaUpdater()
    {
        string exe = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "SiaUpdater.exe"));
        if (!File.Exists(exe))
        {
            Log.Write("SiaUpdater: ручной запуск не выполнен — рядом с программой нет SiaUpdater.exe");
            _vm.ShowFlash("Рядом с программой нет SiaUpdater.exe — обновление недоступно.", MainViewModel.MessageKind.Error);
            return;
        }

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = exe,
                WorkingDirectory = AppContext.BaseDirectory,
                UseShellExecute = true
            });
            Log.Write("SiaUpdater: ручной запуск по кнопке «Обновление» — " + exe);
        }
        catch (Exception ex)
        {
            Log.Write("SiaUpdater: ручной запуск не удался — " + ex.GetType().Name + ": " + ex.Message);
            _vm.ShowFlash("Не удалось запустить SiaUpdater", MainViewModel.MessageKind.Error);
        }
    }

    /// <summary>Держать уведомление под панелями, по центру видимой части окна.</summary>
    private void PlaceNoticeWindow(NoticeWindow? window)
    {
        if (window is null || !window.IsVisible || !IsVisible)
        {
            return;
        }

        var scale = RenderScaling > 0.1 ? RenderScaling : 1.0;
        var left = this.PointToScreen(new Point(0, 0)).X;
        var right = this.PointToScreen(new Point(Math.Max(1, ClientSize.Width), 0)).X;
        var top = MiniBar.PointToScreen(new Point(0, Math.Max(1, MiniBar.Bounds.Height))).Y;
        var width = Math.Min(880.0, Math.Max(420.0, (right - left) / scale - 48.0));
        if (Math.Abs(window.Width - width) > 0.5)
        {
            window.Width = width;
        }

        var x = left + (right - left - width * scale) / 2.0;
        window.Position = new PixelPoint(
            (int)Math.Round(x),
            (int)Math.Round(top + 18.0 * scale));
    }

    private void ToggleHelp()
    {
        _helpOpen = !_helpOpen;
        ApplyHelpState();
        Log.Write(_helpOpen ? "справка: открыта" : "справка: закрыта");
    }

    /// <summary>
    /// Окно справки создаётся один раз и дальше только показывается: содержимое
    /// читается из папки «Справка» рядом с EXE, поэтому пересобирать программу
    /// ради новой статьи или картинки не нужно.
    /// </summary>
    private HelpWindow EnsureHelpWindow()
    {
        if (_helpWindow is not null)
        {
            return _helpWindow;
        }

        var document = HelpCatalog.Load(AppContext.BaseDirectory);
        _helpWindow = new HelpWindow(document, AppContext.BaseDirectory);
        _helpWindow.IsProgramClosing = () => _reallyExit;
        _helpWindow.Dismissed += () => Dispatcher.UIThread.Post(() =>
        {
            _helpOpen = false;
            ApplyHelpState();
            Log.Write("справка: закрыта");
        });

        // Окно справки едет вместе с главным: двигается, растягивается, меняет панель.
        PositionChanged += (_, _) => PlaceHelpWindow();
        SizeChanged += (_, _) => PlaceHelpWindow();
        MiniBar.SizeChanged += (_, _) => PlaceHelpWindow();
        return _helpWindow;
    }

    private void ApplyHelpState()
    {
        if (_helpButton is not null)
        {
        _helpButton.Background = ThemeManager.Br(_helpOpen ? "ThAccentBrush" : "ThAccentSoftBrush");
        }

        if (!_helpOpen)
        {
            _helpWindow?.Hide();
            return;
        }

        var window = EnsureHelpWindow();
        if (!IsVisible)
        {
            return;
        }

        PlaceHelpWindow();
        window.Reveal(this);

        PlaceHelpWindow();
        RaisePanel(window);
    }

    /// <summary>
    /// Справка занимает всю площадь ниже кастомной панели: верхние кнопки остаются
    /// видны и доступны, а схема, полоса сообщений и подвал уходят под неё.
    /// </summary>
    private void PlaceHelpWindow()
    {
        if (_helpWindow is null || !IsVisible || MiniBar.Bounds.Width <= 0)
        {
            return;
        }

        var scale = RenderScaling > 0.1 ? RenderScaling : 1.0;
        var left = MiniBar.PointToScreen(new Point(0, 0)).X;
        var top = MiniBar.PointToScreen(new Point(0, Math.Max(1, MiniBar.Bounds.Height))).Y;
        var right = MiniBar.PointToScreen(new Point(Math.Max(1, MiniBar.Bounds.Width), 0)).X;
        var bottom = this.PointToScreen(new Point(0, Math.Max(1, ClientSize.Height))).Y;

        // Точки уже в физических пикселях: Position — в них, Width/Height — в DIP.
        _helpWindow.Position = new PixelPoint(left, top);
        var width = Math.Max(480.0, (right - left) / scale);
        var height = Math.Max(320.0, (bottom - top) / scale);
        if (Math.Abs(_helpWindow.Width - width) > 0.5)
        {
            _helpWindow.Width = width;
        }

        if (Math.Abs(_helpWindow.Height - height) > 0.5)
        {
            _helpWindow.Height = height;
        }
    }

    /// <summary>
    /// Ручка внизу окна журнала: тянем мышь — окно журнала становится выше или ниже,
    /// а выбранная высота запоминается в настройках. Сама схема под журналом не двигается.
    /// Считаем по экранной координате курсора: ручка едет вместе с окном, и в
    /// координатах самой ручки высота «убегала» бы от мыши.
    /// </summary>
    private void WireLogSplitter()
    {
        var dragging = false;
        var startY = 0.0;
        var startHeight = 0.0;

        LogSplitter.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(LogSplitter).Properties.IsLeftButtonPressed)
            {
                return;
            }

            dragging = true;
            startY = LogSplitter.PointToScreen(e.GetPosition(LogSplitter)).Y;
            startHeight = _logHeight;
            e.Pointer.Capture(LogSplitter);
            e.Handled = true;
        };

        LogSplitter.PointerMoved += (_, e) =>
        {
            if (!dragging)
            {
                return;
            }

            var screenY = LogSplitter.PointToScreen(e.GetPosition(LogSplitter)).Y;
            var renderScale = RenderScaling > 0.1 ? RenderScaling : 1.0;
            var height = Math.Clamp(startHeight + (screenY - startY) / renderScale / UiZoomFactor,
                LogPanelSettings.Min, LogPanelSettings.Max);
            _logHeight = height;
            if (_logWindow is not null)
            {
                _logWindow.Height = (height + LogSplitterHeight) * UiZoomFactor;
            }

            e.Handled = true;
        };

        LogSplitter.PointerReleased += (_, e) =>
        {
            if (!dragging)
            {
                return;
            }

            dragging = false;
            LogPanelSettings.Save(AppContext.BaseDirectory, _logHeight);
            e.Pointer.Capture(null);
            e.Handled = true;
        };
    }

    /// <summary>Метрики сборки в шапку правой колонки: RAM, Flash и время PlatformIO.</summary>
    private void UpdateBuildMetrics(string line)
    {
        var changed = false;

        var ram = RamRx.Match(line);
        if (ram.Success)
        {
            _ramText = "RAM " + ram.Groups[1].Value.Replace('.', ',') + " %";
            changed = true;
        }

        var flash = FlashRx.Match(line);
        if (flash.Success)
        {
            _flashText = "Flash " + flash.Groups[1].Value.Replace('.', ',') + " %";
            changed = true;
        }

        var took = TookRx.Match(line);
        if (took.Success)
        {
            _tookText = took.Groups[1].Value.Replace('.', ',') + " с";
            changed = true;
        }

        if (!changed)
        {
            return;
        }

        LogMetrics.Text = string.Join(" · ", new[] { _ramText, _flashText, _tookText }
            .Where(part => !string.IsNullOrEmpty(part)));
    }

    private void ResetBuildMetrics()
    {
        _ramText = null;
        _flashText = null;
        _tookText = null;
        LogMetrics.Text = string.Empty;
    }

    private static bool AtBottom(ScrollViewer view) =>
        view.Offset.Y + view.Viewport.Height >= view.Extent.Height - 4;

    /// <summary>Порция из каналов в списки панели: раз в 120 мс, только если что-то пришло.</summary>
    private void FlushLog()
    {
        SyncChannel(LogChannel.System, _systemRows, LogSysScroll, 0, _stickSystem, false);
        SyncChannel(LogChannel.Build, _buildRows, LogBuildScroll, 1, _stickBuild, _buildErrorsOnly);
    }

    private void SyncChannel(LogChannel channel, ObservableCollection<LogRow> rows, ScrollViewer scroll,
        int slot, bool stick, bool errorsOnly)
    {
        var revision = SessionLog.Revision(channel);
        if (revision == _logRevision[slot])
        {
            return;
        }

        _logRevision[slot] = revision;
        var lines = SessionLog.Lines(channel);

        // Строк стало меньше — канал почистили: начинаем список заново.
        if (lines.Count < _logShown[slot])
        {
            rows.Clear();
            _logShown[slot] = 0;
        }

        var appended = false;
        for (var index = _logShown[slot]; index < lines.Count; index++)
        {
            var row = lines[index];
            if (errorsOnly && row.Kind == LogKind.Info)
            {
                continue;
            }

            rows.Add(row);
            appended = true;
        }

        _logShown[slot] = lines.Count;
        if (appended && stick)
        {
            scroll.ScrollToEnd();
        }
    }

    private async Task CopyLog(LogChannel channel)
    {
        var errorsOnly = channel == LogChannel.Build && _buildErrorsOnly;
        var text = SessionLog.Text(channel, errorsOnly);
        if (text.Length == 0)
        {
            _vm.ShowFlash("журнал пуст — копировать нечего");
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            _vm.ShowFlash("буфер обмена недоступен");
            return;
        }

        await clipboard.SetTextAsync(text);
        _vm.ShowFlash("скопировано: " + (channel == LogChannel.System ? "система" : "сборка") +
                      (errorsOnly ? " (только предупреждения и ошибки)" : string.Empty) +
                      " · " + text.Length + " символов");
    }

    private void ClearLog(LogChannel channel)
    {
        SessionLog.Clear(channel);
        (channel == LogChannel.System ? _systemRows : _buildRows).Clear();

        var slot = (int)channel;
        _logShown[slot] = 0;
        _logRevision[slot] = SessionLog.Revision(channel);
        _vm.ShowFlash(channel == LogChannel.System ? "системный журнал очищен" : "журнал сборки очищен");
    }

    /// <summary>Фильтр правой колонки: только предупреждения и ошибки — удобно при отладке.</summary>
    private void ToggleBuildErrors()
    {
        _buildErrorsOnly = !_buildErrorsOnly;
        if (_buildErrorsOnly)
        {
            LogBuildErrors.Classes.Add("active");
        }
        else
        {
            LogBuildErrors.Classes.Remove("active");
        }

        _buildRows.Clear();
        _logShown[1] = 0;
        _logRevision[1] = -1;
        FlushLog();
        _vm.ShowFlash(_buildErrorsOnly ? "журнал сборки: только предупреждения и ошибки" : "журнал сборки: все строки");
    }

    private void ShowSettings()
    {
        var context = new SettingsContext
        {
            ProgramId = AppConfig.ProgramId,
            ProgramName = AppConfig.ProgramName,
            Version = AppConfig.Version,
            Mode = "debug",
            ProgramDir = AppContext.BaseDirectory,
            GeneralRows = new List<(string, string)>
            {
                ("Проект", _projects.CurrentProjectName),
                ("Схема", _vm.Blocks + " блоков / " + _vm.Wires + " проводов"),
                ("API", "http://127.0.0.1:" + AppConfig.ApiPort + "/"),
                ("WebView2", WebHost.LastError ?? "работает"),
                ("Страница", AppConfig.StartUrl)
            }
        };

        _vm.ShowFlash("открыты настройки");
        try
        {
            SettingsWindow.ShowSettings(this, context, ChangeLanguage, StartManualSiaUpdater);
        }
        catch (Exception ex)
        {
            Log.Write("настройки: окно не открылось — " + ex);
            throw;
        }
    }

    // ── WebView2: сообщения из редактора ───────────────────────────────────
    private void WireWebHost()
    {
        WebHost.Ready += (_, _) =>
        {
            _vm.OnWebReady();
            Log.Write("web ready: --projects=" + StartupArgs.ShowProjects
                + "; проект=" + (StartupArgs.ProjectPath ?? "нет"));
            if (StartupArgs.ShowProjects)
            {
                StartupArgs.ShowProjects = false;
                Log.Write("web ready: диспетчер будет показан через 1 с");
                DispatcherTimer.RunOnce(
                    () =>
                    {
                        Log.Write("web ready: показываю диспетчер");
                        ShowProjects();
                    },
                    TimeSpan.FromMilliseconds(1000));
            }
        };
        WebHost.Failed += (_, error) => _vm.OnWebFailed(error);
        WebHost.WebMessage += (_, json) => OnWebMessage(json);
        // Новая загрузка страницы: команды до ready не дойдут — выбор пользователя
        // запоминаем и применим, когда страница сообщит о готовности.
        WebHost.NavigationStarted += (_, _) =>
        {
            _pageReady = false;
            // Новая страница ещё не присылала наложения: старое предупреждение
            // относилось к прежней схеме.
            _vm.SetOverlaps(Array.Empty<string>());
        };
    }

    private void WireProjectService()
    {
        _projects.SchemeReady += json =>
        {
            PostJson("{\"type\":\"scheme\",\"scheme\":" + json + "}");
            UpdateCounters(json);
        };

        _projects.Message += payload =>
        {
            PostJson(JsonSerializer.Serialize(payload));
            var type = payload.TryGetValue("type", out var value) ? value as string : null;
            if (type == "saved")
            {
                _vm.ShowFlash("Схема сохранена");
            }
        };

        _projects.ProjectChanged += _ =>
        {
            // Новый проект открыт: индикатор несохранённых изменений сбрасываем.
            _schemeDirty = false;
            _vm.SetProject(_projects.CurrentProjectLabel);
            UpdateProjectPath();
            UpdateBadge();
        };
    }

    /// <summary>
    /// Ответ прокси к плате, упакованный в сообщение странице: {type:"board-signals", ok:…}.
    /// Страница на fbd.local не видит /api/* (там папка web), поэтому монитор ходит сообщениями.
    /// </summary>
    private string BoardMessage(string type, string kind, string method, string body)
    {
        var response = _board?.Handle(method, "/api/board/" + kind, string.Empty, body);
        var text = response is null
            ? "{\"ok\":false,\"error\":\"монитор недоступен\"}"
            : System.Text.Encoding.UTF8.GetString(response.Body);
        return "{\"type\":\"" + type + "\"," + text.TrimStart('{');
    }

    private void OnWebMessage(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("type", out var typeElement))
            {
                return;
            }

            switch (typeElement.GetString())
            {
                case "palette":
                    Reply("palette", PaletteService.Load(AppContext.BaseDirectory));
                    break;

                case "ready":
                    // Страница перезагрузилась: отдаём схему открытого проекта.
                    _webTextInputFocused = false;
                    _projects.NotifyScheme(_projects.StartupSchemeJson ?? _projects.CurrentSchemeJson());
                    PostJson("{\"type\":\"project\",\"path\":" +
                             JsonSerializer.Serialize(_projects.CurrentProjectPath ?? string.Empty) +
                             ",\"readOnly\":" + (_projects.IsCurrentReadOnly ? "true" : "false") + "}");
                    // Спрашиваем у редактора текущую сетку и состояние панелей.
                    PostJson("{\"type\":\"cmd:grid-size\"}");
                    PostJson("{\"type\":\"cmd:panels-state\"}");
                    // И каким цветом человек покрасил холст в прошлый раз.
                    PostJson("{\"type\":\"cmd:bg-ask\"}");
                    // Страница готова принимать команды. Если пользователь щёлкал монитор
                    // во время загрузки, применяем его выбор; иначе монитор остаётся
                    // выключенным — после перезагрузки страница его не держит.
                    _pageReady = true;
                    _projectsOpen = false;
                    _ideasOpen = false;
                    ApplyOverlayButtons();
                    SendThemeToWeb();
                    SendPortTypeModeToWeb();
                    SendWireHitToleranceToWeb();
                    SendFitExtraZoomToWeb();
                    ApplyMonitorAfterReady();
                    // Новая/перезагруженная страница ещё не знает выбранный порт,
                    // скорость и состояние монитора — отдаём их даже без изменений.
                    UpdateSerialUiState(force: true);
                    // Один снимок при открытии проекта: история работы копится сама.
                    // Пауза — чтобы схема и панель успели нарисоваться: иначе в кадр
                    // попадает пустой холст, и «снимок есть, а смотреть нечего».
                    var shotTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
                    shotTimer.Tick += (_, _) =>
                    {
                        shotTimer.Stop();
                        _ = SaveSchemeShotAsync("открытие проекта");
                    };
                    shotTimer.Start();
                    break;

                case "ui:grid":
                    if (root.TryGetProperty("size", out var gridSize) && gridSize.TryGetInt32(out var size))
                    {
                        if (_gridBox is not null)
                        {
                            var text = size.ToString();
                            if (_gridBox.Items.Contains(text))
                            {
                                _suppressUi = true;
                                _gridBox.SelectedItem = text;
                                _suppressUi = false;
                            }
                        }
                    }

                    if (root.TryGetProperty("snap", out var snapElement) && _snapToggle is not null)
                    {
                        _suppressUi = true;
                        _snapToggle.IsChecked = snapElement.GetBoolean();
                        _suppressUi = false;
                    }
                    break;

                // Цвет фона холста: страница помнит его сама, а кнопка показывает прямоугольник.
                case "ui:bg":
                    _bgColor = Text(root, "color");
                    PaintBackgroundSwatch();
                    break;

                // Ctrl+M из холста: фокус в WebView не отдаёт клавишу окну, поэтому
                // страница просит переключить монитор, а переключает кнопка ▶.
                case "monitor-hotkey":
                    if (_monitorToggle is not null)
                    {
                        _monitorToggle.IsChecked = _monitorToggle.IsChecked != true;
                    }

                    break;

                // F1, Ctrl+L из WebView: там клавиши не доходят до окна.
                case "atlas-hotkey":
                    OpenAtlasInBrowser();
                    break;

                case "log-hotkey":
                    ToggleLog();
                    break;

                case "ui:language":
                    ChangeLanguage(Text(root, "code"));
                    break;

                case "ui:panels":
                    _panels.left = root.TryGetProperty("left", out var left) && left.GetBoolean();
                    _panels.right = root.TryGetProperty("right", out var right) && right.GetBoolean();
                    _panels.serial = root.TryGetProperty("serial", out var serial) && serial.GetBoolean();
                    SyncPanelToggles();
                    break;

                // Фокус внутри поля WebView: даже если ключ дошёл до нативного окна,
                // F1–F4 и Ctrl+L/M не должны переключать панели во время набора.
                case "ui:typing":
                    _webTextInputFocused = root.TryGetProperty("typing", out var typingElement) &&
                                           typingElement.ValueKind == JsonValueKind.True;
                    break;

                // Фактическая видимость окон «Проекты» и «Идея» из WebView.
                // Так подсветка кнопки гаснет и при закрытии окна крестиком/Escape.
                case "ui:overlays":
                    _projectsOpen = root.TryGetProperty("projects", out var projectsEl) && projectsEl.GetBoolean();
                    _ideasOpen = root.TryGetProperty("ideas", out var ideasEl) && ideasEl.GetBoolean();
                    ApplyOverlayButtons();
                    break;

                // Состояние живого монитора из страницы: подключение, IP с числом сигналов
                // или ошибка связи. Показываем рядом с кнопкой ▶ в панели команд.
                case "ui:monitor":
                    SetMonitorStatus(
                        Text(root, "state"),
                        Text(root, "host"),
                        root.TryGetProperty("count", out var monitorCount) && monitorCount.TryGetInt32(out var count) ? count : 0,
                        Text(root, "text"));
                    break;

                // Страница сообщает, есть ли что отменять/возвращать и не блокирует ли симуляция.
                case "ui:page":
                {
                    var pageName = Text(root, "name");
                    var pageComment = Text(root, "comment");
                    var pageCount = root.TryGetProperty("count", out var pageCountEl) &&
                                    pageCountEl.TryGetInt32(out var pageCountValue)
                        ? pageCountValue
                        : 0;
                    var pageIndex = root.TryGetProperty("index", out var pageIndexEl) &&
                                    pageIndexEl.TryGetInt32(out var pageIndexValue)
                        ? pageIndexValue
                        : 1;
                    UpdateActivePageButton(pageName, pageComment, pageCount, pageIndex);
                    break;
                }

                case "ui:history":
                {
                    var canUndo = root.TryGetProperty("canUndo", out var undoEl) && undoEl.GetBoolean();
                    var canRedo = root.TryGetProperty("canRedo", out var redoEl) && redoEl.GetBoolean();
                    var simOn = root.TryGetProperty("sim", out var simEl) && simEl.GetBoolean();
                    if (_undoButton is not null)
                    {
                        _undoButton.IsEnabled = canUndo && !simOn;
                        ToolTip.SetTip(_undoButton, simOn
                            ? "В режиме симуляции отмена заблокирована"
                            : canUndo ? "Отменить действие (Ctrl+Z)" : "Нечего отменять");
                    }
                    if (_redoButton is not null)
                    {
                        _redoButton.IsEnabled = canRedo && !simOn;
                        ToolTip.SetTip(_redoButton, simOn
                            ? "В режиме симуляции возврат заблокирован"
                            : canRedo ? "Опять вернуть (Ctrl+Y / Ctrl+Shift+Z)" : "Нечего возвращать");
                    }
                    break;
                }

                // Страница сообщает, отличается ли схема от последнего сохранения.
                // Индикатор — звёздочка у названия проекта в панели.
                case "ui:dirty":
                    _schemeDirty = root.TryGetProperty("dirty", out var dirtyElement) && dirtyElement.GetBoolean();
                    UpdateBadge();
                    break;

                case "ports":
                    RefreshPorts(initial: false);
                    Reply("ports", _vm.Ports.Select(port => port.PortName).ToList());
                    break;

                case "serial-connect":
                    if (!_buildRunning)
                    {
                        var requestedPort = Text(root, "port");
                        if (!string.IsNullOrWhiteSpace(requestedPort))
                        {
                            SelectSerialPort(requestedPort);
                        }

                        if (!_serial.IsOpen)
                        {
                            OpenSerialMonitor();
                        }
                    }
                    break;

                case "serial-disconnect":
                    CloseSerialMonitor();
                    break;

                case "serial-toggle":
                    ToggleSerialMonitor();
                    break;

                case "serial-baud":
                    if (root.TryGetProperty("baud", out var baudElement) && baudElement.TryGetInt32(out var requestedBaud))
                    {
                        SelectMonitorBaud(requestedBaud);
                    }
                    break;

                case "build":
                    StartBuild(root);
                    break;

                // Обратный счётчик связей: страница схемы живёт на fbd.local, где /api/*
                // отдан файлам, поэтому цифру приносим сообщением из того же API.
                case "panel-links":
                {
                    var linksJson = _panelApi?.LinksJson(Text(root, "case"));
                    if (linksJson is not null)
                    {
                        PostJson(JsonSerializer.Serialize(new Dictionary<string, object?>
                        {
                            ["type"] = "panel-links",
                            ["json"] = linksJson
                        }));
                    }
                    break;
                }

                // Живой монитор схемы: значения с платы. Страница живёт на fbd.local,
                // где /api/* отдан файлам, поэтому ходим не HTTP, а сообщениями.
                case "board-poll":
                    _ = Task.Run(() => PostJson(BoardMessage("board-signals", "signals", "GET", string.Empty)));
                    break;

                case "board-command":
                    _ = Task.Run(() => PostJson(BoardMessage("board-result", "command", "POST", json)));
                    break;

                case "load":
                    _projects.NotifyScheme(_projects.CurrentSchemeJson());
                    break;

                case "save":
                    _ = SaveAndReport(root, false);
                    break;

                case "save-as":
                    _ = SaveAndReport(root, true);
                    break;

                case "open-project":
                    Reply("projects", _projects.ListProjects());
                    break;

                // Диспетчер: страница просит снимки выбранного проекта (папки
                // «Скриншот FBD» и «Скриншот HMI»). Файл читается здесь и уходит
                // картинкой в данных — странице не нужен доступ к диску.
                case "project-shots":
                {
                    var shotDir = Text(root, "dir");
                    _ = Task.Run(() => PostJson(ProjectShotsJson(shotDir)));
                    break;
                }

                case "open-path":
                {
                    // Переключение проекта при несохранённой схеме: сначала выбор
                    // «Сохранить / Не сохранять / Отмена».
                    var path = Text(root, "path");
                    _ = GuardThen(() => _projects.LoadProject(path), "Открыть другой проект?");
                    break;
                }

                case "new-project":
                {
                    var name = Text(root, "name");
                    var user = Text(root, "user");
                    var description = Text(root, "description");
                    _ = GuardThen(() =>
                    {
                        var created = _projects.CreateProject(name, user, description);
                        if (!string.IsNullOrWhiteSpace(created))
                        {
                            PostProjectsMessage(created, created: true);
                        }
                    }, "Создать новый проект?");
                    break;
                }

                case "edit-project":
                {
                    var path = Text(root, "path");
                    var name = Text(root, "name");
                    var user = Text(root, "user");
                    var description = Text(root, "description");
                    var currentAtStart = _projects.CurrentProjectPath ?? string.Empty;
                    _ = GuardThen(() =>
                    {
                        var edited = _projects.EditProject(path, name, user, description);
                        if (string.IsNullOrWhiteSpace(edited))
                        {
                            return;
                        }

                        var currentWasEdited = currentAtStart.Length > 0
                            && string.Equals(Path.GetFullPath(currentAtStart), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase);
                        var pathChanged = !string.Equals(Path.GetFullPath(edited), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase);
                        if (currentWasEdited && pathChanged)
                        {
                            _projects.LoadProject(edited);
                        }
                        PostProjectsMessage(edited, edited: true);
                    }, "Редактировать проект?");
                    break;
                }

                case "duplicate-project":
                {
                    var path = Text(root, "path");
                    _ = GuardThen(() => _projects.DuplicateProject(path), "Сделать копию проекта?");
                    break;
                }

                case "copy-example":
                {
                    // Единственный способ получить редактируемую версию канона:
                    // исходник читается, новая папка создаётся у реального пользователя.
                    var path = Text(root, "path");
                    string? edited = null;
                    var currentPath = _projects.CurrentProjectPath;
                    if (!string.IsNullOrWhiteSpace(path)
                        && !string.IsNullOrWhiteSpace(currentPath)
                        && string.Equals(Path.GetFullPath(path), Path.GetFullPath(currentPath),
                            StringComparison.OrdinalIgnoreCase)
                        && root.TryGetProperty("scheme", out var exampleScheme))
                    {
                        edited = exampleScheme.GetRawText();
                    }

                    Action makeCopy = () =>
                    {
                        var copy = _projects.CopyExampleToUser(path, null, edited);
                        if (!string.IsNullOrWhiteSpace(copy))
                        {
                            RefreshUserCatalog();
                            _vm.ShowFlash("Создана ваша копия учебного примера — теперь её можно редактировать и собирать.");
                        }
                    };

                    if (edited is not null)
                    {
                        // Копируем именно открытую в памяти версию примера: правки не теряются.
                        makeCopy();
                    }
                    else
                    {
                        // Другой пример из диспетчера: несохранённую работу текущего проекта не теряем.
                        _ = GuardThen(makeCopy, "Создать вашу копию примера?");
                    }
                    break;
                }

                case "delete-project":
                    _projects.DeleteProject(Text(root, "path"));
                    RefreshUserCatalog();
                    break;

                // Диспетчер проектов: открыть панель выбранного проекта по его scheme.json.
                // Папка проекта — это и есть case для HMI-редактора.
                case "open-hmi":
                {
                    var path = Text(root, "path");
                    var folder = Path.GetDirectoryName(path);
                    if (!string.IsNullOrWhiteSpace(folder) && _projects.IsReadOnlyPath(Path.Combine(folder, "scheme.json")))
                    {
                        _vm.ShowFlash(SystemExamples.ReadOnlyMessage, MainViewModel.MessageKind.Error);
                        break;
                    }

                    var caseId = string.IsNullOrWhiteSpace(folder)
                        ? string.Empty
                        : Path.GetRelativePath(_projects.ProjectsDir, folder).Replace('\\', '/');
                    OpenPanelEditorFor(caseId);
                    break;
                }

                case "open-aistudio":
                {
                    var path = Text(root, "path");
                    var folder = Directory.Exists(path) ? path : Path.GetDirectoryName(path);
                    if (!string.IsNullOrWhiteSpace(folder) && _projects.IsReadOnlyPath(Path.Combine(folder, "scheme.json")))
                    {
                        _vm.ShowFlash(SystemExamples.ReadOnlyMessage, MainViewModel.MessageKind.Error);
                        break;
                    }

                    if (!string.IsNullOrWhiteSpace(folder))
                    {
                        TryOpenAiStudio(folder);
                    }

                    break;
                }

                case "create-shortcut":
                    if (TryCreateDispatcherShortcut(out var shortcutMessage))
                    {
                        _vm.ShowFlash(shortcutMessage);
                    }
                    else
                    {
                        _vm.ShowFlash(shortcutMessage, MainViewModel.MessageKind.Error);
                    }

                    break;

                case "project-zip":
                    _ = PackProjectAsync(Text(root, "path"));
                    break;

                case "ui:zoom":
                    if (root.TryGetProperty("value", out var zoomElement) && zoomElement.TryGetDouble(out var zoom))
                    {
                        _vm.SetZoom(zoom);
                    }
                    break;

                // Всплывающие сообщения редактора: показываем их в полосе сообщений окна,
                // а не поверх холста внизу.
                case "ui:message":
                    _vm.ShowFlash(Text(root, "text"), Text(root, "kind") switch
                    {
                        "err" => MainViewModel.MessageKind.Error,
                        "ok" => MainViewModel.MessageKind.Success,
                        _ => MainViewModel.MessageKind.Info
                    });
                    break;

                // Наложение карточек: редактор присылает набор ID только при изменении.
                // Пустой набор — наложений нет. Пока размеры неизвестны, сообщения нет
                // и последнее известное предупреждение не сбрасывается.
                case "ui:overlaps":
                {
                    var ids = new List<string>();
                    if (root.TryGetProperty("ids", out var idsElement)
                        && idsElement.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in idsElement.EnumerateArray())
                        {
                            if (item.ValueKind == JsonValueKind.String
                                && item.GetString() is { Length: > 0 } id)
                            {
                                ids.Add(id);
                            }
                        }
                    }

                    _vm.SetOverlaps(ids);
                    break;
                }

                case "panel-editor":
                    if (_projects.IsCurrentReadOnly)
                    {
                        _vm.ShowFlash(SystemExamples.ReadOnlyMessage, MainViewModel.MessageKind.Error);
                        break;
                    }

                    Dispatcher.UIThread.Post(OpenPanelEditor);
                    break;

                case "idea-list":
                {
                    var category = Text(root, "category");
                    _ = Task.Run(() =>
                    {
                        var result = _ideas.List(category);
                        PostJson(JsonSerializer.Serialize(new Dictionary<string, object?>
                        {
                            ["type"] = "idea-list-result",
                            ["ok"] = result.Ok,
                            ["json"] = result.Json
                        }));
                    });
                    break;
                }

                case "send-idea":
                {
                    var kind = Text(root, "kind") is { Length: > 0 } k ? k : "Идея";
                    var text = Text(root, "text");
                    var author = Text(root, "author");
                    var category = Text(root, "category") is { Length: > 0 } c ? c : "other";
                    var project = Text(root, "project") is { Length: > 0 } p ? p : AppConfig.ProgramName;
                    var anonymous = root.TryGetProperty("anonymous", out var anonymousElement)
                                    && anonymousElement.ValueKind == JsonValueKind.True;
                    _ = Task.Run(() =>
                    {
                        var result = _ideas.Send(kind, category, text, author, true, anonymous, project);
                        PostJson(JsonSerializer.Serialize(new Dictionary<string, object?>
                        {
                            ["type"] = "idea-result",
                            ["ok"] = result.Ok,
                            ["message"] = result.Message
                        }));
                    });
                    break;
                }

                case "open-url":
                {
                    var url = Text(root, "url");
                    if (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                        || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                            {
                                FileName = url,
                                UseShellExecute = true
                            });
                        }
                        catch (Exception ex)
                        {
                            Log.Write("открыть ссылку: " + ex.Message);
                        }
                    }
                    break;
                }

                case "open-projects-folder":
                    try
                    {
                        Directory.CreateDirectory(_projects.ProjectsDir);
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = "explorer.exe",
                            Arguments = "\"" + _projects.ProjectsDir + "\"",
                            UseShellExecute = true
                        });
                    }
                    catch (Exception ex)
                    {
                        Log.Write("папка проектов: " + ex.Message);
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            _vm.ShowFlash("сообщение редактора не разобрано: " + ex.Message);
            Log.Write("сообщение страницы: " + ex);
        }
    }

    private async Task<bool> SaveFromPage(JsonElement root, bool saveAs)
    {
        var schemeJson = root.TryGetProperty("scheme", out var schemeElement)
            ? schemeElement.GetRawText()
            : _projects.CurrentSchemeJson();
        var saved = await _projects.SaveAsync(schemeJson, saveAs, PickSaveAsync);
        if (saved)
        {
            // Файл записан — схема совпадает с диском, звёздочка гаснет сразу,
            // не дожидаясь сообщения страницы.
            _schemeDirty = false;
            UpdateBadge();
        }

        return saved;
    }

    /// <summary>
    /// Сохранение по просьбе страницы. Результат важен вызывающему: если пользователь
    /// выбирал «Сохранить» перед закрытием или переходом, действие продолжается только
    /// после успешной записи.
    /// </summary>
    private async Task SaveAndReport(JsonElement root, bool saveAs)
    {
        bool saved;
        try
        {
            saved = await SaveFromPage(root, saveAs);
        }
        catch (Exception ex)
        {
            _vm.ShowFlash("Сохранение: " + ex.Message, MainViewModel.MessageKind.Error);
            saved = false;
        }

        _saveWait?.TrySetResult(saved);

        // Каждое сохранение оставляет снимок окна: история работы копится сама.
        if (saved)
        {
            _ = SaveSchemeShotAsync("после сохранения");
            RefreshUserCatalog();
        }
    }

    /// <summary>Окно PlatformIO: выбор папки, проверка записи, места и длины пути.</summary>
    private async void OpenPlatformIoDialog()
    {
        try
        {
            await PlatformIoDialog.AskAsync(this, Path.Combine(AppContext.BaseDirectory, "firmware"));
        }
        catch (Exception ex)
        {
            SessionLog.System("PlatformIO окно: " + ex.Message);
        }
    }

    /// <summary>
    /// Сборка: сначала сохраняем схему (иначе собиралось бы старое), затем в фоне
    /// FbdComposer.Build с прогрессом в статус-бар. Перед сборкой синхронно закрываем
    /// Serial-монитор. После успешной прошивки — короткий опрос порта для IP платы,
    /// затем порт снова свободен.
    /// </summary>
    private void StartBuild(JsonElement root)
    {
        string path;
        string schemeJson;
        try
        {
            path = _projects.SaveScheme(root);
            schemeJson = root.TryGetProperty("scheme", out var schemeElement) ? schemeElement.GetRawText() : "{}";
        }
        catch (Exception ex)
        {
            _vm.ShowFlash("Сборка: " + ex.Message, MainViewModel.MessageKind.Error);
            return;
        }

        StartBuildCore(path, schemeJson, Text(root, "port"));
    }

    /// <summary>
    /// Одна сборка по одной кнопке — из окна или из API. Схема уже сохранена,
    /// дальше всё одинаково: C++ из шаблонов, PlatformIO, при выбранном порте — прошивка.
    /// </summary>
    private void StartBuildCore(string path, string schemeJson, string port)
    {
        _buildRunning = true;
        _buildMessage = "сборка идёт";
        PostJson("{\"type\":\"build-start\",\"message\":\"Собираю C++ из шаблонов и запускаю PlatformIO…\"}");
        _vm.BeginTask("C++: собираю код прошивки из шаблонов");

        ResetBuildMetrics();
        SessionLog.BeginBuild("── сборка " + DateTime.Now.ToString("HH:mm") + " ──");
        SessionLog.Build("C++ из шаблонов: " + _vm.Blocks + " блоков, " + _vm.Wires + " проводов · порт " +
                         (_vm.SelectedPort ?? "не выбран (только сборка)"));

        // Свободный COM-порт нужен PlatformIO/esptool. После успешной прошивки
        // порт ненадолго откроется сам для поиска IP (см. ProbeBoardIpAfterFlashAsync).
        CloseSerialMonitorForBuild();
        Task.Run(() =>
        {
            try
            {
                var outcome = FbdComposer.Build(schemeJson, AppContext.BaseDirectory, port, message =>
                {
                    SessionLog.Build(message);
                    PostJson(JsonSerializer.Serialize(new Dictionary<string, object?>
                    {
                        ["type"] = "build-progress",
                        ["message"] = message
                    }));
                    Dispatcher.UIThread.Post(() =>
                    {
                        ShowBuildStage(message);
                        UpdateBuildMetrics(message);
                    });
                }, Path.GetDirectoryName(path));

                SessionLog.EndBuild(outcome.Ok, outcome.Message);
                _buildMessage = outcome.Message;
                PostJson(JsonSerializer.Serialize(new Dictionary<string, object?>
                {
                    ["type"] = "build-result",
                    ["ok"] = outcome.Ok,
                    ["message"] = outcome.Message,
                    ["path"] = path
                }));
                Dispatcher.UIThread.Post(() =>
                {
                    _vm.EndTask(outcome.Ok, outcome.Ok ? "сборка готова" : "сборка с ошибкой");
                    _vm.ShowFlash(outcome.Message,
                        outcome.Ok ? MainViewModel.MessageKind.Success : MainViewModel.MessageKind.Error);

                    // Каждая удачная сборка оставляет снимок схемы в папке проекта.
                    if (outcome.Ok)
                    {
                        _ = SaveSchemeShotAsync("после сборки");
                    }

                    // Прошили плату — она перезагружается. Через десять секунд снимаем
                    // её живую страницу: история работы пополняется сама, без кнопок.
                    if (outcome.Ok && !string.IsNullOrWhiteSpace(port) &&
                        !port.Equals("None", StringComparison.OrdinalIgnoreCase))
                    {
                        var ipProbe = ProbeBoardIpAfterFlashAsync(port);
                        ScheduleBoardShot(ipProbe);
                    }

                    // PlatformIO не найден — сразу показать окно выбора папки, а не только строку.
                    if (!outcome.Ok && outcome.Message.Contains("PlatformIO не найден", StringComparison.OrdinalIgnoreCase))
                    {
                        OpenPlatformIoDialog();
                    }
                });
            }
            catch (Exception ex)
            {
                SessionLog.EndBuild(false, "исключение: " + ex.Message);
                _buildMessage = "Сборка: " + ex.Message;
                PostJson(JsonSerializer.Serialize(new Dictionary<string, object?>
                {
                    ["type"] = "build-result",
                    ["ok"] = false,
                    ["message"] = "Сборка: " + ex.Message,
                    ["path"] = path
                }));
                Dispatcher.UIThread.Post(() =>
                {
                    _vm.EndTask(false, "сборка с ошибкой");
                    _vm.ShowFlash("Сборка: " + ex.Message, MainViewModel.MessageKind.Error);
                });
            }
            finally
            {
                _buildRunning = false;
                Dispatcher.UIThread.Post(() => UpdateSerialUiState());
            }
        });
    }

    /// <summary>
    /// Этап работы для правой части полосы сообщений: человек должен видеть,
    /// на каком шаге сборка и что она не зависла.
    /// </summary>
    private void ShowBuildStage(string message)
    {
        var text = message.ToLowerInvariant();
        if (text.Contains("код собран"))
        {
            _vm.SetTaskStage("C++ готово → PlatformIO: запускаю сборку прошивки");
        }
        else if (text.Contains("platformio не найден"))
        {
            _vm.SetTaskStage("PlatformIO не найден — нужен pio или python -m platformio");
        }
        else if (text.Contains("compiling"))
        {
            _vm.SetTaskStage("C++ готово → PlatformIO: компилирую блоки");
        }
        else if (text.Contains("linking"))
        {
            _vm.SetTaskStage("C++ готово → PlatformIO: компоную прошивку");
        }
        else if (text.Contains("uploading") || text.Contains("writing"))
        {
            _vm.SetTaskStage("C++ готово → прошивка: пишу в плату");
        }
        else if (text.Contains("success"))
        {
            _vm.SetTaskStage("C++ готово → PlatformIO: собрано");
        }
        else if (text.Contains("failed") || text.Contains("error"))
        {
            _vm.SetTaskStage("ошибка сборки — подробности в firmware\\build.log");
        }
        else
        {
            _vm.SetTaskStage(message);
        }
    }

    /// <summary>
    /// Библиотеки проекта — отдельная форма на весь экран: список, описания, версии
    /// и кнопка закачки в libs. Открывается из «Доп. настроек», а не с рабочей полосы.
    /// </summary>
    private async Task OpenLibrariesAsync()
    {
        try
        {
            // Владелец — открытая форма доп. настроек, иначе главное окно: диалог
            // не должен оказаться под полосой, из которой его позвали.
            var owner = _formOpen && _formWindow is not null ? (Window)_formWindow : this;
            await LibrariesWindow.ShowAsync(owner);
        }
        catch (Exception ex)
        {
            SessionLog.System("библиотеки: окно — " + ex.Message);
            _vm.ShowFlash("Библиотеки: " + ex.Message, MainViewModel.MessageKind.Error);
        }
    }

    /// <summary>
    /// Развернуть окно на весь монитор, перекрыв панель задач, и вернуть стартовый размер.
    /// Панель задач в Windows всегда поверх обычных окон, поэтому в этом режиме окно
    /// становится Topmost. Повторное нажатие возвращает размер и положение, с которыми
    /// программа запускалась (даже если в режиме разворота окно развернули кнопкой кита).
    /// </summary>
    private void ToggleBottomEdge()
    {
        if (_bottomButton is null)
        {
            return;
        }

        try
        {
            if (!_toBottom)
            {
                var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary ?? Screens.All.FirstOrDefault();
                if (screen is null)
                {
                    _vm.ShowFlash("не вижу монитор — не могу развернуть окно", MainViewModel.MessageKind.Error);
                    return;
                }

                var handle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
                var scale = RenderScaling > 0 ? RenderScaling : 1;
                var area = screen.Bounds;

                // Сначала обычное «во весь экран» средствами окна, затем точная подгонка
                // по физическому прямоугольнику: DIP и невидимые рамки давали полосу слева.
                if (WindowState != WindowState.Normal)
                {
                    WindowState = WindowState.Normal;
                }

                Width = Math.Max(MinWidth, area.Width / scale);
                Height = Math.Max(MinHeight, area.Height / scale);
                Position = new PixelPoint(area.X, area.Y);
                Topmost = true;

                var exact = handle != IntPtr.Zero &&
                            WindowPlacement.CoverClient(handle,
                                new WindowPlacement.Bounds(area.X, area.Y, area.Width, area.Height));
                Log.Write("окно: развёрнуто на весь экран " + area.Width + "x" + area.Height +
                          " px, масштаб " + scale + (exact ? ", подгонка по экрану" : ", подгонка не удалась"));

                _toBottom = true;
                _bottomButton.Content = "\uE73F";
                ToolTip.SetTip(_bottomButton, "Вернуть стартовый размер окна");
                _vm.ShowFlash("окно на весь монитор — панель задач перекрыта", MainViewModel.MessageKind.Success);
            }
            else
            {
                RestoreLaunchGeometry();
                _vm.ShowFlash("окно вернулось к стартовому размеру");
            }
        }
        catch (Exception ex)
        {
            Log.Write("окно: не удалось изменить размер — " + ex.Message);
            _vm.ShowFlash("Окно: " + ex.Message, MainViewModel.MessageKind.Error);
        }
    }

    /// <summary>
    /// Вернуть окно к стартовым размеру и положению. Развёрнутое состояние (кнопкой кита)
    /// снимаем до подгонки — иначе SetWindowPos игнорируется, и окно остаётся развёрнутым.
    /// </summary>
    private void RestoreLaunchGeometry()
    {
        Topmost = false;
        if (WindowState != WindowState.Normal)
        {
            WindowState = WindowState.Normal;
        }

        if (_launchSize.Width > 0 && _launchSize.Height > 0)
        {
            Width = _launchSize.Width;
            Height = _launchSize.Height;
            Position = _launchPosition;
        }

        var handle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (handle != IntPtr.Zero && _launchOuter is { } launch)
        {
            WindowPlacement.RestoreOuter(handle, launch);
        }

        _toBottom = false;
        if (_bottomButton is not null)
        {
            _bottomButton.Content = "\uE740";
            ToolTip.SetTip(_bottomButton, "Развернуть на весь экран (поверх панели задач)");
        }

        Log.Write("окно: вернулось к стартовому размеру " + Math.Round(_launchSize.Width) + "x" +
                  Math.Round(_launchSize.Height) + ", положение " + _launchPosition.X + "," + _launchPosition.Y);
    }

    /// <summary>
    /// Кнопка разворота кита меняет состояние окна. Наш полноэкранный режим от этого
    /// не ломается: Topmost снимаем (развёрнутое окно и так живёт обычной жизнью),
    /// а кнопка стрелок остаётся в состоянии «вернуть стартовый размер».
    /// </summary>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property != WindowStateProperty)
        {
            return;
        }

        if (_toBottom && WindowState != WindowState.Normal)
        {
            Topmost = false;
            Log.Write("окно: состояние сменено кнопкой кита (" + WindowState + ") — Topmost снят, " +
                      "стрелки вернут стартовый размер");
        }

        // После разворота или восстановления окна подождём, пока WebView получит
        // финальную геометрию. Сворачивание не должно менять камеру.
        if (_pageReady && WindowState != WindowState.Minimized)
        {
            PostJson("{\"type\":\"cmd:fit-after-layout\"}");
        }
    }

    /// <summary>
    /// Кнопки не меняют текст при смене порта. «Сборка» работает всегда,
    /// «Прошить» ждёт выбранный порт: без порта приглушена и объясняет причину.
    /// </summary>
    private void UpdateBuildButton()
    {
        var port = _vm.SelectedPort;
        var ready = !string.IsNullOrWhiteSpace(port);

        // Подписи и подсказки — через Loc.T: этот метод зовут после каждой смены
        // порта и языка, и голый русский текст вернул бы «Сборка» вместо «Build».
        if (_buildButton is not null)
        {
            UiLocalizer.SetText(_buildButton, "Сборка");
            _buildButton.IsEnabled = true;
            UiLocalizer.SetTip(_buildButton, "Собрать схему и проверить ошибки (плата не нужна)");
        }

        if (_flashButton is not null)
        {
            UiLocalizer.SetText(_flashButton, "Прошить");
            _flashButton.IsEnabled = ready;
            UiLocalizer.SetTip(_flashButton, ready
                ? "Собрать и залить прошивку в " + port
                : "Выберите COM-порт для прошивки");
        }
    }

    private static bool SamePort(string? left, string? right) =>
        string.Equals((left ?? string.Empty).Trim(), (right ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Перечислить COM-порты (без открытия) и аккуратно применить список к UI.
    /// Сохранённый/текущий порт остаётся выбранным, если доступен; иначе берётся
    /// сохранённый доступный или первый из списка. Открытием монитора этот метод
    /// не занимается: при исчезновении выбранного порта он только закрывает старый.
    /// </summary>
    private void RefreshPorts(bool initial)
    {
        IReadOnlyList<SerialPortInfo> discovered;
        try
        {
            discovered = _portDiscovery.Discover();
        }
        catch (Exception ex)
        {
            SessionLog.System("порты: " + ex.Message);
            discovered = Array.Empty<SerialPortInfo>();
        }

        var oldName = _vm.SelectedPort;
        _vm.SetPorts(discovered);

        SerialPortInfo? match = string.IsNullOrWhiteSpace(oldName)
            ? null
            : discovered.FirstOrDefault(port => SamePort(port.PortName, oldName));
        if (match is null && !string.IsNullOrWhiteSpace(_savedSerialPort))
        {
            match = discovered.FirstOrDefault(port => SamePort(port.PortName, _savedSerialPort));
        }

        if (match is null && discovered.Count > 0)
        {
            match = discovered[0];
        }

        var newName = match?.PortName ?? string.Empty;
        var changed = !SamePort(oldName, newName);

        _suppressPortEvent = true;
        try
        {
            if (_portBox is not null)
            {
                _portBox.ItemsSource = _vm.Ports;
                _portBox.SelectedItem = match;
            }

            if (changed)
            {
                _vm.SelectedPort = newName.Length == 0 ? null : newName;
            }
        }
        finally
        {
            _suppressPortEvent = false;
        }

        if (changed)
        {
            _savedSerialPort = newName;
            SerialSettingsStore.Save(AppContext.BaseDirectory, _savedSerialPort, _monitorBaud);
            SessionLog.System("порт: выбран " + (_vm.SelectedPort ?? "нет") +
                              ", доступно: " + (discovered.Count == 0
                                  ? "нет портов"
                                  : string.Join(", ", discovered.Select(port => port.PortName))));
            UpdateBuildButton();

            // Выбранный порт исчез: монитор закрываем синхронно. Новый порт
            // (если вместо исчезнувшего подставился другой) автоматически НЕ
            // открываем — только по явной кнопке «Открыть монитор».
            if (!_buildRunning && _serial.IsOpen && !SamePort(oldName, newName))
            {
                CloseSerialMonitor();
                return;
            }
        }

        if (initial)
        {
            SessionLog.System("порт: выбран " + (_vm.SelectedPort ?? "нет") +
                              ", доступно: " + (discovered.Count == 0
                                  ? "нет портов"
                                  : string.Join(", ", discovered.Select(port => port.PortName))));
        }

        UpdateSerialUiState();
    }

    /// <summary>Явный выбор человека в выпадающем списке. Если монитор открыт,
    /// старый порт закрывается и открывается новый; закрытый монитор не открываем.</summary>
    private void SelectSerialPort(string? portName)
    {
        var name = (portName ?? string.Empty).Trim();
        var chosen = _vm.Ports.FirstOrDefault(port => SamePort(port.PortName, name));
        var newName = chosen?.PortName ?? string.Empty;
        var oldName = _vm.SelectedPort ?? string.Empty;
        if (SamePort(oldName, newName))
        {
            UpdateBuildButton();
            UpdateSerialUiState();
            return;
        }

        if (chosen is null && name.Length > 0)
        {
            return;
        }

        if (_portBox is not null && !ReferenceEquals(_portBox.SelectedItem, chosen))
        {
            _suppressPortEvent = true;
            try
            {
                _portBox.SelectedItem = chosen;
            }
            finally
            {
                _suppressPortEvent = false;
            }
        }

        _vm.SelectedPort = newName.Length == 0 ? null : newName;
        _savedSerialPort = newName;
        SerialSettingsStore.Save(AppContext.BaseDirectory, _savedSerialPort, _monitorBaud);
        UpdateBuildButton();

        if (!_buildRunning && _serial.IsOpen)
        {
            if (newName.Length == 0)
            {
                CloseSerialMonitor();
            }
            else
            {
                RestartSerialMonitor();
            }
        }
        else
        {
            UpdateSerialUiState();
        }
    }

    private void SelectMonitorBaud(int baud)
    {
        if (!SerialSettingsStore.IsBaud(baud) || baud == _monitorBaud)
        {
            return;
        }

        _monitorBaud = baud;
        SerialSettingsStore.Save(AppContext.BaseDirectory, _savedSerialPort, _monitorBaud);
        if (_serial.IsOpen && !_buildRunning)
        {
            RestartSerialMonitor();
        }
        else
        {
            UpdateSerialUiState();
        }
    }

    private bool OpenSerialMonitor()
    {
        if (_buildRunning)
        {
            return false;
        }

        var port = _vm.SelectedPort;
        if (string.IsNullOrWhiteSpace(port))
        {
            _vm.ShowFlash("Выберите COM-порт для монитора", MainViewModel.MessageKind.Error);
            UpdateSerialUiState();
            return false;
        }

        var opened = _serial.Open(port, _monitorBaud, true, true);
        if (opened)
        {
            SessionLog.System("Serial-монитор: открыт " + port + " · " + _monitorBaud + " бод");
        }

        UpdateSerialUiState();
        return opened;
    }

    private void CloseSerialMonitor()
    {
        if (_serial.IsOpen)
        {
            _serial.Close();
        }

        UpdateSerialUiState();
    }

    private void RestartSerialMonitor()
    {
        if (_buildRunning)
        {
            return;
        }

        _serial.Close();
        if (!_serial.IsOpen)
        {
            OpenSerialMonitor();
        }
    }

    private void ToggleSerialMonitor()
    {
        if (_buildRunning)
        {
            return;
        }

        if (_serial.IsOpen)
        {
            CloseSerialMonitor();
        }
        else
        {
            OpenSerialMonitor();
        }
    }

    /// <summary>Перед PlatformIO/esptool синхронно освобождаем порт. После успешной
    /// прошивки его ненадолго откроет ProbeBoardIpAfterFlashAsync, а потом закроет.</summary>
    private void CloseSerialMonitorForBuild()
    {
        if (_serial.IsOpen)
        {
            _serial.Close();
        }

        UpdateSerialUiState(force: true);
    }

    private async Task OpenProjectAsync()
    {
        await _projects.OpenProjectAsync(PickOpenAsync);
    }

    // ── диалоги ────────────────────────────────────────────────────────────
    private async Task<string?> PickOpenAsync()
    {
        try
        {
            var start = await StorageProvider.TryGetFolderFromPathAsync(_projects.ProjectsDir);
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Открыть проект SiaPLC-FBD-Mini",
                AllowMultiple = false,
                SuggestedStartLocation = start,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("Схема SiaPLC-FBD-Mini") { Patterns = new[] { "*.json" } }
                }
            });

            return files.Count == 0 ? null : files[0].TryGetLocalPath();
        }
        catch (Exception ex)
        {
            _vm.ShowFlash("Открытие: " + ex.Message);
            return null;
        }
    }

    private async Task<string?> PickSaveAsync(string suggestedName)
    {
        try
        {
            var start = await StorageProvider.TryGetFolderFromPathAsync(_projects.ProjectsDir);
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Сохранить проект SiaPLC-FBD-Mini",
                SuggestedFileName = suggestedName,
                DefaultExtension = "json",
                ShowOverwritePrompt = true,
                SuggestedStartLocation = start,
                FileTypeChoices = new[]
                {
                    new FilePickerFileType("Схема SiaPLC-FBD-Mini") { Patterns = new[] { "*.json" } }
                }
            });

            return file?.TryGetLocalPath();
        }
        catch (Exception ex)
        {
            _vm.ShowFlash("Сохранение: " + ex.Message);
            return null;
        }
    }

    /// <summary>
    /// «Упаковать в ZIP»: проект + копии использованных паспортов, шаблонов и
    /// виджетов в specs/. Диалог сохранения — системный, имя по умолчанию
    /// &lt;ИмяПроекта&gt;_&lt;ГГГГММДД&gt;.zip.
    /// </summary>
    private async Task PackProjectAsync(string schemePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(schemePath) || !File.Exists(schemePath))
            {
                _vm.ShowFlash("Упаковка: проект не найден", MainViewModel.MessageKind.Error);
                return;
            }

            var projectDir = Path.GetDirectoryName(schemePath) ?? string.Empty;
            var projectName = Path.GetFileName(projectDir);
            if (string.IsNullOrWhiteSpace(projectName))
            {
                projectName = "project";
            }

            var startDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (string.IsNullOrWhiteSpace(startDir) || !Directory.Exists(startDir))
            {
                startDir = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            }

            var start = string.IsNullOrWhiteSpace(startDir)
                ? null
                : await StorageProvider.TryGetFolderFromPathAsync(startDir);

            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Упаковать проект в ZIP",
                SuggestedFileName = projectName + "_" + DateTime.Now.ToString("yyyyMMdd") + ".zip",
                DefaultExtension = "zip",
                ShowOverwritePrompt = true,
                SuggestedStartLocation = start,
                FileTypeChoices = new[]
                {
                    new FilePickerFileType("Архив проекта (*.zip)") { Patterns = new[] { "*.zip" } }
                }
            });

            if (file is null)
            {
                _vm.ShowFlash("Упаковка отменена");
                return;
            }

            ProjectPackager.Result result;
            var localPath = file.TryGetLocalPath();
            if (!string.IsNullOrWhiteSpace(localPath))
            {
                result = await Task.Run(() =>
                    ProjectPackager.Pack(AppContext.BaseDirectory, schemePath, localPath));
                _vm.ShowFlash("Архив готов: " + localPath, MainViewModel.MessageKind.Success);
                SessionLog.System("проект упакован: " + localPath + " · паспортов " + result.Passports +
                                  ", шаблонов " + result.Templates + ", виджетов " + result.Widgets);
            }
            else
            {
                await using var stream = await file.OpenWriteAsync();
                result = await Task.Run(() =>
                    ProjectPackager.Pack(AppContext.BaseDirectory, schemePath, stream));
                _vm.ShowFlash("Архив готов: " + file.Name, MainViewModel.MessageKind.Success);
                SessionLog.System("проект упакован: " + file.Name + " · паспортов " + result.Passports +
                                  ", шаблонов " + result.Templates + ", виджетов " + result.Widgets);
            }
        }
        catch (Exception ex)
        {
            _vm.ShowFlash("Упаковка: " + ex.Message, MainViewModel.MessageKind.Error);
            SessionLog.System("упаковка проекта: " + ex.Message);
        }
    }

    // ── мелочи ─────────────────────────────────────────────────────────────
    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        var typing = FocusManager?.GetFocusedElement() is TextBox || _webTextInputFocused;
        var plainKey = e.KeyModifiers == KeyModifiers.None;
        if (ctrl && e.Key == Key.O)
        {
            e.Handled = true;
            _ = OpenProjectAsync();
            return;
        }

        if (ctrl && e.Key == Key.S)
        {
            e.Handled = true;
            PostJson(e.KeyModifiers.HasFlag(KeyModifiers.Shift)
                ? "{\"type\":\"cmd:save-as\"}"
                : "{\"type\":\"cmd:save\"}");
            return;
        }

        if (ctrl && e.Key == Key.L)
        {
            // Ctrl+L — журнал: открыть или закрыть панель под полосой сообщений.
            if (typing)
            {
                return;
            }

            e.Handled = true;
            ToggleLog();
            return;
        }

        if (ctrl && (e.Key == Key.Z || e.Key == Key.Y))
        {
            // В текстовом поле Ctrl+Z/Y остаются его собственными.
            if (typing)
            {
                return;
            }

            e.Handled = true;
            var redo = e.Key == Key.Y || e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            PostJson(redo ? "{\"type\":\"cmd:redo\"}" : "{\"type\":\"cmd:undo\"}");
            return;
        }

        if (ctrl && e.Key == Key.M)
        {
            // Ctrl+M — живой монитор схемы (та же кнопка ▶ в панели команд справа от «Сборки»).
            if (typing)
            {
                return;
            }

            e.Handled = true;
            if (_monitorToggle is not null)
            {
                _monitorToggle.IsChecked = _monitorToggle.IsChecked != true;
            }

            return;
        }

        // F1–F4 — только без модификаторов и не во время набора: Alt+F4
        // по-прежнему закрывает окно, а поле имени не теряет свои клавиши.
        if (!plainKey || typing)
        {
            return;
        }

        if (e.Key == Key.F2)
        {
            e.Handled = true;
            // Тот же тумблер и тот же путь, что у клика: IsCheckedChanged →
            // SendPanelState → cmd:panel. Поэтому кнопка и панель синхронны.
            if (_leftToggle is not null)
            {
                _leftToggle.IsChecked = _leftToggle.IsChecked != true;
            }

            return;
        }

        if (e.Key == Key.F3)
        {
            e.Handled = true;
            if (_rightToggle is not null)
            {
                _rightToggle.IsChecked = _rightToggle.IsChecked != true;
            }

            return;
        }

        if (e.Key == Key.F4)
        {
            e.Handled = true;
            PostJson("{\"type\":\"cmd:fit\"}");
            return;
        }

        if (e.Key == Key.F1)
        {
            // Справка: онлайн-Атлас по умолчанию или локальный SiaPLC-Atlas по тумблеру в настройках.
            e.Handled = true;
            OpenAtlasInBrowser();
        }
    }

    private void Reply(string type, object payload)
    {
        if (type == "projects")
        {
            PostProjectsMessage();
            return;
        }

        var json = JsonSerializer.Serialize(new Dictionary<string, object?> { ["type"] = type, ["data"] = payload });
        // Страница ждёт поле по имени: palette → blocks, ports → ports, projects → projects.
        var field = type switch
        {
            "palette" => "blocks",
            "ports" => "ports",
            "projects" => "projects",
            _ => "data"
        };
        PostJson(JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["type"] = type,
            [field] = payload
        }));
    }

    /// <summary>Диспетчер проектов: локальные папки FBD и стандартные примеры Атласа.</summary>
    private void PostProjectsMessage(string? selectedPath = null, bool created = false, bool edited = false)
    {
        var payload = new Dictionary<string, object?>
        {
            ["type"] = "projects",
            ["projects"] = _projects.ListProjects(),
            ["atlasProjects"] = _projects.ListAtlasProjects(),
            ["users"] = _projects.ListUsers(),
            ["defaultUser"] = _projects.SuggestedUserFolder
        };
        if (!string.IsNullOrWhiteSpace(selectedPath))
        {
            payload["selectedPath"] = selectedPath;
        }
        if (created)
        {
            payload["createdPath"] = selectedPath ?? string.Empty;
        }
        if (edited)
        {
            payload["editedPath"] = selectedPath ?? string.Empty;
        }
        PostJson(JsonSerializer.Serialize(payload));
    }

    /// <summary>
    /// Снимки проекта для карточки в диспетчере. Папка проекта → самые свежие картинки
    /// из «Скриншот FBD» и «Скриншот HMI», уже в виде данных для страницы.
    /// </summary>
    private static string ProjectShotsJson(string dir)
    {
        return JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["type"] = "project-shots",
            ["dir"] = dir,
            ["fbd"] = ShotPayload(dir, ProjectService.ShotFbdFolder),
            ["hmi"] = ShotPayload(dir, ProjectService.ShotHmiFolder)
        });
    }

    /// <summary>Один снимок: имя, время и картинка. Нет файла — null, карточка берёт миниатюру.</summary>
    private static object? ShotPayload(string dir, string folderName)
    {
        var file = ProjectService.ShotFile(dir, folderName);
        if (string.IsNullOrWhiteSpace(file))
        {
            return null;
        }

        try
        {
            var info = new FileInfo(file);
            if (info.Length > 8L * 1024 * 1024)
            {
                return new { name = info.Name, updated = string.Empty, error = "снимок больше 8 МБ" };
            }

            var mime = Path.GetExtension(file).ToLowerInvariant() switch
            {
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".webp" => "image/webp",
                ".gif" => "image/gif",
                ".bmp" => "image/bmp",
                _ => "application/octet-stream"
            };
            var data = Convert.ToBase64String(File.ReadAllBytes(file));
            return new
            {
                name = info.Name,
                size = info.Length,
                updated = info.LastWriteTime.ToString("dd.MM.yyyy HH:mm"),
                dataUrl = "data:" + mime + ";base64," + data
            };
        }
        catch (Exception ex)
        {
            Log.Write("снимок проекта не прочитан: " + ex.Message);
            return new { name = Path.GetFileName(file), updated = string.Empty, error = ex.Message };
        }
    }

    private void PostJson(string json)
    {
        // Сообщения приходят из фоновых потоков (сборка, serial) — WebView2 требует UI-поток.
        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                WebHost.PostMessage(json);
            }
            catch (Exception ex)
            {
                Log.Write("post: " + ex.Message);
            }
        });
    }

    private void UpdateCounters(string schemeJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(schemeJson);
            var blocks = doc.RootElement.TryGetProperty("blocks", out var b) && b.ValueKind == JsonValueKind.Array
                ? b.GetArrayLength() : 0;
            var wires = doc.RootElement.TryGetProperty("wires", out var w) && w.ValueKind == JsonValueKind.Array
                ? w.GetArrayLength() : 0;
            _vm.SetSchemeCounters(blocks, wires);
        }
        catch (Exception ex)
        {
            Log.Write("счётчики: " + ex.Message);
        }
    }

    private void UpdateBadge()
    {
        var name = _projects.CurrentProjectLabel;
        var shown = name == "проект не открыт" ? string.Empty : name;

        if (ProjectNameBox is not null)
        {
            // В поле — чистое имя проекта, без «Проект:» и без звёздочки:
            // Enter записывает текст как есть, служебные знаки туда не попадут.
            // Пока человек печатает, поле не перебиваем.
            if (!ProjectNameBox.IsFocused)
            {
                ProjectNameBox.Text = shown;
            }

            ToolTip.SetTip(ProjectNameBox, shown.Length == 0
                ? "Проект не открыт: откройте его кнопкой «Проекты» в шапке"
                : "Имя проекта: " + shown + "\nEnter — переименовать, Esc — вернуть прежнее");
        }

        // Несохранённые правки схемы — отдельной звёздочкой рядом с полем.
        if (ProjectDirtyMark is not null)
        {
            ProjectDirtyMark.IsVisible = _schemeDirty;
        }

        // Пользователь — головная папка проекта: Projects\ElenaMe\…
        if (UserBadgeText is not null)
        {
            var user = _projects.CurrentUser;
            var known = user.Length > 0;
            UserBadgeText.Text = known ? user : "без папки";
            if (UserBadge is not null)
            {
                ToolTip.SetTip(UserBadge, known
                    ? "Пользователь проекта: папка Projects\\" + user
                    : "Проект лежит прямо в папке Projects — головной папки пользователя нет");
            }
        }

        Log.Write("панель: проект — " + (shown.Length == 0 ? "—" : shown) +
                  (_schemeDirty ? " *" : string.Empty));

        UpdateTargetBadge();
    }

    /// <summary>
    /// Бейдж цели сборки справа в панели команд: цель берём из профиля платы проекта.
    /// Плата проекта и цель сборки — разные вещи: у плаката SiaPLC-16MR-HMI цель ESP32-S3,
    /// а не STM32F407, поэтому здесь показывается только TargetProfile.Name.
    /// </summary>
    private void UpdateTargetBadge()
    {
        if (TargetBadgeText is null || TargetBadge is null)
        {
            return;
        }

        var boardId = _projects.CurrentBoardId;
        var book = ProfileBook.For(AppContext.BaseDirectory);
        var board = book.Board(boardId);
        var target = book.TargetForBoard(boardId);

        // Не подставляем ESP32-S3 молча: нет профиля — честное «Цель не определена».
        TargetBadgeText.Text = target?.Name ?? "Цель не определена";
        // Название платы живёт в панели окна: «SiaPLC-FBD-Mini — ESP32-S3».
        ApplyChromeTitle(target?.Name);

        var hint = target is null
            ? "Цель сборки не определена: для платы проекта «" + (boardId.Length > 0 ? boardId : "не задана") +
              "» нет записи в Standards\\Boards\\boards.json или профиля в Standards\\Targets"
            : "Цель сборки: " + target.Describe() +
              (board is not null ? "\nПлата проекта: " + board.Label : string.Empty);
        ToolTip.SetTip(TargetBadge, hint);
        // Тот же текст — в свойства автоматизации: бейдж читается экранным диктором
        // и его можно проверить смоук-скриптом без наведения мышью.
        AutomationProperties.SetAutomationId(TargetBadgeText, "TargetBadgeText");
        AutomationProperties.SetName(TargetBadgeText, "Цель сборки: " + (target?.Name ?? "не определена"));
        AutomationProperties.SetHelpText(TargetBadgeText, hint.Replace("\n", " · "));

        LayoutTargetBadge();
    }

    /// <summary>Имя цели сборки текущего проекта — для названия в панели окна.</summary>
    private string TargetNameOfCurrentProject()
    {
        try
        {
            var book = ProfileBook.For(AppContext.BaseDirectory);
            return book.TargetForBoard(_projects.CurrentBoardId)?.Name ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// Название платы — в панели окна: «SiaPLC-FBD-Mini — ESP32-S3».
    /// </summary>
    private void ApplyChromeTitle(string? targetName)
    {
        var text = string.IsNullOrWhiteSpace(targetName)
            ? AppConfig.ProgramName
            : AppConfig.ProgramName + " — " + targetName;

        ChromeOptions.Title = text;
        if (_chromeTitleBlock is not null)
        {
            _chromeTitleBlock.Text = text;
        }

        _chromeTitle = text;
        ApplyChromeTitleFit();
    }

    /// <summary>
    /// Название в панели — поле «Авто»: ширину берёт по тексту, без жёсткого обрезания.
    /// Кит ограничивает левый блок под кнопки, поэтому задаём запас до середины окна
    /// и включаем многоточие только на совсем узком окне.
    /// </summary>
    private void ApplyChromeTitleFit()
    {
        if (_chromeTitleBlock is null)
        {
            return;
        }

        var wide = Bounds.Width * 0.45;
        Control? parent = _chromeTitleBlock.Parent as Control;
        while (parent is not null)
        {
            if (parent is ContentControl host)
            {
                host.MaxWidth = Math.Max(320, wide);
                host.ClipToBounds = false;
                break;
            }

            parent = parent.Parent as Control;
        }

        _chromeTitleBlock.TextTrimming = Bounds.Width < 900
            ? Avalonia.Media.TextTrimming.CharacterEllipsis
            : Avalonia.Media.TextTrimming.None;
    }

    /// <summary>
    /// Бейдж скрывается первым, если панель команд не помещается: кнопки «Сборка» и ▶
    /// важнее. Ориентируемся на фактическую ширину панели и естественную ширину кнопок,
    /// а не на размер окна: панели и масштаб интерфейса меняют доступное место.
    /// </summary>
    private void LayoutTargetBadge()
    {
        // Бейдж «ЦЕЛЬ» переехал в заголовок панели — на панели кнопок его нет.
        if (TargetBadge is not null)
        {
            TargetBadge.IsVisible = false;
            return;
        }

        if (TargetBadge is null || SecondaryBar is null)
        {
            return;
        }

        var available = SecondaryBar.Bounds.Width;
        if (available <= 0)
        {
            return;
        }

        TargetBadge.Measure(Avalonia.Size.Infinity);
        var badgeWidth = TargetBadge.DesiredSize.Width;

        var used = 0.0;
        if (ToolBarHost is not null)
        {
            foreach (var child in ToolBarHost.Children)
            {
                used += child.DesiredSize.Width;
            }

            used += ToolBarHost.Spacing * Math.Max(0, ToolBarHost.Children.Count - 1);
            used += ToolBarHost.Margin.Left + ToolBarHost.Margin.Right;
        }

        TargetBadge.IsVisible = available - used >= badgeWidth + 8;
    }

    /// <summary>Что выбрал человек в диалоге несохранённых изменений.</summary>
    private enum UnsavedChoice
    {
        Save,
        Discard,
        Cancel
    }

    /// <summary>
    /// Защита от потери схемы: перед закрытием окна и сменой проекта спрашиваем,
    /// что делать с несохранёнными изменениями. Возвращает true, если можно продолжать.
    /// </summary>
    private async Task<bool> ConfirmLeaveProject(string question)
    {
        if (!_schemeDirty)
        {
            return true;
        }

        var choice = await AskUnsavedAsync(question);
        switch (choice)
        {
            case UnsavedChoice.Cancel:
                _vm.ShowFlash("Отменено: схема не сохранена");
                return false;

            case UnsavedChoice.Discard:
                _schemeDirty = false;
                UpdateBadge();
                return true;

            default:
                // Сохраняем то, что лежит в редакторе: только после успешной записи
                // продолжаем закрытие или переключение проекта.
                var saved = await RequestPageSave();
                if (!saved)
                {
                    _vm.ShowFlash("Сохранение не выполнено — действие отменено", MainViewModel.MessageKind.Error);
                    return false;
                }

                _schemeDirty = false;
                UpdateBadge();
                return true;
        }
    }

    /// <summary>
    /// Просит страницу сохранить текущую схему и ждёт результата записи.
    /// Отказ от выбора пути, ошибка записи и молчание страницы — «не сохранилось».
    /// </summary>
    private async Task<bool> RequestPageSave()
    {
        _saveWait = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        PostJson("{\"type\":\"cmd:save\"}");

        var completion = _saveWait;
        var finished = await Task.WhenAny(completion.Task, Task.Delay(TimeSpan.FromSeconds(20)));
        var saved = finished == completion.Task && completion.Task.Result;
        _saveWait = null;
        return saved;
    }

    /// <summary>Диалог на три выбора. Закрытие крестиком считается «Отменой».</summary>
    /// <summary>
    /// Диалог подтверждения в стиле экосистемы: ChromeWindow с китовой рамкой,
    /// заголовок в своём слоте шапки, кнопки — стили внешний кит настроек.
    /// </summary>
    private async Task<UnsavedChoice> AskUnsavedAsync(string question)
    {
        var choice = await UnsavedChangesDialog.AskAsync(this, _projects.CurrentProjectLabel, question);
        Log.Write("несохранённые изменения: выбор " + choice + " (" + question.TrimEnd('?') + ")");
        return choice switch
        {
            UnsavedChangesDialog.Choice.Save => UnsavedChoice.Save,
            UnsavedChangesDialog.Choice.Discard => UnsavedChoice.Discard,
            _ => UnsavedChoice.Cancel
        };
    }

    /// <summary>Выполнить действие после проверки несохранённых изменений.</summary>
    private async Task GuardThen(Action action, string question)
    {
        try
        {
            if (!await ConfirmLeaveProject(question))
            {
                return;
            }

            action();

            // Папка проектов изменилась (создали, скопировали, открыли) — каталог для
            // сайта пересобираем сразу, чтобы он показывал ту же картину.
            RefreshUserCatalog();
        }
        catch (Exception ex)
        {
            _vm.ShowFlash("Действие отменено: " + ex.Message, MainViewModel.MessageKind.Error);
            Log.Write("переход проекта: " + ex);
        }
    }

    /// <summary>
    /// Крестик прячет окно в трей — программа продолжает работать. Закрывается
    /// она только по-настоящему: из меню трея. Перед выходом при несохранённой
    /// схеме спрашиваем, как и раньше.
    /// </summary>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!_reallyExit)
        {
            e.Cancel = true;
            // Окно уходит в трей: монитор не должен оставаться владельцем COM-порта.
            CloseSerialMonitor();
            HideToTray();
            return;
        }

        if (!_closeConfirmed && _schemeDirty)
        {
            e.Cancel = true;
            Dispatcher.UIThread.Post(async () =>
            {
                if (!await ConfirmLeaveProject("Закрыть программу?"))
                {
                    _reallyExit = false;
                    return;
                }

                _closeConfirmed = true;
                Close();
            });
            return;
        }

        base.OnClosing(e);

        // Форма и журнал живут в своих окнах: уходя, закрываем их вместе с главным,
        // иначе программа осталась бы жить ради скрытого окна.
        if (_formWindow is not null)
        {
            _formWindow.Close();
        }

        if (_logWindow is not null)
        {
            _logWindow.Close();
        }

        if (_helpWindow is not null)
        {
            _helpWindow.CloseForExit();
        }

        if (_betaNoticeWindow is not null)
        {
            _betaNoticeWindow.Close();
        }

        if (_snapshotNoticeWindow is not null)
        {
            _snapshotNoticeWindow.Close();
        }

        if (_atlasNoticeWindow is not null)
        {
            _atlasNoticeWindow.Close();
        }
    }

    /// <summary>Крестик и «—» прибирают окно в трей. Монитор к этому моменту закрыт
    /// (CloseSerialMonitor в OnClosing) — COM-порт остаётся свободным для других программ.</summary>
    private void HideToTray()
    {
        try
        {
            _formWindow?.Hide();
            _logWindow?.Hide();
            // Справка прячется вместе с окном, но помнит, что была открыта:
            // из трея она вернётся той же статьёй.
            _helpWindow?.HideForTray();
            _betaNoticeWindow?.Hide();
            _snapshotNoticeWindow?.Hide();
            _atlasNoticeWindow?.Hide();

            ShowInTaskbar = false;
            Hide();
            Log.Write("окно: прибрано в трей, программа работает");
        }
        catch (Exception ex)
        {
            Log.Write("окно: не удалось прибрать в трей — " + ex.Message);
        }
    }

    /// <summary>Показать окно из трея: развёрнутым, с открытыми формой и журналом.</summary>
    public void ShowFromTray()
    {
        ShowInTaskbar = true;
        if (!IsVisible)
        {
            Show();
        }

        WindowState = UiSettingsStore.Current.OpenMaximized ? WindowState.Maximized : WindowState.Normal;
        Activate();

        // Форма и журнал прятались вместе с окном. Возвращаем их не сразу, а когда
        // главное окно уже на экране: иначе Position/Bounds у панели ещё старые и
        // полоса встаёт не туда (или остаётся погашенной).
        Dispatcher.UIThread.Post(() =>
        {
            if (_formOpen)
            {
                ApplyFormState();
            }
            else
            {
                // Закрытая форма не должна всплыть пустой полосой поверх схемы.
                _formWindow?.Hide();
            }

            if (_logOpen)
            {
                ApplyLogState();
            }
            else
            {
                _logWindow?.Hide();
            }

            // Справка возвращается вместе с окном, если была открыта: она закрывала
            // схему целиком, и человек ждёт её там же, где оставил.
            if (_helpOpen)
            {
                ApplyHelpState();
            }
            else
            {
                _helpWindow?.HideForTray();
            }

            // Форма — последней: она должна быть выше журнала, если они рядом.
            RaisePanel(_formWindow);
            ShowBetaNoticeOnce();
            if (_snapshotNoticeWindow is not null)
            {
                if (!_snapshotNoticeWindow.IsVisible)
                {
                    _snapshotNoticeWindow.Show(this);
                }
                Dispatcher.UIThread.Post(() => PlaceNoticeWindow(_snapshotNoticeWindow), DispatcherPriority.Loaded);
            }
            if (_atlasNoticeWindow is not null)
            {
                if (!_atlasNoticeWindow.IsVisible)
                {
                    _atlasNoticeWindow.Show(this);
                }
                Dispatcher.UIThread.Post(() => PlaceNoticeWindow(_atlasNoticeWindow), DispatcherPriority.Loaded);
            }

            Log.Write("окно: показано из трея, форма " + (_formOpen ? "возвращена" : "закрыта") +
                      " (видна: " + (IsVisible ? "да" : "нет") + ")");
        }, DispatcherPriority.Loaded);
    }

    /// <summary>Выход по команде человека (меню трея): разрешаем окну закрыться.</summary>
    public void ExitFromTray()
    {
        _reallyExit = true;
        Close();
    }

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    // ── панели редактора (◧ / ◨ / ▤) ───────────────────────────────────────
    private sealed class PanelState
    {
        public bool left;
        public bool right;
        public bool serial;
    }

    private void SyncPanelToggles()
    {
        _suppressUi = true;
        if (_leftToggle is not null) _leftToggle.IsChecked = !_panels.left;
        if (_rightToggle is not null) _rightToggle.IsChecked = !_panels.right;
        if (_serialToggle is not null) _serialToggle.IsChecked = !_panels.serial;
        _suppressUi = false;
    }
    private void SendPanelState(string key, bool hidden)
    {
        if (key == "left") _panels.left = hidden;
        if (key == "right") _panels.right = hidden;
        if (key == "serial") _panels.serial = hidden;
        PostJson("{\"type\":\"cmd:panel\",\"state\":{" +
                 "\"left\":" + (_panels.left ? "true" : "false") + "," +
                 "\"right\":" + (_panels.right ? "true" : "false") + "," +
                 "\"serial\":" + (_panels.serial ? "true" : "false") + "}}");
    }
    // ── редактор интерфейса (panel.json) ───────────────────────────────────
    private MiniResponse? HandleExtraRequest(string method, string path, string query, string body)
    {
        // Витрина: полный настоящий кадр окна по контуру, в выбранной теме,
        // с маскировкой личного пути/пользователя и выгрузкой PNG или WebP.
        if (path.Equals("/api/showcase-shot", StringComparison.OrdinalIgnoreCase))
        {
            return ShowcaseShotApi(query);
        }

        // Пульт и снимки — свои методы: ИИ и человек управляют ими одинаково, через API.
        var pult = HandlePultRequest(path, query);
        if (pult is not null)
        {
            return pult;
        }

        // Библиотеки проекта: список, закачка, отмена и открытие формы — всё через API.
        var libraries = HandleLibrariesRequest(method, path, query);
        if (libraries is not null)
        {
            return libraries;
        }

        // Полоса «Доп. настройки» — тоже по API: проверка вида без мыши.
        // GET|POST /api/form?open=1|0 — показать или прибрать.
        if (path == "/api/form")
        {
            var want = Query(query, "open") != "0";
            var state = OnUi(() =>
            {
                if (_formOpen != want)
                {
                    ToggleForm();
                }

                return Task.FromResult<object?>(new { ok = true, open = _formOpen });
            }, 10000);
            return MiniResponse.Json(JsonSerializer.Serialize(state ?? new { ok = false, open = _formOpen }));
        }

        // Проверка перевода без мыши: GET|POST /api/language?code=en|zh|ru.
        if (path == "/api/language")
        {
            var code = Query(query, "code");
            var result = OnUi(() =>
            {
                ChangeLanguage(code);
                return Task.FromResult<object?>(new { ok = true, lang = Loc.Language });
            }, 20000);
            return MiniResponse.Json(JsonSerializer.Serialize(result ?? new { ok = false, lang = Loc.Language }));
        }

        // Проверка темы без мыши: GET|POST /api/theme?code=qubit-11 (или ?id=).
        // Без параметра — только отчёт: активная тема и список доступных.
        if (path == "/api/theme")
        {
            var code = Query(query, "code");
            if (string.IsNullOrWhiteSpace(code)) code = Query(query, "id");
            bool requestedOk = string.IsNullOrWhiteSpace(code) || ThemeManager.Has(code);
            var result = OnUi(() =>
            {
                if (requestedOk && !string.IsNullOrWhiteSpace(code))
                {
                    SetAppTheme(ThemeManager.Resolve(code).Id);
                }
                return Task.FromResult<object?>(new
                {
                    ok = requestedOk,
                    theme = ThemeManager.Current.Id,
                    title = ThemeManager.Current.DisplayName,
                    themes = ThemeManager.Themes.Select(t => new { id = t.Id, title = t.DisplayName }).ToList()
                });
            }, 20000);
            return MiniResponse.Json(JsonSerializer.Serialize(result ?? new { ok = false, theme = ThemeManager.Current.Id }));
        }

        // Окно «Настройки» (кит) — открыть для проверки вида и перевода.
        if (path == "/api/settings")
        {
            var shown = OnUi(() =>
            {
                ShowSettings();
                return Task.FromResult<object?>(new { ok = true });
            }, 20000);
            return MiniResponse.Json(JsonSerializer.Serialize(shown ?? new { ok = false }));
        }

        // Справка: состояние, проверка версии и скачивание пакета с сайта.
        // Проверка без мыши: GET|POST /api/help/check, /api/help/update, /api/help/state.
        if (path == "/api/help/state")
        {
            var local = HelpService.Local(AppContext.BaseDirectory);
            return MiniResponse.Json(JsonSerializer.Serialize(new
            {
                ok = true,
                version = local.Version,
                updated = local.Updated,
                folder = HelpService.Folder(AppContext.BaseDirectory),
                base_url = HelpService.BaseUrl
            }));
        }

        // Стандарт: состояние, скачивание и окно. Одна кнопка — весь стандарт.
        if (path == "/api/standard/state")
        {
            var local = StandardService.Local(AppContext.BaseDirectory);
            var manifest = StandardService.LocalManifest(AppContext.BaseDirectory);
            return MiniResponse.Json(JsonSerializer.Serialize(new
            {
                ok = true,
                version = local.Version,
                updated = local.Updated,
                passports = local.Parts.Passports,
                help = local.Parts.Help,
                images = local.Parts.Images,
                approved_at = manifest?.ApprovedAt ?? "",
                files = manifest?.Files.Count ?? 0,
                parts = manifest?.Parts,
                sample = manifest?.Files.Take(5).Select(file => new
                {
                    file.Path,
                    file.PartTitle,
                    file.Version,
                    file.Modified,
                    file.Fixed,
                    file.Owner,
                    file.SizeText
                }),
                folder = StandardService.Folder(AppContext.BaseDirectory),
                base_url = StandardService.BaseUrl
            }));
        }

        if (path == "/api/standard/check")
        {
            var local = StandardService.Local(AppContext.BaseDirectory);
            var manifest = StandardService.LocalManifest(AppContext.BaseDirectory);
            var remote = StandardService.RemoteAsync().GetAwaiter().GetResult();
            return MiniResponse.Json(JsonSerializer.Serialize(new
            {
                ok = remote is not null,
                local = local.Version,
                remote = remote?.Version ?? "",
                updated = remote?.Updated ?? "",
                newer = StandardService.NeedsUpdate(remote, local)
            }));
        }

        if (path == "/api/standard/update")
        {
            try
            {
                var installed = Task.Run(() => StandardService.InstallAsync(AppContext.BaseDirectory)).GetAwaiter().GetResult();
                return MiniResponse.Json(JsonSerializer.Serialize(new
                {
                    ok = true,
                    version = installed.Version,
                    passports = installed.Parts.Passports,
                    help = installed.Parts.Help,
                    images = installed.Parts.Images
                }));
            }
            catch (Exception error)
            {
                return MiniResponse.Json(JsonSerializer.Serialize(new { ok = false, error = error.Message }));
            }
        }

        if (path == "/api/standard/open-part")
        {
            var part = Query(query, "part");
            var opened = OnUi(() =>
            {
                if (!IsVisible) ShowFromTray();
                var window = StandardWindow.ShowOrCreate(AppContext.BaseDirectory, this);
                window.OpenPart(part);
                return Task.FromResult<object?>(new { ok = true, part });
            }, 20000);
            return MiniResponse.Json(JsonSerializer.Serialize(opened ?? new { ok = false }));
        }

        if (path == "/api/standard/open")
        {
            var opened = OnUi(() =>
            {
                if (!IsVisible) ShowFromTray();
                StandardWindow.ShowOrCreate(AppContext.BaseDirectory, this);
                return Task.FromResult<object?>(new { ok = true });
            }, 20000);
            return MiniResponse.Json(JsonSerializer.Serialize(opened ?? new { ok = false }));
        }

        if (path == "/api/help/open")
        {
            var opened = OnUi(() =>
            {
                if (!IsVisible) ShowFromTray();
                var window = EnsureHelpWindow();
                window.Activate();
                window.Show();
                PlaceHelpWindow();
                return Task.FromResult<object?>(new { ok = true });
            }, 20000);
            return MiniResponse.Json(JsonSerializer.Serialize(opened ?? new { ok = false }));
        }

        // Окно PlatformIO — тоже для проверки без мыши.
        if (path == "/api/platformio")
        {
            var shown = OnUi(() =>
            {
                _ = PlatformIoDialog.AskAsync(this, Path.Combine(AppContext.BaseDirectory, "firmware"));
                return Task.FromResult<object?>(new { ok = true });
            }, 20000);
            return MiniResponse.Json(JsonSerializer.Serialize(shown ?? new { ok = false }));
        }

        // Справка: состояние, проверка версии и скачивание пакета с сайта.
        // Проверка без мыши: GET|POST /api/help/check, /api/help/update, /api/help/state.
        if (path == "/api/help/state")
        {
            var local = HelpService.Local(AppContext.BaseDirectory);
            return MiniResponse.Json(JsonSerializer.Serialize(new
            {
                ok = true,
                version = local.Version,
                updated = local.Updated,
                folder = HelpService.Folder(AppContext.BaseDirectory),
                base_url = HelpService.BaseUrl
            }));
        }

        if (path == "/api/help/check")
        {
            var local = HelpService.Local(AppContext.BaseDirectory);
            var remote = HelpService.RemoteAsync().GetAwaiter().GetResult();
            return MiniResponse.Json(JsonSerializer.Serialize(new
            {
                ok = remote is not null,
                local = local.Version,
                remote = remote?.Version ?? "",
                updated = remote?.Updated ?? "",
                newer = HelpService.NeedsUpdate(remote, HelpService.LocalManifest(AppContext.BaseDirectory), local.Version),
                sha256 = remote?.Sha256 ?? "",
                images = Directory.Exists(Path.Combine(HelpService.Folder(AppContext.BaseDirectory), "images"))
                    ? Directory.GetFiles(Path.Combine(HelpService.Folder(AppContext.BaseDirectory), "images")).Length
                    : 0
            }));
        }

        // Стандарт: состояние, скачивание и окно. Одна кнопка — весь стандарт.
        if (path == "/api/standard/state")
        {
            var local = StandardService.Local(AppContext.BaseDirectory);
            var manifest = StandardService.LocalManifest(AppContext.BaseDirectory);
            return MiniResponse.Json(JsonSerializer.Serialize(new
            {
                ok = true,
                version = local.Version,
                updated = local.Updated,
                passports = local.Parts.Passports,
                help = local.Parts.Help,
                images = local.Parts.Images,
                approved_at = manifest?.ApprovedAt ?? "",
                files = manifest?.Files.Count ?? 0,
                parts = manifest?.Parts,
                sample = manifest?.Files.Take(5).Select(file => new
                {
                    file.Path,
                    file.PartTitle,
                    file.Version,
                    file.Modified,
                    file.Fixed,
                    file.Owner,
                    file.SizeText
                }),
                folder = StandardService.Folder(AppContext.BaseDirectory),
                base_url = StandardService.BaseUrl
            }));
        }

        if (path == "/api/standard/check")
        {
            var local = StandardService.Local(AppContext.BaseDirectory);
            var manifest = StandardService.LocalManifest(AppContext.BaseDirectory);
            var remote = StandardService.RemoteAsync().GetAwaiter().GetResult();
            return MiniResponse.Json(JsonSerializer.Serialize(new
            {
                ok = remote is not null,
                local = local.Version,
                remote = remote?.Version ?? "",
                updated = remote?.Updated ?? "",
                newer = StandardService.NeedsUpdate(remote, local)
            }));
        }

        if (path == "/api/standard/update")
        {
            try
            {
                var installed = Task.Run(() => StandardService.InstallAsync(AppContext.BaseDirectory)).GetAwaiter().GetResult();
                return MiniResponse.Json(JsonSerializer.Serialize(new
                {
                    ok = true,
                    version = installed.Version,
                    passports = installed.Parts.Passports,
                    help = installed.Parts.Help,
                    images = installed.Parts.Images
                }));
            }
            catch (Exception error)
            {
                return MiniResponse.Json(JsonSerializer.Serialize(new { ok = false, error = error.Message }));
            }
        }

        if (path == "/api/standard/open-part")
        {
            var part = Query(query, "part");
            var opened = OnUi(() =>
            {
                if (!IsVisible) ShowFromTray();
                var window = StandardWindow.ShowOrCreate(AppContext.BaseDirectory, this);
                window.OpenPart(part);
                return Task.FromResult<object?>(new { ok = true, part });
            }, 20000);
            return MiniResponse.Json(JsonSerializer.Serialize(opened ?? new { ok = false }));
        }

        if (path == "/api/standard/open")
        {
            var opened = OnUi(() =>
            {
                if (!IsVisible) ShowFromTray();
                StandardWindow.ShowOrCreate(AppContext.BaseDirectory, this);
                return Task.FromResult<object?>(new { ok = true });
            }, 20000);
            return MiniResponse.Json(JsonSerializer.Serialize(opened ?? new { ok = false }));
        }

        if (path == "/api/help/open")
        {
            var opened = OnUi(() =>
            {
                if (!IsVisible) ShowFromTray();
                var window = EnsureHelpWindow();
                window.Activate();
                window.Show();
                PlaceHelpWindow();
                return Task.FromResult<object?>(new { ok = true });
            }, 20000);
            return MiniResponse.Json(JsonSerializer.Serialize(opened ?? new { ok = false }));
        }

        if (path == "/api/help/update")
        {
            try
            {
                var version = HelpService.UpdateAsync(AppContext.BaseDirectory).GetAwaiter().GetResult();
                return MiniResponse.Json(JsonSerializer.Serialize(new { ok = true, version }));
            }
            catch (Exception error)
            {
                return MiniResponse.Json(JsonSerializer.Serialize(new { ok = false, error = error.Message }));
            }
        }

        var build = HandleBuildRequest(path, query);
        if (build is not null)
        {
            return build;
        }

        // Плата (монитор схемы и предпросмотр «IP платы»), затем пульт на ПК
        // (web\hmi + симулятор), затем редактор панели.
        var board = _board?.Handle(method, path, query, body);
        if (board is not null)
        {
            return board;
        }

        var hmi = _hmi?.Handle(method, path, query, body);
        return hmi ?? HandlePanelEditorRequest(method, path, query, body);
    }

    /// <summary>
    /// Библиотеки проекта снаружи, без мыши и без кликов по форме:
    ///   GET  /api/libraries          — список, версии, описания и состояние закачки;
    ///   POST /api/libraries/install  — закачать недостающие (та же работа, что у кнопки);
    ///   POST /api/libraries/cancel   — остановить начатую закачку;
    ///   POST /api/libraries/open     — открыть форму «Библиотеки» на весь экран.
    /// </summary>
    private MiniResponse? HandleLibrariesRequest(string method, string path, string query)
    {
        var root = AppContext.BaseDirectory;
        switch (path)
        {
            case "/api/libraries":
                return MiniResponse.Json(LibrariesJson(root));

            case "/api/libraries/install":
            {
                var items = LibraryService.Scan(root)
                    .Where(item => item.Needed && (!item.Installed || item.Outdated))
                    .ToList();
                var started = LibraryService.StartInstall(root, items);
                return MiniResponse.Json(JsonSerializer.Serialize(new
                {
                    ok = started,
                    started,
                    total = items.Count,
                    busy = LibraryService.Status.Busy,
                    message = started ? "закачка запущена" : "закачка уже идёт"
                }));
            }

            case "/api/libraries/cancel":
                LibraryService.CancelInstall();
                return MiniResponse.Json("{\"ok\":true}");

            // Снимок формы «Библиотеки» тем же способом, что кнопка «фото»: PrintWindow.
            // ?name=library-form — имя файла; ?to=<путь> — куда положить (по умолчанию
            // папка программы assets\fbd-mini\shots).
            case "/api/libraries/shot":
            {
                var saved = OnUi(() => Task.FromResult(TakeLibrariesShot(query)), 30000);
                return MiniResponse.Json(JsonSerializer.Serialize(new
                {
                    ok = saved is not null,
                    file = saved ?? string.Empty
                }));
            }

            case "/api/libraries/open":
            {
                var opened = OnUi(() =>
                {
                    _ = OpenLibrariesAsync();
                    return Task.FromResult<object?>(true);
                }, 15000);
                return MiniResponse.Json(JsonSerializer.Serialize(new { ok = opened is not null }));
            }

            default:
                return null;
        }
    }

    /// <summary>
    /// Снимок формы «Библиотеки» на диск: окно уже открыто — берём его дескриптор
    /// и снимаем тем же PrintWindow, что кнопка «📷» на панели.
    /// </summary>
    private string? TakeLibrariesShot(string query)
    {
        var window = LibrariesWindow.Current;
        if (window is null)
        {
            _ = OpenLibrariesAsync();
            return null;
        }

        var name = Query(query, "name");
        if (string.IsNullOrWhiteSpace(name))
        {
            name = "library-form";
        }

        var to = Query(query, "to");
        var file = string.IsNullOrWhiteSpace(to)
            ? Path.Combine(AppContext.BaseDirectory, "assets", "fbd-mini", "shots", name + ".png")
            : (to.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? to : Path.Combine(to, name + ".png"));
        var folder = Path.GetDirectoryName(file);
        if (!string.IsNullOrWhiteSpace(folder))
        {
            Directory.CreateDirectory(folder);
        }

        var saved = WindowShot.Capture(window.ShotHandle, file);
        SessionLog.System(saved is null
            ? "снимок формы библиотек не сохранён"
            : "снимок формы библиотек: " + saved);
        return saved;
    }

    /// <summary>Снимок библиотек для API: то же, что видно в форме.</summary>
    private static string LibrariesJson(string root)
    {
        var status = LibraryService.Status;
        var items = LibraryService.Scan(root);
        return JsonSerializer.Serialize(new
        {
            ok = true,
            busy = status.Busy,
            step = status.Step,
            total = status.Total,
            current = status.Current,
            percent = Math.Round(status.Percent, 3),
            message = status.Message,
            stage = status.Stage,
            errors = status.Errors,
            pio = LibraryService.PioDisplay,
            libs = LibraryService.LibsPath(root),
            items = items.Select(item => new
            {
                name = item.Name,
                spec = item.Spec,
                version = item.Version,
                required = item.Required,
                needed = item.Needed,
                installed = item.Installed,
                outdated = item.Outdated,
                state = item.StateText,
                description = item.Description,
                blocks = item.Blocks.Select(block => block.Name).ToArray()
            }).ToArray()
        });
    }

    /// <summary>
    /// API пульта и снимков:
    ///   GET  /api/pult                — где пульт, что показывает, какой адрес платы;
    ///   GET|POST /api/pult/open?host=&amp;mode=board|pc — открыть (или поднять) пульт;
    ///   GET|POST /api/pult/mode?mode= — переключить плату и ПК-стенд;
    ///   GET|POST /api/shot?target=main|pult|both — снимок окна и/или пульта в папку проекта.
    /// Работа с окнами — только в нити интерфейса, поэтому через <see cref="OnUi"/>.
    /// </summary>
    private MiniResponse? HandlePultRequest(string path, string query)
    {
        switch (path)
        {
            case "/api/pult":
            case "/api/pult/state":
                return MiniResponse.Json(PultStateJson());

            case "/api/pult/open":
                return PultAction(
                    () => OpenPultForApi(Query(query, "host"), Query(query, "mode")),
                    "пульт не открылся");

            case "/api/pult/mode":
                return PultAction(
                    () => SetPultModeForApi(Query(query, "mode")),
                    "пульт не переключился");

            // Выбор экрана в пульте — то же, что клик по кнопке «Экран».
            // ?id=square — показать этот экран; пусто — «по панели».
            case "/api/pult/screen":
                return PultAction(
                    () => SetPultScreenForApi(Query(query, "id")),
                    "пульт не сменил экран");

            case "/api/shot":
            case "/api/pult/shot":
                return ShotApi(query);

            default:
                return null;
        }
    }

    /// <summary>
    /// Сборка по кнопке — снаружи, тем же путём, что и человек:
    ///   GET|POST /api/build          — как нажатие «Сборка»: порт берётся из окна;
    ///   GET|POST /api/build?port=COM5 — задать порт, ?port= — только сборка без заливки;
    ///   GET /api/build/state          — идёт ли сборка и чем кончилась прошлая.
    /// Схема берётся из проекта, поэтому перед сборкой её надо сохранить.
    /// </summary>
    private MiniResponse? HandleBuildRequest(string path, string query)
    {
        if (path.Equals("/api/build/state", StringComparison.OrdinalIgnoreCase))
        {
            return MiniResponse.Json(JsonSerializer.Serialize(new
            {
                ok = true,
                running = _buildRunning,
                result = _buildMessage
            }));
        }

        if (!path.Equals("/api/build", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (_buildRunning)
        {
            return MiniResponse.Json(409, JsonSerializer.Serialize(new
            {
                ok = false,
                error = "сборка уже идёт",
                result = _buildMessage
            }));
        }

        // Без имени сборку не начинаем: это то же правило, что и у кнопки в окне.
        if (!UserProfile.HasName(AppContext.BaseDirectory))
        {
            return MiniResponse.Json(409, JsonSerializer.Serialize(new
            {
                ok = false,
                started = false,
                error = "не указано имя пользователя",
                result = "Сначала укажите имя пользователя в «Доп. настройках»",
                state = "/api/build/state"
            }));
        }

        // Без ?port= сборка идёт так же, как по кнопке: берём выбранный в окне порт
        // (COM5 выбирается сам, когда плата одна). ?port=com5 — явно, ?port= — только сборка.
        var hasPort = query.IndexOf("port=", StringComparison.OrdinalIgnoreCase) >= 0;
        var port = hasPort ? Query(query, "port") : (_vm.SelectedPort ?? string.Empty);
        if (port.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            port = string.Empty;
        }

        var root = "{\"type\":\"build\",\"port\":" + JsonSerializer.Serialize(port) +
                   ",\"scheme\":" + _projects.CurrentSchemeJson() + "}";

        var started = OnUi(() =>
        {
            using var doc = JsonDocument.Parse(root);
            if (hasPort)
            {
                _vm.SelectedPort = port.Length > 0 ? port : null;
                UpdateBuildButton();
            }

            StartBuild(doc.RootElement);
            return Task.FromResult<string?>("ok");
        }, 20000);

        return MiniResponse.Json(JsonSerializer.Serialize(new
        {
            ok = started is not null,
            started = started is not null,
            port,
            result = _buildMessage,
            state = "/api/build/state"
        }));
    }

    private MiniResponse PultAction(Func<string?> work, string failure)
    {
        var state = OnUi(() => Task.FromResult(work()), 25000);
        return state is null
            ? MiniResponse.Json(500, JsonSerializer.Serialize(new { ok = false, error = failure }))
            : MiniResponse.Json(state);
    }

    /// <summary>Открыть пульт по просьбе API: адрес и режим — необязательные подсказки.</summary>
    private string? OpenPultForApi(string host, string mode)
    {
        if (host.Length > 0)
        {
            _board?.UseHost(host);
        }

        var pult = EnsurePultOpen();
        if (pult is null)
        {
            return null;
        }

        if (mode.Length > 0)
        {
            pult.SetMode(mode);
        }

        return PultStateJson();
    }

    private string? SetPultModeForApi(string mode)
    {
        var pult = _hmiWindow;
        if (pult is null)
        {
            return null;
        }

        pult.SetMode(mode.Length > 0 ? mode : "board");
        return PultStateJson();
    }

    /// <summary>Экран пульта по просьбе снаружи: пусто — «по панели», иначе id из справочника.</summary>
    private string? SetPultScreenForApi(string id)
    {
        var pult = _hmiWindow;
        if (pult is null)
        {
            return null;
        }

        pult.ShowScreen(id);
        return PultStateJson();
    }

    /// <summary>Где пульт и что он показывает. Без секретов: только адрес платы и режим.</summary>
    private string PultStateJson()
    {
        var host = string.Empty;
        var source = "нет";
        if (_board is not null)
        {
            host = _board.Current(out source);
        }

        var pult = _hmiWindow;
        return JsonSerializer.Serialize(new
        {
            ok = true,
            open = pult is not null,
            mode = pult is null ? "закрыт" : pult.OnBoard ? "board" : "pc",
            url = pult?.CurrentAddress ?? string.Empty,
            host,
            source,
            board = host.Length > 0 ? "http://" + host + "/" : string.Empty,
            sim = "http://127.0.0.1:" + AppConfig.ApiPort + "/hmi/",
            project = ActiveProjectId(),
            // Экран, который объявила сама панель, и полный список экранов: по нему
            // пульт строит свою полосу выбора, а приёмка видит, что показано.
            preset = ScreenPresets.DeclaredPanelMode(_projects.CurrentProjectPath),
            // Выбор человека в пульте (пусто — «по панели») и что показано в итоге.
            screen = pult?.ScreenId ?? string.Empty,
            shown = pult is null
                ? string.Empty
                : (pult.ScreenId.Length > 0
                    ? pult.ScreenId
                    : ScreenPresets.DeclaredPanelMode(_projects.CurrentProjectPath)),
            presets = ScreenPresets.Load(AppContext.BaseDirectory)
                .Select(p => new { id = p.Id, label = p.Label, width = p.Width, height = p.Height })
                .ToList()
        });
    }

    /// <summary>
    /// Снимок по просьбе снаружи: окно, пульт или оба. Файлы — в папку проекта:
    /// окно в «Скриншоты», пульт в «Скриншот HMI». target по умолчанию «both».
    /// </summary>
    private MiniResponse ShotApi(string query)
    {
        var target = Query(query, "target").ToLowerInvariant();
        if (target.Length == 0)
        {
            target = "both";
        }

        var reason = Query(query, "reason");
        if (reason.Length == 0)
        {
            reason = "api";
        }

        if (_projects.IsCurrentReadOnly)
        {
            // Отдельная ранняя ветка: нельзя даже открывать пульт ради кадра или
            // вычислять папку через ShotStore.FolderFor — он создаёт «Скриншоты».
            return MiniResponse.Json(JsonSerializer.Serialize(new
            {
                ok = false,
                target,
                files = Array.Empty<string>(),
                errors = new[] { SystemExamples.ReadOnlyMessage },
                folder = string.Empty
            }));
        }

        var files = new List<string>();
        var errors = new List<string>();

        if (target is "main" or "both" or "window")
        {
            var shot = OnUi(() => Task.FromResult(SaveWindowShot(reason)), 20000);
            if (shot is null)
            {
                errors.Add("снимок окна не получился");
            }
            else
            {
                files.Add(shot.File);
            }
        }

        if (target is "pult" or "both" or "hmi")
        {
            var saved = OnUi(async () =>
            {
                var pult = EnsurePultOpen();
                return pult is null ? null : await pult.ShotAsync(reason, 8000);
            }, 60000);

            if (saved is null || saved.Count == 0)
            {
                errors.Add("снимок пульта не получился");
            }
            else
            {
                foreach (var shot in saved)
                {
                    files.Add(shot.File);
                }
            }
        }

        var json = JsonSerializer.Serialize(new
        {
            ok = errors.Count == 0,
            target,
            files,
            errors,
            folder = target is "pult" or "hmi"
                ? ShotStore.FolderFor(_projects.CurrentProjectPath, ShotStore.HmiFolderName)
                : ShotStore.FolderFor(_projects.CurrentProjectPath)
        });

        return MiniResponse.Json(json);
    }

    /// <summary>
    /// GET|POST /api/showcase-shot?out=C:\foto\screen.png&amp;format=png|webp&amp;quality=78&amp;theme=luma-1&amp;privacy=1
    /// Снимает главное окно через тот же WindowShot, что кнопка «Снимок». Privacy временно
    /// убирает из кадра личный путь и имя пользователя; после кадра состояние возвращается.
    /// </summary>
    private MiniResponse ShowcaseShotApi(string query)
    {
        var output = Query(query, "out");
        if (string.IsNullOrWhiteSpace(output))
        {
            return MiniResponse.Json("{\"ok\":false,\"error\":\"не задан out\"}");
        }

        output = Path.GetFullPath(output);
        var format = Query(query, "format").TrimStart('.').ToLowerInvariant();
        if (format.Length == 0) format = Path.GetExtension(output).TrimStart('.').ToLowerInvariant();
        if (format is not ("png" or "webp"))
        {
            return MiniResponse.Json("{\"ok\":false,\"error\":\"формат только png или webp\"}");
        }

        var privacy = Query(query, "privacy") != "0";
        var quality = int.TryParse(Query(query, "quality"), out var q) ? Math.Clamp(q, 1, 100) : 100;
        var theme = Query(query, "theme").Trim().ToLowerInvariant();
        var saved = OnUi(async () =>
        {
            var previousTheme = ThemeManager.Current.Id;
            var oldPath = ProjectPathText.Text ?? "";
            var oldTip = ToolTip.GetTip(ProjectPathText);
            var oldBadge = UserBadge.IsVisible;
            var oldUser = UserBadgeText.Text ?? "";
            try
            {
                if (theme.Length > 0 && ThemeManager.Has(theme) && !theme.Equals(previousTheme, StringComparison.OrdinalIgnoreCase))
                {
                    SetAppTheme(ThemeManager.Resolve(theme).Id);
                    await Task.Delay(320);
                }

                if (privacy)
                {
                    ProjectPathText.Text = "путь проекта скрыт";
                    ToolTip.SetTip(ProjectPathText, "путь скрыт для публичного кадра");
                    UserBadge.IsVisible = false;
                    UserBadgeText.Text = "";
                }

                await Task.Delay(180);
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Render);
                await Task.Delay(80);

                Directory.CreateDirectory(Path.GetDirectoryName(output) ?? ".");
                string? result;
                if (format == "png")
                {
                    result = WindowShot.Capture(TryGetPlatformHandle()?.Handle ?? IntPtr.Zero, output);
                }
                else
                {
                    var temp = Path.Combine(Path.GetTempPath(), "sia-fbd-showcase-" + Guid.NewGuid().ToString("N") + ".png");
                    try
                    {
                        var captured = WindowShot.Capture(TryGetPlatformHandle()?.Handle ?? IntPtr.Zero, temp);
                        result = captured is not null && ShowcaseExport.TryWebp(captured, output, quality, out _) ? output : null;
                    }
                    finally
                    {
                        try { if (File.Exists(temp)) File.Delete(temp); } catch { }
                    }
                }

                var raster = result is null ? (0, 0) : ShowcaseExport.RasterSize(result);
                return new
                {
                    ok = result is not null,
                    path = result ?? "",
                    format,
                    theme = ThemeManager.Current.Id,
                    privacy,
                    language = Loc.Language,
                    width = raster.Item1,
                    height = raster.Item2
                };
            }
            finally
            {
                if (privacy)
                {
                    ProjectPathText.Text = oldPath;
                    ToolTip.SetTip(ProjectPathText, oldTip);
                    UserBadge.IsVisible = oldBadge;
                    UserBadgeText.Text = oldUser;
                }

                if (theme.Length > 0 && ThemeManager.Has(theme) && !theme.Equals(previousTheme, StringComparison.OrdinalIgnoreCase))
                {
                    SetAppTheme(ThemeManager.Resolve(previousTheme).Id);
                }
            }
        }, 40000);

        if (saved is null)
        {
            return MiniResponse.Json(JsonSerializer.Serialize(new
            {
                ok = false,
                error = "снимок не получился или превышено время ожидания",
                format,
                theme = ThemeManager.Current.Id,
                privacy
            }));
        }

        return MiniResponse.Json(JsonSerializer.Serialize(saved));
    }

    /// <summary>
    /// Выполнить работу в нити интерфейса и дождаться её из нити API.
    /// Окна и WebView2 живут только там: снимок и пульт снаружи трогать нельзя.
    /// </summary>
    private static T? OnUi<T>(Func<Task<T?>> work, int timeoutMs) where T : class
    {
        var done = new TaskCompletionSource<T?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                done.TrySetResult(await work());
            }
            catch (Exception ex)
            {
                SessionLog.System("API → окно: " + ex.Message);
                done.TrySetResult(null);
            }
        });

        try
        {
            return done.Task.Wait(timeoutMs) ? done.Task.Result : null;
        }
        catch (Exception ex)
        {
            SessionLog.System("API → окно: " + ex.Message);
            return null;
        }
    }

    /// <summary>Значение из строки запроса (?target=pult&amp;reason=кнопка).</summary>
    private static string Query(string query, string name)
    {
        if (string.IsNullOrEmpty(query))
        {
            return string.Empty;
        }

        foreach (var pair in query.Split('&'))
        {
            var index = pair.IndexOf('=');
            if (index <= 0)
            {
                continue;
            }

            if (pair[..index].Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    return Uri.UnescapeDataString(pair[(index + 1)..].Replace('+', ' '));
                }
                catch (UriFormatException)
                {
                    return pair[(index + 1)..];
                }
            }
        }

        return string.Empty;
    }

    private MiniResponse? HandlePanelEditorRequest(string method, string path, string query, string body)
    {
        // Панель редактирует отдельная программа SiaPLC-HMI-Mini. Здесь остаётся только
        // то, что нужно самой схеме: сколько виджетов ссылается на каждый веб-кубик.
        return _panelApi?.Handle(method, path, query, body);
    }

    /// <summary>
    /// Пульт на ПК: панель оператора в отдельном окне кита. По умолчанию — настоящая плата
    /// по её адресу (то же, что откроет браузер), переключателем — ПК-стенд с симулятором.
    /// Адрес программа находит сама, на форме он виден и его можно вписать.
    /// </summary>
    private void OpenHmi()
    {
        try
        {
            var pult = EnsurePultOpen();
            if (pult is null)
            {
                return;
            }

            if (pult.IsVisible)
            {
                pult.Activate();
            }
        }
        catch (Exception ex)
        {
            SessionLog.System("пульт не открылся: " + ex.Message);
        }
    }

    /// <summary>
    /// Пульт в единственном экземпляре: открыт — поднимаем, закрыт — создаём на этом же API.
    /// Вызывать только в нити интерфейса (окно создаётся здесь же).
    /// </summary>
    private PultWindow? EnsurePultOpen()
    {
        var url = "http://127.0.0.1:" + AppConfig.ApiPort + "/hmi/";
        var caseId = ActiveProjectId();
        if (!string.IsNullOrWhiteSpace(caseId))
        {
            url += "?case=" + Uri.EscapeDataString(caseId);
        }
        var title = "Пульт — " + _projects.CurrentProjectLabel;
        var declaredPreset = ScreenPresets.DeclaredPanelMode(_projects.CurrentProjectPath);

        if (_hmiWindow is { } existing)
        {
            // Пусть окно остаётся тем же, но проект в нём должен быть актуальным.
            existing.RebindProject(url, title, declaredPreset);
            if (!existing.IsVisible)
            {
                // Пульт — самостоятельная задача в панели задач, без владельца:
                // не висит поверх FBD и не выглядит модальным диалогом.
                existing.Show();
            }

            existing.Activate();
            return existing;
        }

        if (_board is null)
        {
            return null;
        }

        // Второй WebView2 со своим профилем: не делит папку с редактором панели.
        // Экраны — из общего справочника: в пульте человек выбирает ту же форму,
        // что и в редакторе, а «по панели» показывает объявленный экран устройства.
        var pult = new PultWindow(
            _board,
            _projects,
            url,
            title,
            ScreenPresets.Load(AppContext.BaseDirectory),
            declaredPreset);
        pult.Closed += (_, _) => _hmiWindow = null;
        _hmiWindow = pult;
        // Без владельца: самостоятельное окно в панели задач, не модальная карточка.
        pult.Show();
        SessionLog.System("пульт: " + url);
        return pult;
    }

    private void OpenPanelEditor() => OpenPanelEditorFor(ActiveProjectId());

    /// <summary>
    /// Панель оператора редактируется отдельной программой SiaPLC-HMI-Mini — у неё свой
    /// выпуск и своя жизнь. Здесь, в редакторе схем, панели больше нет: кнопка только
    /// передаёт проект туда. Не нашли программу — честно говорим об этом, но второго
    /// редактора взамен не подсовываем: одна работа — одна программа.
    /// </summary>
    private void OpenPanelEditorFor(string caseId)
    {
        try
        {
            var exampleScheme = Path.Combine(_projects.ProjectsDir,
                (caseId ?? string.Empty).Replace('/', Path.DirectorySeparatorChar), "scheme.json");
            if (_projects.IsReadOnlyPath(exampleScheme))
            {
                _vm.ShowFlash(SystemExamples.ReadOnlyMessage, MainViewModel.MessageKind.Error);
                return;
            }

            if (TryOpenHmiApp(caseId ?? string.Empty))
            {
                _vm.ShowFlash("панель открыта в SiaPLC-HMI-Mini");
                return;
            }

            _vm.ShowFlash(
                "SiaPLC-HMI-Mini не найдена рядом — панель редактируется в отдельной программе",
                MainViewModel.MessageKind.Error);
            SessionLog.System("редактор HMI не найден; искали: " + string.Join(" | ", HmiAppCandidates()));
        }
        catch (Exception ex)
        {
            _vm.ShowFlash("редактор панели не открылся: " + ex.Message);
            SessionLog.System("редактор панели не открылся: " + ex);
        }
    }

    /// <summary>
    /// Где искать отдельную программу панели: путь из config.json (ключ hmi_app), потом
    /// рядом с этой программой и в соседних папках групп проектов.
    /// </summary>
    private static IEnumerable<string> HmiAppCandidates()
    {
        const string exe = "SiaPLC-HMI-Mini.exe";
        var baseDir = AppContext.BaseDirectory;

        var fromConfig = ConfigHmiApp();
        if (!string.IsNullOrWhiteSpace(fromConfig))
        {
            yield return Path.IsPathRooted(fromConfig)
                ? fromConfig
                : Path.GetFullPath(Path.Combine(baseDir, fromConfig));
        }

        // Рядом с этой программой и в соседней папке установки.
        yield return Path.Combine(baseDir, exe);
        yield return Path.GetFullPath(Path.Combine(baseDir, "..", "SiaPLC-HMI-Mini", exe));

        // У групп проектов программы лежат в своих папках: DEBUG_ZIP, DEBUG_NOZIP, RELEASE.
        foreach (var group in new[] { "DEBUG_ZIP", "DEBUG_NOZIP", "RELEASE" })
        {
            yield return Path.GetFullPath(Path.Combine(baseDir, "..", "..", group, "SiaPLC-HMI-Mini", exe));
            yield return Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", group, "SiaPLC-HMI-Mini", exe));
        }
    }

    /// <summary>Путь к программе панели из config.json (ключ hmi_app); пусто — не задан.</summary>
    private static string ConfigHmiApp()
    {
        try
        {
            var file = Path.Combine(AppContext.BaseDirectory, "config.json");
            if (!File.Exists(file))
            {
                return string.Empty;
            }

            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            return doc.RootElement.TryGetProperty("hmi_app", out var value)
                ? value.GetString() ?? string.Empty
                : string.Empty;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// Запустить отдельную программу панели и передать ей проект (--case) вместе с
    /// фактической папкой проектов текущего FBD (--projects). HMI может лежать в
    /// другой папке и иметь свой старый config.json — корень проекта берём из FBD.
    /// </summary>
    private bool TryOpenHmiApp(string caseId)
    {
        var projectsDir = _projects.ProjectsDir;
        foreach (var candidate in HmiAppCandidates())
        {
            if (string.IsNullOrWhiteSpace(candidate) || !File.Exists(candidate))
            {
                continue;
            }

            var start = new System.Diagnostics.ProcessStartInfo
            {
                FileName = candidate,
                WorkingDirectory = Path.GetDirectoryName(candidate) ?? AppContext.BaseDirectory,
                UseShellExecute = true
            };
            var args = new List<string>();
            if (!string.IsNullOrWhiteSpace(caseId))
            {
                args.Add("--case \"" + caseId + "\"");
            }
            if (!string.IsNullOrWhiteSpace(projectsDir))
            {
                args.Add("--projects \"" + projectsDir + "\"");
            }
            start.Arguments = string.Join(" ", args);

            System.Diagnostics.Process.Start(start);
            SessionLog.System("редактор HMI: " + candidate + " · " + caseId + " · проекты " + projectsDir);
            return true;
        }

        return false;
    }

    /// <summary>Ярлык на рабочем столе: запускает FBD-Mini сразу с диспетчером (--projects).</summary>
    private static bool TryCreateDispatcherShortcut(out string message)
    {
        try
        {
            var exe = Path.Combine(AppContext.BaseDirectory, "SiaPLC-FBD-Mini.exe");
            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (string.IsNullOrWhiteSpace(desktop) || !Directory.Exists(desktop))
            {
                throw new DirectoryNotFoundException("рабочий стол не найден");
            }

            var link = Path.Combine(desktop, "SiaPLC-FBD-Mini — Диспетчер проектов.lnk");
            var type = Type.GetTypeFromProgID("WScript.Shell")
                ?? throw new InvalidOperationException("WScript.Shell недоступен");
            var shell = Activator.CreateInstance(type)
                ?? throw new InvalidOperationException("WScript.Shell не создан");
            var shortcut = type.InvokeMember(
                "CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { link })
                ?? throw new InvalidOperationException("CreateShortcut не вернул объект");
            var shortcutType = shortcut.GetType();
            void Set(string name, object value) =>
                shortcutType.InvokeMember(name, BindingFlags.SetProperty, null, shortcut, new[] { value });

            Set("TargetPath", exe);
            Set("Arguments", "--projects");
            Set("WorkingDirectory", Path.GetDirectoryName(exe) ?? AppContext.BaseDirectory);
            Set("IconLocation", exe + ",0");
            Set("Description", "SiaPLC-FBD-Mini — Диспетчер проектов");
            shortcutType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
            Marshal.FinalReleaseComObject(shortcut);
            Marshal.FinalReleaseComObject(shell);
            message = "Ярлык создан: " + link;
            return true;
        }
        catch (Exception ex)
        {
            message = "Ярлык не создан: " + ex.Message;
            return false;
        }
    }

    /// <summary>Открыть папку проекта в SiaPLC-AiStudio для Аудита.</summary>
    private static bool TryOpenAiStudio(string folder)
    {
        foreach (var candidate in AiStudioCandidates())
        {
            if (string.IsNullOrWhiteSpace(candidate) || !File.Exists(candidate))
            {
                continue;
            }

            var start = new System.Diagnostics.ProcessStartInfo
            {
                FileName = candidate,
                WorkingDirectory = Path.GetDirectoryName(candidate) ?? AppContext.BaseDirectory,
                UseShellExecute = true,
                Arguments = "--audit \"" + folder + "\""
            };
            System.Diagnostics.Process.Start(start);
            SessionLog.System("Аудит: " + folder + " → " + candidate);
            return true;
        }

        return false;
    }

    private static IEnumerable<string> AiStudioCandidates()
    {
        const string exe = "SiaPLC-AiStudio.exe";
        yield return Path.Combine(AppContext.BaseDirectory, exe);
        yield return @"C:\SiaGlobe\core\SiaPLC-AiStudio\" + exe;
        yield return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "SiaPLC-AiStudio", exe));
    }

    /// <summary>Идентификатор активного проекта — путь папки с scheme.json относительно Projects.</summary>
    private string ActiveProjectId()
    {
        var path = _projects.CurrentProjectPath;
        if (!string.IsNullOrWhiteSpace(path))
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                var relative = Path.GetRelativePath(_projects.ProjectsDir, directory).Replace('\\', '/');
                if (!string.IsNullOrWhiteSpace(relative) && relative != ".")
                {
                    return relative;
                }
            }
        }

        try
        {
            if (Directory.Exists(_projects.ProjectsDir))
            {
                var first = Directory.EnumerateDirectories(_projects.ProjectsDir, "*", SearchOption.AllDirectories)
                    .Where(dir => File.Exists(Path.Combine(dir, "scheme.json")))
                    .Select(dir => Path.GetRelativePath(_projects.ProjectsDir, dir).Replace('\\', '/'))
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
                    .FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(first))
                {
                    return first!;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Write("активный проект: " + ex.Message);
        }

        return "Blink";
    }

    /// <summary>
    /// Показ окна по просьбе второй копии (<c>POST /api/window</c>): поднимаем окно
    /// из свёрнутого состояния и даём фокус. Второго окна при этом не открывается.
    /// </summary>
    public void ShowFromSecondCopy()
    {
        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                App.ShowMainWindow();
                Log.Write("окно показано: просьба второй копии");
            }
            catch (Exception ex)
            {
                Log.Write("вторая копия: не удалось показать окно — " + ex.Message);
            }
        });
    }

    protected override void OnClosed(EventArgs e)
    {
        _windowClosed = true;
        _portsTimer?.Stop();
        _serial.Data -= OnSerialData;
        _serial.StateChanged -= OnSerialStateChanged;

        // Закрытие проходит чисто при любом исходе запуска: ошибка освобождения
        // попадает в журнал, а не системным окном на экран.
        try
        {
            _serial.Dispose();
        }
        catch (Exception ex)
        {
            Log.Write("закрытие: Serial — " + ex.Message);
        }

        try
        {
            _api?.Dispose();
        }
        catch (Exception ex)
        {
            Log.Write("закрытие: API — " + ex.Message);
        }

        Log.Write("закрытие: ресурсы освобождены");
        base.OnClosed(e);

        // Окно закрылось по-настоящему: значок в трее снимаем, программа завершается.
        App.OnWindowClosed();
    }
}
