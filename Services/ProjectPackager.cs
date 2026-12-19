/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Самодостаточный пакет проекта: scheme.json, panel.json и метаданные рядом с
/// копиями использованных паспортов, .tpl-шаблонов и виджетов панели — в specs/.
/// Пакет можно открыть на другой машине и понять, из чего и как собрана программа.
/// </summary>
public static class ProjectPackager
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public sealed record Result(string? ZipPath, int Passports, int Templates, int Widgets, int Files);

    /// <summary>Упаковать проект в файл. Возвращает сводку для уведомления.</summary>
    public static Result Pack(string root, string schemePath, string zipPath)
    {
        EnsurePackable(root, schemePath);
        using var stream = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None);
        var summary = Pack(root, schemePath, stream);
        return summary with { ZipPath = zipPath };
    }

    /// <summary>Упаковать проект в поток (когда файловый путь недоступен).</summary>
    public static Result Pack(string root, string schemePath, Stream output)
    {
        EnsurePackable(root, schemePath);
        if (!File.Exists(schemePath))
        {
            throw new FileNotFoundException("scheme.json не найден", schemePath);
        }

        var projectDir = Path.GetDirectoryName(Path.GetFullPath(schemePath))
            ?? throw new InvalidOperationException("не удалось определить папку проекта");
        var projectName = Path.GetFileName(projectDir);

        var scheme = ReadJson(schemePath) ?? new JsonObject();
        var blocks = scheme["blocks"] as JsonArray ?? new JsonArray();
        var wires = scheme["wires"] as JsonArray ?? new JsonArray();

        var masterPassportRoot = Path.Combine(root, "Standards", "Passports");
        var widgetRoot = Path.Combine(root, "Standards", "widgets");

        // Паспорта: мастер-Standards, затем USER-STANDART — одинаковый id перекрывает мастер.
        var byId = new Dictionary<string, (string File, string Relative, JsonObject Passport)>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in UserStandart.PassportFiles(root))
        {
            try
            {
                var passport = ReadJson(file);
                if (passport is null)
                {
                    continue;
                }

                var filenameId = Path.GetFileNameWithoutExtension(file);
                var declared = passport["id"]?.GetValue<string>()?.Trim();
                var id = string.IsNullOrWhiteSpace(declared) ? filenameId : declared;
                if (string.IsNullOrWhiteSpace(id))
                {
                    continue;
                }

                var relative = UserStandart.IsUserFile(root, file)
                    ? Path.Combine(UserStandart.FolderName, Path.GetRelativePath(UserStandart.Root(root), file))
                    : Path.GetRelativePath(masterPassportRoot, file);
                var entry = (file, relative, passport);
                byId[id] = entry;
                if (!string.Equals(filenameId, id, StringComparison.OrdinalIgnoreCase))
                {
                    byId[filenameId] = entry;
                }
            }
            catch (Exception ex)
            {
                Log.Write("упаковка: паспорт " + file + " — " + ex.Message);
            }
        }

        var used = new List<(string Id, string File, string Relative, JsonObject Passport)>();
        var seenPassports = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var block in blocks.OfType<JsonObject>())
        {
            var id = block["passport"]?.GetValue<string>()?.Trim();
            if (string.IsNullOrWhiteSpace(id) || !seenPassports.Add(id))
            {
                continue;
            }

            if (byId.TryGetValue(id, out var entry))
            {
                used.Add((id, entry.File, entry.Relative, entry.Passport));
            }
        }

        var templates = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (_, _, _, passport) in used)
        {
            var snippet = passport["codegen"]?["snippet"]?.GetValue<string>()?.Trim();
            if (string.IsNullOrWhiteSpace(snippet))
            {
                continue;
            }

            var source = UserStandart.FindTemplate(root, snippet);
            if (source is not null)
            {
                templates[snippet] = source;
            }
        }

        var widgetTypes = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var panelFile = Path.Combine(projectDir, "panel.json");
        if (File.Exists(panelFile) && ReadJson(panelFile) is { } panel)
        {
            CollectWidgets(panel["pages"] as JsonObject, widgetTypes);
            CollectWidgets(panel["sharedWidgets"] as JsonArray, widgetTypes);
            CollectWidgets(panel["widgets"] as JsonArray, widgetTypes);
        }

        using var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var fileCount = 0;

        void AddFile(string entryName, byte[] bytes)
        {
            var name = entryName.Replace('\\', '/');
            if (name.StartsWith('/'))
            {
                name = name[1..];
            }

            if (!written.Add(name))
            {
                return;
            }

            var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
            using var entryStream = entry.Open();
            entryStream.Write(bytes, 0, bytes.Length);
            fileCount++;
        }

        void AddText(string entryName, string text) =>
            AddFile(entryName, new UTF8Encoding(false).GetBytes(text));

        // Сам проект и его метаданные — в корне архива.
        var projectFiles = new List<string> { "scheme.json", "panel.json", "settings.json", "programs.json", "device-settings.json" };
        foreach (var name in projectFiles)
        {
            var path = Path.Combine(projectDir, name);
            if (File.Exists(path))
            {
                AddFile(name, File.ReadAllBytes(path));
            }
        }

        // Паспорта блоков: сохраняем исходную структуру папок (logic/, hardware/, …).
        foreach (var (_, file, relative, _) in used)
        {
            AddFile("specs/passports/" + relative, File.ReadAllBytes(file));
        }

        // Шаблоны кода — по тем же путям, что в паспортах.
        foreach (var (snippet, source) in templates)
        {
            AddFile("specs/templates/" + snippet, File.ReadAllBytes(source));
        }

        // Виджеты панели: html/css/js/json — чтобы панель можно было изучить без программы.
        var widgetCount = 0;
        var widgetEntries = new List<string>();
        foreach (var type in widgetTypes)
        {
            var dir = Path.Combine(widgetRoot, type);
            if (!Directory.Exists(dir))
            {
                continue;
            }

            foreach (var file in Directory.GetFiles(dir))
            {
                var entryName = $"specs/widgets/{type}/{Path.GetFileName(file)}";
                AddFile(entryName, File.ReadAllBytes(file));
                widgetEntries.Add(entryName.Replace('\\', '/'));
            }

            widgetCount++;
        }

        var programVersion = "0.0.0";
        try
        {
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exe))
            {
                programVersion = FileVersionInfo.GetVersionInfo(exe).ProductVersion ?? programVersion;
            }
        }
        catch
        {
            // версия — украшение пакета, не повод его не собрать
        }

        var manifest = new JsonObject
        {
            ["format"] = "siaplc/fbd-mini/project-pack/1",
            ["project"] = projectName,
            ["exportedAt"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            ["program"] = "SiaPLC-FBD-Mini",
            ["programVersion"] = programVersion,
            ["counts"] = new JsonObject
            {
                ["blocks"] = blocks.Count,
                ["wires"] = wires.Count,
                ["passports"] = used.Count,
                ["templates"] = templates.Count,
                ["widgets"] = widgetCount
            },
            ["blocks"] = new JsonArray(blocks.OfType<JsonObject>().Select(block => (JsonNode)new JsonObject
            {
                ["id"] = block["id"]?.GetValue<string>() ?? string.Empty,
                ["passport"] = block["passport"]?.GetValue<string>() ?? string.Empty
            }).ToArray()),
            ["widgets"] = new JsonArray(widgetTypes.Select(type => (JsonNode)JsonValue.Create(type)!).ToArray()),
            ["files"] = new JsonObject
            {
                ["project"] = new JsonArray(projectFiles.Where(name => File.Exists(Path.Combine(projectDir, name)))
                    .Select(name => (JsonNode)JsonValue.Create(name)!).ToArray()),
                ["passports"] = new JsonArray(used.Select(item => (JsonNode)JsonValue.Create("specs/passports/" + item.Relative.Replace('\\', '/'))!).ToArray()),
                ["templates"] = new JsonArray(templates.Keys.Select(key => (JsonNode)JsonValue.Create("specs/templates/" + key)!).ToArray()),
                ["widgets"] = new JsonArray(widgetEntries.Select(entry => (JsonNode)JsonValue.Create(entry)!).ToArray())
            }
        };
        AddText("manifest.json", manifest.ToJsonString(JsonOptions));

        return new Result(null, used.Count, templates.Count, widgetCount, fileCount);
    }

    private static void EnsurePackable(string root, string schemePath)
    {
        if (SystemExamples.IsSystemPath(Path.Combine(root, "Projects"), schemePath)
            || SystemExamples.IsSystemPathAnywhere(schemePath))
        {
            throw new UnauthorizedAccessException(
                SystemExamples.ReadOnlyMessage + " Упаковка доступна только для пользовательской копии.");
        }
    }

    private static void CollectWidgets(JsonObject? pages, ISet<string> into)
    {
        if (pages is null)
        {
            return;
        }

        foreach (var page in pages)
        {
            if (page.Value is JsonObject pageObject)
            {
                CollectWidgets(pageObject["widgets"] as JsonArray, into);
            }
        }
    }

    private static void CollectWidgets(JsonArray? widgets, ISet<string> into)
    {
        if (widgets is null)
        {
            return;
        }

        foreach (var widget in widgets.OfType<JsonObject>())
        {
            var type = widget["type"]?.GetValue<string>()?.Trim();
            if (!string.IsNullOrWhiteSpace(type))
            {
                into.Add(type);
            }
        }
    }

    private static JsonObject? ReadJson(string path)
    {
        try
        {
            return JsonNode.Parse(File.ReadAllText(path)) as JsonObject;
        }
        catch
        {
            return null;
        }
    }
}
