/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.IO;
using System.Text.Json.Nodes;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Секреты проекта. Источник Wi-Fi — _private\Network.private.json (ssid/password):
/// это приватный файл сети, его значения подставляются в прошивку как есть.
/// Старый _private\secrets.json (entries по id) остаётся запасным путём, пока
/// Network.private.json не заведён. В коде и в журнале значения не печатаем.
/// </summary>
public static class Secrets
{
    public static (string Ssid, string Password) Wifi(string root)
    {
        var network = WifiFromNetworkFile(root);
        if (!string.IsNullOrWhiteSpace(network.Ssid))
        {
            return network;
        }

        return WifiFromSecretsFile(root);
    }

    /// <summary>
    /// Значение сетевого поля для ответов API и журналов: реальные SSID/пароли наружу
    /// не отдаём — только факт «настроено». Маска одинаково читается человеком и тестом.
    /// </summary>
    public static string Mask(string? value) =>
        string.IsNullOrWhiteSpace(value) ? string.Empty : "скрыто";

    /// <summary>Новый приватный файл: { "ssid": "…", "password": "…", "webPassword": "…" }.</summary>
    private static (string Ssid, string Password) WifiFromNetworkFile(string root)
    {
        try
        {
            var path = Path.Combine(root, "_private", "Network.private.json");
            if (!File.Exists(path) || JsonNode.Parse(File.ReadAllText(path)) is not JsonObject network)
            {
                return (string.Empty, string.Empty);
            }

            var ssid = network["ssid"]?.GetValue<string>()?.Trim() ?? string.Empty;
            var password = network["password"]?.GetValue<string>() ?? string.Empty;
            return (ssid, password);
        }
        catch
        {
            // нет файла или он битый — пробуем старый источник
            return (string.Empty, string.Empty);
        }
    }

    /// <summary>Старый файл: entries[] с id "wifi.sta.ssid" / "wifi.sta.password".</summary>
    private static (string Ssid, string Password) WifiFromSecretsFile(string root)
    {
        var ssid = string.Empty;
        var password = string.Empty;

        try
        {
            var path = Path.Combine(root, "_private", "secrets.json");
            if (!File.Exists(path) || JsonNode.Parse(File.ReadAllText(path)) is not JsonObject secrets
                || secrets["entries"] is not JsonArray entries)
            {
                return (ssid, password);
            }

            foreach (var entry in entries.OfType<JsonObject>())
            {
                var id = entry["id"]?.GetValue<string>();
                var value = entry["value"]?.GetValue<string>() ?? string.Empty;
                if (id == "wifi.sta.ssid") { ssid = value; }
                if (id == "wifi.sta.password") { password = value; }
            }
        }
        catch
        {
            // нет файла или он битый — остаются пустые значения
        }

        return (ssid, password);
    }
}
