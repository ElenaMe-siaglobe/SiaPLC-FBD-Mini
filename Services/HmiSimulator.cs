/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using SiaPLC.FbdMini;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Симулятор устройства на ПК: тот же контур, что в прошивке (датчик NTC → гистерезис →
/// нагреватель → тепловая инерция), плюс стенд с виртуальной температурой. Отдаёт панель
/// оператора (web\hmi) и состояние по тому же контракту, что будет у ESP32:
/// GET /api/hmi/state, POST /api/hmi/command {action,payload}.
/// </summary>
public sealed class HmiSimulator : IDisposable
{
    private const double RoomC = 22.0;
    private const double BandC = 1.0;        // половина полосы гистерезиса
    private const double HeatCPerSec = 4.0;  // скорость нагрева на стенде
    private const double CoolTauSec = 45.0;  // постоянная остывания

    private readonly string _root;
    private readonly Func<string> _caseId;
    private readonly Func<string> _projectName;
    private readonly string _wifiSsid;
    private readonly object _gate = new();
    private readonly Timer _timer;

    private DateTime _last = DateTime.UtcNow;
    private double _plant = RoomC;      // температура «объекта» без стенда
    private double _setpoint = 60.0;
    private bool _heater;
    private double _power;
    private bool _benchEnabled;
    private double? _benchTemperature;
    private bool _benchFault;
    // Значения, которые оператор выставил с панели: ключ кубика → число.
    // Без этого кнопка и переключатель на ПК-стенде меняли бы только себя.
    private readonly Dictionary<string, double> _values = new(StringComparer.Ordinal);
    // ПК-стенд диагностической матрицы: те же поля, что отдаёт прошивка MAX7219.
    private readonly JsonObject _matrixProbe = new()
    {
        ["pattern"] = "text",
        ["map"] = "row",
        ["flipColumns"] = false,
        ["flipRows"] = false,
        ["reverseModules"] = false,
        ["brightness"] = 3,
        ["auto"] = false
    };
    // Симуляция на ПК-стенде: холодный старт — всегда боевой режим.
    private bool _sim;

    public HmiSimulator(string root, Func<string> caseId, Func<string> projectName)
    {
        _root = root;
        _caseId = caseId;
        _projectName = projectName;
        _wifiSsid = Secrets.Wifi(root).Ssid;
        _timer = new Timer(_ => Tick(), null, 250, 250);
    }

    public void Dispose() => _timer.Dispose();

    // ── модель ─────────────────────────────────────────────────────────────
    private void Tick()
    {
        lock (_gate)
        {
            var now = DateTime.UtcNow;
            var dt = Math.Clamp((now - _last).TotalSeconds, 0.0, 1.0);
            _last = now;

            var measured = Measure();

            if (!double.IsNaN(measured))
            {
                // Гистерезис: включаем ниже уставки на полосу, выключаем выше.
                if (!_heater && measured < _setpoint - BandC) { _heater = true; }
                else if (_heater && measured > _setpoint + BandC) { _heater = false; }
            }
            else
            {
                _heater = false;
            }

            _power = _heater ? 1.0 : 0.0;

            // Объект живёт сам: греется от нагревателя, остывает к комнате.
            _plant += (_heater ? HeatCPerSec : -(_plant - RoomC) / CoolTauSec) * dt;
            _plant = Math.Clamp(_plant, RoomC, 180.0);
        }
    }

    private double Measure()
    {
        if (_benchFault)
        {
            return double.NaN;
        }

        if (_benchEnabled && _benchTemperature.HasValue)
        {
            return _benchTemperature.Value;
        }

        return _plant;
    }

    // ── HTTP ───────────────────────────────────────────────────────────────
    public MiniResponse? Handle(string method, string path, string query, string body)
    {
        if (path.StartsWith("/hmi/", StringComparison.OrdinalIgnoreCase) || path.Equals("/hmi", StringComparison.OrdinalIgnoreCase))
        {
            return TryStatic(path);
        }

        switch (path)
        {
            case "/api/hmi/state":
                return MiniResponse.Json(StateJson());
            case "/api/hmi/command":
                return Command(method, query, body);
            case "/api/hmi/simulation":
                return Simulation(method, query);
            default:
                return null;
        }
    }

    /// <summary>
    /// Поля для общего /api/state: редактор панели в «живом» режиме читает именно его,
    /// поэтому предпросмотр показывает температуру/уставку/нагрев, а не демо-числа.
    /// </summary>
    public string StateFragmentJson()
    {
        lock (_gate)
        {
            var measured = Measure();
            var temperature = double.IsNaN(measured) ? (double?)null : Math.Round(measured, 1);

            return JsonSerializer.Serialize(new
            {
                sim = _sim,
                temperature,
                setpoint = Math.Round(_setpoint, 1),
                heater = _heater,
                power = Math.Round(_power, 3),
                progress = Math.Round(_power * 100, 1),
                ip = "127.0.0.1",
                wifiText = Secrets.Mask(_wifiSsid),
                bench = new
                {
                    enabled = _benchEnabled,
                    sensors = new[]
                    {
                        new { id = "temp", name = "Температура NTC", unit = "°C", value = temperature, fault = _benchFault }
                    }
                }
            });
        }
    }

    /// <summary>
    /// Симуляция на ПК: тот же контракт, что у платы. GET — состояние, POST — вкл/выкл.
    /// source=ai не требует подтверждений; human подтверждает барьеры на странице.
    /// </summary>
    private MiniResponse Simulation(string method, string query)
    {
        if (method.Equals("POST", StringComparison.OrdinalIgnoreCase))
        {
            var on = QueryValue(query, "on");
            _sim = !(on == "0" || string.Equals(on, "false", StringComparison.OrdinalIgnoreCase)
                || string.Equals(on, "off", StringComparison.OrdinalIgnoreCase));
            SessionLog.System("симуляция ПК: " + (_sim ? "включена" : "выключена"));
        }

        return MiniResponse.Json(JsonSerializer.Serialize(new { ok = true, sim = _sim }));
    }

    private MiniResponse Command(string method, string query, string body)
    {
        if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
        {
            return MiniResponse.Json(405, "{\"ok\":false,\"error\":\"нужен POST\"}");
        }

        try
        {
            var node = JsonNode.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body) as JsonObject ?? new JsonObject();
            var action = node["action"]?.GetValue<string>() ?? QueryValue(query, "action");
            var payload = node["payload"] as JsonObject ?? new JsonObject();
            // Два вида одной команды: пульт присылает строку запроса (так же отвечает
            // плата на ESP32), редактор панели — тело JSON. Принимаем оба.
            var key = RawText(payload["key"]).Trim();
            if (key.Length == 0) { key = QueryValue(query, "key").Trim(); }
            var rawValue = RawText(payload["value"]);
            if (rawValue.Length == 0) { rawValue = RawText(payload["number"]); }
            if (rawValue.Length == 0) { rawValue = QueryValue(query, "value"); }

            lock (_gate)
            {
                switch (action)
                {
                    case "setpoint":
                    case "setpoint.set":
                    {
                        var value = payload["value"]?.GetValue<double>() ?? _setpoint;
                        _setpoint = Math.Clamp(value, 0, 140);
                        break;
                    }

                    case "bench.set":
                        _benchEnabled = payload["enabled"]?.GetValue<bool>() ?? !_benchEnabled;
                        if (!_benchEnabled) { _benchTemperature = null; _benchFault = false; }
                        SessionLog.System("стенд ПК: " + (_benchEnabled ? "включён" : "выключен"));
                        break;

                    case "bench.temperature":
                        _benchTemperature = payload["value"]?.GetValue<double>() ?? _benchTemperature ?? RoomC;
                        SessionLog.System("стенд ПК: виртуальная температура " + _benchTemperature);
                        break;

                    case "bench.fault":
                        _benchFault = payload["enabled"]?.GetValue<bool>() ?? !_benchFault;
                        SessionLog.System("стенд ПК: обрыв датчика " + (_benchFault ? "включён" : "снят"));
                        break;

                    // Общий случай веб-кубика: «поставь значение» и «нажми».
                    // На плате это делает прошивка, на ПК — эта память значений.
                    case "set":
                    case "pulse":
                        if (key.Length > 0)
                        {
                            var number = NumberOf(rawValue, action);
                            // Уставка — живая величина модели, остальные ключи просто копятся.
                            if (key.Equals("setpoint", StringComparison.OrdinalIgnoreCase))
                            {
                                _setpoint = Math.Clamp(number, 0, 140);
                            }
                            else
                            {
                                _values[key] = number;
                            }
                        }
                        break;

                    case "settings.set":
                    {
                        var field = payload["field"] != null ? RawText(payload["field"]).Trim() : QueryValue(query, "field").Trim();
                        if (key == "matrix_probe") SetMatrixProbe(field, rawValue);
                        break;
                    }

                    case "settings.reset":
                        if (key == "matrix_probe") ResetMatrixProbe();
                        break;
                }
            }

            return MiniResponse.Json(StateJson());
        }
        catch (Exception ex)
        {
            return MiniResponse.Json(400, JsonSerializer.Serialize(new { ok = false, error = ex.Message }));
        }
    }

    /// <summary>Текст значения из JSON-узла: строка, число или флаг.</summary>
    private static string RawText(JsonNode? node)
    {
        if (node is not JsonValue value) { return string.Empty; }
        if (value.TryGetValue<string>(out var text)) { return text ?? string.Empty; }
        if (value.TryGetValue<double>(out var number)) { return number.ToString(CultureInfo.InvariantCulture); }
        if (value.TryGetValue<bool>(out var flag)) { return flag ? "1" : "0"; }
        return string.Empty;
    }

    /// <summary>Значение команды числом: «вкл/выкл» — 1/0, «нажал» без числа — 1.</summary>
    private static double NumberOf(string raw, string action)
    {
        var text = (raw ?? string.Empty).Trim().ToLowerInvariant();
        if (text.Length == 0) { return action == "pulse" ? 1.0 : 0.0; }
        if (text is "true" or "on" or "да" or "1") { return 1.0; }
        if (text is "false" or "off" or "нет" or "0") { return 0.0; }
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : 0.0;
    }

    private void SetMatrixProbe(string field, string raw)
    {
        if (field == "next")
        {
            var variant = (ProbeBit("map") == "column" ? 8 : 0) |
                          (ProbeBool("flipColumns") ? 1 : 0) |
                          (ProbeBool("flipRows") ? 2 : 0) |
                          (ProbeBool("reverseModules") ? 4 : 0);
            variant = (variant + 1) & 15;
            _matrixProbe["map"] = (variant & 8) == 0 ? "row" : "column";
            _matrixProbe["flipColumns"] = (variant & 1) != 0;
            _matrixProbe["flipRows"] = (variant & 2) != 0;
            _matrixProbe["reverseModules"] = (variant & 4) != 0;
            return;
        }
        if (field == "reset")
        {
            ResetMatrixProbe();
            return;
        }
        if (field == "map")
        {
            if (raw is "row" or "column") _matrixProbe["map"] = raw;
            return;
        }
        if (field == "pattern")
        {
            var valid = new[] { "text", "dot", "outline", "rows", "columns", "diagonal", "modules", "checker", "walk" };
            if (valid.Contains(raw)) _matrixProbe["pattern"] = raw;
            return;
        }
        if (field == "brightness" && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var level))
        {
            _matrixProbe["brightness"] = Math.Clamp(level, 0, 15);
            return;
        }
        if (field is "flipColumns" or "flipRows" or "reverseModules" or "auto")
        {
            _matrixProbe[field] = raw is "1" or "true" or "on" or "yes";
        }
    }

    private void ResetMatrixProbe()
    {
        _matrixProbe["pattern"] = "text";
        _matrixProbe["map"] = "row";
        _matrixProbe["flipColumns"] = false;
        _matrixProbe["flipRows"] = false;
        _matrixProbe["reverseModules"] = false;
        _matrixProbe["brightness"] = 3;
        _matrixProbe["auto"] = false;
    }

    private string ProbeBit(string field) => _matrixProbe[field]?.GetValue<string>() ?? string.Empty;
    private bool ProbeBool(string field) => _matrixProbe[field]?.GetValue<bool>() ?? false;

    private string StateJson()
    {
        lock (_gate)
        {
            var measured = Measure();
            var temperature = double.IsNaN(measured) ? (double?)null : Math.Round(measured, 1);

            var payload = new
            {
                ok = true,
                sim = _sim,
                project = _projectName(),
                temperature,
                setpoint = Math.Round(_setpoint, 1),
                heater = _heater,
                power = Math.Round(_power, 3),
                wifi = new
                {
                    ssid = Secrets.Mask(_wifiSsid),
                    configured = !string.IsNullOrWhiteSpace(_wifiSsid),
                    connected = true,
                    ip = "127.0.0.1"
                },
                bench = new
                {
                    enabled = _benchEnabled,
                    sensors = new[]
                    {
                        new
                        {
                            id = "temp",
                            name = "Температура NTC",
                            unit = "°C",
                            value = temperature,
                            fault = _benchFault
                        }
                    }
                }
            };

            return MergeValues(payload);
        }
    }

    /// <summary>
    /// Добавляет к состоянию значения, выставленные с панели: панель читает их
    /// по тому же ключу, что указан в «Источнике»/«Цели» кубика.
    /// </summary>
    private string MergeValues(object payload)
    {
        var node = JsonSerializer.SerializeToNode(payload) as JsonObject ?? new JsonObject();
        foreach (var pair in _values)
        {
            if (!node.ContainsKey(pair.Key)) { node[pair.Key] = pair.Value; }
        }
        node["matrix_probe"] = _matrixProbe.DeepClone();
        node["matrix_time"] = "16 декабря";
        node["wifi_ip"] = "127.0.0.1";
        node["wifi_connected"] = true;
        node["ntp_synced"] = true;
        node["ntp_server"] = "pool.ntp.org";
        return node.ToJsonString();
    }

    /// <summary>
    /// Статика пульта: страница (web\hmi), panel.json проекта и файлы виджетов
    /// (WidgetCatalog.Root: Standards\widgets или фактический Стандарт\widgets). Те же файлы потом уезжают в LittleFS устройства,
    /// поэтому путь у них одинаковый: /hmi/panel.json, /hmi/widgets/&lt;id&gt;/widget.html.
    /// </summary>
    private MiniResponse? TryStatic(string path)
    {
        var relative = path.Equals("/hmi", StringComparison.OrdinalIgnoreCase) || path.Equals("/hmi/", StringComparison.OrdinalIgnoreCase)
            ? "index.html"
            : path["/hmi/".Length..];

        if (relative.Contains("..", StringComparison.Ordinal))
        {
            return null;
        }

        string file;
        if (relative.Equals("panel.json", StringComparison.OrdinalIgnoreCase))
        {
            file = Path.Combine(_root, "Projects", _caseId(), "panel.json");
        }
        else if (relative.Equals("screen-presets.json", StringComparison.OrdinalIgnoreCase))
        {
            // Справочник экранов — общий для редактора и пульта; на плате он
            // лежит рядом со страницей (firmware\data\screen-presets.json).
            file = Path.Combine(_root, "Standards", "screen_presets.json");
        }
        else if (relative.StartsWith("widgets/", StringComparison.OrdinalIgnoreCase))
        {
            var tail = relative["widgets/".Length..].Replace('/', Path.DirectorySeparatorChar);
            var cut = tail.IndexOf(Path.DirectorySeparatorChar);
            file = cut <= 0 ? string.Empty : (WidgetCatalog.FindFile(_root, tail[..cut], tail[(cut + 1)..]) ?? string.Empty);
        }
        else if (relative.Equals("i18n.js", StringComparison.OrdinalIgnoreCase)
            || relative.StartsWith("lang/", StringComparison.OrdinalIgnoreCase)
            || relative.StartsWith("flags/", StringComparison.OrdinalIgnoreCase))
        {
            file = Path.Combine(_root, "web", relative.Replace('/', Path.DirectorySeparatorChar));
        }
        else
        {
            file = Path.Combine(_root, "web", "hmi", relative.Replace('/', Path.DirectorySeparatorChar));
        }

        if (!File.Exists(file))
        {
            return null;
        }

        // Тема должна быть в HTML ещё до первой отрисовки. panel.json читаем
        // только здесь, на отдаче страницы, а не после загрузки скриптов.
        if (relative.Equals("index.html", StringComparison.OrdinalIgnoreCase))
        {
            var panelFile = Path.Combine(_root, "Projects", _caseId(), "panel.json");
            var html = File.ReadAllText(file, System.Text.Encoding.UTF8)
                .Replace("{{HMI_DEFAULT_THEME}}", HmiThemeDefaults.InitialTheme(panelFile));
            return MiniResponse.File("text/html; charset=utf-8", System.Text.Encoding.UTF8.GetBytes(html));
        }

        var type = Path.GetExtension(file).ToLowerInvariant() switch
        {
            ".html" => "text/html; charset=utf-8",
            ".css" => "text/css; charset=utf-8",
            ".js" => "text/javascript; charset=utf-8",
            ".json" => "application/json; charset=utf-8",
            ".png" => "image/png",
            ".svg" => "image/svg+xml",
            _ => "application/octet-stream"
        };

        return MiniResponse.File(type, File.ReadAllBytes(file));
    }

    private static string QueryValue(string query, string name)
    {
        if (string.IsNullOrEmpty(query))
        {
            return string.Empty;
        }

        foreach (var pair in query.Split('&'))
        {
            var index = pair.IndexOf('=');
            if (index <= 0)
            {
                continue;
            }

            if (pair[..index].Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return Uri.UnescapeDataString(pair[(index + 1)..]);
            }
        }

        return string.Empty;
    }
}
