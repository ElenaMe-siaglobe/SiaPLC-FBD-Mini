/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Avalonia.Threading;
using SiaPLC.FbdMini.Services;

namespace SiaPLC.FbdMini.ViewModels;

/// <summary>
/// Состояние окна редактора. Пока здесь оболочка: проект, счётчики схемы,
/// масштаб холста и короткие отметки. Файлы, сборка и serial подключаются
/// на следующих этапах — методы-приёмники уже готовы.
/// </summary>
public sealed class MainViewModel : INotifyPropertyChanged
{
    /// <summary>Тон сообщения или состояния работы: цвет в полосе сообщений.</summary>
    public enum MessageKind
    {
        Info,
        Busy,
        Success,
        Error
    }

    // Кисти — из активной темы (Стандарт №2): меняются вместе с остальным окном.
    private static Avalonia.Media.IBrush InfoBrush => ThemeManager.Br("ThMutedBrush");
    private static Avalonia.Media.IBrush BusyBrush => ThemeManager.Br("ThBlueBrush");
    private static Avalonia.Media.IBrush SuccessBrush => ThemeManager.Br("ThGreenBrush");
    private static Avalonia.Media.IBrush ErrorBrush => ThemeManager.Br("ThAlarmBrush");

    /// <summary>Предупреждение схемы: наложение карточек — не ошибка сборки.</summary>
    private static Avalonia.Media.IBrush WarnBrush => ThemeManager.Br("ThWarnBrush");

    private readonly DispatcherTimer _flashTimer;
    private readonly DispatcherTimer _taskTimer;
    private readonly DispatcherTimer _clockTimer;
    private string _buildStamp = BuildInfo.Tag + " · " + DateTime.Now.ToString("HH:mm");

    private string _projectTitle = "проект не открыт";
    private string _zoomText = "масштаб: 100 %";
    private double _zoomValue = 100;
    private string _flash = string.Empty;
    private MessageKind _messageKind = MessageKind.Info;
    private string _taskLine = string.Empty;
    private string _taskStage = string.Empty;
    private MessageKind _taskKind = MessageKind.Info;
    private bool _taskActive;
    private DateTime _taskStarted;
    private string _webSource = AppConfig.StartUrl;
    private IReadOnlyList<SerialPortInfo> _ports = Array.Empty<SerialPortInfo>();
    private string? _selectedPort;
    private string _serialState = "не подключён";
    private int _blocks;
    private int _wires;
    private bool _dirty;

    public MainViewModel()
    {
        _flashTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) };
        _flashTimer.Tick += (_, _) =>
        {
            _flashTimer.Stop();
            Flash = string.Empty;
        };

        _taskTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _taskTimer.Tick += (_, _) => RefreshTaskLine();

        // Часы: первый тик — на границе следующей минуты, дальше ровно раз в минуту.
        _clockTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(61 - DateTime.Now.Second),
        };
        _clockTimer.Tick += (_, _) =>
        {
            _clockTimer.Interval = TimeSpan.FromSeconds(60);
            BuildStamp = BuildInfo.Tag + " · " + DateTime.Now.ToString("HH:mm");
        };
        _clockTimer.Start();

        RefreshZoom();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Имя открытого проекта — в плашке панели и в центре статус-бара.</summary>
    public string ProjectTitle
    {
        get => _projectTitle;
        private set
        {
            if (Set(ref _projectTitle, value))
            {
                RefreshZoom();
            }
        }
    }

    public int Blocks
    {
        get => _blocks;
        private set
        {
            if (Set(ref _blocks, value))
            {
                RefreshZoom();
            }
        }
    }

    public int Wires
    {
        get => _wires;
        private set
        {
            if (Set(ref _wires, value))
            {
                RefreshZoom();
            }
        }
    }

    /// <summary>Есть несохранённые изменения.</summary>
    public bool IsDirty
    {
        get => _dirty;
        private set
        {
            if (Set(ref _dirty, value))
            {
                RefreshZoom();
            }
        }
    }

    /// <summary>Левая зона статус-бара: масштаб холста.</summary>
    public string ZoomText
    {
        get => _zoomText;
        private set => Set(ref _zoomText, value);
    }

    /// <summary>
    /// Центр статус-бара: авторская строка по LICENSE_STYLE.md — собирается
    /// в окне со ссылками, поэтому во ViewModel её нет.
    /// </summary>
    public string LicenseLine => AppConfig.LicenseLine;

    /// <summary>Левая зона полосы сообщений: короткая отметка, гаснет сама.</summary>
    public string Flash
    {
        get => _flash;
        private set => Set(ref _flash, value);
    }

    /// <summary>Цвет отметки: обычное сообщение, успех или ошибка.</summary>
    public Avalonia.Media.IBrush MessageBrush => BrushOf(_messageKind);

    /// <summary>Правая зона полосы: что сейчас делает сборка или закачка библиотек.</summary>
    public string TaskLine
    {
        get => _taskLine;
        private set => Set(ref _taskLine, value);
    }

    public Avalonia.Media.IBrush TaskBrush => BrushOf(_taskKind);

    /// <summary>
    /// Правее задачи: версия сборки и местное время, вид «версия · ЧЧ:ММ».
    /// Версия приходит из метаданных EXE (BuildInfo), время — из системных часов,
    /// обновляется по смене минуты.
    /// </summary>
    public string BuildStamp
    {
        get => _buildStamp;
        private set => Set(ref _buildStamp, value);
    }

    // ── центр полосы сообщений: наложение карточек ────────────────────────
    private IReadOnlyList<string> _overlapIds = Array.Empty<string>();

    /// <summary>Центр полосы: пусто или ровно «Есть наложения блоков».</summary>
    public string OverlapWarning => _overlapIds.Count > 0 ? "Есть наложения блоков" : string.Empty;

    /// <summary>Подсказка со списком ID перекрытых карточек.</summary>
    public string OverlapHint => _overlapIds.Count > 0
        ? "Перекрываются карточки: " + string.Join(", ", _overlapIds)
        : string.Empty;

    public bool HasOverlaps => _overlapIds.Count > 0;

    public Avalonia.Media.IBrush OverlapBrush => WarnBrush;

    /// <summary>
    /// Редактор прислал новый набор перекрытых блоков (порядок не важен).
    /// Пока размеры карточек неизвестны, редактор не присылает ничего — последнее
    /// известное предупреждение остаётся как есть.
    /// </summary>
    public void SetOverlaps(IReadOnlyList<string> ids)
    {
        var next = ids
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.Ordinal)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToArray();

        if (next.SequenceEqual(_overlapIds, StringComparer.Ordinal))
        {
            return;
        }

        _overlapIds = next;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(OverlapWarning)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(OverlapHint)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasOverlaps)));
    }

    /// <summary>Работа идёт: в полосе крутится индикатор.</summary>
    public bool TaskActive
    {
        get => _taskActive;
        private set => Set(ref _taskActive, value);
    }

    public string WebSource
    {
        get => _webSource;
        private set => Set(ref _webSource, value);
    }

    // ── данные, которые приходят из редактора (этап 2-4) ───────────────────
    public void SetProject(string name)
    {
        ProjectTitle = string.IsNullOrWhiteSpace(name) ? "проект не открыт" : name;
    }

    public void SetSchemeCounters(int blocks, int wires)
    {
        Blocks = blocks;
        Wires = wires;
        IsDirty = false;
    }

    /// <summary>Список доступных COM-портов с дружественными именами для панели.</summary>
    public IReadOnlyList<SerialPortInfo> Ports
    {
        get => _ports;
        private set => Set(ref _ports, value);
    }

    /// <summary>Выбранный COM-порт (для сборки и прошивки).</summary>
    public string? SelectedPort
    {
        get => _selectedPort;
        set => Set(ref _selectedPort, value);
    }

    /// <summary>Последняя строка serial-монитора — коротко в статус-баре.</summary>
    public string SerialState
    {
        get => _serialState;
        private set => Set(ref _serialState, value);
    }

    /// <summary>Обновить только перечень портов. Выбор и закрытие монитора делает MainWindow.</summary>
    public void SetPorts(IReadOnlyList<SerialPortInfo> ports)
    {
        Ports = ports;
    }

    public void SetSerialState(bool open, string message)
    {
        SerialState = message;
        ShowFlash(message);
    }

    public void SetZoom(double zoom)
    {
        _zoomValue = Math.Round(zoom * 100);
        ZoomPercent = _zoomValue;
        RefreshZoom();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ZoomPercent)));
    }

    public double ZoomPercent { get; private set; } = 100;

    public void MarkDirty() => IsDirty = true;

    public void ShowFlash(string text) => ShowFlash(text, MessageKind.Info);

    /// <summary>
    /// Показать отметку в полосе сообщений. Ошибки висят дольше обычных отметок,
    /// чтобы их успели прочитать.
    /// </summary>
    public void ShowFlash(string text, MessageKind kind)
    {
        _messageKind = kind;
        var localized = Loc.T(text);
        Flash = localized;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(MessageBrush)));
        _flashTimer.Stop();
        _flashTimer.Interval = TimeSpan.FromSeconds(kind switch
        {
            MessageKind.Error => 10,
            MessageKind.Success => 8,
            _ => 3.2
        });
        _flashTimer.Start();
    }

    /// <summary>
    /// Постоянная надпись в полосе сообщений (например, полный путь схемы):
    /// не гаснет по таймеру, пока её не сменит следующее сообщение.
    /// </summary>
    public void ShowStatus(string text, MessageKind kind = MessageKind.Info)
    {
        _messageKind = kind;
        Flash = Loc.T(text);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(MessageBrush)));
        _flashTimer.Stop();
    }

    /// <summary>
    /// Начало долгой работы (сборка, закачка библиотек): правая зона показывает этап
    /// и секунды, чтобы было видно, что программа не зависла.
    /// </summary>
    public void BeginTask(string stage)
    {
        _taskStarted = DateTime.Now;
        _taskKind = MessageKind.Busy;
        _taskStage = stage;
        TaskActive = true;
        RefreshTaskLine();
        _taskTimer.Start();
    }

    /// <summary>Сменить этап: «C++», «PlatformIO», «прошивка».</summary>
    public void SetTaskStage(string stage)
    {
        _taskStage = stage;
        if (_taskActive)
        {
            RefreshTaskLine();
        }
    }

    /// <summary>Работа закончена: этап заменяется итогом, индикатор останавливается.</summary>
    public void EndTask(bool ok, string text)
    {
        _taskTimer.Stop();
        _taskKind = ok ? MessageKind.Success : MessageKind.Error;
        _taskStage = text;
        TaskLine = text + " · за " + TookFinal(DateTime.Now - _taskStarted);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TaskBrush)));
        // Свойство (а не поле!) — иначе UI не узнает, что работа кончилась,
        // и индикатор продолжит вращаться.
        TaskActive = false;
    }

    private void RefreshTaskLine()
    {
        if (!_taskActive)
        {
            return;
        }

        TaskLine = _taskStage + " · ждите " + Took(DateTime.Now - _taskStarted);
    }

    /// <summary>«7.842 с» — точный итог работы: три знака после точки, точка как разделитель.</summary>
    private static string TookFinal(TimeSpan spent) =>
        spent.TotalSeconds.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " с";

    /// <summary>«12 с» или «1:05» — длительность работы.</summary>
    /// <remarks>
    /// Живая строка «ждите …» нарочно без долей секунды: цифры менялись бы каждые 15 мс
    /// и рябили. Точный замер — только в итоговой строке, через <see cref="TookFinal"/>.
    /// </remarks>
    private static string Took(TimeSpan spent) =>
        spent.TotalMinutes >= 1
            ? (int)spent.TotalMinutes + ":" + spent.Seconds.ToString("00")
            : Math.Max(0, spent.Seconds) + " с";

    private static Avalonia.Media.IBrush BrushOf(MessageKind kind) => kind switch
    {
        MessageKind.Busy => BusyBrush,
        MessageKind.Success => SuccessBrush,
        MessageKind.Error => ErrorBrush,
        _ => InfoBrush
    };

    // ── события программы ──────────────────────────────────────────────────
    public void OnWebReady() => ShowFlash("редактор загружается");

    public void OnWebFailed(string error) => ShowFlash("WebView2: " + error);

    public void OnPlaceholder(string what) => ShowFlash(what + " — появится на следующем этапе");

    // ── сообщения из HTML (пока только масштаб) ────────────────────────────
    public void HandleWebMessage(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var type = root.TryGetProperty("type", out var t) ? t.GetString() : null;

            switch (type)
            {
                case "ui:zoom":
                    if (root.TryGetProperty("value", out var value) && value.TryGetDouble(out var zoom))
                    {
                        SetZoom(zoom);
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            ShowFlash("сообщение из редактора не разобрано: " + ex.Message);
        }
    }

    /// <summary>Левая зона: масштаб, счётчики схемы и состояние сохранения.</summary>
    private void RefreshZoom()
    {
        var counts = Blocks > 0 || Wires > 0
            ? " · " + Blocks + " блок. / " + Wires + " пров."
            : string.Empty;
        var state = IsDirty ? " · изменения" : string.Empty;
        ZoomText = Loc.T("масштаб: " + (int)Math.Round(_zoomValue) + " %" + counts + state);
    }

    /// <summary>Пересчитать нижнюю строку после смены языка.</summary>
    public void RefreshLanguageFooter() => RefreshZoom();

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (Equals(field, value))
        {
            return false;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        return true;
    }
}
