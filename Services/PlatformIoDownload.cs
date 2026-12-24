/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Скачивание комплекта PlatformIO по частям. Основной и всегда включённый источник —
/// GitHub Release (адреса в pio-tools.lock.json). Запасной склад siaplc.ru/kits —
/// только по явному выбору человека, если GitHub не работает. Адреса, размеры и
/// SHA-256 — из lock-файла.
///
/// Зачем отдельно от PlatformIoToolsRelease: колхознику нужен прогресс, пауза и
/// продолжение. Часть недокачалась — она лежит в &lt;папка&gt;.partial и в следующий
/// раз докачивается по Range с того же байта, а не начинается заново.
/// Размеры и SHA-256 берутся из pio-tools.lock.json — не из сайта.
/// </summary>
public static class PlatformIoDownload
{
    public enum Stage
    {
        Prepare,
        Download,
        Verify,
        Extract,
        Done
    }

    public sealed record Progress(
        Stage Stage,
        int PartIndex,
        int PartCount,
        long PartDone,
        long PartTotal,
        string PartName,
        long Done,
        long Total,
        double BytesPerSecond,
        TimeSpan? Eta,
        string Text);

    private const int BufferSize = 128 * 1024;

    public static async Task<PlatformIoToolsRelease.Result> RunAsync(
        string lockPath,
        string root,
        IProgress<Progress>? progress = null,
        CancellationToken cancellationToken = default,
        bool allowFallback = false)
    {
        var lines = new List<string>();

        void Say(string message)
        {
            lines.Add(message);
            SessionLog.System("pio-скачивание: " + message);
        }

        var (tag, parts, expected, error) = PlatformIoToolsRelease.ReadLock(lockPath);
        if (error is not null)
        {
            return new PlatformIoToolsRelease.Result(false, error, lines);
        }

        if (!PlatformIoToolsRelease.IsPinned(parts))
        {
            return new PlatformIoToolsRelease.Result(false,
                "В pio-tools.lock.json нет адресов, размеров и SHA-256 всех частей комплекта.", lines);
        }

        var targetFull = Path.GetFullPath(root).TrimEnd('\\');
        if (targetFull.Length > PlatformIoSetup.PracticalPathLimit)
        {
            return new PlatformIoToolsRelease.Result(false,
                "Путь установки длиннее " + PlatformIoSetup.PracticalPathLimit + " символов: выберите папку покороче.", lines);
        }

        if (Directory.Exists(targetFull) && Directory.EnumerateFileSystemEntries(targetFull).Any())
        {
            return new PlatformIoToolsRelease.Result(false,
                "Папка установки не пуста — существующую установку не перезаписываю.", lines);
        }

        var staging = targetFull + ".partial";
        var total = parts.Sum(part => part.Size);
        Directory.CreateDirectory(staging);

        using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        client.DefaultRequestHeaders.Add("User-Agent", AppConfig.ProgramName + "/" + BuildInfo.Full);

        var doneBase = 0L;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var lastSpeedDone = 0L;
        var lastSpeedTicks = 0L;
        var speedAvg = 0.0;

        void Report(Stage stage, int index, long partDone, long partTotal, string partName, long done, string text)
        {
            // Скорость — сглаженная по времени: иначе всплеск чтения из кэша
            // рисует «640 МБ/с» и «осталось 1 с», и цифрам перестают верить.
            var nowMs = clock.ElapsedMilliseconds;
            var dt = nowMs - lastSpeedTicks;
            if (dt >= 400)
            {
                var instant = (done - lastSpeedDone) * 1000.0 / dt;
                if (instant < 0)
                {
                    instant = 0;
                }

                speedAvg = speedAvg <= 0 ? instant : speedAvg * 0.7 + instant * 0.3;
                lastSpeedTicks = nowMs;
                lastSpeedDone = done;
            }

            var speed = speedAvg;
            TimeSpan? eta = speed > 0 ? TimeSpan.FromSeconds(Math.Max(0, total - done) / speed) : null;
            progress?.Report(new Progress(stage, index, parts.Count, partDone, partTotal, partName, done, total, speed, eta, text));
        }

        try
        {
            Report(Stage.Download, 1, 0, parts[0].Size, parts[0].Name, doneBase, "Скачиваю");

            for (var i = 0; i < parts.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var part = parts[i];
                var path = Path.Combine(staging, part.Name);
                var before = doneBase;

                await DownloadPartAsync(client, part, path, delta =>
                {
                    Report(Stage.Download, i + 1, delta, part.Size, part.Name, before + delta, "Скачиваю");
                }, cancellationToken, allowFallback);

                var length = new FileInfo(path).Length;
                if (length != part.Size)
                {
                    throw new InvalidOperationException(part.Name + ": размер " + length + ", ожидался " + part.Size);
                }

                Report(Stage.Verify, i + 1, part.Size, part.Size, part.Name, doneBase, "Проверяю");
                var actual = await Sha256Async(path, cancellationToken);
                if (!string.Equals(actual, part.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    TryDelete(path);
                    throw new InvalidOperationException(part.Name + ": SHA-256 не совпал — часть скачана заново не будет, начните установку снова");
                }

                Say(part.Name + ": размер и SHA-256 совпали");
                doneBase += part.Size;
                Report(Stage.Download, i + 1, part.Size, part.Size, part.Name, doneBase, "Скачиваю");
            }

            Report(Stage.Extract, parts.Count, 0, 0, string.Empty, total, "Распаковываю");

            var zipPath = Path.Combine(staging, "tools.zip");
            await AssembleAsync(parts, staging, zipPath, cancellationToken);

            var payload = Path.Combine(staging, "payload");
            if (Directory.Exists(payload))
            {
                Directory.Delete(payload, true);
            }

            ExtractZipSafely(zipPath, payload);

            foreach (var relative in expected)
            {
                if (!Directory.Exists(Path.Combine(payload, relative.Replace('/', '\\'))))
                {
                    throw new InvalidOperationException("в архиве нет папки " + relative);
                }
            }

            // Папку мог создать сам мастер установки — пустую убираем, чтобы перенос прошёл.
            if (Directory.Exists(targetFull))
            {
                if (Directory.EnumerateFileSystemEntries(targetFull).Any())
                {
                    throw new InvalidOperationException("папка установки не пуста: " + targetFull);
                }

                Directory.Delete(targetFull);
            }

            MoveWithRetry(payload, targetFull);
            Say("комплект разложен: " + targetFull);

            TryDeleteDirectory(staging);
            Report(Stage.Done, parts.Count, 0, 0, string.Empty, total, "Готово");
            return new PlatformIoToolsRelease.Result(true, "Комплект установлен: " + targetFull, lines);
        }
        catch (OperationCanceledException)
        {
            // Пауза: недокачанные части остаются, следующий запуск продолжит с того же места.
            Say("пауза — недокачанное осталось в " + staging);
            return new PlatformIoToolsRelease.Result(false,
                "Скачивание приостановлено. Продолжим с того же места.", lines);
        }
        catch (Exception ex)
        {
            Say("ошибка: " + ex.Message + " (" + ex.GetType().Name + ")");
            return new PlatformIoToolsRelease.Result(false, "Скачивание не удалось: " + ex.Message, lines);
        }
    }

    /// <summary>Одна часть: докачка с текущего размера файла по Range.</summary>
    private static async Task DownloadPartAsync(
        HttpClient client,
        PlatformIoToolsRelease.Part part,
        string path,
        Action<long> onBytes,
        CancellationToken cancellationToken,
        bool allowFallback)
    {
        try
        {
            await DownloadPartFromUrlAsync(client, part, part.Url, path, onBytes, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception primaryError)
        {
            if (!allowFallback)
            {
                throw new InvalidOperationException(
                    part.Name + ": GitHub недоступен — " + primaryError.Message +
                    ". Запасной склад с сайта выключен. Если GitHub действительно не работает, " +
                    "включите «Разрешить запасной склад» в окне PlatformIO и повторите установку.",
                    primaryError);
            }

            if (string.IsNullOrWhiteSpace(part.FallbackUrl)
                || string.Equals(part.FallbackUrl, part.Url, StringComparison.OrdinalIgnoreCase))
            {
                throw;
            }

            SessionLog.System("pio-скачивание: GitHub не отдал " + part.Name +
                              " (" + primaryError.Message + ") — пробую запасной склад");
            try
            {
                await DownloadPartFromUrlAsync(client, part, part.FallbackUrl, path, onBytes, cancellationToken);
            }
            catch (Exception fallbackError)
            {
                throw new InvalidOperationException(
                    part.Name + ": GitHub — " + primaryError.Message +
                    "; запасной склад — " + fallbackError.Message, fallbackError);
            }
        }
    }

    private static async Task DownloadPartFromUrlAsync(
        HttpClient client,
        PlatformIoToolsRelease.Part part,
        string url,
        string path,
        Action<long> onBytes,
        CancellationToken cancellationToken)
    {
        var existing = File.Exists(path) ? new FileInfo(path).Length : 0;
        if (existing > part.Size)
        {
            TryDelete(path);
            existing = 0;
        }

        if (existing == part.Size)
        {
            return;
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (existing > 0)
        {
            request.Headers.Range = new RangeHeaderValue(existing, null);
        }

        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (response.StatusCode != HttpStatusCode.OK && response.StatusCode != HttpStatusCode.PartialContent)
        {
            throw new InvalidOperationException("HTTP " + (int)response.StatusCode + " для " + part.Name);
        }

        // Сервер не умеет докачку и отдал файл целиком — начинаем с нуля.
        if (existing > 0 && response.StatusCode == HttpStatusCode.OK)
        {
            existing = 0;
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var file = new FileStream(path, existing > 0 ? FileMode.Append : FileMode.Create,
            FileAccess.Write, FileShare.None, BufferSize, useAsync: true);

        var buffer = new byte[BufferSize];
        var received = existing;
        while (true)
        {
            var read = await stream.ReadAsync(buffer, cancellationToken);
            if (read <= 0)
            {
                break;
            }

            await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            received += read;
            onBytes(received);
        }

        await file.FlushAsync(cancellationToken);
    }

    private static async Task AssembleAsync(
        IReadOnlyList<PlatformIoToolsRelease.Part> parts,
        string staging,
        string zipPath,
        CancellationToken cancellationToken)
    {
        await using var output = File.Create(zipPath);
        foreach (var part in parts)
        {
            await using var input = File.OpenRead(Path.Combine(staging, part.Name));
            await input.CopyToAsync(output, cancellationToken);
        }
    }

    private static void ExtractZipSafely(string archive, string destination)
    {
        Directory.CreateDirectory(destination);
        var prefix = Path.GetFullPath(destination).TrimEnd('\\') + "\\";
        using var zip = ZipFile.OpenRead(archive);
        foreach (var entry in zip.Entries)
        {
            // Каталог в архиве бывает и со слэшем, и с обратным слэшем, и иногда без него.
            var isDirectory = entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\');
            var relative = entry.FullName.Replace('/', '\\').TrimEnd('\\');
            var path = Path.GetFullPath(Path.Combine(destination, relative));
            if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("в архиве путь вне папки: " + entry.FullName);
            }

            if (isDirectory)
            {
                Directory.CreateDirectory(path);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            entry.ExtractToFile(path, true);
        }
    }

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
                SessionLog.System("pio-скачивание: перенос не удался (попытка " + attempt + "/5): " + ex.Message);
                Thread.Sleep(1500);
            }
        }
    }

    private static async Task<string> Sha256Async(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // файл занят — оставим как есть
        }
    }

    private static void TryDeleteDirectory(string path)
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
            // папка не удалилась — не мешает установке
        }
    }
}
