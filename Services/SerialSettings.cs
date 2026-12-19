/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SiaPLC.FbdMini.Services;

/// <summary>Сохранённый выбор Serial-монитора: имя COM-порта и скорость.</summary>
public sealed record SerialSettings(string Port, int Baud);

/// <summary>
/// Настройки монитора в config.json. API-порт там же, поэтому меняем только
/// свои ключи (serial_port, monitor_baud) и сохраняем остальное содержимое.
/// Сами по себе настройки порт не открывают.
/// </summary>
public static class SerialSettingsStore
{
    public const int DefaultBaud = 115200;
    public static readonly IReadOnlyList<int> BaudOptions = new[] { 9600, 57600, 115200, 230400, 460800, 921600 };

    public static SerialSettings Load(string root)
    {
        try
        {
            var path = Path.Combine(root, "config.json");
            if (!File.Exists(path))
            {
                return new SerialSettings(string.Empty, DefaultBaud);
            }

            if (JsonNode.Parse(File.ReadAllText(path)) is not JsonObject config)
            {
                return new SerialSettings(string.Empty, DefaultBaud);
            }

            var port = config["serial_port"] is JsonValue portValue
                && portValue.TryGetValue<string>(out var configuredPort)
                    ? configuredPort.Trim()
                    : string.Empty;
            var baud = config["monitor_baud"] is JsonValue baudValue
                && baudValue.TryGetValue<int>(out var configuredBaud)
                && BaudOptions.Contains(configuredBaud)
                    ? configuredBaud
                    : DefaultBaud;
            return new SerialSettings(port, baud);
        }
        catch
        {
            return new SerialSettings(string.Empty, DefaultBaud);
        }
    }

    public static void Save(string root, string? port, int baud)
    {
        try
        {
            var path = Path.Combine(root, "config.json");
            var config = File.Exists(path)
                ? JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? new JsonObject()
                : new JsonObject();
            config["serial_port"] = (port ?? string.Empty).Trim();
            config["monitor_baud"] = BaudOptions.Contains(baud) ? baud : DefaultBaud;
            File.WriteAllText(path, config.ToJsonString(new JsonSerializerOptions { WriteIndented = true }),
                new UTF8Encoding(false));
        }
        catch
        {
            // Настройка — не повод падать: в этом сеансе работает выбранное значение.
        }
    }

    public static bool IsBaud(int baud) => BaudOptions.Contains(baud);
}
