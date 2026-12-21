/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SiaPLC.FbdMini.Services.UpdateCheck;

/// <summary>Итог только проверки: сервис никогда не скачивает и не запускает обновление.</summary>
public enum UpdateCheckOutcome
{
    UpdateAvailable,
    UpToDate,
    NoPublicRelease,
    Failed
}

/// <summary>
/// Результат сверки установленной версии с публичными источниками.
/// Ссылки — только страницы/архивы, которые открывает браузер по явному клику человека.
/// </summary>
public sealed class UpdateCheckResult
{
    public UpdateCheckOutcome Outcome { get; init; } = UpdateCheckOutcome.Failed;
    public string CurrentVersion { get; init; } = "";
    public string? LatestVersion { get; init; }
    public string? SiteDownloadUrl { get; init; }
    public string? GitHubDownloadUrl { get; init; }
    public string? StoreDownloadUrl { get; init; }
    public bool HasUnavailableSources { get; init; }
    public bool HasNewVersion => Outcome == UpdateCheckOutcome.UpdateAvailable;
}

/// <summary>
/// Безопасная проверка обновлений SiaPLC-FBD-Mini и SiaPLC-HMI-Mini.
/// Читает публичную страницу сайта (programData) и GitHub Releases latest,
/// сравнивает версии и возвращает ссылки для браузера. Ничего не скачивает,
/// не устанавливает, не запускает обновлятор и не меняет файлы программы.
/// </summary>
public static class UpdateCheckService
{
    private const string SiteBaseUrl = "https://siaplc.ru/Core/";
    private const string GitHubOwner = "ElenaMe-siaglobe";
    private const string StoreCatalogUrl = "https://siaplc.ru/programs.json";

    private static readonly Regex ProgramDataPattern = new(
        @"<script\b[^>]*\bid\s*=\s*[""']programData[""'][^>]*>(.*?)</script\s*>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex TitlePattern = new(
        @"<title\b[^>]*>(.*?)</title\s*>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex SafeProgramId = new(
        @"^[A-Za-z0-9._-]+$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    // Один HttpClient на процесс: оба запроса идут параллельно, таймаут ограничен.
    private static readonly HttpClient Http = CreateHttpClient();

    /// <summary>Проверить обновления по ProgramId и версии текущего exe. Исключения наружу не выходят.</summary>
    public static async Task<UpdateCheckResult> CheckAsync(
        string programId,
        string currentVersion,
        CancellationToken cancellationToken = default)
    {
        string id = (programId ?? "").Trim();
        string currentText = (currentVersion ?? "").Trim();
        if (id.Length == 0 || id.Length > 128 || !SafeProgramId.IsMatch(id))
        {
            return Failed(currentText);
        }

        if (!TryParseVersion(currentText, out Version current))
        {
            Log.Write("проверка обновлений: некорректная текущая версия " + id);
            return Failed(currentText);
        }

        string currentDisplay = FormatVersion(current);
        try
        {
            Task<SourceProbe> siteTask = ProbeSiteAsync(id, cancellationToken);
            Task<SourceProbe> githubTask = ProbeGitHubAsync(id, cancellationToken);
            SourceProbe[] probes = await Task.WhenAll(siteTask, githubTask).ConfigureAwait(false);
            SourceProbe site = probes[0];
            SourceProbe github = probes[1];
            UpdateCheckResult result = Combine(id, current, site, github);
            Log.Write(
                $"проверка обновлений {id}: установлена {currentDisplay}; сайт — {Describe(site)}; " +
                $"GitHub — {Describe(github)}; итог — {result.Outcome}");
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception error)
        {
            Log.Write("проверка обновлений: " + id + ": " + error.GetType().Name + ": " + error.Message);
            return Failed(currentDisplay);
        }
    }

    /// <summary>
    /// Тихая проверка только по каталогу Store — тот же принцип, что у SiaUpdater:
    /// <c>programs.json</c> → запись программы → релизный артефакт → числовое сравнение версий.
    /// Ничего не скачивает и не запускает; результат используется только для подсказки.
    /// </summary>
    public static async Task<UpdateCheckResult> CheckStoreAsync(
        string programId,
        string currentVersion,
        CancellationToken cancellationToken = default)
    {
        string id = (programId ?? "").Trim();
        string currentText = (currentVersion ?? "").Trim();
        if (id.Length == 0 || id.Length > 128 || !SafeProgramId.IsMatch(id)
            || !TryParseVersion(currentText, out Version current))
        {
            return Failed(currentText);
        }

        string currentDisplay = FormatVersion(current);
        try
        {
            using HttpResponseMessage response = await Http.GetAsync(
                StoreCatalogUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                Log.Write($"проверка Store {id}: каталог недоступен, HTTP {(int)response.StatusCode}");
                return Failed(currentDisplay);
            }

            string json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(json);
            }
            catch (JsonException error)
            {
                Log.Write($"проверка Store {id}: каталог не JSON: {error.Message}");
                return Failed(currentDisplay);
            }

            using (document)
            {
                JsonElement root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object
                    || !TryGetStoreEntry(root, id, out JsonElement entry)
                    || !TryGetStoreRelease(entry, out string? versionText, out string? file)
                    || string.IsNullOrWhiteSpace(file)
                    || !TryParseVersion(versionText, out Version latest))
                {
                    Log.Write($"проверка Store {id}: релиза нет в каталоге");
                    return new UpdateCheckResult
                    {
                        Outcome = UpdateCheckOutcome.NoPublicRelease,
                        CurrentVersion = currentDisplay
                    };
                }

                string latestDisplay = FormatVersion(latest);
                bool isNewer = latest > current;
                Log.Write($"проверка Store {id}: установлена {currentDisplay}; в каталоге {latestDisplay}; " +
                          $"итог — {(isNewer ? UpdateCheckOutcome.UpdateAvailable : UpdateCheckOutcome.UpToDate)}");
                return new UpdateCheckResult
                {
                    Outcome = isNewer ? UpdateCheckOutcome.UpdateAvailable : UpdateCheckOutcome.UpToDate,
                    CurrentVersion = currentDisplay,
                    LatestVersion = latestDisplay,
                    StoreDownloadUrl = isNewer
                        ? "https://siaplc.ru/download/" + Uri.EscapeDataString(id)
                        : null
                };
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception error)
        {
            Log.Write($"проверка Store {id}: {error.GetType().Name}: {error.Message}");
            return Failed(currentDisplay);
        }
    }

    private static bool TryGetStoreEntry(JsonElement root, string id, out JsonElement entry)
    {
        entry = default;
        if (!root.TryGetProperty("programs", out JsonElement programs)
            || programs.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        foreach (JsonElement item in programs.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            string? itemId = ReadString(item, "id");
            if (string.Equals(itemId, id, StringComparison.OrdinalIgnoreCase))
            {
                entry = item;
                return true;
            }
        }

        return false;
    }

    /// <summary>Выбор релиза как в SiaUpdater.Catalog.Release: other→release, активный release или legacy release.</summary>
    private static bool TryGetStoreRelease(JsonElement entry, out string? version, out string? file)
    {
        JsonElement release = entry;
        string? channel = ReadString(entry, "channel");
        if (entry.TryGetProperty("other", out JsonElement other)
            && other.ValueKind == JsonValueKind.Object
            && string.Equals(ReadString(other, "channel"), "release", StringComparison.OrdinalIgnoreCase))
        {
            release = other;
        }
        else if (!string.Equals(channel, "release", StringComparison.OrdinalIgnoreCase))
        {
            if (entry.TryGetProperty("release", out JsonElement legacy)
                && legacy.ValueKind == JsonValueKind.Object)
            {
                release = legacy;
            }
            else
            {
                version = null;
                file = null;
                return false;
            }
        }

        version = ReadString(release, "version") ?? ReadString(entry, "version");
        file = ReadString(release, "file");
        return !string.IsNullOrWhiteSpace(version) && !string.IsNullOrWhiteSpace(file);
    }

    private static UpdateCheckResult Combine(string id, Version current, SourceProbe site, SourceProbe github)
    {
        var published = new List<(bool IsSite, Version Version, string? Url)>();
        if (site.State == ProbeState.Published && site.Version is not null)
        {
            published.Add((true, site.Version, site.Url));
        }

        if (github.State == ProbeState.Published && github.Version is not null)
        {
            published.Add((false, github.Version, github.Url));
        }

        int unavailable = (site.State == ProbeState.Failed ? 1 : 0) + (github.State == ProbeState.Failed ? 1 : 0);
        string currentDisplay = FormatVersion(current);
        if (published.Count == 0)
        {
            return new UpdateCheckResult
            {
                // 404/страница без programData — «не опубликовано»; сетевой сбой/битый ответ — «не удалось».
                Outcome = unavailable == 0 ? UpdateCheckOutcome.NoPublicRelease : UpdateCheckOutcome.Failed,
                CurrentVersion = currentDisplay,
                HasUnavailableSources = unavailable > 0
            };
        }

        Version latest = published[0].Version;
        foreach (var item in published)
        {
            if (item.Version > latest) latest = item.Version;
        }

        if (latest > current)
        {
            string? siteUrl = null;
            string? githubUrl = null;
            foreach (var item in published)
            {
                if (item.Version <= current) continue;
                if (item.IsSite) siteUrl = item.Url;
                else githubUrl = item.Url;
            }

            return new UpdateCheckResult
            {
                Outcome = UpdateCheckOutcome.UpdateAvailable,
                CurrentVersion = currentDisplay,
                LatestVersion = FormatVersion(latest),
                SiteDownloadUrl = siteUrl,
                GitHubDownloadUrl = githubUrl,
                HasUnavailableSources = unavailable > 0
            };
        }

        // Один источник не ответил: по оставшемуся нельзя уверенно утверждать, что версия последняя.
        if (unavailable > 0)
        {
            return new UpdateCheckResult
            {
                Outcome = UpdateCheckOutcome.Failed,
                CurrentVersion = currentDisplay,
                HasUnavailableSources = true
            };
        }

        return new UpdateCheckResult
        {
            Outcome = UpdateCheckOutcome.UpToDate,
            CurrentVersion = currentDisplay,
            LatestVersion = FormatVersion(latest)
        };
    }

    private static async Task<SourceProbe> ProbeSiteAsync(string programId, CancellationToken cancellationToken)
    {
        Uri pageUri = new(SiteBaseUrl + Uri.EscapeDataString(programId));
        try
        {
            using HttpResponseMessage response = await Http.GetAsync(
                pageUri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound) return SourceProbe.NotPublished();
            if (!response.IsSuccessStatusCode)
            {
                return SourceProbe.Failed("HTTP " + (int)response.StatusCode);
            }

            string html = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            Match programData = ProgramDataPattern.Match(html);
            if (!programData.Success)
            {
                return LooksLikeProgramPage(html, programId)
                    ? SourceProbe.NotPublished()
                    : SourceProbe.Failed("в ответе страницы нет programData");
            }

            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(programData.Groups[1].Value);
            }
            catch (JsonException error)
            {
                return SourceProbe.Failed("programData не JSON: " + error.Message);
            }

            using (document)
            {
                JsonElement root = document.RootElement;
                if (!TryGetProgram(root, out JsonElement program))
                {
                    return LooksLikeProgramPage(html, programId)
                        ? SourceProbe.NotPublished()
                        : SourceProbe.Failed("в programData нет данных программы");
                }

                string? pageProgramId = ReadString(program, "id");
                if (!string.IsNullOrEmpty(pageProgramId)
                    && !pageProgramId.Equals(programId, StringComparison.OrdinalIgnoreCase))
                {
                    return SourceProbe.Failed("programData относится к другой программе");
                }

                string? visibility = ReadString(program, "visibility");
                if (!string.IsNullOrEmpty(visibility)
                    && !visibility.Equals("public", StringComparison.OrdinalIgnoreCase))
                {
                    return SourceProbe.NotPublished();
                }

                string? versionText = ReadString(program, "latest") ?? ReadString(program, "version");
                if (string.IsNullOrEmpty(versionText)) return SourceProbe.NotPublished();
                if (!TryParseVersion(versionText, out Version version))
                {
                    return SourceProbe.Failed("некорректная версия на странице");
                }

                string downloadUrl = pageUri.AbsoluteUri;
                if (TryGetPublicMarketEntry(root, programId, version, out string? entryUrl)
                    && IsSafeSiteDownloadUrl(entryUrl, programId))
                {
                    downloadUrl = entryUrl!;
                }
                else if (IsNotDownloadableMarketEntry(root, programId))
                {
                    return SourceProbe.NotPublished();
                }

                return SourceProbe.Published(version, downloadUrl);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception error)
        {
            return SourceProbe.Failed(error.GetType().Name + ": " + error.Message);
        }
    }

    private static async Task<SourceProbe> ProbeGitHubAsync(string programId, CancellationToken cancellationToken)
    {
        Uri apiUri = new(
            "https://api.github.com/repos/" + GitHubOwner + "/" +
            Uri.EscapeDataString(programId) + "/releases/latest");
        try
        {
            using HttpRequestMessage request = new(HttpMethod.Get, apiUri);
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using HttpResponseMessage response = await Http.SendAsync(
                request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound) return SourceProbe.NotPublished();
            if (!response.IsSuccessStatusCode)
            {
                return SourceProbe.Failed("HTTP " + (int)response.StatusCode);
            }

            string json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(json);
            }
            catch (JsonException error)
            {
                return SourceProbe.Failed("ответ GitHub не JSON: " + error.Message);
            }

            using (document)
            {
                JsonElement root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                {
                    return SourceProbe.Failed("неожиданный ответ GitHub");
                }

                // latest и так не отдаёт черновики/пререлизы; проверяем явно, чтобы их не предложить.
                if ((root.TryGetProperty("draft", out JsonElement draft) && draft.ValueKind == JsonValueKind.True)
                    || (root.TryGetProperty("prerelease", out JsonElement prerelease)
                        && prerelease.ValueKind == JsonValueKind.True))
                {
                    return SourceProbe.NotPublished();
                }

                string? tag = ReadString(root, "tag_name");
                if (!TryParseVersion(tag, out Version version))
                {
                    return SourceProbe.Failed("некорректный тег GitHub Release");
                }

                string? htmlUrl = ReadString(root, "html_url");
                if (!IsSafeGitHubReleaseUrl(htmlUrl, programId))
                {
                    return SourceProbe.Failed("некорректная ссылка GitHub Release");
                }

                return SourceProbe.Published(version, htmlUrl!);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception error)
        {
            return SourceProbe.Failed(error.GetType().Name + ": " + error.Message);
        }
    }

    private static bool TryGetProgram(JsonElement root, out JsonElement program)
    {
        if (root.ValueKind == JsonValueKind.Object)
        {
            if (root.TryGetProperty("program", out program)
                && program.ValueKind == JsonValueKind.Object)
            {
                return true;
            }

            // На случай, если страница начнёт отдавать данные вложенно, как page.program.
            if (root.TryGetProperty("page", out JsonElement page)
                && page.ValueKind == JsonValueKind.Object
                && page.TryGetProperty("program", out program)
                && program.ValueKind == JsonValueKind.Object)
            {
                return true;
            }
        }

        program = default;
        return false;
    }

    private static bool TryGetPublicMarketEntry(
        JsonElement root,
        string programId,
        Version expectedVersion,
        out string? url)
    {
        url = null;
        if (!TryGetMarketEntry(root, programId, out JsonElement entry)) return false;
        if (entry.TryGetProperty("downloadable", out JsonElement downloadable)
            && downloadable.ValueKind != JsonValueKind.True)
        {
            return false;
        }

        string? channel = ReadString(entry, "channel");
        if (!string.IsNullOrEmpty(channel) && !channel.Equals("release", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string? versionText = ReadString(entry, "version");
        if (!string.IsNullOrEmpty(versionText)
            && (!TryParseVersion(versionText, out Version entryVersion) || entryVersion != expectedVersion))
        {
            return false;
        }

        string? rawUrl = ReadString(entry, "url");
        if (!IsSafeSiteDownloadUrl(rawUrl, programId)) return false;
        url = rawUrl;
        return true;
    }

    /// <summary>В каталоге страницы запись с downloadable=false или debug-каналом — не публичное обновление.</summary>
    private static bool IsNotDownloadableMarketEntry(JsonElement root, string programId)
    {
        if (!TryGetMarketEntry(root, programId, out JsonElement entry)) return false;
        if (entry.TryGetProperty("downloadable", out JsonElement downloadable)
            && downloadable.ValueKind != JsonValueKind.True)
        {
            return true;
        }

        string? channel = ReadString(entry, "channel");
        return !string.IsNullOrEmpty(channel)
            && !channel.Equals("release", StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryGetMarketEntry(JsonElement root, string programId, out JsonElement entry)
    {
        entry = default;
        if (!root.TryGetProperty("market", out JsonElement market) || market.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        foreach (JsonProperty item in market.EnumerateObject())
        {
            if (item.Value.ValueKind != JsonValueKind.Object) continue;
            if (item.Name.Equals(programId, StringComparison.OrdinalIgnoreCase))
            {
                entry = item.Value;
                return true;
            }

            string? id = ReadString(item.Value, "id");
            if (!string.IsNullOrEmpty(id) && id.Equals(programId, StringComparison.OrdinalIgnoreCase))
            {
                entry = item.Value;
                return true;
            }
        }

        return false;
    }

    private static bool LooksLikeProgramPage(string html, string programId)
    {
        Match title = TitlePattern.Match(html);
        if (!title.Success) return false;
        string text = WebUtility.HtmlDecode(title.Groups[1].Value);
        return text.Contains(programId, StringComparison.OrdinalIgnoreCase);
    }

    private static string? ReadString(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        string? text = value.GetString()?.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    private static bool IsSafeSiteDownloadUrl(string? raw, string programId)
    {
        if (!Uri.TryCreate(raw, UriKind.Absolute, out Uri? uri)) return false;
        if (!uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
        if (!uri.Host.Equals("siaplc.ru", StringComparison.OrdinalIgnoreCase)
            && !uri.Host.Equals("www.siaplc.ru", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string prefix = "/Core/" + programId + "/";
        return uri.AbsolutePath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSafeGitHubReleaseUrl(string? raw, string programId)
    {
        if (!Uri.TryCreate(raw, UriKind.Absolute, out Uri? uri)) return false;
        if (!uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
        if (!uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)) return false;
        string prefix = "/" + GitHubOwner + "/" + programId + "/releases/";
        return uri.AbsolutePath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryParseVersion(string? raw, out Version version)
    {
        version = new Version(0, 0, 0, 0);
        if (string.IsNullOrWhiteSpace(raw)) return false;
        string text = raw.Trim();
        if (text.StartsWith("v", StringComparison.OrdinalIgnoreCase)) text = text[1..];
        int suffix = text.IndexOfAny(new[] { '+', '-', ' ' });
        if (suffix >= 0) text = text[..suffix];
        string[] parts = text.Split('.');
        if (parts.Length is < 2 or > 4) return false;
        var numbers = new int[4];
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length == 0
                || !int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i])
                || numbers[i] < 0)
            {
                return false;
            }
        }

        version = new Version(numbers[0], numbers[1], numbers[2], numbers[3]);
        return true;
    }

    private static string FormatVersion(Version version)
    {
        return version.Revision > 0
            ? $"{version.Major}.{version.Minor}.{version.Build}.{version.Revision}"
            : $"{version.Major}.{version.Minor}.{version.Build}";
    }

    private static UpdateCheckResult Failed(string currentVersion)
    {
        return new UpdateCheckResult
        {
            Outcome = UpdateCheckOutcome.Failed,
            CurrentVersion = currentVersion
        };
    }

    private static string Describe(SourceProbe probe)
    {
        return probe.State switch
        {
            ProbeState.Published when probe.Version is not null => "доступна " + FormatVersion(probe.Version),
            ProbeState.NotPublished => "публичной версии нет",
            _ => "ошибка: " + (probe.Error ?? "неизвестно")
        };
    }

    private static HttpClient CreateHttpClient()
    {
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            ConnectTimeout = TimeSpan.FromSeconds(5),
            PooledConnectionLifetime = TimeSpan.FromMinutes(10)
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SiaPLC-UpdateCheck/1.0");
        return client;
    }

    private enum ProbeState
    {
        Published,
        NotPublished,
        Failed
    }

    private readonly struct SourceProbe
    {
        private SourceProbe(ProbeState state, Version? version, string? url, string? error)
        {
            State = state;
            Version = version;
            Url = url;
            Error = error;
        }

        public ProbeState State { get; }
        public Version? Version { get; }
        public string? Url { get; }
        public string? Error { get; }

        public static SourceProbe Published(Version version, string url) =>
            new(ProbeState.Published, version, url, null);

        public static SourceProbe NotPublished() => new(ProbeState.NotPublished, null, null, null);

        public static SourceProbe Failed(string error) => new(ProbeState.Failed, null, null, error);
    }
}
