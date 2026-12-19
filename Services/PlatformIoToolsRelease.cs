/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Комплект PlatformIO из GitHub Release `tools-v4`: части zip скачиваются во
/// временную папку, сверяются по размеру и SHA-256 каждая, склеиваются по порядку
/// и распаковываются с защитой от выхода за пределы папки.
///
/// Ожидаемые размеры и хэши берутся только из поставляемого lock-файла
/// (pio-tools.lock.json рядом с программой), а не из самого релиза.
/// Пока в lock-файле нет адресов и хэшей, установка не включается.
/// </summary>
public static class PlatformIoToolsRelease
{
    public sealed record Part(
        string Name, long Size, string Sha256, string Url, string? FallbackUrl = null);

    public sealed record Result(bool Ok, string Message, IReadOnlyList<string> Lines);

    /// <summary>Загрузчик части: адрес, куда сохранить, отмена. Подменяется в тестах.</summary>
    public delegate Task Downloader(string url, string destination, CancellationToken cancellationToken);

    /// <summary>Обычное HTTPS-скачивание части во временный файл.</summary>
    public static async Task HttpDownloadAsync(string url, string destination, CancellationToken cancellationToken)
    {
        using var client = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        client.DefaultRequestHeaders.Add("User-Agent", AppConfig.ProgramName + "/" + BuildInfo.Full);
        using var response = await client.GetAsync(url, System.Net.Http.HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException("HTTP " + (int)response.StatusCode + " для " + url);
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var file = File.Create(destination);
        await stream.CopyToAsync(file, cancellationToken);
    }

    public static (string? Tag, IReadOnlyList<Part> Parts, IReadOnlyList<string> Expected, string? Error) ReadLock(string lockPath)
    {
        try
        {
            if (!File.Exists(lockPath))
            {
                return (null, Array.Empty<Part>(), Array.Empty<string>(), "нет pio-tools.lock.json");
            }

            if (JsonNode.Parse(File.ReadAllText(lockPath)) is not JsonObject spec)
            {
                return (null, Array.Empty<Part>(), Array.Empty<string>(), "lock-файл не разобран");
            }

            var tag = spec["tag"]?.GetValue<string>();
            var parts = new List<Part>();
            foreach (var part in (spec["parts"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
            {
                parts.Add(new Part(
                    part["name"]?.GetValue<string>() ?? string.Empty,
                    part["size"]?.GetValue<long>() ?? 0,
                    part["sha256"]?.GetValue<string>() ?? string.Empty,
                    part["url"]?.GetValue<string>() ?? string.Empty,
                    part["fallback_url"]?.GetValue<string>() ?? string.Empty));
            }

            var expected = (spec["expected"] as JsonArray ?? new JsonArray())
                .Select(node => node?.GetValue<string>() ?? string.Empty)
                .Where(value => value.Length > 0)
                .ToList();

            return (tag, parts, expected, null);
        }
        catch (Exception ex)
        {
            return (null, Array.Empty<Part>(), Array.Empty<string>(), "lock-файл не прочитан: " + ex.Message);
        }
    }

    /// <summary>Все ли части закреплены: адрес, размер, SHA-256.</summary>
    public static bool IsPinned(IReadOnlyList<Part> parts) =>
        parts.Count > 0 && parts.All(part =>
            part.Size > 0 &&
            part.Sha256.Length == 64 &&
            part.Url.Length > 0);

    public static async Task<Result> InstallAsync(
        string lockPath,
        string target,
        Downloader downloader,
        Action<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var lines = new List<string>();

        void Say(string message)
        {
            lines.Add(message);
            progress?.Invoke(message);
        }

        var (tag, parts, expected, error) = ReadLock(lockPath);
        if (error is not null)
        {
            return new Result(false, error, lines);
        }

        if (tag is null || !tag.StartsWith("tools-", StringComparison.Ordinal))
        {
            return new Result(false, "lock-файл описывает не релиз tools-*: " + tag, lines);
        }

        if (!IsPinned(parts))
        {
            return new Result(false,
                "Источник ещё не закреплён: в pio-tools.lock.json нет прямых адресов, размеров и SHA-256 всех частей. " +
                "Загрузка не включается, пока они не подтверждены.", lines);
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

        var staging = targetFull + ".partial";
        var zipPath = Path.Combine(staging, "tools.zip");
        SessionLog.System("pio-установка: старт — " + targetFull + ", частей " + parts.Count + ", тег " + tag);
        try
        {
            DeleteQuietly(staging);
            Directory.CreateDirectory(staging);

            var ordered = new List<string>();
            foreach (var part in parts)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var file = Path.Combine(staging, part.Name);
                Say("скачиваю " + part.Name + "…");
                await downloader(part.Url, file, cancellationToken);

                var length = new FileInfo(file).Length;
                if (length != part.Size)
                {
                    throw new InvalidOperationException(part.Name + ": размер " + length + ", ожидался " + part.Size);
                }

                var actual = await Sha256Async(file, cancellationToken);
                if (!string.Equals(actual, part.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(part.Name + ": SHA-256 не совпал");
                }

                Say(part.Name + ": размер и SHA-256 совпали");
                ordered.Add(file);
            }

            await using (var output = File.Create(zipPath))
            {
                foreach (var file in ordered)
                {
                    await using var input = File.OpenRead(file);
                    await input.CopyToAsync(output, cancellationToken);
                }
            }

            Say("части склеены по порядку");

            var payload = Path.Combine(staging, "payload");
            ExtractZipSafely(zipPath, payload, Say);

            foreach (var relative in expected)
            {
                var path = Path.Combine(payload, relative.Replace('/', '\\'));
                if (!Directory.Exists(path))
                {
                    throw new InvalidOperationException("в архиве нет папки " + relative);
                }
            }

            MoveWithRetry(payload, targetFull);
            DeleteQuietly(staging);
            Say("комплект разложен: " + targetFull);
            SessionLog.System("pio-установка: комплект разложен — " + targetFull);
            return new Result(true, "Комплект установлен: " + targetFull, lines);
        }
        catch (OperationCanceledException)
        {
            DeleteQuietly(staging);
            SessionLog.System("pio-установка: отменена, временные данные удалены");
            return new Result(false, "Установка отменена — временные данные удалены.", lines);
        }
        catch (Exception ex)
        {
            DeleteQuietly(staging);
            SessionLog.System("pio-установка: ошибка — " + ex.Message + " (" + ex.GetType().Name + ")");
            return new Result(false, "Установка отменена: " + ex.Message, lines);
        }
    }

    /// <summary>Перенос папки: антивирус или индексатор могут держать файлы — повторяем попытки.</summary>
    private static void MoveWithRetry(string source, string destination)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Move(source, destination);
                return;
            }
            catch (Exception ex) when (attempt < 5 && ex is IOException or UnauthorizedAccessException)
            {
                SessionLog.System("pio-установка: перенос не удался (попытка " + attempt + "/5): " + ex.Message);
                Thread.Sleep(1500);
            }
        }
    }

    private static void ExtractZipSafely(string archive, string destination, Action<string> say)
    {
        Directory.CreateDirectory(destination);
        using var zip = ZipFile.OpenRead(archive);
        var count = 0;
        foreach (var entry in zip.Entries)
        {
            var path = Path.GetFullPath(Path.Combine(destination, entry.FullName.Replace('/', '\\')));
            var prefix = Path.GetFullPath(destination).TrimEnd('\\') + "\\";
            if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("в архиве путь вне папки: " + entry.FullName);
            }

            if (entry.FullName.EndsWith('/'))
            {
                Directory.CreateDirectory(path);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            entry.ExtractToFile(path, true);
            count++;
        }

        say("распаковано файлов: " + count);
    }

    private static async Task<string> Sha256Async(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexString(hash).ToLowerInvariant();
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
