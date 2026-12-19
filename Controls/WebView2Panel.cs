/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Microsoft.Web.WebView2.Core;

namespace SiaPLC.FbdMini.Controls;

/// <summary>
/// Хост WebView2 для Avalonia: дочерний HWND через NativeControlHost, контроллер
/// WebView2 и Bounds по размеру панели. Папка web рядом с exe публикуется как
/// https://fbd.local/ — страница редактора грузится по нормальному адресу.
/// </summary>
public sealed class WebView2Panel : NativeControlHost
{
    public static readonly StyledProperty<string?> SourceProperty =
        AvaloniaProperty.Register<WebView2Panel, string?>(nameof(Source));

    /// <summary>Масштаб страницы: глобальный размер шрифта из кит-настроек.</summary>
    public static readonly StyledProperty<double> ZoomFactorProperty =
        AvaloniaProperty.Register<WebView2Panel, double>(nameof(ZoomFactor), 1.0);

    private const int WsChild = 0x40000000;
    private const int WsVisible = 0x10000000;
    private const int WsClipChildren = 0x02000000;
    private const int WsClipSiblings = 0x04000000;

    private IntPtr _hwnd;
    private CoreWebView2Controller? _controller;
    private int _generation;
    private bool _destroyed;

    /// <summary>WebView2 поднят и готов принимать адрес (пульт ждёт этого, чтобы открыть страницу).</summary>
    public bool IsReady => _controller?.CoreWebView2 is not null;

    /// <summary>Адрес, который сейчас открыт в окне (нужен пульту для «где я» и для снимка).</summary>
    public string? Address
    {
        get
        {
            try
            {
                return _controller?.CoreWebView2?.Source;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }

    /// <summary>Имя подпапки профиля: у редактора своё, чтобы не смешивать кеши.</summary>
    public string? UserDataName { get; set; }

    public event EventHandler<string>? WebMessage;

    public event EventHandler? Ready;

    /// <summary>Страница уходит на новую загрузку: её состояние (монитор, настройки
    /// холста) сбрасывается, окну нужно узнать об этом до прихода ready.</summary>
    public event EventHandler? NavigationStarted;

    /// <summary>
    /// Страница закончила загрузку. Второй аргумент — код ошибки WebView2 (пусто, если всё хорошо):
    /// пульт по этому событию честно пишет «связь есть» или «нет связи», а не догадывается.
    /// </summary>
    public event Action<bool, string>? NavigationFinished;

    public event EventHandler<string>? Failed;

    public string? LastError { get; private set; }

    public WebView2Panel()
    {
        ClipToBounds = true;
        SizeChanged += (_, _) => UpdateBounds();
    }

    public string? Source
    {
        get => GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public double ZoomFactor
    {
        get => GetValue(ZoomFactorProperty);
        set => SetValue(ZoomFactorProperty, value);
    }

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        _destroyed = false;
        _generation++;
        var generation = _generation;

        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("WebView2 доступен только в Windows");
        }

        _hwnd = CreateWindowExW(
            0,
            "STATIC",
            string.Empty,
            WsChild | WsVisible | WsClipChildren | WsClipSiblings,
            0,
            0,
            8,
            8,
            parent.Handle,
            IntPtr.Zero,
            GetModuleHandleW(null),
            IntPtr.Zero);

        if (_hwnd == IntPtr.Zero)
        {
            var code = Marshal.GetLastWin32Error();
            LastError = $"CreateWindowExW: {code}";
            throw new InvalidOperationException(LastError);
        }

        _ = InitializeAsync(_hwnd, generation);
        return new PlatformHandle(_hwnd, "HWND");
    }

    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        _destroyed = true;
        _generation++;

        var controller = _controller;
        _controller = null;
        try
        {
            controller?.Close();
        }
        catch
        {
            // WebView2 мог закрыться сам
        }

        if (control.Handle != IntPtr.Zero)
        {
            DestroyWindow(control.Handle);
        }

        _hwnd = IntPtr.Zero;
        base.DestroyNativeControlCore(control);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var result = base.ArrangeOverride(finalSize);
        UpdateBounds();
        return result;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SourceProperty)
        {
            Navigate();
        }
        else if (change.Property == ZoomFactorProperty)
        {
            ApplyZoom();
        }
    }

    /// <summary>Отправить JSON из C# в страницу редактора.</summary>
    public void PostMessage(string json)    {
        try
        {
            _controller?.CoreWebView2?.PostWebMessageAsJson(json);
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
        }
    }

    /// <summary>
    /// Снимок того, что видно на холсте, в PNG. Пишет сам WebView2 — окно может быть
    /// скрыто за другими, кадр всё равно получится. Возвращает путь или null.
    /// </summary>
    public async Task<string?> CapturePngAsync(string file)
    {
        try
        {
            var core = _controller?.CoreWebView2;
            if (core is null) { return null; }

            var dir = Path.GetDirectoryName(file);
            if (!string.IsNullOrWhiteSpace(dir)) { Directory.CreateDirectory(dir); }

            // Пробный кадр: после перестройки панели первый захват отдаёт ещё не
            // перерисованную сцену. Второй уже показывает то, что видит оператор.
            using (var warm = new MemoryStream())
            {
                await core.CapturePreviewAsync(
                    Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png, warm);
                await Task.Delay(250);
            }

            // Панель длиннее окна: с галереи нужен весь пульт, а не обрезанный экран.
            // Снимаем страницу целиком по границам «сцены» — так в кадр попадают
            // и нижние карточки, а пустые поля по бокам не остаются.
            if (await CaptureWholePageAsync(core, file))
            {
                return file;
            }

            await using var stream = File.Create(file);
            await core.CapturePreviewAsync(
                Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png, stream);
            return file;
        }
        catch (Exception ex)
        {
            LastError = "снимок: " + ex.Message;
            return null;
        }
    }

    /// <summary>
    /// Снимок всей схемы из внутреннего WebView2. Перед кадром «Вписать» вписывает
    /// все блоки, провода и плашки монитора в видимую область, снимает кадр самим
    /// WebView2 (CapturePreviewAsync) и возвращает прежнюю камеру.
    /// </summary>
    public async Task<string?> CaptureCanvasPngAsync(string file)
    {
        var core = _controller?.CoreWebView2;
        if (core is null)
        {
            return null;
        }

        var cameraSaved = false;
        try
        {
            // Снимок — вся схема, а не только текущий видимый кусок. Перед кадром
            // «Вписать» временно вписывает все блоки, провода и плашки монитора
            // с отступами; старую камеру возвращаем в finally сразу после захвата.
            const string prepare =
                "(function(){var F=window.FBD;if(!F||!F.state||!F.fitToWindow){return 'no';}" +
                "if(F.cancelScheduledFit){F.cancelScheduledFit();}" +
                "window.__siaScreenshotCamera={zoom:F.state.zoom,x:F.state.cameraX,y:F.state.cameraY};" +
                "return F.fitToWindow(true)?'ok':'fail';})()";
            var fit = (await core.ExecuteScriptAsync(prepare) ?? string.Empty).Trim().Trim('"');
            if (fit != "ok")
            {
                return null;
            }
            cameraSaved = true;
            await Task.Delay(220);

            var dir = Path.GetDirectoryName(file);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            // CapturePreviewAsync снимает видимую область WebView2 без CDP-манипуляций
            // с viewport: прежний Page.captureScreenshot с clip оставлял окно WebView2
            // уменьшенным после кадра. Сцена уже вписана в эту область «Вписать».
            await using var stream = File.Create(file);
            await core.CapturePreviewAsync(
                Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png, stream);
            return file;
        }
        catch (Exception ex)
        {
            LastError = "снимок схемы: " + ex.Message;
            return null;
        }
        finally
        {
            if (cameraSaved)
            {
                try
                {
                    const string restore =
                        "(function(){var c=window.__siaScreenshotCamera;if(!c){return false;}" +
                        "FBD.setCamera(c.zoom,c.x,c.y);" +
                        "if(FBD.setFooterLeft){FBD.setFooterLeft('масштаб: '+Math.round(c.zoom*100)+'%');}" +
                        "if(FBD.post){FBD.post({type:'ui:zoom',value:c.zoom});}" +
                        "delete window.__siaScreenshotCamera;return true;})()";
                    await core.ExecuteScriptAsync(restore);
                }
                catch (Exception)
                {
                    // Вернуть камеру не вышло — страница всё равно остаётся живой;
                    // при следующем «Вписать» пользователь восстановит вид сам.
                }
            }
        }
    }

    /// <summary>
    /// Снимок всей страницы (не только видимой части). Сначала временно делаем окно
    /// страницы ровно по размеру сцены панели: тогда сцена стоит в нуле, кадр
    /// приходит целиком и без пустых полей — независимо от того, по центру она
    /// или справа. Если браузер не дал — снимаем по границам сцены (старый способ),
    /// а если и это не вышло — вызывающий снимет видимую часть.
    /// </summary>
    private static async Task<bool> CaptureWholePageAsync(
        Microsoft.Web.WebView2.Core.CoreWebView2 core, string file)
    {
        const string measure =
            "(function(){" +
            "var s=document.getElementById('stage');var el=s||document.body;" +
            "var r=el.getBoundingClientRect();" +
            "var h=Math.max(Math.round(r.height),(s?s.scrollHeight:0));" +
            "return Math.round(r.left)+'x'+Math.round(r.top+window.scrollY)+'x'+Math.round(r.width)+'x'+h;" +
            "})()";

        int left, top, width, height;
        try
        {
            var raw = (await core.ExecuteScriptAsync(measure) ?? string.Empty).Trim().Trim('"');
            var parts = raw.Split('x');
            if (parts.Length != 4 ||
                !int.TryParse(parts[0], out left) ||
                !int.TryParse(parts[1], out top) ||
                !int.TryParse(parts[2], out width) ||
                !int.TryParse(parts[3], out height))
            {
                return false;
            }
        }
        catch (Exception)
        {
            return false;
        }

        left = Math.Max(0, left);
        top = Math.Max(0, top);
        width = Math.Clamp(width, 200, 2000);
        height = Math.Clamp(height, 200, 5000);

        // Способ 1: окно страницы = сцена. Сцена в нуле, прокрутки нет, кадр точно
        // её размера. Иначе Page.captureScreenshot с clip по центрированной сцене
        // отдаёт пустое поле слева: край панели прижимается к правому краю кадра.
        var overridden = false;
        try
        {
            var metrics = "{\"width\":" + width + ",\"height\":" + height +
                          ",\"deviceScaleFactor\":1,\"mobile\":false}";
            await core.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride", metrics);
            overridden = true;
            await Task.Delay(350);

            var json = await core.CallDevToolsProtocolMethodAsync(
                "Page.captureScreenshot", "{\"format\":\"png\",\"fromSurface\":true}");
            if (TryReadPng(json, width, height, out var bytes))
            {
                await File.WriteAllBytesAsync(file, bytes);
                return true;
            }
        }
        catch (Exception)
        {
            // Старый WebView2 мог не знать Emulation — ниже обычный путь.
        }
        finally
        {
            if (overridden)
            {
                try
                {
                    await core.CallDevToolsProtocolMethodAsync("Emulation.clearDeviceMetricsOverride", "{}");
                }
                catch (Exception)
                {
                    // Нечего чистить — окно страницы вернётся само при закрытии.
                }
            }
        }

        // Способ 2: снимок страницы по границам сцены.
        try
        {
            var args =
                "{\"format\":\"png\",\"fromSurface\":true,\"captureBeyondViewport\":true,\"clip\":{\"x\":" +
                left + ",\"y\":" + top + ",\"width\":" + width + ",\"height\":" + height + ",\"scale\":1}}";

            var json = await core.CallDevToolsProtocolMethodAsync("Page.captureScreenshot", args);
            if (TryReadPng(json, 0, 0, out var bytes))
            {
                await File.WriteAllBytesAsync(file, bytes);
                return true;
            }
        }
        catch (Exception)
        {
            // Ни один способ не сработал — пусть вызывающий снимет видимую часть.
        }

        return false;
    }

    /// <summary>
    /// Разобрать ответ Page.captureScreenshot: base64 → PNG. Если задан ожидаемый
    /// размер, проверяем его по картинке — так «снимок не той области» сразу видно.
    /// </summary>
    private static bool TryReadPng(string json, int expectWidth, int expectHeight, out byte[] bytes)
    {
        bytes = Array.Empty<byte>();
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("data", out var data))
            {
                return false;
            }

            var raw = Convert.FromBase64String(data.GetString() ?? string.Empty);
            if (raw.Length < 1000)
            {
                return false;
            }

            if (expectWidth > 0 && expectHeight > 0)
            {
                using var bitmap = SkiaSharp.SKBitmap.Decode(raw);
                if (bitmap is null ||
                    Math.Abs(bitmap.Width - expectWidth) > 2 ||
                    Math.Abs(bitmap.Height - expectHeight) > 2)
                {
                    return false;
                }
            }

            bytes = raw;
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Выполнить скрипт на странице (панель окна зовёт кнопку «Сохранить»).
    /// Возвращает null, пока WebView2 не готов или скрипт упал.
    /// </summary>
    public async Task<string?> ExecuteScriptAsync(string script)    {
        try
        {
            var core = _controller?.CoreWebView2;
            return core is null ? null : await core.ExecuteScriptAsync(script);
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            return null;
        }
    }

    /// <summary>
    /// Отладочный DevTools-порт: задайте FBD_DEBUG_PORT=9224 и откройте
    /// http://127.0.0.1:9224 — консоль страницы редактора.
    /// </summary>
    private static CoreWebView2EnvironmentOptions CreateOptions()
    {
        var options = new CoreWebView2EnvironmentOptions();
        // Полосы прокрутки — классические и всегда видимые: наложенные в Windows
        // растворяются, и непонятно, куда тянуть холст.
        var flags = "--disable-features=FluentOverlayScrollbar,OverlayScrollbar";
        var port = Environment.GetEnvironmentVariable("FBD_DEBUG_PORT");
        if (!string.IsNullOrWhiteSpace(port))
        {
            flags += " --remote-debugging-port=" + port;
        }

        options.AdditionalBrowserArguments = flags;
        return options;
    }

    private async Task InitializeAsync(IntPtr hwnd, int generation)
    {
        try
        {
            // Профиль рядом с программой: <exe>.WebView2\<UserDataName|default>.
            var exeName = Path.GetFileName(Environment.ProcessPath ?? "SiaPLC-FBD-Mini.exe");
            var userData = Path.Combine(
                AppContext.BaseDirectory,
                exeName + ".WebView2",
                string.IsNullOrWhiteSpace(UserDataName) ? "default" : UserDataName!);
            Directory.CreateDirectory(userData);

            var environment = await CoreWebView2Environment.CreateAsync(null, userData, CreateOptions());
            if (generation != _generation || _destroyed)
            {
                return;
            }

            var controller = await environment.CreateCoreWebView2ControllerAsync(hwnd);
            if (generation != _generation || _destroyed)
            {
                controller.Close();
                return;
            }

            _controller = controller;
            controller.BoundsMode = CoreWebView2BoundsMode.UseRasterizationScale;
            controller.DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, 7, 11, 20);
            controller.ShouldDetectMonitorScaleChanges = true;
            controller.ZoomFactor = Math.Clamp(ZoomFactor, 0.5, 2.5);
            UpdateBounds();

            var core = controller.CoreWebView2;

            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Settings.AreDevToolsEnabled = true;
            core.Settings.IsWebMessageEnabled = true;

            // Папка web рядом с exe → https://fbd.local/ : привязываем ТОЛЬКО виртуальный хост.
            // Для окон, которые грузятся по http://127.0.0.1:<порт>/..., привязка запрещена —
            // иначе WebView2 уводит запросы /api/... в файлы и редактор панели остаётся без связи.
            var webDir = Path.Combine(AppContext.BaseDirectory, "web");
            Directory.CreateDirectory(webDir);
            var initialHost = HostOf(Source);
            if (IsVirtualHost(initialHost))
            {
                core.SetVirtualHostNameToFolderMapping(
                    initialHost!,
                    webDir,
                    CoreWebView2HostResourceAccessKind.Allow);
                // Виджеты живут в папке Standards рядом с exe: отдельный хост, чтобы
                // страница холста могла показать виджет в рамке, не копируя стандарт.
                MapWidgetHost(core);
            }

            core.WebMessageReceived += (_, e) =>
            {
                try
                {
                    WebMessage?.Invoke(this, e.WebMessageAsJson);
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                }
            };

            core.NavigationStarting += (_, _) =>
            {
                try
                {
                    NavigationStarted?.Invoke(this, EventArgs.Empty);
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                }
            };

            core.NavigationCompleted += (_, e) =>
            {
                try
                {
                    NavigationFinished?.Invoke(e.IsSuccess, e.IsSuccess ? string.Empty : e.WebErrorStatus.ToString());
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                }
            };

            controller.IsVisible = true;
            Ready?.Invoke(this, EventArgs.Empty);
            Navigate();
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            if (generation == _generation && !_destroyed)
            {
                Failed?.Invoke(this, ex.Message);
            }
        }
    }

    private void ApplyZoom()
    {
        try
        {
            if (_controller is not null)
            {
                _controller.ZoomFactor = Math.Clamp(ZoomFactor, 0.5, 2.5);
                UpdateBounds();
            }
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
        }
    }

    private void Navigate()
    {
        var source = Source;
        if (string.IsNullOrWhiteSpace(source) || _controller is null)
        {
            return;
        }

        try
        {
            var core = _controller.CoreWebView2;

            // Хост сопоставляем до первой навигации — и только если это наш виртуальный хост.
            var host = HostOf(source);
            if (IsVirtualHost(host))
            {
                core.SetVirtualHostNameToFolderMapping(
                    host!,
                    Path.Combine(AppContext.BaseDirectory, "web"),
                    CoreWebView2HostResourceAccessKind.Allow);
                MapWidgetHost(core);
            }

            if (string.Equals(core.Source, source, StringComparison.OrdinalIgnoreCase))
            {
                core.Reload();
            }
            else
            {
                core.Navigate(source);
            }
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            Failed?.Invoke(this, ex.Message);
        }
    }

    /// <summary>
    /// Открыть адрес. Тот же адрес — перезагрузка (кнопка «Открыть» на пульте должна
    /// обновлять страницу платы, а не молчать).
    /// </summary>
    public void NavigateTo(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        if (string.Equals(Source, url, StringComparison.Ordinal))
        {
            Reload();
            return;
        }

        Source = url;
    }

    /// <summary>Перезагрузить то, что открыто.</summary>
    public void Reload()
    {
        try
        {
            _controller?.CoreWebView2?.Reload();
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
        }
    }

    private static string? HostOf(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && !string.IsNullOrWhiteSpace(uri.Host)
            ? uri.Host
            : null;

    /// <summary>Наш виртуальный хост (fbd.local): только для него папка web подменяет сеть.</summary>
    private static bool IsVirtualHost(string? host) =>
        !string.IsNullOrWhiteSpace(host)
        && host.Equals(SiaPLC.FbdMini.Services.AppConfig.WebHostName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Папка Standards рядом с exe → https://fbdwidgets.local/ : из неё страница холста
    /// берёт widget.html виджета. Файлы стандарта не копируются — картинка на схеме
    /// всегда ровно та, что в Standards\widgets.
    /// </summary>
    private void MapWidgetHost(CoreWebView2 core)
    {
        try
        {
            var standards = Path.Combine(AppContext.BaseDirectory, "Standards");
            if (!Directory.Exists(standards))
            {
                return;
            }

            core.SetVirtualHostNameToFolderMapping(
                SiaPLC.FbdMini.Services.AppConfig.WidgetHostName,
                standards,
                CoreWebView2HostResourceAccessKind.Allow);
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
        }
    }

    private void UpdateBounds()
    {
        if (_controller is null)
        {
            return;
        }

        try
        {
            var scale = 1.0;
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel is not null && this.TransformToVisual(topLevel) is { } matrix && matrix.M11 > 0.1)
            {
                scale = matrix.M11;
            }

            var width = Math.Max(1, (int)Math.Round(Bounds.Width * scale));
            var height = Math.Max(1, (int)Math.Round(Bounds.Height * scale));
            _controller.Bounds = new System.Drawing.Rectangle(0, 0, width, height);
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
        }
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowExW(
        int exStyle,
        string className,
        string windowName,
        int style,
        int x,
        int y,
        int width,
        int height,
        IntPtr parent,
        IntPtr menu,
        IntPtr instance,
        IntPtr param);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? name);
}
