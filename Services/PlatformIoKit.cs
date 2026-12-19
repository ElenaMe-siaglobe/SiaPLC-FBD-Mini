/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.IO;
using System.Text.Json.Nodes;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Установка комплекта PlatformIO строго по manifest.json.
/// Источник — папка с компонентами и манифестом (кэш или распакованный архив);
/// порядок: сначала проверяем путь и пустоту папки, затем копируем во временную
/// папку, сверяем SHA-256 каждого компонента и только после этого переносим на место.
/// Существующую установку не перезаписываем: непустая папка — отказ.
/// </summary>
public static class PlatformIoKit
{
    public sealed record Result(bool Ok, string Message, IReadOnlyList<string> Lines);

    public static Result Install(string sourceRoot, string target, Action<string>? progress = null)
    {
        var lines = new List<string>();

        void Say(string message)
        {
            lines.Add(message);
            progress?.Invoke(message);
        }

        var manifestPath = Path.Combine(sourceRoot, "manifest.json");
        if (!File.Exists(manifestPath))
        {
            return new Result(false, "В источнике нет manifest.json — устанавливать нечего.", lines);
        }

        var targetFull = Path.GetFullPath(target).TrimEnd('\\');
        if (targetFull.Length > PlatformIoSetup.PracticalPathLimit)
        {
            return new Result(false,
                "Путь установки длиннее " + PlatformIoSetup.PracticalPathLimit + " символов: " +
                "48 — практический предел в логике проекта, а не лимит Windows. Выберите короткий путь, например " +
                PlatformIoSetup.RecommendedRoot + ".", lines);
        }

        if (Directory.Exists(targetFull) && Directory.EnumerateFileSystemEntries(targetFull).Any())
        {
            return new Result(false, "Папка установки не пуста — существующую установку не перезаписываю.", lines);
        }

        JsonArray components;
        try
        {
            if (JsonNode.Parse(File.ReadAllText(manifestPath)) is not JsonObject manifest
                || manifest["components"] is not JsonArray array)
            {
                return new Result(false, "manifest.json не разобран.", lines);
            }

            components = array;
        }
        catch (Exception ex)
        {
            return new Result(false, "manifest.json не разобран: " + ex.Message, lines);
        }

        var staging = targetFull + ".partial";
        try
        {
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, true);
            }

            Directory.CreateDirectory(staging);
            foreach (var component in components.OfType<JsonObject>())
            {
                var id = component["id"]?.GetValue<string>() ?? "?";
                var relative = component["path"]?.GetValue<string>();
                var expected = component["sha256"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(relative) || string.IsNullOrWhiteSpace(expected))
                {
                    continue;
                }

                var from = Path.Combine(sourceRoot, relative.Replace('/', '\\'));
                var to = Path.Combine(staging, relative.Replace('/', '\\'));
                if (!Directory.Exists(from))
                {
                    throw new InvalidOperationException(id + ": в источнике нет папки " + relative);
                }

                Say("копирую " + id + "…");
                CopyDirectory(from, to);
                var actual = PlatformIoSetup.AggregateSha(to);
                if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(id + ": SHA-256 не совпал с manifest.json");
                }

                Say(id + ": SHA-256 совпал");
            }

            // Манифест едет вместе с комплектом: по нему потом проверяется установка.
            File.Copy(manifestPath, Path.Combine(staging, "manifest.json"), true);

            Directory.Move(staging, targetFull);
            Say("комплект разложен: " + targetFull);
            return new Result(true, "Комплект установлен: " + targetFull, lines);
        }
        catch (Exception ex)
        {
            try
            {
                if (Directory.Exists(staging))
                {
                    Directory.Delete(staging, true);
                }
            }
            catch
            {
                // временную папку убрать не удалось — она не мешает установке
            }

            return new Result(false, "Установка отменена: " + ex.Message, lines);
        }
    }

    private static void CopyDirectory(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(from, file);
            var destination = Path.Combine(to, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, true);
        }
    }
}
