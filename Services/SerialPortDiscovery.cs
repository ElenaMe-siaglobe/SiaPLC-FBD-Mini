/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.IO.Ports;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace SiaPLC.FbdMini.Services;

/// <summary>Активный COM-порт и его имя из реестра USB (в списке — только идентификатор порта).</summary>
public sealed record SerialPortInfo(string PortName, string FriendlyName)
{
    public string DisplayName => PortName;

    public override string ToString() => DisplayName;
}

/// <summary>
/// Перечисление COM-портов без открытия и захвата: актуальные имена даёт
/// SerialPort.GetPortNames(), дружественные имена — реестр USB.
/// </summary>
public sealed class SerialPortDiscovery
{
    public IReadOnlyList<SerialPortInfo> Discover()
    {
        var friendly = ReadFriendlyNames();
        var active = new List<string>();
        try
        {
            foreach (var port in SerialPort.GetPortNames())
            {
                if (!string.IsNullOrWhiteSpace(port))
                {
                    active.Add(port.Trim());
                }
            }
        }
        catch
        {
            // Перечисление недоступно — список будет пустым, но порт не откроем.
        }

        return active
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(ComNumber)
            .ThenBy(port => port, StringComparer.OrdinalIgnoreCase)
            .Select(port => new SerialPortInfo(
                port,
                friendly.TryGetValue(port, out var title) ? title : string.Empty))
            .ToList();
    }

    private static Dictionary<string, string> ReadFriendlyNames()
    {
        var friendly = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var usb = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USB");
            if (usb is null)
            {
                return friendly;
            }

            foreach (var vidName in usb.GetSubKeyNames())
            {
                using var vid = usb.OpenSubKey(vidName);
                if (vid is null)
                {
                    continue;
                }

                foreach (var instanceName in vid.GetSubKeyNames())
                {
                    using var instance = vid.OpenSubKey(instanceName);
                    if (instance is null)
                    {
                        continue;
                    }

                    using var deviceParams = instance.OpenSubKey("Device Parameters");
                    if (deviceParams?.GetValue("PortName") is not string port
                        || !port.StartsWith("COM", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (instance.GetValue("FriendlyName") is string name && !string.IsNullOrWhiteSpace(name))
                    {
                        friendly[port] = CleanFriendly(name, port);
                    }
                }
            }
        }
        catch
        {
            // Реестр недоступен — список всё равно останется (порты из GetPortNames).
        }

        return friendly;
    }

    private static string CleanFriendly(string raw, string port)
    {
        var text = raw.Trim();
        text = Regex.Replace(text, @"\s*\(COM\d+\)\s*$", "", RegexOptions.IgnoreCase).Trim();
        return text;
    }

    private static int ComNumber(string port)
    {
        var digits = new string(port.Where(char.IsDigit).ToArray());
        return int.TryParse(digits, out var number) ? number : int.MaxValue;
    }
}
