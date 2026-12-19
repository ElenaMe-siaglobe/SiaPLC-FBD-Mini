/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SiaPLC.FbdMini.Services;

/// <summary>Что сайт говорит о стандарте: версия, дата утверждения, состав, размер.</summary>
public sealed class StandardVersion
{
    [JsonPropertyName("version")] public string Version { get; set; } = "";
    [JsonPropertyName("updated")] public string Updated { get; set; } = "";
    [JsonPropertyName("approved_at")] public string ApprovedAt { get; set; } = "";
    [JsonPropertyName("sha256")] public string Sha256 { get; set; } = "";
    [JsonPropertyName("bytes")] public long Bytes { get; set; }
    [JsonPropertyName("parts")] public StandardParts Parts { get; set; } = new();
}

/// <summary>Одна строка описи: файл стандарта со своей версией и датами.</summary>
public sealed class StandardFile
{
    [JsonPropertyName("path")] public string Path { get; set; } = "";
    /// <summary>Имя для человека: «Реле», «Шаблон adc.cpp» — то, что видно в таблице.</summary>
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("part")] public string Part { get; set; } = "";
    [JsonPropertyName("part_title")] public string PartTitle { get; set; } = "";
    /// <summary>Превью для списка (картинка виджета) — если оно есть в стандарте.</summary>
    [JsonPropertyName("image")] public string Image { get; set; } = "";
    /// <summary>Короткий комментарий для подсказки: зачем блок, что делает виджет.</summary>
    [JsonPropertyName("comment")] public string Comment { get; set; } = "";
    [JsonPropertyName("version")] public string Version { get; set; } = "";
    [JsonPropertyName("modified")] public string Modified { get; set; } = "";
    [JsonPropertyName("fixed")] public string Fixed { get; set; } = "";
    [JsonPropertyName("owner")] public string Owner { get; set; } = "";
    [JsonPropertyName("bytes")] public long Bytes { get; set; }
    [JsonPropertyName("sha256")] public string Sha256 { get; set; } = "";

    /// <summary>Размер по-человечески: 4,2 КБ / 1,1 МБ.</summary>
    [JsonIgnore]
    public string SizeText => Bytes >= 1024 * 1024
        ? (Bytes / 1024.0 / 1024.0).ToString("0.0") + " МБ"
        : Bytes >= 1024
            ? (Bytes / 1024.0).ToString("0") + " КБ"
            : Bytes + " Б";
}

/// <summary>Опись стандарта: версия, дата утверждения и все файлы.</summary>
public sealed class StandardManifest
{
    [JsonPropertyName("version")] public string Version { get; set; } = "";
    [JsonPropertyName("approved_at")] public string ApprovedAt { get; set; } = "";
    [JsonPropertyName("parts")] public Dictionary<string, int> Parts { get; set; } = new();
    [JsonPropertyName("part_titles")] public Dictionary<string, string> PartTitles { get; set; } = new();
    [JsonPropertyName("files")] public List<StandardFile> Files { get; set; } = new();
}
public sealed class StandardParts
{
    public int Passports { get; set; }
    public int Help { get; set; }
    public int Images { get; set; }
}

/// <summary>Прогресс установки стандарта: по одной строке на часть пакета.</summary>
public sealed class StandardProgress
{
    public string Part { get; set; } = "";
    public int Done { get; set; }
    public int Total { get; set; }
    public string Line { get; set; } = "";
}

/// <summary>
/// Единый стандарт программы: паспорта блоков, справка по блокам и картинки.
///
/// Источник правды — сайт (`assets/standard`). В программе лежит копия в папке
/// «Стандарт»: паспорта, справка и картинки. Кнопка одна — «Получить стандарт»:
/// она скачивает пакет целиком и показывает прогресс по каждой части.
/// Справка сама ничего не качает: и текст, и картинки приезжают стандартом.
/// </summary>
public static class StandardService
{
    private const string DefaultBase = "https://siaplc.ru/assets/standard";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };

    public const string FolderName = "Стандарт";

    public static string BaseUrl { get; private set; } = DefaultBase;

    public static void Init(string root)
    {
        try
        {
            var path = Path.Combine(root, "config.json");
            if (!File.Exists(path)) return;
            using var document = JsonDocument.Parse(File.ReadAllText(path, System.Text.Encoding.UTF8));
            if (document.RootElement.TryGetProperty("standard_url", out var value)
                && value.ValueKind == JsonValueKind.String)
            {
                var url = value.GetString();
                if (!string.IsNullOrWhiteSpace(url)) BaseUrl = url.TrimEnd('/');
            }
        }
        catch
        {
            // кривой конфиг — остаёмся на адресе сайта
        }
    }

    public static string Folder(string root) => Path.Combine(root, FolderName);

    /// <summary>Локальный стандарт: что уже лежит рядом с программой.</summary>
    public static StandardVersion Local(string root)
    {
        var folder = Folder(root);
        var version = new StandardVersion();
        var manifest = Path.Combine(folder, "version.json");
        if (File.Exists(manifest))
        {
            try
            {
                version = JsonSerializer.Deserialize<StandardVersion>(
                    File.ReadAllText(manifest, System.Text.Encoding.UTF8),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new StandardVersion();
            }
            catch
            {
                // битый манифест — покажем нули
            }
        }

        version.Parts = new StandardParts
        {
            Passports = CountFiles(Path.Combine(folder, "passports")),
            Help = CountFiles(Path.Combine(folder, "help")),
            Images = CountFiles(Path.Combine(folder, "images"))
        };
        return version;
    }

    /// <summary>Опись скачанного стандарта: что именно лежит в папке и с какими датами.</summary>
    public static StandardManifest? LocalManifest(string root)
    {
        var path = Path.Combine(Folder(root), "manifest.json");
        if (!File.Exists(path)) return null;
        try
        {
            var manifest = JsonSerializer.Deserialize<StandardManifest>(
                File.ReadAllText(path, System.Text.Encoding.UTF8),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            return manifest;
        }
        catch
        {
            return null;
        }
    }

    public static async Task<StandardVersion?> RemoteAsync(CancellationToken cancel = default)
    {
        try
        {
            using var response = await Http.GetAsync(BaseUrl + "/version.json", cancel);
            if (!response.IsSuccessStatusCode) return null;
            var json = await response.Content.ReadAsStringAsync(cancel);
            return JsonSerializer.Deserialize<StandardVersion>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Нужно ли обновление: версия или отпечаток пакета отличаются.</summary>
    public static bool NeedsUpdate(StandardVersion? remote, StandardVersion local)
    {
        if (remote is null || string.IsNullOrWhiteSpace(remote.Version)) return false;
        if (string.IsNullOrWhiteSpace(local.Version)) return true;
        if (!string.Equals(remote.Version, local.Version, StringComparison.Ordinal)) return true;
        return !string.IsNullOrWhiteSpace(remote.Sha256)
               && !string.IsNullOrWhiteSpace(local.Sha256)
               && !string.Equals(remote.Sha256, local.Sha256, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Скачать и поставить стандарт. Прогресс идёт по частям: паспорта, справка,
    /// картинки — у каждой свой счётчик и своя строка.
    /// </summary>
    public static async Task<StandardVersion> InstallAsync(string root, IProgress<StandardProgress>? progress = null,
        CancellationToken cancel = default)
    {
        var target = Folder(root);
        var staging = target + ".new";
        var previous = target + ".old";
        var zipPath = Path.Combine(Path.GetTempPath(), "siaplc-standard-" + Guid.NewGuid().ToString("N") + ".zip");

        try
        {
            progress?.Report(new StandardProgress { Part = "package", Line = "Скачиваю пакет стандарта…" });
            using (var response = await Http.GetAsync(BaseUrl + "/standard.zip", cancel))
            {
                if (!response.IsSuccessStatusCode)
                {
                    throw new InvalidOperationException("сайт ответил " + (int)response.StatusCode);
                }

                await using var file = File.Create(zipPath);
                await response.Content.CopyToAsync(file, cancel);
            }

            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            Directory.CreateDirectory(staging);

            using var archive = ZipFile.OpenRead(zipPath);
            var entries = archive.Entries.Where(entry => !string.IsNullOrEmpty(entry.Name)).ToList();
            // Считаем по всем частям стандарта: паспорта, шаблоны, виджеты, платы,
            // картинки блоков и виджетов, справка.
            var totals = entries
                .Where(e => e.FullName.Contains('/'))
                .GroupBy(e => e.FullName.Split('/')[0], StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
            var done = new Dictionary<string, int>(StringComparer.Ordinal);

            foreach (var entry in entries)
            {
                cancel.ThrowIfCancellationRequested();
                var name = entry.FullName.Replace('\\', '/');
                if (name.Contains("..")) continue;

                var destination = Path.Combine(staging, name.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                entry.ExtractToFile(destination, true);

                var part = name.Split('/')[0];
                if (!totals.ContainsKey(part)) continue;
                done[part] = done.GetValueOrDefault(part) + 1;
                progress?.Report(new StandardProgress
                {
                    Part = part,
                    Done = done[part],
                    Total = totals[part],
                    Line = PartTitle(part) + ": " + done[part] + " из " + totals[part]
                });
            }

            progress?.Report(new StandardProgress { Part = "package", Line = "Ставлю стандарт на место…" });
            if (Directory.Exists(previous)) Directory.Delete(previous, true);
            if (Directory.Exists(target)) Directory.Move(target, previous);
            Directory.Move(staging, target);
            if (Directory.Exists(previous)) Directory.Delete(previous, true);

            // Манифест скачанного пакета — чтобы видеть версию и отпечаток.
            var remote = await RemoteAsync(cancel);
            if (remote is not null)
            {
                File.WriteAllText(Path.Combine(target, "version.json"),
                    JsonSerializer.Serialize(remote, new JsonSerializerOptions { WriteIndented = true }),
                    new System.Text.UTF8Encoding(false));
            }

            progress?.Report(new StandardProgress { Part = "package", Line = "Готово" });
            return Local(root);
        }
        finally
        {
            try
            {
                if (File.Exists(zipPath)) File.Delete(zipPath);
            }
            catch
            {
                // временный файл уберёт система
            }

            try
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, true);
            }
            catch
            {
                // недоделанная распаковка не должна мешать
            }
        }
    }

    public static string PartTitle(string part) => part switch
    {
        "passports" => "Паспорта блоков",
        "templates" => "Шаблоны кода",
        "widgets" => "Стандарт виджетов",
        "boards" => "Платы, цели, панель",
        "images" => "Картинки блоков",
        "images-widgets" => "Картинки виджетов",
        "help" => "Справка",
        _ => "Пакет"
    };

    private static int CountFiles(string folder)
    {
        try
        {
            return Directory.Exists(folder)
                ? Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Length
                : 0;
        }
        catch
        {
            return 0;
        }
    }
}