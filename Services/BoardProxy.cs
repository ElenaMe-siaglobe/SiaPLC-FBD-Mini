/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.Net.Http;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Прокси к плате. Страница редактора живёт на http://127.0.0.1, а плата — на
/// http://192.168.x.x: браузер такой запрос считает чужим origin и молча режет.
/// Поэтому всё, что нужно от платы, забирает программа и отдаёт своим API:
///   GET  /api/board/info     — какой IP подставлять по умолчанию (из panel.json);
///   GET  /api/board/state    — состояние в формате пульта (values/bench) для предпросмотра;
///   POST /api/board/command  — команда панели, переводится в строку запроса /api/command;
///   GET  /api/board/signals  — значения всех выходов блоков для живого монитора схемы.
/// Адрес платы: ?host=192.168.200.117, иначе последний известный (board-ip.txt).
/// </summary>
public sealed class BoardProxy
{
    /// <summary>Короткий клиент на всю программу: соединение с платой переиспользуется.</summary>
    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        ConnectTimeout = TimeSpan.FromSeconds(2),
        PooledConnectionLifetime = TimeSpan.FromMinutes(2)
    })
    {
        Timeout = TimeSpan.FromSeconds(3)
    };

    private static readonly JsonSerializerOptions Json = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>Монитор спрашивает значения 2–3 раза в секунду. Кэш на 400 мс: свежо и без
    /// лишних TCP-подключений к ESP32, которая плохо переносит частые запросы.</summary>
    private static readonly TimeSpan SignalsCache = TimeSpan.FromMilliseconds(400);

    private readonly string _root;
    private readonly string _projectsDir;
    private readonly Func<string> _activeProjectId;
    private readonly Action<string> _log;

    private readonly object _signalsGate = new();

    /// <summary>Плата обслуживает один запрос за раз: опрос монитора и команда,
    /// пришедшие одновременно, упираются друг в друга. Все обращения к сети — по очереди.</summary>
    private readonly object _ioGate = new();
    private string _signalsKey = string.Empty;
    private string _signalsBody = string.Empty;
    private DateTime _signalsAt = DateTime.MinValue;

    /// <summary>Ошибка связи пишется в журнал один раз, а не каждые 400 мс.</summary>
    private string _errorHost = string.Empty;

    public BoardProxy(string projectsDir, Func<string> activeProjectId, Action<string> log)
    {
        _root = AppContext.BaseDirectory;
        _projectsDir = projectsDir;
        _activeProjectId = activeProjectId;
        _log = log;
    }

    public MiniResponse? Handle(string method, string path, string query, string body)
    {
        return path switch
        {
            "/api/board/info" => Info(query),
            "/api/board/state" => State(query),
            "/api/board/signals" => Signals(query),
            "/api/board/command" => Command(method, query, body),
            "/api/board/simulation" => Simulation(method, query, body),
            _ => null
        };
    }

    // ── адрес платы ────────────────────────────────────────────────────────
    /// <summary>Пустой ответ — плата ещё не настроена: редактор попросит IP.</summary>
    private MiniResponse Info(string query)
    {
        var host = ResolveHost(query, out var source);
        return MiniResponse.Json(JsonSerializer.Serialize(new
        {
            ok = true,
            host,
            source,
            project = _activeProjectId()
        }, Json));
    }

    private string ResolveHost(string query, out string source)
    {
        var asked = SanitizeHost(QueryValue(query, "host"));
        if (asked.Length > 0)
        {
            source = "запрос";
            Remember(asked);
            return asked;
        }

        // Сначала адрес, который плата сама назвала в порту, потом панель: живой
        // адрес важнее записанного когда-то в проекте.
        var saved = SavedHost();
        if (saved.Length > 0)
        {
            source = "board-ip.txt";
            return saved;
        }

        var fromPanel = PanelBoardIp();
        if (fromPanel.Length > 0)
        {
            source = "panel.json";
            return fromPanel;
        }

        source = "нет";
        return string.Empty;
    }

    /// <summary>
    /// Адрес платы, который программа считает текущим, и откуда он взялся
    /// (board-ip.txt → panel.json → нет). Один ответ на всех: монитор, пульт и API.
    /// </summary>
    public string Current(out string source) => ResolveHost(string.Empty, out source);

    /// <summary>
    /// Адрес назвал человек или ИИ — он становится текущим и живёт в board-ip.txt.
    /// Пустая и битая строка не затирает прежний адрес: возвращается false.
    /// </summary>
    public bool UseHost(string? host)
    {
        var clean = SanitizeHost(host);
        if (clean.Length == 0)
        {
            return false;
        }

        Remember(clean);
        return true;
    }

    /// <summary>
    /// Только хост: из вставленного «http://192.168.0.10/api/state» остаётся адрес.
    /// Поле адреса на пульте принимает что угодно и не пускает за пределы сети.
    /// </summary>
    public static string Clean(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        var scheme = text.IndexOf("://", StringComparison.Ordinal);
        if (scheme is > 0 and < 10)
        {
            text = text[(scheme + 3)..];
        }

        var slash = text.IndexOf('/');
        if (slash > 0)
        {
            text = text[..slash];
        }

        return SanitizeHost(text);
    }

    /// <summary>Плата назвала свой адрес в Serial — запоминаем, чтобы монитор её нашёл.</summary>
    public void RememberHost(string host)
    {
        var clean = SanitizeHost(host);
        if (clean.Length > 0)
        {
            Remember(clean);
        }
    }

    /// <summary>IP из панели проекта: Projects\&lt;id&gt;\panel.json → settings.boardIp.</summary>
    private string PanelBoardIp()
    {
        try
        {
            var id = _activeProjectId();
            if (string.IsNullOrWhiteSpace(id))
            {
                return string.Empty;
            }

            var file = Path.Combine(_projectsDir, id, "panel.json");
            if (!File.Exists(file))
            {
                return string.Empty;
            }

            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            if (!doc.RootElement.TryGetProperty("settings", out var settings)
                || settings.ValueKind != JsonValueKind.Object)
            {
                return string.Empty;
            }

            return settings.TryGetProperty("boardIp", out var ip) && ip.ValueKind == JsonValueKind.String
                ? SanitizeHost(ip.GetString())
                : string.Empty;
        }
        catch (Exception ex)
        {
            _log("плата: panel.json не прочитан — " + ex.Message);
            return string.Empty;
        }
    }

    private string SavedHost()
    {
        try
        {
            var file = Path.Combine(_root, "board-ip.txt");
            return File.Exists(file) ? SanitizeHost(File.ReadAllText(file)) : string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    /// <summary>Последний рабочий адрес — чтобы монитор подхватывал плату без ввода.</summary>
    private void Remember(string host)
    {
        try
        {
            var file = Path.Combine(_root, "board-ip.txt");
            if (File.Exists(file) && SanitizeHost(File.ReadAllText(file)) == host)
            {
                return;
            }

            File.WriteAllText(file, host, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        catch (Exception)
        {
            // файл — удобство, а не условие работы: молча живём дальше
        }
    }

    /// <summary>Только IP или имя хоста: без схемы, пути и пробелов — за пределы сети не уйти.</summary>
    private static string SanitizeHost(string? value)
    {
        var host = (value ?? string.Empty).Trim();
        if (host.Length == 0 || host.Length > 64 || host.Contains("..", StringComparison.Ordinal))
        {
            return string.Empty;
        }

        foreach (var symbol in host)
        {
            if (!char.IsLetterOrDigit(symbol) && symbol != '.' && symbol != '-' && symbol != ':')
            {
                return string.Empty;
            }
        }

        return host;
    }

    // ── состояние для предпросмотра панели ─────────────────────────────────
    private MiniResponse State(string query)
    {
        var host = ResolveHost(query, out _);
        if (host.Length == 0)
        {
            return NoHost();
        }

        try
        {
            var state = ReadState(host);
            _errorHost = string.Empty;
            return MiniResponse.Json(state);
        }
        catch (Exception ex)
        {
            return Failure(host, ex);
        }
    }

    /// <summary>
    /// Состояние платы в формате пульта: виджеты редактора читают values[...] и bench,
    /// ровно как у HmiSimulator. Так предпросмотр «IP платы» показывает живые числа.
    /// </summary>
    private string ReadState(string host)
    {
        var raw = Fetch(host, "/api/state");
        using var doc = JsonDocument.Parse(raw);
        var root = doc.RootElement;

        var temperature = Number(root, "temperature");
        var power = Number(root, "power") ?? 0;
        var connected = Flag(root, "connected");
        var ip = Text(root, "ip");
        var displayIp = ip.Length > 0 ? ip : host;
        var run = Flag(root, "run");
        var bench = Flag(root, "bench");
        var fault = root.TryGetProperty("alarmActive", out var alarm) && alarm.ValueKind == JsonValueKind.True;

        var payload = new Dictionary<string, object?>
        {
            ["ok"] = true,
            ["host"] = host,
            ["project"] = _activeProjectId(),
            ["values"] = new Dictionary<string, object?>
            {
                ["temperature"] = temperature,
                ["setpoint"] = Number(root, "setpoint") ?? 0,
                ["heater"] = Flag(root, "heater"),
                ["power"] = Math.Round(power, 3),
                ["progress"] = Math.Round(power * 100, 1),
                ["ip"] = displayIp,
                ["wifi"] = connected,
                ["wifiText"] = (connected ? "STA · " : "AP · ") + displayIp,
                ["wifiStatus"] = connected ? "STA" : "AP",
                ["wifiTone"] = connected ? "ok" : "warn",
                ["run"] = run,
                ["canStop"] = run,
                ["time"] = Text(root, "time"),
                ["fault"] = fault,
                ["hint"] = fault ? "авария: датчик вне нормы" : string.Empty
            },
            ["bench"] = new
            {
                enabled = bench,
                sensors = Sensors(root)
            },
            ["settings"] = new Dictionary<string, object?>()
        };

        return JsonSerializer.Serialize(payload, Json);
    }

    /// <summary>Датчики стенда: как их отдаёт прошивка, плюс запасной из temperature.</summary>
    private static List<Dictionary<string, object?>> Sensors(JsonElement root)
    {
        var list = new List<Dictionary<string, object?>>();
        if (root.TryGetProperty("benchSensors", out var sensors) && sensors.ValueKind == JsonValueKind.Array)
        {
            foreach (var sensor in sensors.EnumerateArray())
            {
                if (sensor.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                list.Add(new Dictionary<string, object?>
                {
                    ["id"] = Text(sensor, "id"),
                    ["name"] = Text(sensor, "name"),
                    ["unit"] = Text(sensor, "unit"),
                    ["value"] = Number(sensor, "value"),
                    ["fault"] = Flag(sensor, "fault")
                });
            }
        }

        if (list.Count == 0)
        {
            list.Add(new Dictionary<string, object?>
            {
                ["id"] = "temp",
                ["name"] = "Температура NTC",
                ["unit"] = "°C",
                ["value"] = Number(root, "temperature"),
                ["fault"] = false
            });
        }

        return list;
    }

    // ── команда панели ─────────────────────────────────────────────────────
    private MiniResponse Command(string method, string query, string body)
    {
        if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
        {
            return MiniResponse.Json(405, "{\"ok\":false,\"error\":\"нужен POST\"}");
        }

        var host = ResolveHost(query, out _);
        if (host.Length == 0)
        {
            return NoHost();
        }

        try
        {
            var (action, args) = CommandArgs(body);
            if (action.Length == 0)
            {
                return MiniResponse.Json(400, "{\"ok\":false,\"error\":\"не указано действие\"}");
            }

            var url = "http://" + host + "/api/command?action=" + Uri.EscapeDataString(action) + args;
            var answer = SendCommand(url);
            _errorHost = string.Empty;

            var state = ReadState(host);
            return MiniResponse.Json("{\"ok\":true,\"host\":\"" + Esc(host) + "\",\"action\":\"" + Esc(action) +
                                     "\",\"board\":" + SafeObject(answer) + ",\"state\":" + state + "}");
        }
        catch (Exception ex)
        {
            return Failure(host, ex);
        }
    }

    // ── симуляция ─────────────────────────────────────────────────────────
    private MiniResponse Simulation(string method, string query, string body)
    {
        if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
        {
            return MiniResponse.Json(405, "{\"ok\":false,\"error\":\"нужен POST\"}");
        }

        var host = ResolveHost(query, out _);
        if (host.Length == 0)
        {
            return NoHost();
        }

        try
        {
            var node = string.IsNullOrWhiteSpace(body)
                ? new JsonObject()
                : JsonNode.Parse(body) as JsonObject ?? new JsonObject();
            var on = node["on"]?.GetValue<bool>() ?? false;
            var source = node["source"]?.GetValue<string>()?.Trim() ?? "ai";
            var pin = node["pin"]?.GetValue<string>() ?? string.Empty;

            var url = "http://" + host + "/api/simulation?on=" + (on ? "1" : "0") +
                      "&source=" + Uri.EscapeDataString(source) +
                      (pin.Length > 0 ? "&pin=" + Uri.EscapeDataString(pin) : string.Empty);
            var answer = SendCommand(url);
            _errorHost = string.Empty;
            var state = ReadState(host);
            return MiniResponse.Json("{\"ok\":true,\"host\":\"" + Esc(host) +
                                     "\",\"board\":" + SafeObject(answer) + ",\"state\":" + state + "}");
        }
        catch (Exception ex)
        {
            return Failure(host, ex);
        }
    }

    /// <summary>
    /// POST команды. Плата отвечает по одному соединению: если опрос монитора
    /// занял её, первый заход отваливается — повторяем один раз, а не молча теряем нажатие.
    /// </summary>
    private string SendCommand(string url)
    {
        lock (_ioGate)
        {
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Post, url);
                    request.Content = new StringContent(string.Empty, Encoding.UTF8, "application/x-www-form-urlencoded");
                    using var response = Http.Send(request);
                    return response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                }
                catch (Exception ex) when (attempt == 0 && ex is HttpRequestException or TaskCanceledException)
                {
                    Thread.Sleep(150);
                }
            }
        }
    }

    /// <summary>
    /// Тело команды редактора ({action:'bench.temperature', value:25}) переводится
    /// в строку запроса прошивки (?action=bench.temperature&amp;value=25): на плате
    /// нет JSON-парсера, только server_.arg().
    /// </summary>
    private static (string Action, string Args) CommandArgs(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return (string.Empty, string.Empty);
        }

        JsonNode? node;
        try
        {
            node = JsonNode.Parse(body);
        }
        catch (JsonException)
        {
            return (string.Empty, string.Empty);
        }

        if (node is not JsonObject root)
        {
            return (string.Empty, string.Empty);
        }

        var action = root["action"]?.GetValue<string>() ?? string.Empty;
        var args = new StringBuilder();

        void Add(string name, JsonNode? value)
        {
            if (value is null || name.Length == 0 || name.Equals("action", StringComparison.OrdinalIgnoreCase)
                || name.Equals("payload", StringComparison.OrdinalIgnoreCase)
                || name.Equals("type", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var text = value.GetValueKind() switch
            {
                JsonValueKind.True => "1",
                JsonValueKind.False => "0",
                JsonValueKind.String => value.GetValue<string>(),
                JsonValueKind.Number => value.ToJsonString(),
                _ => null
            };

            if (text is null)
            {
                return;
            }

            args.Append('&').Append(Uri.EscapeDataString(name)).Append('=').Append(Uri.EscapeDataString(text));
        }

        foreach (var pair in root)
        {
            if (pair.Value is JsonObject nested && pair.Key.Equals("payload", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var inner in nested)
                {
                    Add(inner.Key, inner.Value);
                }

                continue;
            }

            Add(pair.Key, pair.Value);
        }

        return (action, args.ToString());
    }

    // ── сигналы для живого монитора схемы ──────────────────────────────────
    private MiniResponse Signals(string query)
    {
        var host = ResolveHost(query, out _);
        if (host.Length == 0)
        {
            return NoHost();
        }

        lock (_signalsGate)
        {
            if (_signalsKey == host && DateTime.UtcNow - _signalsAt < SignalsCache && _signalsBody.Length > 0)
            {
                return MiniResponse.Json(_signalsBody);
            }
        }

        try
        {
            var raw = Fetch(host, "/api/signals");
            var body = "{\"ok\":true,\"host\":\"" + Esc(host) + "\",\"at\":" +
                       DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + ",\"signals\":" + SafeObject(raw) + "}";

            lock (_signalsGate)
            {
                _signalsKey = host;
                _signalsBody = body;
                _signalsAt = DateTime.UtcNow;
            }

            _errorHost = string.Empty;
            return MiniResponse.Json(body);
        }
        catch (Exception ex)
        {
            return Failure(host, ex);
        }
    }

    // ── сеть ───────────────────────────────────────────────────────────────
    /// <summary>GET к плате: один запрос за раз, короткий таймаут, тело — UTF-8 как есть.</summary>
    private string Fetch(string host, string path)
    {
        lock (_ioGate)
        {
            return FetchOnce(host, path);
        }
    }

    private static string FetchOnce(string host, string path)
    {
        using var response = Http.GetAsync("http://" + host + path).GetAwaiter().GetResult();
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException("плата ответила " + (int)response.StatusCode);
        }

        var bytes = response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
        return Encoding.UTF8.GetString(bytes);
    }

    private MiniResponse Failure(string host, Exception ex)
    {
        // Журнал — только на смену состояния: иначе опрос монитора забивает лог.
        if (_errorHost != host)
        {
            _errorHost = host;
            _log("плата " + host + ": " + ex.Message);
        }

        return MiniResponse.Json(JsonSerializer.Serialize(new
        {
            ok = false,
            host,
            error = "нет связи с платой " + host + ": " + ex.Message
        }, Json));
    }

    private MiniResponse NoHost() =>
        MiniResponse.Json(JsonSerializer.Serialize(new
        {
            ok = false,
            error = "не задан IP платы: укажите его в панели проекта или в поле «Монитор»"
        }, Json));

    // ── разбор JSON платы ──────────────────────────────────────────────────
    private static double? Number(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            ? value.GetDouble()
            : null;

    private static bool Flag(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True;

    private static string Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    /// <summary>JSON с платы вставляем в ответ как есть, но только если это объект.</summary>
    private static string SafeObject(string raw)
    {
        var text = (raw ?? string.Empty).Trim();
        if (!text.StartsWith('{'))
        {
            return "{}";
        }

        try
        {
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.GetRawText();
        }
        catch (JsonException)
        {
            return "{}";
        }
    }

    private static string Esc(string value) =>
        JsonSerializer.Serialize(value).Trim('"');

    /// <summary>Значение параметра строки запроса (?host=…) уже раскодированное.</summary>
    private static string QueryValue(string query, string key)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return string.Empty;
        }

        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = pair.IndexOf('=');
            var name = separator >= 0 ? pair[..separator] : pair;
            if (!name.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var value = separator >= 0 ? pair[(separator + 1)..] : string.Empty;
            try
            {
                return Uri.UnescapeDataString(value.Replace('+', ' ')).Trim();
            }
            catch (UriFormatException)
            {
                return value.Trim();
            }
        }

        return string.Empty;
    }
}
