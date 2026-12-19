/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Каталог проектов для сайта. Источник — программа: она сама обходит свою папку
/// проектов и пишет один JSON с иерархией — пользователи, проекты, папки, снимки.
/// Ядро SiaGlobe читает только этот файл и по диску проектов не ходит: программа —
/// источник, сайт — проекция.
///
/// Файл лежит там же, где сами проекты: Projects\catalog.json. Другого адреса нет —
/// папка проектов и есть структура, каталог только пересказывает её сайту.
/// Пути снимков записаны относительно корня всех проектов контура — по ним сайт
/// отдаёт картинки своим обычным маршрутом, ничего не досчитывая.
/// </summary>
public static class UserCatalog
{
    /// <summary>Формат файла: по нему сайт понимает, что читает каталог программы.</summary>
    public const string Format = "sia-user-projects/1";

    private const string FileName = "catalog.json";
    private const int MaxShots = 200;
    private const int MaxAllImages = 400;
    private const int MaxDocChars = 20000;

    private static readonly string[] ImageExt = { ".png", ".jpg", ".jpeg", ".webp", ".gif", ".bmp" };
    private static readonly string[] ShotDirNames = { "Скриншоты", "shots" };
    private static readonly string[] ServiceDirs =
    {
        "bin", "obj", "target", "node_modules", "publish", "publish-debug", ".vs", ".git"
    };

    /// <summary>
    /// Обойти папку проектов и записать каталог рядом с ней (Projects\catalog.json).
    /// Возвращает путь к файлу или null, если папку не удалось прочитать.
    /// </summary>
    public static string? Build(string catalogDir, string name, string projectsDir)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(catalogDir))
            {
                return null;
            }

            var root = GlobalRoot(projectsDir);
            var projects = new JsonArray();
            var users = new JsonArray();
            var all = new List<(string Project, string Name, string Rel, long Time)>();

            foreach (var projectDir in ChildDirs(projectsDir))
            {
                // Учебные примеры Атласа — системная библиотека, а не пользователь.
                // В пользовательский каталог сайта, счётчики и ленту снимков не входят.
                if (SystemExamples.IsReservedName(projectDir.Name))
                {
                    continue;
                }

                var project = projectDir.Name;
                // Головные папки — пользователи: Projects\ElenaMe\… .
                users.Add(project);
                projects.Add(BuildNode(projectDir, project, project, root, true));

                // Общий список снимков — для журнала: все проекты, свежие сверху.
                if (all.Count < MaxAllImages)
                {
                    foreach (var shot in Collect(projectDir.FullName, root, 0, 4))
                    {
                        all.Add((project, shot.Name, shot.Rel, shot.Time));
                        if (all.Count >= MaxAllImages)
                        {
                            break;
                        }
                    }
                }
            }

            all.Sort((a, b) => b.Time.CompareTo(a.Time));
            var images = new JsonArray();
            foreach (var shot in all)
            {
                images.Add(new JsonObject
                {
                    ["name"] = shot.Name,
                    ["rel"] = shot.Rel,
                    ["mtime"] = shot.Time,
                    ["project"] = shot.Project
                });
            }

            var json = new JsonObject
            {
                ["format"] = Format,
                ["user"] = name,
                ["users"] = users,
                ["program"] = AppConfig.ProgramId,
                ["root"] = projectsDir,
                ["updated"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                ["projects"] = projects,
                ["images"] = images
            };

            Directory.CreateDirectory(catalogDir);
            var path = Path.Combine(catalogDir, FileName);
            File.WriteAllText(path, json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }),
                new UTF8Encoding(false));
            return path;
        }
        catch
        {
            // Каталог — удобство для сайта, а не условие работы программы.
            return null;
        }
    }

    /// <summary>Одна папка дерева: имя, путь, счётчики, свои снимки и подпапки.</summary>
    private static JsonObject BuildNode(DirectoryInfo dir, string name, string relPath, string root, bool isProject)
    {
        var children = new JsonArray();
        var fileNames = new JsonArray();
        try
        {
            foreach (var file in dir.EnumerateFiles()
                         .Where(f => !f.Name.StartsWith('.'))
                         .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
            {
                fileNames.Add(file.Name);
            }
        }
        catch
        {
            // Папка без доступа — показываем как пустую, обход не рвём.
        }

        foreach (var child in ChildDirs(dir.FullName))
        {
            children.Add(BuildNode(child, child.Name, relPath + "/" + child.Name, root, false));
        }

        var shots = Shots(dir, root);
        var node = new JsonObject
        {
            ["name"] = name,
            ["path"] = relPath,
            ["folders"] = children.Count,
            ["files"] = fileNames.Count,
            ["fileNames"] = fileNames,
            ["images"] = shots.Count,
            ["shots"] = ShotsJson(shots),
            ["children"] = children
        };

        if (isProject)
        {
            var doc = ReadDoc(dir);
            if (!string.IsNullOrEmpty(doc))
            {
                node["doc"] = doc;
            }
        }

        return node;
    }

    /// <summary>
    /// Снимки папки: «Скриншоты» — первоисточник, иначе картинки внутри самой папки
    /// и её подпапок. Свежие сверху, старое не выбрасываем — это история проекта.
    /// </summary>
    private static List<Shot> Shots(DirectoryInfo dir, string root)
    {
        foreach (var shotName in ShotDirNames)
        {
            var shotDir = ChildDirs(dir.FullName)
                .FirstOrDefault(d => d.Name.Equals(shotName, StringComparison.OrdinalIgnoreCase));
            if (shotDir is not null)
            {
                return Collect(shotDir.FullName, root, 0, 2);
            }
        }

        return Collect(dir.FullName, root, 0, 2);
    }

    private static JsonArray ShotsJson(List<Shot> shots)
    {
        var array = new JsonArray();
        foreach (var shot in shots)
        {
            array.Add(new JsonObject
            {
                ["name"] = shot.Name,
                ["rel"] = shot.Rel,
                ["mtime"] = shot.Time
            });
        }

        return array;
    }

    /// <summary>Все картинки папки и вложенных папок, свежие сверху.</summary>
    private static List<Shot> Collect(string dir, string root, int depth, int maxDepth)
    {
        var list = new List<Shot>();
        Walk(dir, root, depth, maxDepth, list);
        list.Sort((a, b) => b.Time.CompareTo(a.Time));
        if (list.Count > MaxShots)
        {
            list.RemoveRange(MaxShots, list.Count - MaxShots);
        }

        return list;
    }

    private static void Walk(string dir, string root, int depth, int maxDepth, List<Shot> list)
    {
        if (depth > maxDepth)
        {
            return;
        }

        try
        {
            foreach (var file in new DirectoryInfo(dir).EnumerateFiles())
            {
                if (file.Name.StartsWith('.'))
                {
                    continue;
                }

                if (!ImageExt.Any(ext => file.Name.EndsWith(ext, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                var rel = Rel(root, file.FullName);
                if (rel is null)
                {
                    continue;
                }

                var time = new DateTimeOffset(file.LastWriteTimeUtc).ToUnixTimeSeconds();
                list.Add(new Shot(file.Name, rel, time));
            }
        }
        catch
        {
            // Папку не прочитать — пропускаем, остальные остаются в каталоге.
        }

        foreach (var child in ChildDirs(dir))
        {
            Walk(child.FullName, root, depth + 1, maxDepth, list);
        }
    }

    /// <summary>Текст проекта (ПРОЕКТ.md и подобное) — целиком, в разумном пределе.</summary>
    private static string? ReadDoc(DirectoryInfo dir)
    {
        try
        {
            var docs = dir.EnumerateFiles("*.md")
                .Where(f => !f.Name.StartsWith('.'))
                .ToList();
            if (docs.Count == 0)
            {
                return null;
            }

            docs.Sort((a, b) => Rank(a.Name).CompareTo(Rank(b.Name)));
            var text = File.ReadAllText(docs[0].FullName);
            return text.Length > MaxDocChars ? text[..MaxDocChars] : text;
        }
        catch
        {
            return null;
        }
    }

    private static int Rank(string name) =>
        name.Contains("проект", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("project", StringComparison.OrdinalIgnoreCase)
            ? 0
            : 1;

    /// <summary>Подпапки по алфавиту, без служебных и скрытых.</summary>
    private static IEnumerable<DirectoryInfo> ChildDirs(string path)
    {
        try
        {
            return new DirectoryInfo(path)
                .EnumerateDirectories()
                .Where(d => !d.Name.StartsWith('.'))
                .Where(d => !ServiceDirs.Any(s => s.Equals(d.Name, StringComparison.OrdinalIgnoreCase)))
                .OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }
        catch
        {
            return Array.Empty<DirectoryInfo>();
        }
    }

    /// <summary>Путь файла относительно корня всех проектов — так его понимает сайт.</summary>
    private static string? Rel(string root, string full)
    {
        try
        {
            return Path.GetRelativePath(root, full).Replace('\\', '/');
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Корень всех проектов контура: поднимаемся от папки программы вверх до папки
    /// с именем Projects. Нет такого — считаем корнем саму папку проектов.
    /// </summary>
    private static string GlobalRoot(string projectsDir)
    {
        try
        {
            var dir = Directory.GetParent(projectsDir.TrimEnd('\\', '/'));
            while (dir is not null)
            {
                if (dir.Name.Equals("Projects", StringComparison.OrdinalIgnoreCase))
                {
                    return dir.FullName;
                }

                dir = dir.Parent;
            }
        }
        catch
        {
            // Ниже — та же папка проектов.
        }

        return projectsDir;
    }

    private readonly record struct Shot(string Name, string Rel, long Time);
}
