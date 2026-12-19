/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;

namespace SiaPLC.FbdMini.Services;

/// <summary>Что сайт говорит о свежей справке: версия, дата, размер пакета.</summary>
public sealed class HelpVersion
{
    public string Version { get; set; } = "";
    public string Updated { get; set; } = "";
    public string Title { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public long Bytes { get; set; }
}

/// <summary>
/// Справка живёт на сайте, а программа держит её копию в папке «Справка».
///
/// Почему так: правка текста или новая картинка раньше требовали выпуска версии
/// программы, а картинки раздували установщик. Теперь справка — отдельный пакет
/// на сайте: <c>version.json</c> (проверка версии) и <c>help.zip</c> (сам пакет
/// с help.json и images). Программа проверяет версию, скачивает пакет, распаковывает
/// в свою папку и читает локальную копию — поэтому справка работает без интернета.
/// </summary>
public static class HelpService
{
    private const string DefaultBase = "https://siaplc.ru/assets/help";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(25) };

    /// <summary>Откуда берём справку. Меняется через config.json → help_url.</summary>
    public static string BaseUrl { get; private set; } = DefaultBase;

    /// <summary>Адрес пакета справки: свой можно задать в config.json (локальный контур, зеркало).</summary>
    public static void Init(string root)
    {
        try
        {
            var path = Path.Combine(root, "config.json");
            if (!File.Exists(path)) return;
            using var document = JsonDocument.Parse(File.ReadAllText(path, System.Text.Encoding.UTF8));
            if (document.RootElement.TryGetProperty("help_url", out var value)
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

    /// <summary>Папка справки рядом с программой.</summary>
    public static string Folder(string root) => Path.Combine(root, HelpCatalog.FolderName);

    /// <summary>Локальная версия: из help.json в папке программы.</summary>
    public static HelpVersion Local(string root)
    {
        var document = HelpCatalog.Load(root);
        return new HelpVersion
        {
            Version = document.Version,
            Updated = document.Updated,
            Title = document.Title
        };
    }

    /// <summary>Спросить у сайта, какая справка там лежит. null — не ответил.</summary>
    public static async Task<HelpVersion?> RemoteAsync(CancellationToken cancel = default)
    {
        try
        {
            using var response = await Http.GetAsync(BaseUrl + "/version.json", cancel);
            if (!response.IsSuccessStatusCode) return null;
            var json = await response.Content.ReadAsStringAsync(cancel);
            return JsonSerializer.Deserialize<HelpVersion>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Версии сравниваем как строки дат: 2026.12.12 новее 2026.12.11.</summary>
    public static bool IsNewer(string remote, string local)
    {
        remote = (remote ?? "").Trim();
        local = (local ?? "").Trim();
        if (remote.Length == 0) return false;
        if (local.Length == 0) return true;
        return string.CompareOrdinal(remote, local) > 0;
    }

    /// <summary>
    /// Паспорт скачанного пакета: что именно лежит в папке справки. Нужен, чтобы
    /// обновлять не только по номеру версии, но и по отпечатку содержимого —
    /// картинку поправили, а версию поднять забыли, и человек всё равно получит
    /// свежие картинки.
    /// </summary>
    public static HelpVersion? LocalManifest(string root)
    {
        try
        {
            var path = Path.Combine(Folder(root), "version.json");
            if (!File.Exists(path)) return null;
            var json = File.ReadAllText(path, System.Text.Encoding.UTF8);
            return JsonSerializer.Deserialize<HelpVersion>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Нужно ли обновление: новая версия, другой отпечаток пакета или паспорта нет.
    /// Отпечаток сравниваем, только когда он есть с обеих сторон.
    /// </summary>
    public static bool NeedsUpdate(HelpVersion? remote, HelpVersion? manifest, string localVersion)
    {
        if (remote is null || string.IsNullOrWhiteSpace(remote.Version)) return false;
        if (manifest is null)
        {
            // Паспорта нет (первый запуск или старая копия): ставим пакет с сайта
            // один раз, чтобы картинки гарантированно совпали с текстом.
            return true;
        }

        if (!string.Equals(remote.Version, manifest.Version, StringComparison.Ordinal)) return true;
        if (!string.IsNullOrWhiteSpace(remote.Sha256)
            && !string.IsNullOrWhiteSpace(manifest.Sha256)
            && !string.Equals(remote.Sha256, manifest.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    /// <summary>
    /// Скачать пакет и заменить локальную копию. Порядок такой, чтобы справка
    /// не пропала при сбое: скачиваем во временную папку, распаковываем в «.new»,
    /// старую копию уводим в «.old», новую ставим на место, «.old» удаляем.
    /// </summary>
    public static async Task<string> UpdateAsync(string root, IProgress<string>? progress = null,
        CancellationToken cancel = default)
    {
        var target = Folder(root);
        var staging = target + ".new";
        var previous = target + ".old";
        var zipPath = Path.Combine(Path.GetTempPath(), "siaplc-help-" + Guid.NewGuid().ToString("N") + ".zip");

        progress?.Report("Скачиваю пакет с сайта…");
        using (var response = await Http.GetAsync(BaseUrl + "/help.zip", cancel))
        {
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException("сайт ответил " + (int)response.StatusCode);
            }

            await using (var file = File.Create(zipPath))
            {
                await response.Content.CopyToAsync(file, cancel);
            }
        }

        try
        {
            progress?.Report("Распаковываю справку…");
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            Directory.CreateDirectory(staging);

            using (var archive = ZipFile.OpenRead(zipPath))
            {
                foreach (var entry in archive.Entries)
                {
                    var name = entry.FullName.Replace('\\', '/');
                    // Только справка: help.json и папка images. Никаких выходов наверх.
                    if (name.Contains("..") || (!name.Equals("help.json", StringComparison.OrdinalIgnoreCase)
                        && !name.StartsWith("images/", StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    if (name.EndsWith('/'))
                    {
                        continue;
                    }

                    var destination = Path.Combine(staging, name.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    entry.ExtractToFile(destination, true);
                }
            }

            if (!File.Exists(Path.Combine(staging, HelpCatalog.FileName)))
            {
                throw new InvalidOperationException("в пакете нет help.json");
            }

            progress?.Report("Ставлю новую справку на место…");
            if (Directory.Exists(previous)) Directory.Delete(previous, true);
            if (Directory.Exists(target)) Directory.Move(target, previous);
            Directory.Move(staging, target);
            if (Directory.Exists(previous)) Directory.Delete(previous, true);

            // Паспорт пакета кладём рядом со справкой: по нему видно, что именно
            // скачано, и отпечаток картинок сравнивается без повторной загрузки.
            var manifest = await RemoteAsync(cancel);
            if (manifest is not null)
            {
                var manifestPath = Path.Combine(target, "version.json");
                File.WriteAllText(manifestPath,
                    JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }),
                    new System.Text.UTF8Encoding(false));
            }

            var imageCount = Directory.Exists(Path.Combine(target, "images"))
                ? Directory.GetFiles(Path.Combine(target, "images")).Length
                : 0;
            var fresh = Local(root);
            progress?.Report("Готово: справка " + fresh.Version + ", картинок " + imageCount);
            return fresh.Version;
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
}
