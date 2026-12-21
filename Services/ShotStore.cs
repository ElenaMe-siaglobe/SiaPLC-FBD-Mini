/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.IO;

namespace SiaPLC.FbdMini.Services;

/// <summary>Куда лёг снимок: файл в проекте. Других копий нет — папка проекта и есть галерея.</summary>
public sealed record ShotResult(string File);

/// <summary>
/// Снимки живут рядом со схемой проекта, каждый в своей папке: окно программы — в
/// <c>Скриншоты</c>, холст FBD — в <c>Скриншот FBD</c>, пульт — в <c>Скриншот HMI</c>.
/// Имя — <c>&lt;проект&gt;-&lt;метка&gt;-&lt;дата-время&gt;.png</c>. Диспетчер проектов
/// читает две последние папки напрямую: свежий кадр каждой сразу становится превью.
/// Старая общая папка <c>shots</c> при первом обращении к окну переезжает в <c>Скриншоты</c>.
/// </summary>
public static class ShotStore
{
    /// <summary>Имя папки снимков внутри проекта.</summary>
    public const string FolderName = "Скриншоты";

    /// <summary>Снимок только холста FBD для окна «Скриншот FBD» в диспетчере.</summary>
    public const string FbdFolderName = "Скриншот FBD";

    /// <summary>Снимок пульта оператора для окна «Скриншот HMI» в диспетчере.</summary>
    public const string HmiFolderName = "Скриншот HMI";

    /// <summary>Как папка снимков называлась раньше — её содержимое переезжает в новую.</summary>
    private const string LegacyFolderName = "shots";

    /// <summary>
    /// Папка снимков проекта: &lt;папка проекта&gt;\&lt;имя папки&gt;. По умолчанию — «Скриншоты»
    /// для окна программы; FBD и HMI передают свои имена. Проект не открыт — рядом с exe.
    /// </summary>
    public static string FolderFor(string? projectPath, string? folderName = null)
    {
        var name = string.IsNullOrWhiteSpace(folderName) ? FolderName : folderName;
        var parent = AppContext.BaseDirectory;
        if (!string.IsNullOrWhiteSpace(projectPath))
        {
            var dir = Path.GetDirectoryName(projectPath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                parent = dir;
            }
        }

        var folder = Path.Combine(parent, name);
        try
        {
            Directory.CreateDirectory(folder);
            if (string.Equals(name, FolderName, StringComparison.Ordinal))
            {
                MoveLegacy(parent, folder);
            }
        }
        catch (Exception ex)
        {
            SessionLog.System("снимки: папка " + folder + " недоступна — " + ex.Message);
        }

        return folder;
    }

    /// <summary>
    /// Переезд из старой папки <c>shots</c>. Копируем только недостающие файлы, затем убираем
    /// пустую старую папку: снимки — история проекта, ни один кадр не выбрасывается.
    /// </summary>
    private static void MoveLegacy(string parent, string folder)
    {
        var legacy = Path.Combine(parent, LegacyFolderName);
        if (!Directory.Exists(legacy) ||
            string.Equals(legacy, folder, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var moved = 0;
        foreach (var file in Directory.EnumerateFiles(legacy))
        {
            var target = Path.Combine(folder, Path.GetFileName(file));
            if (File.Exists(target))
            {
                continue;
            }

            try
            {
                File.Move(file, target);
                moved++;
            }
            catch (Exception ex)
            {
                SessionLog.System("снимки: не удалось перенести " + Path.GetFileName(file) + " — " + ex.Message);
            }
        }

        try
        {
            if (!Directory.EnumerateFileSystemEntries(legacy).GetEnumerator().MoveNext())
            {
                Directory.Delete(legacy);
            }
        }
        catch (Exception)
        {
            // Папка занята — оставим как есть, снимки уже в новой.
        }

        if (moved > 0)
        {
            SessionLog.System("снимки: " + moved + " файлов переехали в " + folder);
        }
    }

    /// <summary>Имя снимка: пробелы в имени проекта заменяются дефисом, время — до секунды.</summary>
    public static string NameFor(string? projectName, string mark)
    {
        var name = string.IsNullOrWhiteSpace(projectName) ? "схема" : projectName.Trim();
        name = name.Replace(' ', '-');
        var tail = string.IsNullOrWhiteSpace(mark) ? string.Empty : "-" + mark.Trim().Replace(' ', '-');
        return name + tail + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png";
    }

    /// <summary>
    /// Путь, которого ещё нет: два снимка в одну секунду не должны затирать друг друга.
    /// Секунда — слишком грубая сетка, когда снимают пульт и окно подряд.
    /// </summary>
    public static string Unique(string file)
    {
        if (!File.Exists(file))
        {
            return file;
        }

        var dir = Path.GetDirectoryName(file) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(file);
        var ext = Path.GetExtension(file);
        for (var index = 2; index < 100; index++)
        {
            var candidate = Path.Combine(dir, stem + "-" + index + ext);
            if (!File.Exists(candidate))
            {
                return candidate;
            }
        }

        return file;
    }

    /// <summary>Снимок готов: одна строка в журнал. Копий для сайта больше не делаем —
    /// он читает папку проекта напрямую.</summary>
    public static ShotResult? Finish(string? file, string reason)
    {
        if (string.IsNullOrWhiteSpace(file) || !File.Exists(file))
        {
            return null;
        }

        SessionLog.System("снимок (" + reason + "): " + file);
        return new ShotResult(file);
    }
}
