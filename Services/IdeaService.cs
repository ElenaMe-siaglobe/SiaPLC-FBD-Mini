/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Идеи: отправка на сайт с проверкой (challenge + proof of work) и чтение ленты.
/// Если сайт недоступен — идея уходит в idea-outbox.jsonl и отправляется позже.
/// Логика перенесена из старой сборки без изменений в поведении.
/// </summary>
public sealed class IdeaService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(6) };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly string _root;

    public IdeaService(string root)
    {
        _root = root;
    }

    public (bool Ok, string Json) List(string category)
    {
        try
        {
            var url = "http://127.0.0.1/ideas/data?limit=50&project=" + AppConfig.ProgramName;
            if (!string.IsNullOrWhiteSpace(category))
            {
                url += "&category=" + Uri.EscapeDataString(category);
            }

            using var response = Http.GetAsync(url).GetAwaiter().GetResult();
            var json = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            return (response.IsSuccessStatusCode, json);
        }
        catch (Exception ex)
        {
            Log.Write("лента идей: сайт недоступен: " + ex.Message);
            return (false, "{\"ok\":false,\"error\":\"Сайт недоступен\"}");
        }
    }

    public (bool Ok, string Message) Send(
        string kind, string category, string text, string author,
        bool queueOnFailure = true, bool anonymous = false, string project = "")
    {
        text = (text ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return (false, "Пустая идея — напишите пару слов.");
        }

        if (text.Length < 5)
        {
            return (false, "Напишите хотя бы несколько слов.");
        }

        if (text.Length > 4000)
        {
            text = text[..4000];
        }

        var cleanKind = kind switch
        {
            "Доработка" or "improvement" => "improvement",
            "Ошибка" or "error" => "error",
            _ => "idea"
        };
        var cleanCategory = category is "hardware" or "logic" or "ui" or "errors" or "cooperation" or "other"
            ? category
            : "other";
        var cleanAuthor = string.IsNullOrWhiteSpace(author) ? AppConfig.ProgramName : author.Trim();
        var cleanProject = string.IsNullOrWhiteSpace(project) ? AppConfig.ProgramName : project.Trim();
        if (cleanProject.Length > 80)
        {
            cleanProject = cleanProject[..80];
        }

        try
        {
            var (token, difficulty) = Challenge();
            var solution = SolvePow(token, difficulty);
            var payload = JsonSerializer.Serialize(new
            {
                author = cleanAuthor,
                text,
                kind = cleanKind,
                category = cleanCategory,
                project = cleanProject,
                source = "app",
                website = "",
                anonymous,
                challenge = token,
                solution
            }, JsonOptions);

            using var content = new StringContent(payload, Encoding.UTF8, "application/json");
            using var response = Http.PostAsync("http://127.0.0.1/ideas/add", content).GetAwaiter().GetResult();
            var responseText = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            if (response.IsSuccessStatusCode)
            {
                using var json = JsonDocument.Parse(responseText);
                if (json.RootElement.TryGetProperty("ok", out var ok) && ok.GetBoolean())
                {
                    var message = "Спасибо! Заявка опубликована.";
                    if (json.RootElement.TryGetProperty("message", out var serverMessage)
                        && serverMessage.ValueKind == JsonValueKind.String
                        && !string.IsNullOrWhiteSpace(serverMessage.GetString()))
                    {
                        message = serverMessage.GetString()!;
                    }

                    Log.Write((anonymous ? "анонимная идея отправлена: " : "идея отправлена: ") +
                              cleanKind + " / " + cleanCategory);
                    return (true, message);
                }
            }

            Log.Write("идея не принята сайтом: " + responseText);
        }
        catch (Exception ex)
        {
            Log.Write("идея: сайт недоступен: " + ex.Message);
        }

        try
        {
            if (!queueOnFailure)
            {
                return (false, "Сайт недоступен");
            }

            var line = JsonSerializer.Serialize(new
            {
                time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                kind = cleanKind,
                category = cleanCategory,
                author = cleanAuthor,
                text,
                anonymous,
                project = cleanProject
            }, JsonOptions);
            File.AppendAllText(Path.Combine(_root, "idea-outbox.jsonl"), line + Environment.NewLine, new UTF8Encoding(false));
            return (false, anonymous
                ? "Сайт недоступен — анонимная идея сохранена локально: idea-outbox.jsonl"
                : "Сайт недоступен — идея сохранена локально: idea-outbox.jsonl");
        }
        catch (Exception ex)
        {
            Log.Write("идея: локальное сохранение не удалось: " + ex.Message);
            return (false, "Не удалось сохранить идею: " + ex.Message);
        }
    }

    /// <summary>Дослать накопленные идеи, когда сайт снова доступен.</summary>
    public void FlushOutbox()
    {
        var path = Path.Combine(_root, "idea-outbox.jsonl");
        if (!File.Exists(path))
        {
            return;
        }

        try
        {
            var lines = File.ReadAllLines(path);
            var left = new List<string>();
            foreach (var line in lines)
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                try
                {
                    using var doc = JsonDocument.Parse(line);
                    var root = doc.RootElement;
                    var anonymous = root.TryGetProperty("anonymous", out var anonymousElement)
                                    && anonymousElement.ValueKind == JsonValueKind.True;
                    var project = root.TryGetProperty("project", out var projectElement)
                        ? projectElement.GetString() ?? string.Empty
                        : string.Empty;
                    var result = Send(
                        root.TryGetProperty("kind", out var kind) ? kind.GetString() ?? "idea" : "idea",
                        root.TryGetProperty("category", out var category) ? category.GetString() ?? "other" : "other",
                        root.TryGetProperty("text", out var text) ? text.GetString() ?? string.Empty : string.Empty,
                        root.TryGetProperty("author", out var author) ? author.GetString() ?? string.Empty : string.Empty,
                        false, anonymous, project);
                    if (!result.Ok)
                    {
                        left.Add(line);
                    }
                }
                catch
                {
                    // битую строку выбрасываем
                }
            }

            if (left.Count == 0)
            {
                File.Delete(path);
            }
            else
            {
                File.WriteAllLines(path, left, new UTF8Encoding(false));
            }
        }
        catch (Exception ex)
        {
            Log.Write("идея: разбор очереди: " + ex.Message);
        }
    }

    private static (string Token, uint Difficulty) Challenge()
    {
        using var response = Http.GetAsync("http://127.0.0.1/ideas/challenge").GetAwaiter().GetResult();
        var json = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException("сайт не выдал проверку");
        }

        using var doc = JsonDocument.Parse(json);
        var token = doc.RootElement.TryGetProperty("token", out var tokenElement)
            ? tokenElement.GetString() ?? string.Empty
            : string.Empty;
        var difficulty = doc.RootElement.TryGetProperty("difficulty", out var difficultyElement)
            ? difficultyElement.GetUInt32()
            : 18u;
        if (token.Length == 0)
        {
            throw new InvalidOperationException("пустая задача проверки");
        }

        return (token, difficulty);
    }

    private static ulong SolvePow(string token, uint difficulty)
    {
        for (ulong nonce = 0; nonce < 5_000_000; nonce++)
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(token + ":" + nonce));
            var full = (int)(difficulty / 8);
            var rest = (int)(difficulty % 8);
            var ok = true;
            for (var i = 0; i < full; i++)
            {
                if (hash[i] != 0)
                {
                    ok = false;
                    break;
                }
            }

            if (ok && rest > 0)
            {
                var mask = (byte)(0xFF << (8 - rest));
                ok = (hash[full] & mask) == 0;
            }

            if (ok)
            {
                return nonce;
            }
        }

        throw new InvalidOperationException("не удалось решить проверку");
    }
}
