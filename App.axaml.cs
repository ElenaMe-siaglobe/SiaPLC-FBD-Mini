/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC.FbdMini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using SiaPLC.FbdMini.Controls;
using SiaPLC.FbdMini.Services;
using SiaPLC.FbdMini.Views;

namespace SiaPLC.FbdMini;

public partial class App : Application
{
    private static MainWindow? _window;
    private static TrayIcon? _tray;
    private static TrayIcons? _trayIcons;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);

        // Своя панель окна: полоса вместо системного заголовка.
        ChromeOptions.Use(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Окно живёт в трее: закрытие главного окна не завершает программу,
            // поэтому выход — только явный (меню трея или подтверждённое закрытие).
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            UiSettingsStore.Load(AppContext.BaseDirectory);
            var kit = UiSettingsStore.Current;

            // Единая тема программы: четыре JSON в web/themes (LUMA-1, VECTRA-9,
            // KIBER-7 и дополнительная QUBIT-11). Выбор хранится в config.json → theme.
            ThemeManager.Initialize(Path.Combine(AppContext.BaseDirectory, "web", "themes"));
            ThemeManager.Apply(AppConfig.ReadTheme(AppContext.BaseDirectory));

            // Главное окно собираем сразу (API, проект, схема — всё готово), но
            // desktop.MainWindow назначаем только при показе: иначе Avalonia сама
            // вызовет Show() и окно при старте моргнёт.
            _window = new MainWindow();

            var icon = LoadTrayIcon();
            if (icon is not null)
            {
                _window.Icon = icon;
            }

            _tray = BuildTray(_window, icon);

            UiSettingsStore.Changed += () => Dispatcher.UIThread.Post(() => ApplyTrayIcon(UiSettingsStore.Current));

            var requestedWindow = StartupArgs.ShowProjects
                || StartupArgs.ShowWindow
                || !string.IsNullOrWhiteSpace(StartupArgs.ProjectPath);
            Log.Write("окно при старте: StartInTray=" + kit.StartInTray
                + "; requestedWindow=" + requestedWindow);
            if (kit.StartInTray && !requestedWindow)
            {
                Log.Write("старт: окно прибрано в трей (настройка «Запускать свёрнуто в трей»)");
            }
            else
            {
                ShowMainWindow();
            }

            desktop.Exit += (_, _) =>
            {
                _tray?.Dispose();
                _tray = null;
                _trayIcons = null;
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Показать главное окно: из трея, по ярлыку и по просьбе второй копии.
    /// Окно всегда поднимается развёрнутым — так просил Капитан.
    /// </summary>
    public static void ShowMainWindow()
    {
        if (_window is null)
        {
            return;
        }

        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = _window;
        }

        _window.ShowFromTray();

        if (_window.TryGetPlatformHandle() is { } handle)
        {
            SetForegroundWindow(handle.Handle);
        }
    }

    /// <summary>Выход из меню трея: закрываем окно, а программа завершится вместе с ним.</summary>
    public static void ExitApp()
    {
        if (_window is not null)
        {
            _window.ExitFromTray();
            return;
        }

        _tray?.Dispose();
        _tray = null;

        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Shutdown();
        }
    }

    /// <summary>Окно закрылось по-настоящему: снимаем значок и завершаем программу.</summary>
    public static void OnWindowClosed()
    {
        _tray?.Dispose();
        _tray = null;

        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Shutdown();
        }
    }

    private static TrayIcon? BuildTray(MainWindow window, WindowIcon? icon)
    {
        try
        {
            var menu = new NativeMenu();

            var open = new NativeMenuItem("Открыть SiaPLC-FBD-Mini");
            open.Click += (_, _) => ShowMainWindow();
            menu.Items.Add(open);

            menu.Items.Add(new NativeMenuItemSeparator());

            var exit = new NativeMenuItem("Выход");
            exit.Click += (_, _) => ExitApp();
            menu.Items.Add(exit);

            var tray = new TrayIcon
            {
                Icon = icon ?? window.Icon,
                ToolTipText = "SiaPLC-FBD-Mini — мини-редактор FBD-схем",
                Menu = menu,
                IsVisible = true
            };

            tray.Clicked += (_, _) => ShowMainWindow();

            if (Application.Current is { } app)
            {
                _trayIcons ??= new TrayIcons();
                TrayIcon.SetIcons(app, _trayIcons);
                _trayIcons.Add(tray);
            }

            Log.Write("трей: значок поставлен");
            return tray;
        }
        catch (Exception ex)
        {
            Log.Write("трей: " + ex.Message);
            return null;
        }
    }

    /// <summary>
    /// Свежий значок из кита (или наш по умолчанию) — окну и трею. После смены .Icon
    /// значок снимается и ставится заново: Windows кэширует картинку по GUID и на
    /// «изменить» отвечает успехом, оставляя старую.
    /// </summary>
    private static void ApplyTrayIcon(UiSettings ui)
    {
        var fresh = LoadTrayIcon(ui);
        if (fresh is null)
        {
            return;
        }

        try
        {
            if (_window is not null)
            {
                _window.Icon = fresh;
            }

            if (_tray is not null)
            {
                _tray.Icon = fresh;
                _tray.IsVisible = false;
                _tray.IsVisible = true;
            }
        }
        catch (Exception ex)
        {
            Log.Write("трей: значок не сменился — " + ex.Message);
        }
    }

    /// <summary>Значок из кита настроек, иначе — значок Капитана, нарисованный здесь же.</summary>
    private static WindowIcon? LoadTrayIcon(UiSettings? ui = null)
    {
        return BuildIcon();
    }

    /// <summary>
    /// Значок программы: синяя плитка, светлая карточка, на ней три кружка,
    /// соединённые оранжевыми линиями. Сначала берём готовый .ico из сборки:
    /// в нём кадры 16 и 24 px нарисованы по пикселям, и трей показывает их,
    /// а не уменьшенную картинку 64×64 — иначе кружки сливаются в пятно.
    /// Если значка нет — рисуем кодом.
    /// </summary>
    private static WindowIcon? BuildIcon()
    {
        try
        {
            var uri = new Uri("avares://SiaPLC-FBD-Mini/Assets/SiaPLC-FBD-Mini.ico");
            if (AssetLoader.Exists(uri))
            {
                using var iconStream = AssetLoader.Open(uri);
                return new WindowIcon(iconStream);
            }
        }
        catch (Exception ex)
        {
            Log.Write("значок из сборки: " + ex.Message);
        }

        try
        {
            const int side = 64;
            var bitmap = new RenderTargetBitmap(new PixelSize(side, side), new Vector(96, 96));

            using (var context = bitmap.CreateDrawingContext())
            {
                // Синяя плитка с мягкими углами.
                context.DrawRectangle(
                    new SolidColorBrush(Color.Parse("#0050FA")),
                    null,
                    new Rect(0, 0, side, side),
                    14,
                    14);

                // Светлая карточка: на ней читаются кружки.
                context.DrawRectangle(
                    new SolidColorBrush(Color.Parse("#F4F7FC")),
                    null,
                    new Rect(12, 12, 40, 40),
                    9,
                    9);

                // Оранжевые линии — связи между кружками.
                var wire = new Pen(new SolidColorBrush(Color.Parse("#FF8A00")), 2.6,
                    lineCap: PenLineCap.Round);
                context.DrawLine(wire, new Point(26, 26), new Point(38, 32));
                context.DrawLine(wire, new Point(26, 38), new Point(38, 32));

                // Три кружка: два слева, один справа.
                var dot = new SolidColorBrush(Color.Parse("#0050FA"));
                context.DrawEllipse(dot, null, new Point(26, 26), 5, 5);
                context.DrawEllipse(dot, null, new Point(26, 38), 5, 5);
                context.DrawEllipse(dot, null, new Point(38.5, 32), 5, 5);
            }

            return new WindowIcon(bitmap);
        }
        catch (Exception ex)
        {
            Log.Write("значок: " + ex.Message);
            return null;
        }
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}
