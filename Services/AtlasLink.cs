/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Локальный SiaPLC-Atlas и его адрес в этой сети. Если Атлас не запущен или
/// не ответил — возвращаем null: показывать браузер с мёртвой ссылкой нельзя.
/// </summary>
public static class AtlasLink
{
    /// <summary>Онлайн-Атлас — публичная справка по умолчанию, если локальный режим не включён в настройках.</summary>
    public const string OnlineUrl = "https://siaplc.ru/atlas";

    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMilliseconds(1500) };

    /// <summary>LAN-адрес живого Атласа или null, если локальный Атлас не отвечает.</summary>
    public static async Task<string?> ResolveAsync(int port)
    {
        try
        {
            var raw = await Client.GetStringAsync("http://127.0.0.1:" + port + "/api/state").ConfigureAwait(false);
            using var document = JsonDocument.Parse(raw);
            foreach (var key in new[] { "lan_url", "local_url" })
            {
                if (document.RootElement.TryGetProperty(key, out var address)
                    && address.ValueKind == JsonValueKind.String)
                {
                    var url = address.GetString();
                    if (!string.IsNullOrWhiteSpace(url))
                    {
                        return url;
                    }
                }
            }
        }
        catch
        {
            // Атлас не запущен / не отвечает — открывать нечего, вернём null.
        }

        return null;
    }

    /// <summary>
    /// Открыть URL в браузере по умолчанию. На этой машине и ShellExecute по URL, и
    /// прямой запуск browser.exe из окна FBD поднимали Yandex без окна; explorer.exe
    /// передаёт адрес штатному браузеру через уже работающую оболочку — как двойной
    /// клик по ссылке — и окно браузера с нужной страницей появляется.
    /// </summary>
    public static bool TryOpenInBrowser(string url, out string error)
    {
        error = string.Empty;
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = "\"" + url + "\"",
                UseShellExecute = false
            });
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }
}
