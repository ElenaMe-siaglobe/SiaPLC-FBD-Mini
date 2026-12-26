/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.Text;
using System.Text.Json.Nodes;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Открытая папка пользователя рядом с мастер-стандартом: <c>USER-STANDARD</c>.
/// Паспорта из <c>USER-STANDARD\Passports</c> и шаблоны <c>.tpl</c> из
/// <c>USER-STANDARD\Templates</c> (или по пути сниппета прямо в <c>USER-STANDARD</c>)
/// дополняют <c>Standards\Passports</c> и <c>Codegen\Templates</c>, перекрывая мастер
/// по id/пути. Мастер-папка <c>Standards</c> не меняется: нестандартный блок и его
/// шаблон создаются только здесь, в том числе когда <c>Standards</c> недоступна для записи.
/// </summary>
public static class UserStandard
{
    public const string FolderName = "USER-STANDARD";

    public const string VisualFolderName = "Visual";

    public static string Root(string root) => Path.Combine(root, FolderName);

    public static string PassportsFolder(string root) => Path.Combine(Root(root), "Passports");

    public static string TemplatesFolder(string root) => Path.Combine(Root(root), "Templates");

    /// <summary>Создаёт папку и подпапки при запуске — она открыта для пользователя.</summary>
    public static void Ensure(string root)
    {
        try
        {
            Directory.CreateDirectory(PassportsFolder(root));
            Directory.CreateDirectory(TemplatesFolder(root));
        }
        catch (Exception ex)
        {
            Log.Write("USER-STANDARD: папка не создана — " + ex.Message);
        }
    }

    /// <summary>
    /// Файлы паспортов: сначала мастер-<c>Standards\Passports</c>, затем всё в
    /// <c>USER-STANDARD</c>. Порядок важен: одинаковый id из USER-STANDARD
    /// перекрывает мастер-паспорт.
    /// </summary>
    public static List<string> PassportFiles(string root)
    {
        var files = new List<string>();
        AddJsonFiles(files, Path.Combine(root, "Standards", "Passports"));
        AddJsonFiles(files, Root(root));
        return files;
    }

    /// <summary>Лежит ли файл внутри USER-STANDARD (а не в мастер-Standards).</summary>
    public static bool IsUserFile(string root, string file)
    {
        try
        {
            var filePath = Path.GetFullPath(file);
            return Under(filePath, Root(root));
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Путь пользовательского файла для упаковки проекта:
    /// <c>USER-STANDARD\…</c> относительно корня программы.
    /// Пусто — файл не из пользовательской папки.
    /// </summary>
    public static string? UserRelativePath(string root, string file)
    {
        try
        {
            var filePath = Path.GetFullPath(file);
            var userRoot = Root(root);
            if (!Under(filePath, userRoot)) return null;
            var relative = Path.GetRelativePath(Path.GetFullPath(userRoot), filePath);
            return Path.Combine(FolderName, relative);
        }
        catch
        {
        }

        return null;
    }

    private static bool Under(string filePath, string dir)
    {
        var rootPath = Path.GetFullPath(dir)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return filePath.StartsWith(rootPath, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Лежит ли паспорт в мастер-контуре визуальных и монтажных блоков
    /// <c>Standards\Passports\Visual</c>. Пользовательские файлы из
    /// <c>USER-STANDARD</c> сюда не входят: они остаются в контуре User.
    /// </summary>
    public static bool IsVisualPassportFile(string root, string file)
    {
        try
        {
            var visualRoot = Path.GetFullPath(Path.Combine(root, "Standards", "Passports", VisualFolderName))
                .TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var filePath = Path.GetFullPath(file);
            return filePath.StartsWith(visualRoot, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Шаблон кода по пути из паспорта (<c>codegen.snippet</c>): сначала в
    /// <c>USER-STANDARD\Templates</c>, затем прямо в <c>USER-STANDARD</c> (по пути
    /// сниппета), затем в мастер-<c>Codegen\Templates</c>. Пользовательский шаблон
    /// перекрывает мастер.
    /// </summary>
    public static string? FindTemplate(string root, string snippet)
    {
        if (string.IsNullOrWhiteSpace(snippet))
        {
            return null;
        }

        var rel = snippet.Trim()
            .Replace('/', Path.DirectorySeparatorChar)
            .Replace('\\', Path.DirectorySeparatorChar)
            .TrimStart(Path.DirectorySeparatorChar);
        if (rel.Length == 0 || rel.Contains("..", StringComparison.Ordinal))
        {
            return null;
        }

        var userRoot = Root(root);
        var candidates = new[]
        {
            Path.Combine(userRoot, "Templates", rel),
            Path.Combine(userRoot, rel),
            Path.Combine(userRoot, "Codegen", "Templates", rel),
            Path.Combine(root, "Codegen", "Templates", rel)
        };
        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>Первый пользовательский паспорт с нужным id (по имени файла или полю id).</summary>
    public static string? FindUserPassportFile(string root, string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        var wanted = id.Trim();
        var fileName = wanted + ".json";
        try
        {
            var userRoot = Root(root);
            if (!Directory.Exists(userRoot))
            {
                return null;
            }

            foreach (var file in Directory.EnumerateFiles(userRoot, "*.json", SearchOption.AllDirectories)
                         .OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
            {
                if (Path.GetFileName(file).Equals(fileName, StringComparison.OrdinalIgnoreCase))
                {
                    return file;
                }

                try
                {
                    if (JsonNode.Parse(File.ReadAllText(file, Encoding.UTF8)) is JsonObject node
                        && string.Equals(node["id"]?.GetValue<string>()?.Trim(), wanted, StringComparison.OrdinalIgnoreCase))
                    {
                        return file;
                    }
                }
                catch
                {
                    // не паспорт или битый JSON — ищем дальше
                }
            }
        }
        catch (Exception ex)
        {
            Log.Write("USER-STANDARD: список паспортов — " + ex.Message);
        }

        return null;
    }

    private static void AddJsonFiles(List<string> into, string dir)
    {
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
        {
            return;
        }

        try
        {
            into.AddRange(Directory.EnumerateFiles(dir, "*.json", SearchOption.AllDirectories)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase));
        }
        catch (Exception ex)
        {
            Log.Write("список паспортов " + dir + ": " + ex.Message);
        }
    }
}
