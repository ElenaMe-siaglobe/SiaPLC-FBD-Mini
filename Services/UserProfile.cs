/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Имя пользователя — одно на программу и на сайт. Проекты, панели и снимки лежат
/// под этим именем: в программе оно задаётся в «Доп. настройках», а сайт читает
/// общую копию и показывает проекты как есть, без второго списка имён.
///
/// Живёт в двух местах: ui.json (раздел user, рабочая настройка окна) и
/// UserProjects\profile.json рядом с мастер-базой контура (одна короткая запись
/// для сайта: имя и папка проектов программы). ui.json пересобирает кит настроек,
/// поэтому общая копия — страховка: имя не теряется и не вводится дважды.
/// </summary>
public static class UserProfile
{
    /// <summary>Имя при первом запуске: его подставляет программа, пока человек не сменил.</summary>
    public const string DefaultName = "ElenaMe";

    private const string Section = "user";
    private const string NameKey = "name";
    private const string ProfileFile = "profile.json";

    /// <summary>
    /// Имя из ui.json. Ключа нет — смотрим общую копию (кит мог пересобрать ui.json).
    /// Возвращает false, только если имени нет нигде: это и есть «не указано».
    /// </summary>
    public static bool TryLoad(string root, out string name)
    {
        var ui = ReadUi(root);
        if (ui[Section] is JsonObject user && user[NameKey] is JsonValue value &&
            value.TryGetValue<string>(out var text))
        {
            name = (text ?? string.Empty).Trim();
            return true;
        }

        name = SharedName(root);
        return name.Length > 0;
    }

    public static string LoadName(string root) => TryLoad(root, out var name) ? name : string.Empty;

    public static bool HasName(string root) => LoadName(root).Length > 0;

    /// <summary>Первый запуск: имени ещё нет — подставляем имя по умолчанию.</summary>
    public static void EnsureDefault(string root, string projectsDir)
    {
        if (!TryLoad(root, out var name))
        {
            Save(root, DefaultName, projectsDir);
            return;
        }

        // Имя есть, а ключа в ui.json нет (кит пересобрал файл) — возвращаем ключ.
        Publish(name, projectsDir);
    }

    public static void Save(string root, string name, string projectsDir)
    {
        var trimmed = (name ?? string.Empty).Trim();
        WriteUi(root, trimmed);
        Publish(trimmed, projectsDir);
    }

    /// <summary>Общая запись для сайта: имя и папка проектов этой программы.</summary>
    public static void Publish(string name, string projectsDir)
    {
        try
        {
            var path = SharedPath();
            if (path is null)
            {
                return;
            }

            var json = new JsonObject
            {
                [NameKey] = name,
                ["program"] = AppConfig.ProgramId,
                ["projects"] = projectsDir,
                ["updated"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
            };
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }),
                new System.Text.UTF8Encoding(false));

            // Каталог структуры папок — в самой папке проектов программы:
            // Projects\catalog.json рядом с папками пользователей. Это единственный
            // адрес, откуда ядро SiaGlobe берёт иерархию: программа пишет, сайт читает.
            UserCatalog.Build(projectsDir, name, projectsDir);
        }
        catch
        {
            // Общая копия — удобство для сайта, а не условие работы программы.
        }
    }

    private static string SharedName(string root)
    {
        try
        {
            var path = SharedPath(root);
            if (path is null || !File.Exists(path))
            {
                return string.Empty;
            }

            var node = JsonNode.Parse(File.ReadAllText(path)) as JsonObject;
            return node?[NameKey] is JsonValue value && value.TryGetValue<string>(out var text)
                ? (text ?? string.Empty).Trim()
                : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// UserProjects\profile.json: ищем корень контура по двум приметам рядом —
    /// папке UserProjects и мастер-базе. Путь не выдумывается и не хардкодится.
    /// </summary>
    private static string? SharedPath(string? startDirectory = null)
    {
        var dir = new DirectoryInfo(string.IsNullOrWhiteSpace(startDirectory) ? AppContext.BaseDirectory : startDirectory);
        for (var i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "UserProjects")) &&
                File.Exists(Path.Combine(dir.FullName, "sia_globe_core.db")))
            {
                return Path.Combine(dir.FullName, "UserProjects", ProfileFile);
            }
        }

        return null;
    }

    private static JsonObject ReadUi(string root)
    {
        try
        {
            var path = Path.Combine(root, "ui.json");
            if (!File.Exists(path))
            {
                return new JsonObject();
            }

            return JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? new JsonObject();
        }
        catch
        {
            return new JsonObject();
        }
    }

    private static void WriteUi(string root, string name)
    {
        try
        {
            var path = Path.Combine(root, "ui.json");
            var node = ReadUi(root);
            var section = node[Section] is JsonObject existing
                ? (JsonObject)existing.DeepClone()
                : new JsonObject();
            section[NameKey] = name;
            node[Section] = section;
            File.WriteAllText(path, node.ToJsonString(new JsonSerializerOptions { WriteIndented = true }),
                new System.Text.UTF8Encoding(false));
        }
        catch
        {
            // Имя уже записано в общую копию — окно прочитает его оттуда.
        }
    }
}
