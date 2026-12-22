/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.IO;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Зарезервированная системная библиотека учебных примеров Атласа:
/// <c>Projects\SiaPlc-STANDART-Projects\examples\&lt;slug&gt;\project</c>.
/// Она лежит внутри Projects, но не является пользователем. Все пути записи
/// проверяют принадлежность к ней; обычный пользователь получает только копию.
/// </summary>
public static class SystemExamples
{
    public const string FolderName = "SiaPlc-STANDART-Projects";
    private const string LegacyFolderName = "USER-STANDART-Projects";

    public const string ReadOnlyMessage =
        "Это системный учебный пример Атласа. Он открыт только для чтения — создайте свою копию.";

    public static string Root(string projectsDir) => Path.Combine(projectsDir, FolderName);

    /// <summary>
    /// Стандартная библиотека Атласа живёт рядом с FBD: SiaPLC-Atlas\Projects\SiaPlc-STANDART-Projects.
    /// Это внешний системный каталог, но для FBD он такой же read-only, как своя папка примеров.
    /// </summary>
    public static string? AtlasRoot(string projectsDir)
    {
        try
        {
            var projects = Normalize(projectsDir);
            var fbdRoot = Directory.GetParent(projects)?.FullName;
            var releaseRoot = fbdRoot is null ? null : Directory.GetParent(fbdRoot)?.FullName;
            if (releaseRoot is null)
            {
                return null;
            }

            var atlasRoot = Normalize(Path.Combine(releaseRoot, "SiaPLC-Atlas", "Projects", FolderName));
            return Directory.Exists(Path.Combine(atlasRoot, "examples")) ? atlasRoot : null;
        }
        catch
        {
            return null;
        }
    }

    public static string? AtlasExamplesDir(string projectsDir) =>
        AtlasRoot(projectsDir) is { } root ? Path.Combine(root, "examples") : null;

    /// <summary>
    /// В прежних архивах библиотека лежала под именем USER-…; после обновления
    /// переносим её в нашу папку SiaPlc-…. Если новая уже пришла в архиве, старую
    /// всё равно считаем зарезервированной и не показываем как пользователя.
    /// </summary>
    public static void MigrateLegacy(string projectsDir)
    {
        try
        {
            string legacy = Path.Combine(projectsDir, LegacyFolderName);
            string current = Root(projectsDir);
            if (!Directory.Exists(legacy))
            {
                return;
            }

            if (!Directory.Exists(current))
            {
                Directory.Move(legacy, current);
                Log.Write("системные примеры: библиотека перенесена в " + FolderName);
            }
            else
            {
                Log.Write("системные примеры: прежняя папка " + LegacyFolderName + " оставлена зарезервированной");
            }
        }
        catch (Exception ex)
        {
            Log.Write("системные примеры: не удалось перенести прежнюю папку — " + ex.Message);
        }
    }

    /// <summary>Имя головной папки зарезервировано, даже если регистр или хвостовые точки другие.</summary>
    public static bool IsReservedName(string? name)
    {
        var clean = (name ?? string.Empty).Trim().TrimEnd('.', ' ');
        return clean.Equals(FolderName, StringComparison.OrdinalIgnoreCase)
               || clean.Equals(LegacyFolderName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Путь лежит в системной библиотеке или ведёт в неё через каталог-ссылка.
    /// Проверяем и лексический полный путь, и цепочку существующих ссылок.
    /// </summary>
    public static bool IsSystemPath(string projectsDir, string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            var logicalPath = Normalize(path);
            foreach (string folder in new[] { FolderName, LegacyFolderName })
            {
                var logicalRoot = Normalize(Path.Combine(projectsDir, folder));
                if (IsSameOrInside(logicalRoot, logicalPath))
                {
                    return true;
                }

                var resolvedRoot = ResolveLinks(logicalRoot);
                var resolvedPath = ResolveLinks(logicalPath);
                if (IsSameOrInside(resolvedRoot, resolvedPath))
                {
                    return true;
                }
            }

            var atlasRoot = AtlasRoot(projectsDir);
            if (atlasRoot is not null)
            {
                var logicalAtlas = Normalize(atlasRoot);
                if (IsSameOrInside(logicalAtlas, logicalPath)
                    || IsSameOrInside(ResolveLinks(logicalAtlas), ResolveLinks(logicalPath)))
                {
                    return true;
                }
            }
            return false;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Путь сам содержит зарезервированную цепочку Projects\SiaPlc-STANDART-Projects.
    /// Нужен упаковщику: он получает только root и путь схемы и обязан отказать,
    /// даже если root передан от другой копии запуска.
    /// </summary>
    public static bool IsSystemPathAnywhere(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            return HasReservedProjectPair(Normalize(path))
                   || HasReservedProjectPair(ResolveLinks(Normalize(path)));
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Slug канонического пакета для папки project; иначе null.</summary>
    public static string? ExampleSlugForProject(string projectsDir, string? projectDir)
    {
        if (string.IsNullOrWhiteSpace(projectDir))
        {
            return null;
        }

        try
        {
            var full = Normalize(projectDir);
            foreach (var candidate in new[] { Root(projectsDir), AtlasRoot(projectsDir) })
            {
                if (string.IsNullOrWhiteSpace(candidate))
                {
                    continue;
                }

                var root = Normalize(candidate);
                if (!IsSameOrInside(root, full))
                {
                    continue;
                }

                var relative = Path.GetRelativePath(root, full);
                var parts = relative.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                    StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 3
                    && parts[0].Equals("examples", StringComparison.OrdinalIgnoreCase)
                    && parts[2].Equals("project", StringComparison.OrdinalIgnoreCase))
                {
                    return parts[1];
                }
            }
            return null;
        }
        catch
        {
            return null;
        }
    }

    private static string Normalize(string path) =>
        Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    private static bool IsSameOrInside(string root, string path) =>
        path.Equals(root, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static bool HasReservedProjectPair(string fullPath)
    {
        var parts = fullPath.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
            StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i + 1 < parts.Length; i++)
        {
            if (parts[i].Equals("Projects", StringComparison.OrdinalIgnoreCase)
                && IsReservedName(parts[i + 1]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Разрешает существующие звенья каталогов и файла; недостающий хвост дописывает.</summary>
    private static string ResolveLinks(string fullPath)
    {
        var full = Normalize(fullPath);
        var root = Path.GetPathRoot(full) ?? string.Empty;
        var rest = full[root.Length..]
            .Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                StringSplitOptions.RemoveEmptyEntries);
        var current = root;
        for (var i = 0; i < rest.Length; i++)
        {
            var next = Path.Combine(current, rest[i]);
            FileSystemInfo? entry = Directory.Exists(next)
                ? new DirectoryInfo(next)
                : File.Exists(next) ? new FileInfo(next) : null;
            if (entry is null)
            {
                current = Path.Combine(new[] { next }.Concat(rest[(i + 1)..]).ToArray());
                break;
            }

            try
            {
                if (entry.LinkTarget is not null && entry.ResolveLinkTarget(true) is { } target)
                {
                    current = Normalize(target.FullName);
                }
                else
                {
                    current = next;
                }
            }
            catch
            {
                current = next;
            }
        }

        return Normalize(current);
    }
}
