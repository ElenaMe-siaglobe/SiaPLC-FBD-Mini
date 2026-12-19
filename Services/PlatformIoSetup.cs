/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.IO;
using System.Text.Json.Nodes;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Где лежит PlatformIO и можно ли туда ставить. Выбранная папка живёт в pio.json
/// рядом с программой: она же используется для запуска pio и как рабочий кэш
/// (PLATFORMIO_CORE_DIR). Рекомендуемый короткий путь — C:\PlatformIO.
///
/// Про длину пути: 48 символов — практический предел в логике этого проекта
/// (на длинном пути xtensa-компилятор падает), а не ограничение Windows; около
/// 260 символов — старое ограничение Windows, это отдельная проблема.
/// </summary>
public static class PlatformIoSetup
{
    public const string RecommendedRoot = @"C:\PlatformIO";

    /// <summary>Практический предел пути в проекте (не лимит Windows).</summary>
    public const int PracticalPathLimit = 48;

    /// <summary>Старое ограничение Windows — отдельная, не наша проблема.</summary>
    public const int WindowsPathLimit = 260;

    /// <summary>Загрузка включена: GitHub Release tools-v4 + запасной склад, части сверяются по хэшам.</summary>
    public const bool InstallAvailable = true;

    public const string InstallBlockedReason =
        "Загрузка выключена: прямые ссылки и SHA-256 частей релиза tools-v4 ещё не подтверждены.";

    private static string ConfigPath => Path.Combine(AppContext.BaseDirectory, "pio.json");

    /// <summary>Сохранённая папка PlatformIO (null — не выбирали).</summary>
    public static string? SavedRoot()
    {
        try
        {
            if (!File.Exists(ConfigPath))
            {
                return null;
            }

            if (JsonNode.Parse(File.ReadAllText(ConfigPath)) is JsonObject config
                && config["root"]?.GetValue<string>() is { Length: > 0 } root)
            {
                return root;
            }
        }
        catch
        {
            // битый pio.json — считаем, что путь не выбран
        }

        return null;
    }

    public static void SaveRoot(string root)
    {
        try
        {
            var json = new JsonObject { ["root"] = root.Trim() }.ToJsonString();
            File.WriteAllText(ConfigPath, json);
        }
        catch (Exception ex)
        {
            SessionLog.System("pio.json: не сохранился — " + ex.Message);
        }
    }

    /// <summary>
    /// Быстрая проверка «что-то уже стоит» — только файлы, без запуска процессов:
    /// так окно выбора не тормозит на старте сборки.
    /// </summary>
    public static bool LooksInstalled()
    {
        var saved = SavedRoot();
        if (saved is not null && HasPio(saved))
        {
            return true;
        }

        if (HasPio(Path.Combine(AppContext.BaseDirectory, "tools", "platformio")))
        {
            return true;
        }

        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (File.Exists(Path.Combine(profile, ".platformio", "penv", "Scripts", "pio.exe")))
        {
            return true;
        }

        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                if (File.Exists(Path.Combine(dir.Trim(), "pio.exe")))
                {
                    return true;
                }
            }
            catch (ArgumentException)
            {
                // кривая запись в PATH — пропускаем
            }
        }

        return false;
    }

    /// <summary>В папке есть чем запускать PlatformIO.</summary>
    public static bool HasPio(string root)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
        {
            return false;
        }

        return File.Exists(Path.Combine(root, "penv", "Scripts", "pio.exe"))
               || File.Exists(Path.Combine(root, "penv", "python.exe"))
               || File.Exists(Path.Combine(root, "Scripts", "pio.exe"))
               || File.Exists(Path.Combine(root, "pio.exe"));
    }

    /// <summary>Компонент комплекта: что именно проверяли в папке.</summary>
    public sealed record KitComponent(string Name, bool Present);

    /// <summary>
    /// Что реально лежит в выбранной папке. Автономный комплект — это не только
    /// PlatformIO Core: нужен свой penv\python.exe, платформа espressif32, компилятор
    /// xtensa и загрузчик esptool. Только Core — при первой сборке компоненты будут
    /// скачиваться, и называть такой комплект автономным нельзя.
    /// </summary>
    public static IReadOnlyList<KitComponent> InspectKit(string root)
    {
        root = KitDir(root);
        var list = new List<KitComponent>();
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
        {
            return list;
        }

        list.Add(new KitComponent("PlatformIO Core (penv)", Directory.Exists(Path.Combine(root, "penv"))));
        list.Add(new KitComponent("свой Python (penv\\python.exe)",
            File.Exists(Path.Combine(root, "penv", "python.exe")) ||
            File.Exists(Path.Combine(root, "penv", "Scripts", "python.exe"))));

        var platforms = Path.Combine(root, "platforms");
        list.Add(new KitComponent("платформа espressif32", HasDirectory(platforms, "espressif32*")));

        var packages = Path.Combine(root, "packages");
        list.Add(new KitComponent("компилятор xtensa", HasDirectory(packages, "toolchain-*")));
        list.Add(new KitComponent("загрузчик esptool", HasDirectory(packages, "tool-esptool*")));
        list.Add(new KitComponent("framework Arduino ESP32", HasDirectory(packages, "framework-arduinoespressif32*")));
        return list;
    }

    /// <summary>В папке есть все компоненты — её можно называть автономной.</summary>
    public static bool IsSelfContained(string root)
    {
        var components = InspectKit(root);
        return components.Count > 0 && components.All(component => component.Present);
    }

    /// <summary>Где лежит сам комплект: он может стоять в выбранной папке как &lt;папка&gt;\tools\platformio.</summary>
    public static string KitDir(string root)
    {
        if (string.IsNullOrWhiteSpace(root))
        {
            return root;
        }

        var nested = Path.Combine(root, "tools", "platformio");
        return Directory.Exists(nested) ? nested : root;
    }

    /// <summary>Короткая строка для окна: автономен или что ещё придётся докачать.</summary>
    public static string DescribeKit(string root)
    {
        var components = InspectKit(root);
        if (components.Count == 0)
        {
            return "Комплект не проверен: папки ещё нет.";
        }

        var missing = components.Where(component => !component.Present).Select(component => component.Name).ToList();
        if (missing.Count > 0)
        {
            return "Комплект неполный: при первой сборке понадобится скачать — " + string.Join(", ", missing) + ".";
        }

        if (!HasManifest(root))
        {
            return "Компоненты на месте, но manifest.json нет — сверять состав нечем.";
        }

        if (!HasOfflineProof(root))
        {
            return "Компоненты и манифест на месте; сборка с заблокированным прокси ещё не проверялась.";
        }

        return "Компоненты на месте. Сборка с заблокированными прокси проходила; полной изоляции сети не было, поэтому о полной автономности судить нельзя.";
    }

    /// <summary>Метка успешной сборки без сети — ставится после офлайн-прогона.</summary>
    public static bool HasOfflineProof(string root) => File.Exists(Path.Combine(KitDir(root), "offline-build.ok"));

    /// <summary>
    /// Проверка установленных файлов по manifest.files.json: неизменяемые файлы
    /// сверяются по SHA-256, изменяемый кэш и настройки пропускаются.
    /// </summary>
    public static (bool Ok, IReadOnlyList<string> Problems, int Checked) VerifyInstalled(string root)
    {
        var problems = new List<string>();
        var kitRoot = KitDir(root);
        var manifestPath = Path.Combine(kitRoot, "manifest.files.json");
        if (!File.Exists(manifestPath))
        {
            problems.Add("нет manifest.files.json — установка не проверялась");
            return (false, problems, 0);
        }

        var checkedFiles = 0;
        try
        {
            if (JsonNode.Parse(File.ReadAllText(manifestPath)) is not JsonObject manifest
                || manifest["immutable"] is not JsonArray files)
            {
                problems.Add("manifest.files.json не разобран");
                return (false, problems, 0);
            }

            foreach (var entry in files.OfType<JsonObject>())
            {
                var relative = entry["path"]?.GetValue<string>();
                var expected = entry["sha256"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(relative) || string.IsNullOrWhiteSpace(expected))
                {
                    continue;
                }

                var path = Path.Combine(kitRoot, relative.Replace('/', '\\'));
                if (!File.Exists(path))
                {
                    problems.Add(relative + ": файла нет");
                    continue;
                }

                using var stream = File.OpenRead(path);
                var actual = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream)).ToLowerInvariant();
                checkedFiles++;
                if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase) && problems.Count < 20)
                {
                    problems.Add(relative + ": SHA-256 не совпал");
                }
            }
        }
        catch (Exception ex)
        {
            problems.Add("проверка не выполнена: " + ex.Message);
        }

        return (problems.Count == 0, problems, checkedFiles);
    }

    private static bool HasDirectory(string root, string pattern)
    {
        try
        {
            return Directory.Exists(root) && Directory.EnumerateDirectories(root, pattern).Any();
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Манифест комплекта: компоненты, версии и SHA-256.</summary>
    public static bool HasManifest(string root) => File.Exists(Path.Combine(KitDir(root), "manifest.json"));

    /// <summary>
    /// Сверка комплекта с manifest.json: пересчитываем SHA-256 каждого компонента
    /// и сравниваем с записанным. Тяжёлая операция (гигабайты) — вызывать в фоне.
    /// </summary>
    public static (bool Ok, IReadOnlyList<string> Problems) VerifyManifest(string root)
    {
        var problems = new List<string>();
        var kitRoot = KitDir(root);
        var manifestPath = Path.Combine(kitRoot, "manifest.json");
        if (!File.Exists(manifestPath))
        {
            problems.Add("нет manifest.json — состав комплекта не подтверждён");
            return (false, problems);
        }

        try
        {
            if (JsonNode.Parse(File.ReadAllText(manifestPath)) is not JsonObject manifest
                || manifest["components"] is not JsonArray components)
            {
                problems.Add("manifest.json не разобран");
                return (false, problems);
            }

            foreach (var component in components.OfType<JsonObject>())
            {
                var id = component["id"]?.GetValue<string>() ?? "?";
                var relative = component["path"]?.GetValue<string>();
                var expected = component["sha256"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(relative) || string.IsNullOrWhiteSpace(expected))
                {
                    continue;
                }

                var dir = Path.Combine(kitRoot, relative.Replace('/', '\\'));
                if (!Directory.Exists(dir))
                {
                    problems.Add(id + ": папки нет");
                    continue;
                }

                if (!string.Equals(AggregateSha(dir), expected, StringComparison.OrdinalIgnoreCase))
                {
                    problems.Add(id + ": SHA-256 не совпал");
                }
            }
        }
        catch (Exception ex)
        {
            problems.Add("manifest.json не проверен: " + ex.Message);
        }

        return (problems.Count == 0, problems);
    }

    /// <summary>Сводный SHA-256 папки: строки «путь\tхеш» по алфавиту, затем хеш строки.</summary>
    public static string AggregateSha(string dir)
    {
        var builder = new System.Text.StringBuilder();
        foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                     .OrderBy(path => path, StringComparer.Ordinal))
        {
            using var stream = File.OpenRead(file);
            var hash = System.Security.Cryptography.SHA256.HashData(stream);
            var relative = Path.GetRelativePath(dir, file).Replace('\\', '/');
            builder.Append(relative).Append('\t').Append(Convert.ToHexString(hash).ToLowerInvariant()).Append('\n');
        }

        var bytes = System.Text.Encoding.UTF8.GetBytes(builder.ToString());
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
    }

    /// <summary>
    /// Проверка папки перед установкой или выбором: доступ на запись, свободное место,
    /// содержимое (не перезаписываем чужое), длины путей платформы и рабочей папки.
    /// Возвращает строки для человека и признак «можно использовать».
    /// </summary>
    public static (bool Ok, IReadOnlyList<string> Lines) CheckFolder(string root, string firmwareDir)
    {
        var lines = new List<string>();
        var ok = true;

        var path = (root ?? string.Empty).Trim().TrimEnd('\\');
        if (path.Length == 0)
        {
            return (false, new[] { "Путь не задан." });
        }

        lines.Add("Папка PlatformIO: " + path);

        if (!Path.IsPathRooted(path))
        {
            ok = false;
            lines.Add("Нужен полный путь с диском, например " + RecommendedRoot + ".");
        }

        try
        {
            var existed = Directory.Exists(path);
            var probeDir = path;
            if (!existed)
            {
                lines.Add("Папки ещё нет — она будет создана при установке.");
                probeDir = Path.GetDirectoryName(path) ?? string.Empty;
                if (probeDir.Length == 0 || !Directory.Exists(probeDir))
                {
                    ok = false;
                    lines.Add("Родительской папки тоже нет: выберите существующий короткий корень, например " +
                              RecommendedRoot + ".");
                    probeDir = string.Empty;
                }
            }
            else if (Directory.EnumerateFileSystemEntries(path).Take(1).Any())
            {
                lines.Add("Папка не пуста: чужие файлы не перезаписываем, PlatformIO ставится рядом.");
            }

            if (probeDir.Length > 0)
            {
                var probe = Path.Combine(probeDir, ".siapio-write-test");
                File.WriteAllText(probe, "probe");
                File.Delete(probe);
                lines.Add("Запись: есть.");
            }
        }
        catch (Exception ex)
        {
            ok = false;
            lines.Add("Запись недоступна: " + ex.Message);
            lines.Add("Нужна папка, куда можно писать без прав администратора, например " + RecommendedRoot + ".");
        }

        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(path) ?? "C:\\");
            var freeGb = drive.AvailableFreeSpace / 1024d / 1024d / 1024d;
            lines.Add("Свободно на диске: " + freeGb.ToString("0.0") + " ГБ.");
            if (freeGb < 2)
            {
                ok = false;
                lines.Add("Меньше 2 ГБ: PlatformIO и компиляторы могут не поместиться.");
            }
        }
        catch (Exception ex)
        {
            lines.Add("Свободное место проверить не удалось: " + ex.Message);
        }

        lines.Add("Длина пути PlatformIO: " + path.Length + " символов; практический предел проекта — " +
                  PracticalPathLimit + ".");
        if (path.Length > PracticalPathLimit)
        {
            ok = false;
            lines.Add("Путь PlatformIO длиннее " + PracticalPathLimit + " символов: 48 — практический предел в логике проекта, " +
                      "а не лимит Windows (около " + WindowsPathLimit + " — старое ограничение Windows, отдельная проблема). " +
                      "Выберите короткий вариант, например " + RecommendedRoot + ".");
        }

        if (!string.IsNullOrWhiteSpace(firmwareDir))
        {
            lines.Add("Длина пути рабочей папки прошивки: " + firmwareDir.Length + " символов.");
            if (firmwareDir.Length > PracticalPathLimit)
            {
                // Это длина пути проекта, а не папки PlatformIO: выбор папки не блокируем,
                // но человек должен понимать, откуда берётся длинный путь.
                lines.Add("Длинный путь задаёт сам проект (" + Path.GetDirectoryName(firmwareDir) + "), а не PlatformIO. " +
                          "Проект не перемещаем: короткий корень PlatformIO уменьшает общую длину, но полностью снимает " +
                          "проблему только короткий путь проекта.");
            }
        }

        return (ok, lines);
    }
}
