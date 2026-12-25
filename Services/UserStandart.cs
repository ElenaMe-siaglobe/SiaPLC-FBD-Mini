/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.Text;
using System.Text.Json.Nodes;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Открытая папка пользователя рядом с мастер-стандартом: <c>USER-STANDART</c>.
/// Паспорта из <c>USER-STANDART\Passports</c> и шаблоны <c>.tpl</c> из
/// <c>USER-STANDART\Templates</c> (или по пути сниппета прямо в <c>USER-STANDART</c>)
/// дополняют <c>Standards\Passports</c> и <c>Codegen\Templates</c>, перекрывая мастер
/// по id/пути. Мастер-папка <c>Standards</c> не меняется: нестандартный блок и его
/// шаблон создаются только здесь, в том числе когда <c>Standards</c> недоступна для записи.
/// </summary>
public static class UserStandart
{
    public const string FolderName = "USER-STANDART";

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
            Log.Write("USER-STANDART: папка не создана — " + ex.Message);
        }
    }

    /// <summary>
    /// Файлы паспортов: сначала мастер-<c>Standards\Passports</c>, затем всё в
    /// <c>USER-STANDART</c>. Порядок важен: одинаковый id из USER-STANDART
    /// перекрывает мастер-паспорт.
    /// </summary>
    public static List<string> PassportFiles(string root)
    {
        var files = new List<string>();
        AddJsonFiles(files, Path.Combine(root, "Standards", "Passports"));
        AddJsonFiles(files, Root(root));
        return files;
    }

    /// <summary>Лежит ли файл внутри USER-STANDART (а не в мастер-Standards).</summary>
    public static bool IsUserFile(string root, string file)
    {
        try
        {
            var userRoot = Path.GetFullPath(Root(root)).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var filePath = Path.GetFullPath(file);
            return filePath.StartsWith(userRoot, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Лежит ли паспорт в мастер-контуре визуальных и монтажных блоков
    /// <c>Standards\Passports\Visual</c>. Пользовательские файлы из
    /// <c>USER-STANDART</c> сюда не входят: они остаются в контуре User.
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
    /// <c>USER-STANDART\Templates</c>, затем прямо в <c>USER-STANDART</c> (по пути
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

        var candidates = new[]
        {
            Path.Combine(TemplatesFolder(root), rel),
            Path.Combine(Root(root), rel),
            Path.Combine(Root(root), "Codegen", "Templates", rel),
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

        var userRoot = Root(root);
        if (!Directory.Exists(userRoot))
        {
            return null;
        }

        var wanted = id.Trim();
        var fileName = wanted + ".json";
        try
        {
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
            Log.Write("USER-STANDART: список паспортов — " + ex.Message);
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
