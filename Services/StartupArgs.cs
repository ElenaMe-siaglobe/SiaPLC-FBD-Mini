/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Аргументы запуска. <c>--project "путь\scheme.json"</c> открывает проект сразу,
/// не заставляя человека искать его в диспетчере: так программу зовут ярлыки,
/// контур и проверки.
/// </summary>
public static class StartupArgs
{
    /// <summary>Файл схемы, который нужно открыть при старте (если задан).</summary>
    public static string? ProjectPath { get; private set; }

    /// <summary>Сразу открыть диспетчер проектов (--projects).</summary>
    public static bool ShowProjects { get; set; }

    /// <summary>Показать окно схемы, даже если в настройках включён старт в трее (--show).</summary>
    public static bool ShowWindow { get; set; }

    public static void Parse(string[] args)
    {
        ProjectPath = null;
        ShowProjects = false;
        ShowWindow = false;
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i] ?? string.Empty;
            if (arg is "--projects")
            {
                ShowProjects = true;
                continue;
            }

            if (arg is "--show")
            {
                ShowWindow = true;
                continue;
            }

            if (arg is "--project" or "-p")
            {
                if (i + 1 < args.Length)
                {
                    ProjectPath = args[i + 1];
                }

                break;
            }

            const string pref = "--project=";
            if (arg.StartsWith(pref, StringComparison.OrdinalIgnoreCase))
            {
                ProjectPath = arg[pref.Length..];
                break;
            }
        }

        if (!string.IsNullOrWhiteSpace(ProjectPath))
        {
            ProjectPath = ProjectPath.Trim().Trim('"');
        }
    }
}
