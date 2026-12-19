/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC.FbdMini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using Avalonia;
using SiaPLC.FbdMini.Services;

namespace SiaPLC.FbdMini;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Порт API — рабочая настройка из config.json (по умолчанию 48841).
        AppConfig.LoadPort(AppContext.BaseDirectory);

        // Аргументы запуска: --project "<схема>" открывает нужный проект сразу.
        Log.Write("запуск: exe=" + (Environment.ProcessPath ?? "?") + "; args=[" + string.Join(" | ", args) + "]");
        StartupArgs.Parse(args);
        Log.Write("аргументы разобраны: --projects=" + StartupArgs.ShowProjects
            + "; --project=" + (StartupArgs.ProjectPath ?? "нет"));

        // Сбой .NET всегда оставляет след в журнале: вместо «неизвестного исключения»
        // на экране — строка с текстом и стеком в SiaPLC-FBD-Mini.log.
        InstallCrashLog();

        // Одна копия: вторая просит первую показать окно и уходит. Без этого
        // вторая копия падала на занятом порту API ещё до открытия окна.
        var single = SingleInstance.Acquire(AppConfig.ProgramId);
        if (single is null)
        {
            // Вторая копия передаёт первой намерение из командной строки:
            // --projects → диспетчер; без аргументов → закрыть диспетчер и показать схему.
            var action = StartupArgs.ShowProjects ? "projects"
                : StartupArgs.ShowWindow ? "show-scheme"
                : "show-scheme";
            var shown = SingleInstance.AskFirstInstance(AppConfig.ApiPort, action);
            Log.Write(shown
                ? "вторая копия: первая показала " + action + ", выходим"
                : "вторая копия: первая не ответила по API, выходим без окна");
            return;
        }

        using (single)
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            Log.Write("выход: окно закрыто, программа завершилась");
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();

    /// <summary>
    /// Журнал сбоев: необработанное исключение любой нити и исключение в задаче,
    /// которое никто не ждал. Обе записи — с полным стеком, до выхода процесса.
    /// </summary>
    private static void InstallCrashLog()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            var error = e.ExceptionObject?.ToString() ?? "неизвестный объект";
            Log.Write("СБОЙ (необработанное исключение): " + error);
        };

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Write("СБОЙ (исключение в фоновой задаче): " + e.Exception);
            e.SetObserved();
        };
    }
}
