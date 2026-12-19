/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.IO;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Граница «неизменяемое / изменяемое» в установленном комплекте. PlatformIO
/// сам пишет кэш и настройки (appstate.json, settings.ini, .cache, __pycache__,
/// векторы платформ), их нельзя считать повреждением; всё остальное — файлы
/// комплекта и проверяются по SHA-256.
/// </summary>
public static class PlatformIoFiles
{
    public static readonly string[] MutablePrefixes =
    {
        "appstate.json",
        "settings.ini",
        ".cache/",
        "__pycache__/",
        "penv/pip-selfcheck.json",
    };

    public static bool IsMutable(string relativePath)
    {
        var path = relativePath.Replace('\\', '/');

        foreach (var prefix in MutablePrefixes)
        {
            if (path.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        if (path.Contains("/__pycache__/", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".pyc", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Кэш и служебные файлы платформ/пакетов, которые создаёт PlatformIO.
        if (path.StartsWith("platforms/", StringComparison.OrdinalIgnoreCase) &&
            (path.EndsWith("/.piopm", StringComparison.OrdinalIgnoreCase) ||
             path.Contains("/.cache/", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return path.StartsWith("packages/", StringComparison.OrdinalIgnoreCase) &&
               path.Contains("/.cache/", StringComparison.OrdinalIgnoreCase);
    }
}
