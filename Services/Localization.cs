/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Язык интерфейса: русский — эталон, английский и китайский — готовые пакеты.
/// Пакет — обычный JSON рядом с программой; нет перевода — остаётся русская строка.
/// </summary>
public static class Loc
{
    public const string Auto = "auto";

    public static readonly string[] Codes = { "ru", "en", "zh" };

    private static readonly Dictionary<string, string> Phrases = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, Dictionary<string, string>> Blocks = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, List<string>> Cards = new(StringComparer.Ordinal);
    private static readonly List<(Regex Pattern, string Replacement)> Rules = new();
    private static readonly object Gate = new();

    public static string Language { get; private set; } = "ru";

    public static event Action? Changed;

    public static void Init(string root)
    {
        var configured = ReadConfigured(root);
        Apply(root, configured, save: false);
    }

    public static void SetLanguage(string root, string code)
    {
        Apply(root, code, save: true);
        Changed?.Invoke();
    }

    private static void Apply(string root, string code, bool save)
    {
        var resolved = Resolve(code);
        lock (Gate)
        {
            Phrases.Clear();
            Blocks.Clear();
            Cards.Clear();
            Rules.Clear();
            Language = resolved;

            var file = Path.Combine(root, "web", "lang", resolved + ".json");
            try
            {
                if (File.Exists(file))
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(file));
                    if (doc.RootElement.TryGetProperty("phrases", out var phrases)
                        && phrases.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var item in phrases.EnumerateObject())
                        {
                            if (item.Value.ValueKind == JsonValueKind.String)
                            {
                                Phrases[item.Name] = item.Value.GetString() ?? string.Empty;
                            }
                        }
                    }

                    if (doc.RootElement.TryGetProperty("blocks", out var blocks)
                        && blocks.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var block in blocks.EnumerateObject())
                        {
                            if (block.Value.ValueKind != JsonValueKind.Object) continue;
                            var fields = new Dictionary<string, string>(StringComparer.Ordinal);
                            foreach (var field in block.Value.EnumerateObject())
                            {
                                if (field.Value.ValueKind == JsonValueKind.String)
                                {
                                    fields[field.Name] = field.Value.GetString() ?? string.Empty;
                                }
                            }
                            if (fields.Count > 0) Blocks[block.Name] = fields;
                        }
                    }

                    if (doc.RootElement.TryGetProperty("cards", out var cards)
                        && cards.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var card in cards.EnumerateObject())
                        {
                            if (card.Value.ValueKind != JsonValueKind.Array) continue;
                            var lines = new List<string>();
                            foreach (var line in card.Value.EnumerateArray())
                            {
                                if (line.ValueKind == JsonValueKind.String) lines.Add(line.GetString() ?? string.Empty);
                            }
                            if (lines.Count > 0) Cards[card.Name] = lines;
                        }
                    }

                    if (doc.RootElement.TryGetProperty("patterns", out var patterns)
                        && patterns.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in patterns.EnumerateArray())
                        {
                            var re = item.TryGetProperty("re", out var reEl) ? reEl.GetString() : null;
                            var repl = item.TryGetProperty("repl", out var replEl) ? replEl.GetString() : null;
                            if (string.IsNullOrWhiteSpace(re) || repl is null) continue;
                            try
                            {
                                Rules.Add((new Regex(re, RegexOptions.CultureInvariant), repl));
                            }
                            catch
                            {
                                // битое правило перевода не мешает остальным
                            }
                        }
                    }
                }
            }
            catch
            {
                // битый пакет — работаем по-русски
            }
        }

        if (save)
        {
            SaveConfigured(root, code);
        }

        WriteCurrent(root, resolved);
    }

    private static string Resolve(string code)
    {
        if (!string.IsNullOrWhiteSpace(code) && code != Auto && Codes.Contains(code))
        {
            return code;
        }

        var native = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return Codes.Contains(native) ? native : "ru";
    }

    /// <summary>Перевод одной строки: точное совпадение, затем правила с числами.</summary>
    public static string T(string? text)
    {
        if (string.IsNullOrEmpty(text)) return text ?? string.Empty;
        lock (Gate)
        {
            if (Phrases.TryGetValue(text, out var exact)) return exact;
            foreach (var (pattern, replacement) in Rules)
            {
                if (pattern.IsMatch(text)) return pattern.Replace(text, replacement);
            }
        }
        return text;
    }

    /// <summary>Поле блока по id паспорта: имя, назначение, как работает, подсказка.</summary>
    public static string BlockText(string id, string field, string fallback)
    {
        lock (Gate)
        {
            if (Blocks.TryGetValue(id, out var fields)
                && fields.TryGetValue(field, out var value)
                && !string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }
        return fallback;
    }

    /// <summary>Строки сводки на карточке блока; null — оставить как в паспорте.</summary>
    public static List<string>? CardLines(string id)
    {
        lock (Gate)
        {
            return Cards.TryGetValue(id, out var lines) ? new List<string>(lines) : null;
        }
    }

    private static string ReadConfigured(string root)
    {
        try
        {
            var path = Path.Combine(root, "config.json");
            if (!File.Exists(path)) return Auto;
            if (JsonNode.Parse(File.ReadAllText(path)) is JsonObject obj
                && obj["language"] is JsonValue value
                && value.TryGetValue<string>(out var code)
                && !string.IsNullOrWhiteSpace(code))
            {
                return code;
            }
        }
        catch
        {
            // битый конфиг — язык по системе
        }
        return Auto;
    }

    private static void SaveConfigured(string root, string code)
    {
        try
        {
            var path = Path.Combine(root, "config.json");
            var obj = File.Exists(path)
                ? JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? new JsonObject()
                : new JsonObject();
            obj["language"] = code;
            File.WriteAllText(path, obj.ToJsonString(new JsonSerializerOptions { WriteIndented = true }),
                new UTF8Encoding(false));
        }
        catch
        {
            // настройка не сохранилась — язык всё равно применён на этот запуск
        }
    }

    private static void WriteCurrent(string root, string code)
    {
        try
        {
            var dir = Path.Combine(root, "web", "lang");
            Directory.CreateDirectory(dir);
            var header = "/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */\n";
            File.WriteAllText(Path.Combine(dir, "current.js"),
                header + "window.SIA_LANG = \"" + code + "\";\n", new UTF8Encoding(false));
        }
        catch
        {
            // страница возьмёт русский по умолчанию
        }
    }
}
