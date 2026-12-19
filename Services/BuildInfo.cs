/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.Diagnostics;
using System.IO;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Версия сборки из метаданных собственного EXE (ProductVersion, куда сборка пишет режим:
/// «0.5.0+Debug»), а не из XAML, ViewModel, config.json или реестра. Единственный источник —
/// файл программы: Tag для окна («v0.5.0+Debug»), Full для User-Agent, Semver для API.
/// </summary>
public static class BuildInfo
{
    private static readonly string CachedFull = Load();

    /// <summary>Полная версия с режимом: «0.5.0+Debug».</summary>
    public static string Full => CachedFull;

    /// <summary>Короткая метка для окна: «v0.5.0+Debug».</summary>
    public static string Tag => "v" + CachedFull;

    /// <summary>Версия без режима — для API и каталога: «0.5.0».</summary>
    public static string Semver => CachedFull.Split('+')[0];

    private static string Load()
    {
        try
        {
            var path = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return "0.0.0";
            }

            var version = FileVersionInfo.GetVersionInfo(path).ProductVersion;
            return string.IsNullOrWhiteSpace(version) ? "0.0.0" : version.Trim();
        }
        catch
        {
            return "0.0.0";
        }
    }
}
