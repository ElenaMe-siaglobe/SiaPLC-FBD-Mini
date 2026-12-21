/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using SiaPLC.FbdMini.Controls;
using SiaPLC.FbdMini.Services;

namespace SiaPLC.FbdMini.Views;

/// <summary>
/// Пульт на ПК в костюмной панели кита: шапка с адресом платы, полоса выбора источника
/// и WebView2 с самой панелью оператора. Источников два, страница одна и та же:
/// плата (<c>http://адрес/</c>) и ПК-стенд (локальный <c>/hmi/</c> с симулятором).
/// Адрес платы программа находит сама — его называет плата в Serial, иначе он записан
/// в панели проекта; на форме он всегда виден и его можно вписать руками.
/// Снимок делает сам WebView2, поэтому в кадр попадает ровно то, что видит оператор.
/// </summary>
public sealed class PultWindow : ChromeWindow
{
    // Палитра — активная тема (Стандарт №2), а не зашитые цвета.
    private static string Bg => ThemeManager.Current.Bg;
    private static string Strip => ThemeManager.Current.PanelAlt;
    private static string Line => ThemeManager.Current.Line;
    private static string Ink => ThemeManager.Current.Text;
    private static string Dim => ThemeManager.Current.Muted;
    private static string Ok => ThemeManager.Current.Green;
    private static string Bad => ThemeManager.Current.Alarm;
    private static string Input => ThemeManager.Current.InputBg;
    private static string HeaderInk => ThemeManager.Current.HeaderText;
    private readonly double _kitFont;

    private readonly WebView2Panel _web = new() { UserDataName = "FBDMiniHmiPult" };
    private readonly BoardProxy _board;
    private readonly ProjectService _projects;
    private readonly string _pcUrl;

    /// <summary>Экраны из общего справочника: что можно показать в пульте.</summary>
    private readonly IReadOnlyList<ScreenPreset> _presets;

    /// <summary>Экран, объявленный панелью проекта (panel.mode). Пусто — панель не называет.</summary>
    private readonly string _declaredPreset;

    /// <summary>Выбор человека в пульте. Пусто — показываем экран «по панели».</summary>
    private string _screenId = string.Empty;

    private readonly List<(string Id, Chip Chip)> _screenChips = new();

    private readonly TextBox _address;
    private readonly Chip _boardChip;
    private readonly Chip _pcChip;
    private readonly Border _dot;
    private readonly TextBlock _badge;
    private readonly TextBlock _status;
    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromSeconds(8) };

    private bool _loaded;
    private bool _navigating;

    public PultWindow(
        BoardProxy board,
        ProjectService projects,
        string pcUrl,
        string? title = null,
        IReadOnlyList<ScreenPreset>? presets = null,
        string? declaredPreset = null)
    {
        var kit = UiSettingsStore.Current;
        UiSettingsStore.ApplyToWindow(this, kit);
        _kitFont = Math.Max(14, kit.FontSize);
        _board = board;
        _projects = projects;
        _pcUrl = pcUrl;
        _presets = presets ?? Array.Empty<ScreenPreset>();
        _declaredPreset = (declaredPreset ?? string.Empty).Trim();

        Title = title ?? "Пульт — " + AppConfig.ProgramName;
        AutomationProperties.SetAutomationId(this, "PultWindow");
        AutomationProperties.SetName(this, "Пульт");
        RequestedThemeVariant = ThemeVariant.Dark;
        Background = Brush.Parse(Bg);
        FontFamily = new FontFamily("Segoe UI");
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ApplyWindowSize(_presets.FirstOrDefault(p => p.Id == _declaredPreset));
        Resources["TextBrush"] = new SolidColorBrush(Color.Parse(Ink));

        // Стили панели — как у полосы «Форма» главного окна: тот же тёмный язык.
        Styles.Add(new Style(x => x.OfType<TextBlock>())
        {
            Setters = { new Setter(TextBlock.ForegroundProperty, new SolidColorBrush(Color.Parse(Ink))) }
        });

        HeaderLeft = BuildHeaderLeft();
        HeaderRight = BuildHeaderRight(out _dot, out _badge);
        Body = BuildBody(out _address, out _boardChip, out _pcChip, out _status);

        _web.Ready += (_, _) => Navigate();
        _web.Failed += (_, message) => ShowStatus("WebView2: " + message, sticky: true);
        _web.NavigationStarted += (_, _) =>
        {
            _navigating = true;
            _loaded = false;
            PaintDot(null);
        };
        _web.NavigationFinished += (ok, error) =>
        {
            _navigating = false;
            _loaded = ok;
            PaintDot(ok);
            ShowStatus(ok
                ? "связь есть · " + (CurrentAddress.Length > 0 ? CurrentAddress : "страница открыта")
                : "нет связи" + (error.Length > 0 ? " · " + error : string.Empty), sticky: !ok);
        };

        _statusTimer.Tick += (_, _) =>
        {
            _statusTimer.Stop();
            RestoreStatus();
        };

        BuildChrome();
        UiLocalizer.Attach(this);

        // Источник по умолчанию: плата, если программа знает её адрес. Иначе — ПК-стенд,
        // чтобы пульт открылся не пустым, а с панелью проекта.
        var host = _board.Current(out var source);
        _address.Text = host;
        SetMode(Host().Length > 0, navigate: false);
        RestoreStatus();
        if (source.Length > 0 && source != "нет")
        {
            ShowStatus("адрес: " + SourceText(source), sticky: false);
        }
    }

    /// <summary>Показывается ли плата (иначе — ПК-стенд с симулятором).</summary>
    public bool OnBoard { get; private set; }

    /// <summary>Экран, выбранный в пульте (пусто — «по панели»).</summary>
    public string ScreenId => _screenId;

    /// <summary>
    /// Показать экран по id — то же, что нажать кнопку в полосе «Экран».
    /// Нужно и человеку, и приёмке через API.
    /// </summary>
    public void ShowScreen(string id) => SetScreen(id);

    /// <summary>Адрес, который сейчас открыт (страница платы или ПК-стенд).</summary>
    public string CurrentAddress { get; private set; } = string.Empty;

    /// <summary>Адрес платы в том виде, в каком он стоит в поле пульта.</summary>
    public string BoardHost => Host();

    /// <summary>
    /// Плата назвала новый адрес после прошивки. Обновляем поле, статус и —
    /// если пульт уже смотрит на плату — переходим на новый адрес.
    /// </summary>
    public bool UseBoardHost(string? host)
    {
        var clean = BoardProxy.Clean(host);
        if (clean.Length == 0 || string.Equals(Host(), clean, StringComparison.Ordinal))
        {
            return false;
        }

        _address.Text = clean;
        RefreshBadge();
        if (OnBoard)
        {
            SetMode(true, navigate: true);
        }

        return true;
    }

    /// <summary>Переключить источник по имени режима: «board» — плата, «pc» — ПК-стенд.</summary>
    public void SetMode(string mode) =>
        SetMode(string.Equals(mode, "board", StringComparison.OrdinalIgnoreCase), navigate: true);

    /// <summary>
    /// Снимок того, что видит оператор: экран, выбранный в пульте (или объявленный
    /// панелью). Раньше здесь принудительно снимались «планшет» и «смартфон» — для
    /// витрины сайта; но у пульта теперь есть свой выбор экрана, и подменять его
    /// кадром чужой формы нельзя: настенная панель в планшетной форме выглядит
    /// обрезанной и врёт о вёрстке.
    /// Пульт мог только что открыться — <paramref name="waitMs"/> даёт странице
    /// время загрузиться, иначе в кадр попадёт пустой фон.
    /// </summary>
    public async Task<List<ShotResult>> ShotAsync(string reason, int waitMs = 0)
    {
        var saved = new List<ShotResult>();
        if (_projects.IsCurrentReadOnly)
        {
            ShowStatus(SystemExamples.ReadOnlyMessage, sticky: true);
            return saved;
        }

        if (waitMs > 0)
        {
            var neededWait = !(_web.IsReady && _loaded && AddressReady());
            var until = DateTime.UtcNow.AddMilliseconds(waitMs);
            while (DateTime.UtcNow < until && !(_web.IsReady && _loaded && AddressReady()))
            {
                await Task.Delay(120);
            }

            // Загрузка страницы — не конец: панель собирается после panel.json, а каждый
            // виджет — это отдельный iframe, который по сети тянет свой widget.html.
            // Без ожидания в кадр попадает пустая сцена с одной кнопкой «глаз».
            await WaitForPageAsync(neededWait ? 7000 : 2500, 30000);
        }

        var screen = EffectiveScreen();
        var folder = ShotStore.FolderFor(_projects.CurrentProjectPath, ShotStore.HmiFolderName);
        var file = ShotStore.Unique(Path.Combine(folder, ShotStore.NameFor(_projects.CurrentProjectName, string.Empty)));
        var shot = await _web.CapturePngAsync(file);
        if (shot is null)
        {
            ShowStatus("скриншот HMI не получился: " + (_web.LastError ?? "страница не нарисована"), sticky: true);
            return saved;
        }

        var result = ShotStore.Finish(
            shot,
            (reason.Length > 0 ? reason : "пульт") + " · " + ScreenLabel(screen));
        if (result is not null)
        {
            saved.Add(result);
        }

        ShowStatus(saved.Count == 0
            ? "скриншот HMI не получился"
            : "скриншот HMI сохранён · " + ScreenLabel(screen) + " · страница: " + await PageModeAsync(), sticky: false);
        return saved;
    }

    /// <summary>Подпись экрана для журнала и имени снимка.</summary>
    private string ScreenLabel(string id)
    {
        if (id.Length == 0)
        {
            return "по ширине окна";
        }

        var preset = _presets.FirstOrDefault(p => p.Id == id);
        return preset is null ? id : preset.Label.ToLowerInvariant();
    }

    /// <summary>
    /// Ждём, пока панель действительно нарисуется. Числа виджетов мало: панель строит
    /// все iframe сразу после panel.json, а внутри каждого ещё грузится свой widget.html,
    /// и до его загрузки в кадре пустая рамка. Поэтому смотрим два признака: iframe
    /// дочитался (<c>readyState = complete</c>) и в нём есть текст. Готово, когда так
    /// у всех, и два замера подряд совпали; раньше <paramref name="minMs"/> не выходим,
    /// позже <paramref name="maxMs"/> — не ждём (плата может молчать).
    /// </summary>
    private async Task WaitForPageAsync(int minMs, int maxMs)
    {
        var started = DateTime.UtcNow;
        var stable = 0;
        var last = string.Empty;

        while (true)
        {
            var elapsed = (DateTime.UtcNow - started).TotalMilliseconds;
            if (elapsed >= maxMs) { break; }

            var (total, complete, painted) = await PageProgressAsync();
            var ready = total > 0 && complete >= total && painted >= Math.Max(1, total - 2);
            var key = total + "/" + complete + "/" + painted;

            if (ready && key == last) { stable++; }
            else { stable = 0; }

            last = key;

            if (ready && stable >= 2 && elapsed >= minMs) { break; }

            // Виджетов нет вовсе — панель не построилась (нет panel.json). Ждать нечего.
            if (total == 0 && elapsed >= minMs) { break; }

            await Task.Delay(400);
        }

        // Виджеты доезжают сразу после загрузки: подписи и значения встают на места.
        await Task.Delay(700);
    }

    /// <summary>
    /// Сколько виджетов на странице и сколько из них дочиталось и уже с текстом.
    /// Виджеты — свои же iframe с того же адреса, поэтому их документы доступны.
    /// </summary>
    private async Task<(int Total, int Complete, int Painted)> PageProgressAsync()
    {
        const string script =
            "(function(){" +
            "var frames=document.querySelectorAll('iframe'),total=frames.length,done=0,painted=0;" +
            "for(var i=0;i<frames.length;i++){" +
            "var d=null;try{d=frames[i].contentDocument;}catch(e){d=null;}" +
            "if(!d){continue;}" +
            "if(d.readyState==='complete'){done++;}" +
            "var b=d.body;" +
            "if(b&&b.getBoundingClientRect().height>10&&(b.innerText||'').trim().length>0){painted++;}" +
            "}" +
            "return total+'|'+done+'|'+painted;" +
            "})()";

        try
        {
            var raw = (await _web.ExecuteScriptAsync(script) ?? string.Empty).Trim().Trim('"');
            var parts = raw.Split('|');
            if (parts.Length == 3 &&
                int.TryParse(parts[0], out var total) &&
                int.TryParse(parts[1], out var complete) &&
                int.TryParse(parts[2], out var painted))
            {
                return (total, complete, painted);
            }
        }
        catch (Exception)
        {
            // страница ещё не готова — считаем, что ничего не собрано
        }

        return (0, 0, 0);
    }

    /// <summary>
    /// Режим страницы сейчас — для журнала и приёмки: «auto», «tablet», «square»…
    /// Страница хранит выбор в localStorage; в адрес его кладёт сам пульт.
    /// </summary>
    private async Task<string> PageModeAsync()
    {
        try
        {
            var raw = await _web.ExecuteScriptAsync(
                "(function(){ try { var k='sia-hmi-mode';"
                + " var m=location.search.match(/[?&]case=([^&]*)/);"
                + " if(m && m[1]){ k=k+':'+decodeURIComponent(m[1]); }"
                + " return localStorage.getItem(k) || localStorage.getItem('sia-hmi-mode') || 'auto'; }"
                + " catch(e){ return 'auto'; } })()");
            var mode = (raw ?? string.Empty).Trim().Trim('"');
            return mode.Length > 0 ? mode : "auto";
        }
        catch (Exception)
        {
            return "auto";
        }
    }

    // ── шапка ──────────────────────────────────────────────────────────────
    /// <summary>
    /// Открыт ли уже нужный адрес. WebView2 со своим профилем может сначала показать
    /// восстановленную прошлую страницу — снимок по ней был бы чужим кадром.
    /// </summary>
    private bool AddressReady()
    {
        var expected = CurrentAddress.TrimEnd('/');
        var actual = (_web.Address ?? string.Empty).TrimEnd('/');
        return expected.Length > 0 && actual.Length > 0 &&
               actual.StartsWith(expected, StringComparison.OrdinalIgnoreCase);
    }

    private Control BuildHeaderLeft()
    {
        var stack = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(14, 0, 12, 0)
        };

        stack.Children.Add(new TextBlock
        {
            Text = "Пульт",
            FontSize = _kitFont * (15 / 20.0),
            FontWeight = FontWeight.Bold,
            Foreground = new SolidColorBrush(Color.Parse(HeaderInk)),
            VerticalAlignment = VerticalAlignment.Center
        });

        stack.Children.Add(new TextBlock
        {
            Text = _projects.CurrentProjectLabel,
            FontSize = _kitFont * (12 / 20.0),
            Foreground = new SolidColorBrush(Color.Parse(HeaderInk)),
            VerticalAlignment = VerticalAlignment.Center
        });

        return stack;
    }

    /// <summary>Адрес платы в шапке: виден всегда, даже когда пульт показывает ПК-стенд.</summary>
    private Control BuildHeaderRight(out Border dot, out TextBlock badge)
    {
        var stack = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0)
        };

        dot = new Border
        {
            Width = 8,
            Height = 8,
            CornerRadius = new CornerRadius(4),
            Background = new SolidColorBrush(Color.Parse(Dim)),
            VerticalAlignment = VerticalAlignment.Center
        };

        badge = new TextBlock
        {
            Text = "адрес не задан",
            FontSize = _kitFont * (13 / 20.0),
            FontFamily = new FontFamily("Consolas"),
            Foreground = new SolidColorBrush(Color.Parse(HeaderInk)),
            VerticalAlignment = VerticalAlignment.Center
        };

        stack.Children.Add(dot);
        stack.Children.Add(badge);

        var host = new Border
        {
            Child = stack,
            Background = ThemeManager.Br("ThAccentSoftBrush"),
            BorderBrush = ThemeManager.Br("ThAccentBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 4),
            VerticalAlignment = VerticalAlignment.Center
        };
        ToolTip.SetTip(host, "Адрес платы: его называет сама плата в Serial, иначе он записан в панели проекта");
        return host;
    }

    // ── полоса адреса ──────────────────────────────────────────────────────
    private Control BuildBody(out TextBox address, out Chip boardChip, out Chip pcChip, out TextBlock status)
    {
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };

        _boardChipRef = boardChip = new Chip("Плата", accentWhenOn: true);
        _pcChipRef = pcChip = new Chip("ПК-стенд", accentWhenOn: true);
        boardChip.Click += () => SetMode(true, navigate: true);
        pcChip.Click += () => SetMode(false, navigate: true);
        ToolTip.SetTip(boardChip, "Показать настоящую плату по её адресу — то же, что откроет браузер");
        ToolTip.SetTip(pcChip, "Показать панель проекта на ПК: симулятор устройства без железа");

        var caption = new TextBlock
        {
            Text = "IP платы",
            FontSize = _kitFont * (12 / 20.0),
            Foreground = new SolidColorBrush(Color.Parse(Dim)),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 0, 0)
        };

        address = new TextBox
        {
            Text = string.Empty,
            Width = 170,
            Height = 30,
            MinHeight = 30,
            Padding = new Thickness(8, 4),
            VerticalContentAlignment = VerticalAlignment.Center,
            FontFamily = new FontFamily("Consolas"),
            FontSize = _kitFont * (13 / 20.0),
            Background = new SolidColorBrush(Color.Parse(Input)),
            Foreground = new SolidColorBrush(Color.Parse(Ink)),
            BorderBrush = new SolidColorBrush(Color.Parse(Line)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetAutomationId(address, "PultAddress");
        ToolTip.SetTip(address, "Адрес платы в локальной сети. Можно вставить целиком с http:// — останется только адрес");
        address.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter)
            {
                return;
            }

            e.Handled = true;
            OpenAddressFromField();
        };

        var open = new Chip("Открыть");
        open.Click += OpenAddressFromField;
        ToolTip.SetTip(open, "Открыть этот адрес на плате (Enter в поле адреса делает то же)");
        AutomationProperties.SetAutomationId(open, "PultOpenAddress");

        var shot = new Chip("📷 Скриншот HMI", fontSize: 14);
        shot.Click += () => _ = ShotAsync("кнопка Скриншот HMI", 8000);
        ToolTip.SetTip(shot, "Скриншот HMI — то, что видно в пульте; файл в папке проекта «Скриншот HMI»");
        AutomationProperties.SetAutomationId(shot, "PultShot");

        status = new TextBlock
        {
            FontSize = _kitFont * (12 / 20.0),
            Foreground = new SolidColorBrush(Color.Parse(Dim)),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(6, 0, 0, 0)
        };

        var left = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center
        };
        left.Children.Add(boardChip);
        left.Children.Add(pcChip);
        left.Children.Add(Separator());
        left.Children.Add(caption);
        left.Children.Add(address);
        left.Children.Add(open);
        left.Children.Add(status);

        var strip = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        strip.Children.Add(left);
        var right = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        right.Children.Add(shot);
        Grid.SetColumn(right, 1);
        strip.Children.Add(right);

        var bar = new Border
        {
            Background = new SolidColorBrush(Color.Parse(Strip)),
            BorderBrush = new SolidColorBrush(Color.Parse(Line)),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(12, 8),
            Child = new StackPanel { Children = { strip, ScreensStrip() } }
        };
        grid.Children.Add(bar);
        Grid.SetRow(_web, 1);
        grid.Children.Add(_web);

        return grid;
    }

    // Переключатели режима: ссылки нужны и в методах, а out-параметры этого не дают.
    private Chip? _boardChipRef;
    private Chip? _pcChipRef;

    /// <summary>
    /// Полоса выбора экрана: формы берутся из справочника, поэтому новый пресет
    /// становится новой кнопкой без правок окна. «По панели» — форма самого проекта.
    /// </summary>
    private Control ScreensStrip()
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(0, 8, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };

        row.Children.Add(new TextBlock
        {
            Text = "Экран",
            FontSize = _kitFont * (12 / 20.0),
            Foreground = new SolidColorBrush(Color.Parse(Dim)),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 0, 0)
        });

        var auto = new Chip("По панели", accentWhenOn: true);
        auto.Click += () => SetScreen(string.Empty);
        ToolTip.SetTip(auto, "Экран, который объявила сама панель проекта (panel.mode)");
        AutomationProperties.SetAutomationId(auto, "PultScreenAuto");
        _screenChips.Add((string.Empty, auto));
        row.Children.Add(auto);

        foreach (var preset in _presets)
        {
            var chip = new Chip(preset.Label, accentWhenOn: true);
            var id = preset.Id;
            chip.Click += () => SetScreen(id);
            ToolTip.SetTip(chip, preset.Width + "×" + preset.Height +
                (preset.NoScroll ? " · без прокрутки, встроенный экран" : string.Empty));
            AutomationProperties.SetAutomationId(chip, "PultScreen" + id);
            _screenChips.Add((id, chip));
            row.Children.Add(chip);
        }

        SyncScreenChips();
        return row;
    }

    /// <summary>Показать экран по id. Пусто — «по панели». На плате экран свой, форма не меняется.</summary>
    private void SetScreen(string id)
    {
        _screenId = (id ?? string.Empty).Trim();
        SyncScreenChips();
        if (OnBoard)
        {
            ShowStatus("на плате экран свой: форма выбрана только для стенда", sticky: false);
            return;
        }

        Navigate();
    }

    private void SyncScreenChips()
    {
        foreach (var (id, chip) in _screenChips)
        {
            chip.SetOn(id == _screenId);
        }
    }

    private static Control Separator() => new Border
    {
        Width = 1,
        Height = 20,
        Background = new SolidColorBrush(Color.Parse(Line)),
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(4, 0)
    };

    // ── адрес и переход ────────────────────────────────────────────────────
    private string Host() => BoardProxy.Clean(_address.Text);

    private void OpenAddressFromField()
    {
        var host = Host();
        if (host.Length == 0)
        {
            ShowStatus("впишите адрес платы: например 192.168.0.10", sticky: true);
            return;
        }

        // Адрес, вписанный руками, становится текущим: его же подхватят монитор и API.
        _board.UseHost(host);
        _address.Text = host;
        SetMode(true, navigate: true);
        RefreshBadge();
    }

    private void SetMode(bool board, bool navigate)
    {
        OnBoard = board;
        _boardChipRef?.SetOn(board);
        _pcChipRef?.SetOn(!board);
        if (navigate)
        {
            Navigate();
        }
    }

    private void Navigate()
    {
        if (!_web.IsReady)
        {
            return; // Ready придёт и позовёт снова: WebView2 ещё поднимается
        }

        var url = OnBoard ? BoardUrl() : StandUrl();
        if (url.Length == 0)
        {
            CurrentAddress = string.Empty;
            PaintDot(false);
            ShowStatus("адрес платы не задан: впишите IP и нажмите «Открыть»", sticky: true);
            return;
        }

        CurrentAddress = url;
        _loaded = false;
        _navigating = true;
        PaintDot(null);
        ShowStatus("открываю " + url, sticky: false);
        _web.NavigateTo(url);
        RefreshBadge();
    }

    private string BoardUrl()
    {
        var host = Host();
        return host.Length == 0 ? string.Empty : "http://" + host + "/";
    }

    /// <summary>
    /// Какой экран показывать: выбор человека в полосе «Экран», иначе тот, что
    /// объявила панель проекта. Пусто — страница решает сама по ширине окна.
    /// </summary>
    private string EffectiveScreen() =>
        _screenId.Length > 0 ? _screenId : _declaredPreset;

    /// <summary>
    /// Адрес ПК-стенда с выбранной формой экрана. Форму называет сам адрес: страница
    /// читает mode из него и рисует панель этого размера, не оглядываясь на ширину окна.
    /// </summary>
    private string StandUrl()
    {
        var screen = EffectiveScreen();
        if (screen.Length == 0)
        {
            return _pcUrl;
        }

        var separator = _pcUrl.IndexOf('?') >= 0 ? '&' : '?';
        return _pcUrl + separator + "mode=" + Uri.EscapeDataString(screen);
    }

    /// <summary>Шапка и поле адреса показывают одно и то же — то, что программа считает текущим.</summary>
    private void RefreshBadge()
    {
        var host = Host();
        if (host.Length == 0)
        {
            host = _board.Current(out _);
            if (host.Length > 0 && string.IsNullOrWhiteSpace(_address.Text))
            {
                _address.Text = host;
            }
        }

        _badge.Text = host.Length > 0 ? host : "адрес не задан";
        ToolTip.SetTip(_badge, host.Length > 0
            ? "Адрес платы: " + BoardUrl()
            : "Адрес платы не задан: его называет плата в Serial или он записан в панели проекта");
    }

    private void PaintDot(bool? ok)
    {
        var color = ok switch
        {
            true => Ok,
            false => Bad,
            _ => Dim
        };

        _dot.Background = new SolidColorBrush(Color.Parse(color));
        ToolTip.SetTip(_dot, ok switch
        {
            true => "связь есть",
            false => "нет связи",
            _ => _navigating ? "открываю страницу" : "состояние связи неизвестно"
        });
    }

    private void ShowStatus(string text, bool sticky)
    {
        _status.Text = text;
        _status.Foreground = new SolidColorBrush(Color.Parse(sticky ? Bad : Dim));
        _statusTimer.Stop();
        if (!sticky)
        {
            _statusTimer.Start();
        }
    }

    private void RestoreStatus()
    {
        var host = Host();
        _status.Text = host.Length == 0
            ? "адрес платы не задан"
            : (OnBoard ? "плата: " : "ПК-стенд · плата: ") + BoardUrl();
        _status.Foreground = new SolidColorBrush(Color.Parse(Dim));
        _statusTimer.Stop();
    }

    private static string SourceText(string source) => source switch
    {
        "board-ip.txt" => "последний известный (плата назвала его в Serial)",
        "panel.json" => "из панели проекта",
        "запрос" => "задан вручную",
        _ => source
    };

    private void ApplyWindowSize(ScreenPreset? screen)
    {
        const double minWidth = 760;
        const double minHeight = 520;
        var designWidth = 1180.0;
        var designHeight = 860.0;

        // Встроенный экран имеет свой размер: окно пульта открываем так, чтобы
        // панель была видна целиком, а не обрезана по краю. Ширину держим не меньше
        // полосы инструментов: IP, источник, снимок и выбор экрана — одна строка.
        if (screen is { Width: > 0, Height: > 0 })
        {
            designWidth = Math.Max(minWidth, screen.Width + 320);
            designHeight = Math.Max(minHeight, screen.Height + 220);
        }

        var work = Screens.Primary ?? Screens.All.FirstOrDefault();
        if (work != null && work.Scaling > 0)
        {
            var workWidth = work.WorkingArea.Width / work.Scaling;
            var workHeight = work.WorkingArea.Height / work.Scaling;
            MinWidth = Math.Min(minWidth, Math.Floor(workWidth * 0.7));
            MinHeight = Math.Min(minHeight, Math.Floor(workHeight * 0.6));
            Width = Math.Max(Math.Min(designWidth, Math.Floor(workWidth * 0.9)), MinWidth);
            Height = Math.Max(Math.Min(designHeight, Math.Floor(workHeight * 0.9)), MinHeight);
            return;
        }

        MinWidth = minWidth;
        MinHeight = minHeight;
        Width = designWidth;
        Height = designHeight;
    }
}
