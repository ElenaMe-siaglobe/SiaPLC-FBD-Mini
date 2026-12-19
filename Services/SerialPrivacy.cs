/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.Text.RegularExpressions;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Маскировка сетевых данных в выводе Serial-монитора и журнале: реальные IP,
/// MAC, SSID, имена сетей, пароли и токены остаются звездёжками. IP сохраняет
/// привычный человеку префикс сети: 192.168.100.125 → 192.168.***.***.
/// </summary>
public static class SerialPrivacy
{
    private static readonly Regex IPv4 = new(
        @"(?<![\d.])(?:25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)(?:\.(?:25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)){3}(?![\d.])",
        RegexOptions.Compiled);

    private static readonly Regex Mac = new(
        @"\b(?:[0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}\b",
        RegexOptions.Compiled);

    private static readonly Regex SensitiveValue = new(
        @"(?im)^(?<prefix>.*?\b(?:ssid|bssid|wifi(?:[ _-]*(?:name|ssid))?|network[ _-]*name|password|passwd|pwd|token|secret|api[_-]?key)\b[""']?[ \t]*[:=][ \t]*).*$",
        RegexOptions.Compiled);

    public static string Mask(string? text, string? root = null)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var safe = IPv4.Replace(text, match =>
        {
            var octets = match.Value.Split('.');
            return octets[0] + "." + octets[1] + ".***.***";
        });
        safe = Mac.Replace(safe, "**:**:**:**:**:**");
        safe = SensitiveValue.Replace(safe, match => match.Groups["prefix"].Value + "***");

        if (!string.IsNullOrEmpty(root))
        {
            var (ssid, password) = Secrets.Wifi(root);
            safe = ReplaceSecret(safe, ssid);
            safe = ReplaceSecret(safe, password);
        }

        return safe;
    }

    private static string ReplaceSecret(string text, string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length < 3)
        {
            return text;
        }

        return Regex.Replace(text, Regex.Escape(value), "***", RegexOptions.IgnoreCase);
    }
}
