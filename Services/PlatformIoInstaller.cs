/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Сетевая установка комплекта PlatformIO строго по pio-kit.lock.json.
/// Порядок: проверка пути/места/пустоты папки → скачивание во временную папку →
/// сверка SHA-256 каждого архива ДО распаковки → распаковка с защитой от выхода
/// за пределы папки → установка колёс из локального wheelhouse → перенос на место.
/// Любая ошибка или отмена удаляет временные данные и не трогает прежнюю установку.
/// </summary>
public static class PlatformIoInstaller
{
    public sealed record Result(bool Ok, string Message, IReadOnlyList<string> Lines);

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.Add("User-Agent", AppConfig.ProgramName + "/" + BuildInfo.Full);
        return client;
    }

    public static async Task<Result> InstallAsync(
        string lockPath,
        string target,
        string wheelhouseDir,
        Action<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var lines = new List<string>();

        void Say(string message)
        {
            lines.Add(message);
            progress?.Invoke(message);
        }

        if (!File.Exists(lockPath))
        {
            return new Result(false, "Нет pio-kit.lock.json — устанавливать нечего.", lines);
        }

        JsonObject lockJson;
        try
        {
            lockJson = JsonNode.Parse(File.ReadAllText(lockPath)) as JsonObject
                       ?? throw new InvalidOperationException("lock-манифест не JSON-объект");
        }
        catch (Exception ex)
        {
            return new Result(false, "lock-манифест не разобран: " + ex.Message, lines);
        }

        var targetFull = Path.GetFullPath(target).TrimEnd('\\');
        if (targetFull.Length > PlatformIoSetup.PracticalPathLimit)
        {
            return new Result(false,
                "Путь установки длиннее " + PlatformIoSetup.PracticalPathLimit + " символов: " +
                "48 — практический предел в логике проекта, а не лимит Windows.", lines);
        }

        if (Directory.Exists(targetFull) && Directory.EnumerateFileSystemEntries(targetFull).Any())
        {
            return new Result(false, "Папка установки не пуста — существующую установку не перезаписываю.", lines);
        }

        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(targetFull) ?? "C:\\");
            if (drive.AvailableFreeSpace < 4L * 1024 * 1024 * 1024)
            {
                return new Result(false, "На диске меньше 4 ГБ — комплекту PlatformIO не хватит места.", lines);
            }
        }
        catch (Exception ex)
        {
            Say("Свободное место проверить не удалось: " + ex.Message);
        }

        var staging = targetFull + ".partial";
        var downloads = staging + ".downloads";
        try
        {
            DeleteQuietly(staging);
            DeleteQuietly(downloads);
            Directory.CreateDirectory(staging);
            Directory.CreateDirectory(downloads);

            foreach (var component in (lockJson["components"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
            {
                cancellationToken.ThrowIfCancellationRequested();
                await InstallComponentAsync(component, staging, downloads, Say, cancellationToken);
            }

            await InstallPythonAndWheelsAsync(lockJson, staging, downloads, wheelhouseDir, Say, cancellationToken);

            // Проверка до переноса: свой Python из комплекта видит PlatformIO.
            var python = Path.Combine(staging, "penv", "python.exe");
            if (!File.Exists(python))
            {
                throw new InvalidOperationException("в комплекте нет своего penv\\python.exe");
            }

            var probe = await RunCaptureAsync(python, staging, new[] { "-m", "platformio", "--version" }, cancellationToken);
            if (!probe.Ok || !probe.Text.Contains("PlatformIO", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Python комплекта не запускает PlatformIO: " + probe.Text.Trim());
            }

            Say("проверка Python/PlatformIO: " + probe.Text.Trim());

            if (Directory.Exists(targetFull))
            {
                Directory.Delete(targetFull, true);
            }

            Directory.Move(staging, targetFull);
            File.Copy(lockPath, Path.Combine(targetFull, "pio-kit.lock.json"), true);
            WriteFileManifest(targetFull);
            DeleteQuietly(downloads);
            Say("комплект разложен: " + targetFull);
            return new Result(true, "Комплект установлен: " + targetFull, lines);
        }
        catch (OperationCanceledException)
        {
            Cleanup(staging, downloads);
            return new Result(false, "Установка отменена — временные данные удалены, прежняя установка не тронута.", lines);
        }
        catch (Exception ex)
        {
            Cleanup(staging, downloads);
            return new Result(false, "Установка отменена: " + ex.Message, lines);
        }
    }

    private static async Task InstallComponentAsync(
        JsonObject component,
        string staging,
        string downloads,
        Action<string> say,
        CancellationToken cancellationToken)
    {
        var id = component["id"]?.GetValue<string>() ?? "?";
        var url = component["url"]?.GetValue<string>();
        var sha = component["sha256"]?.GetValue<string>();
        var file = component["file"]?.GetValue<string>() ?? (id + ".bin");
        var kind = component["kind"]?.GetValue<string>() ?? "tool";
        if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(sha))
        {
            throw new InvalidOperationException(id + ": в lock-манифесте нет url/sha256");
        }

        var archive = Path.Combine(downloads, file);
        say("скачиваю " + id + "…");
        await DownloadAsync(url, archive, cancellationToken);

        var actual = await Sha256Async(archive, cancellationToken);
        if (!string.Equals(actual, sha, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(id + ": SHA-256 архива не совпал с lock-манифестом");
        }

        say(id + ": SHA-256 совпал");

        var destination = kind switch
        {
            "platform" => Path.Combine(staging, "platforms", "espressif32"),
            "python-embed" => Path.Combine(staging, "penv"),
            _ => Path.Combine(staging, "packages", id),
        };

        Extract(archive, destination);

        // PlatformIO узнаёт установленный пакет по .piopm рядом с package.json.
        if (kind is "platform" or "tool")
        {
            var version = component["version"]?.GetValue<string>() ?? string.Empty;
            var owner = component["owner"]?.GetValue<string>() ?? "platformio";
            var registryId = component["registry_id"]?.GetValue<int>() ?? 0;
            var piopm = new JsonObject
            {
                ["type"] = kind,
                ["name"] = id,
                ["version"] = version,
                ["spec"] = new JsonObject
                {
                    ["owner"] = owner,
                    ["id"] = registryId,
                    ["name"] = id,
                    ["requirements"] = null,
                    ["uri"] = null,
                },
            };
            File.WriteAllText(Path.Combine(destination, ".piopm"), piopm.ToJsonString());
        }

        say(id + ": распакован");
    }

    private static async Task InstallPythonAndWheelsAsync(
        JsonObject lockJson,
        string staging,
        string downloads,
        string wheelhouseDir,
        Action<string> say,
        CancellationToken cancellationToken)
    {
        var python = lockJson["python"] as JsonObject
                     ?? throw new InvalidOperationException("в lock-манифесте нет python");

        // Python ставим как обычный компонент (kind=python-embed), если он ещё не скачан.
        var pythonTarget = Path.Combine(staging, "penv");
        if (!File.Exists(Path.Combine(pythonTarget, "python.exe")))
        {
            await InstallComponentAsync(python, staging, downloads, say, cancellationToken);
        }

        // Embeddable-архив содержит python312._pth, который отключает PYTHONPATH;
        // PlatformIO добавляет туда пакеты инструментов, поэтому файл убираем.
        var pth = Path.Combine(pythonTarget, "python312._pth");
        if (File.Exists(pth))
        {
            File.Delete(pth);
        }

        var sitePackages = Path.Combine(pythonTarget, "Lib", "site-packages");
        Directory.CreateDirectory(sitePackages);

        foreach (var wheel in (lockJson["wheels"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var name = wheel["file"]?.GetValue<string>() ?? string.Empty;
            var sha = wheel["sha256"]?.GetValue<string>() ?? string.Empty;
            var path = Path.Combine(wheelhouseDir, name);
            if (!File.Exists(path))
            {
                throw new InvalidOperationException("в wheelhouse нет " + name);
            }

            var actual = await Sha256Async(path, cancellationToken);
            if (!string.Equals(actual, sha, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(name + ": SHA-256 не совпал с lock-манифестом");
            }

            Extract(path, sitePackages);
        }

        say("колёса установлены из локального wheelhouse: " + ((lockJson["wheels"] as JsonArray)?.Count ?? 0));
    }

    /// <summary>
    /// Манифест установленных файлов: неизменяемые файлы комплекта с SHA-256,
    /// отдельно — изменяемый кэш и настройки, которые PlatformIO пишет сам.
    /// По нему проверка после установки находит повреждения.
    /// </summary>
    private static void WriteFileManifest(string root)
    {
        var immutable = new JsonArray();
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (PlatformIoFiles.IsMutable(relative))
            {
                continue;
            }

            using var stream = File.OpenRead(file);
            var hash = SHA256.HashData(stream);
            immutable.Add(new JsonObject
            {
                ["path"] = relative,
                ["sha256"] = Convert.ToHexString(hash).ToLowerInvariant(),
            });
        }

        var manifest = new JsonObject
        {
            ["format"] = "siaplc/pio-installed/1",
            ["created"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            ["root"] = root,
            ["note"] = "Неизменяемые файлы комплекта сверяются по SHA-256; изменяемый кэш и настройки PlatformIO в проверку не входят.",
            ["mutable"] = new JsonArray(PlatformIoFiles.MutablePrefixes
                .Select(prefix => (JsonNode)JsonValue.Create(prefix)!)
                .ToArray()),
            ["immutable"] = immutable,
        };

        File.WriteAllText(Path.Combine(root, "manifest.files.json"),
            manifest.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = false }));
    }

    private static async Task DownloadAsync(string url, string path, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (url.Contains("dl.registry.platformio.org", StringComparison.OrdinalIgnoreCase))
        {
            // Реестр отдаёт архивы только клиенту PlatformIO.
            request.Headers.Remove("User-Agent");
            request.Headers.Add("User-Agent", "PlatformIO/6.2.0");
        }

        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new InvalidOperationException("HTTP " + (int)response.StatusCode + " для " + url);
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var file = File.Create(path);
        await stream.CopyToAsync(file, cancellationToken);
    }

    private static void Extract(string archive, string destination)
    {
        Directory.CreateDirectory(destination);
        if (archive.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
            archive.EndsWith(".whl", StringComparison.OrdinalIgnoreCase))
        {
            using var zip = ZipFile.OpenRead(archive);
            foreach (var entry in zip.Entries)
            {
                var path = SafePath(destination, entry.FullName);
                if (path is null)
                {
                    continue;
                }

                if (entry.FullName.EndsWith('/'))
                {
                    Directory.CreateDirectory(path);
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                entry.ExtractToFile(path, true);
            }

            return;
        }

        using var file = File.OpenRead(archive);
        using var gzip = new GZipStream(file, CompressionMode.Decompress);
        using var tar = new TarReader(gzip);
        while (tar.GetNextEntry() is { } entry)
        {
            var path = SafePath(destination, entry.Name);
            if (path is null)
            {
                continue;
            }

            if (entry.EntryType is TarEntryType.Directory)
            {
                Directory.CreateDirectory(path);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            entry.ExtractToFile(path, true);
        }
    }

    /// <summary>Путь внутри папки; null — попытка выйти за её пределы (zip-slip).</summary>
    private static string? SafePath(string root, string name)
    {
        var combined = Path.GetFullPath(Path.Combine(root, name.Replace('/', '\\')));
        var prefix = Path.GetFullPath(root).TrimEnd('\\') + "\\";
        return combined.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? combined : null;
    }

    private static async Task<string> Sha256Async(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static async Task<(bool Ok, string Text)> RunCaptureAsync(
        string exe, string workdir, string[] args, CancellationToken cancellationToken)
    {
        try
        {
            var info = new System.Diagnostics.ProcessStartInfo
            {
                FileName = exe,
                WorkingDirectory = workdir,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            foreach (var arg in args)
            {
                info.ArgumentList.Add(arg);
            }

            using var process = System.Diagnostics.Process.Start(info);
            if (process is null)
            {
                return (false, "процесс не запустился");
            }

            var output = await process.StandardOutput.ReadToEndAsync(cancellationToken);
            var error = await process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);
            return (process.ExitCode == 0, (output + " " + error).Trim());
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static void Cleanup(string staging, string downloads)
    {
        DeleteQuietly(staging);
        DeleteQuietly(downloads);
    }

    private static void DeleteQuietly(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, true);
            }
        }
        catch
        {
            // временная папка не удалилась — установка всё равно отменена
        }
    }
}
