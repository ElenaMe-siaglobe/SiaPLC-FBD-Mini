/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Linq;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Локальный HTTP API на новом порту (AppConfig.ApiPort). Пока отдаёт состояние
/// и текущую схему — этого достаточно, чтобы снаружи проверять, что программа жива
/// и какой проект открыт. Сборка и serial добавятся на следующем этапе.
/// </summary>
public sealed class ApiService : IDisposable
{
    /// <summary>
    /// Дополнительные поля состояния: симулятор устройства на ПК (температура, уставка,
    /// нагрев, мощность, стенд). Редактор панели читает их в «живом» предпросмотре.
    /// </summary>
    public Func<string?>? ExtraState { get; set; }

    /// <summary>Живое состояние Serial-монитора для /api/state: open, port, baud, state.</summary>
    public Func<object?>? SerialState { get; set; }

    /// <summary>
    /// Показ окна по просьбе второй копии (<c>POST /api/window</c>). Вызывается
    /// в нити API, окно поднимает сама программа на своей нити.
    /// </summary>
    public Action? ShowWindow { get; set; }

    /// <summary>Открыть диспетчер проектов по запросу снаружи (POST /api/projects).</summary>
    public Action? ShowProjects { get; set; }

    /// <summary>Закрыть диспетчер и показать схему (вторая копия без аргументов).</summary>
    public Action? ShowScheme { get; set; }

    /// <summary>Открыть схему проекта по запросу снаружи (POST /api/open?path=...).</summary>
    public Action<string>? OpenProject { get; set; }

    private readonly ProjectService _projects;
    private readonly Func<string, string, string, string, MiniResponse?>? _extra;
    private readonly MiniApi _api;

    public ApiService(ProjectService projects, Func<string, string, string, string, MiniResponse?>? extra = null)
    {
        _projects = projects;
        _extra = extra;
        _api = new MiniApi(AppConfig.ApiPort, Handle);
    }

    /// <summary>
    /// Поднять API. Порт занят — не падаем: чаще всего это уже запущенная копия,
    /// а редактор умеет работать и без API. Причина остаётся в журнале.
    /// </summary>
    public bool Start()
    {
        try
        {
            _api.Start();
            SessionLog.System("API новой сборки: http://127.0.0.1:" + AppConfig.ApiPort + "/");
            return true;
        }
        catch (SocketException ex)
        {
            Log.Write("API: порт " + AppConfig.ApiPort + " занят, API не поднят — " + ex.Message);
            SessionLog.System("API не поднят: порт " + AppConfig.ApiPort + " уже занят");
            _api.Dispose();
            return false;
        }
    }

    private MiniResponse Handle(string method, string path, string query, string body)
    {
        // Сначала свои маршруты схемы (панель проекта, пульт, плата), потом обычные методы.
        var extra = _extra?.Invoke(method, path, query, body);
        if (extra is not null)
        {
            return extra;
        }

        switch (path)
        {
            case "/api/state":
                return MiniResponse.Json(StateJson());

            case "/api/scheme":
                return MiniResponse.Json(_projects.CurrentSchemeJson());

            // Проверка схемы без прошивки: те же шаги, что у сборки до компилятора.
            // Нужна приёмке и автоматике: «валидатор пропускает» видно без PlatformIO.
            case "/api/scheme/check":
            {
                var currentPath = _projects.CurrentProjectPath;
                var projectDir = string.IsNullOrWhiteSpace(currentPath) ? null : Path.GetDirectoryName(currentPath);
                var check = FbdComposer.Check(_projects.CurrentSchemeJson(), AppContext.BaseDirectory, projectDir);
                return MiniResponse.Json(JsonSerializer.Serialize(new
                {
                    ok = check.Ok,
                    message = check.Message,
                    blocks = check.Blocks,
                    wires = check.Wires
                }));
            }

            case "/api/ports":
            {
                try
                {
                    var ports = new SerialPortDiscovery().Discover().Select(port => port.PortName).ToList();
                    return MiniResponse.Json(JsonSerializer.Serialize(new { ok = true, ports }));
                }
                catch (Exception ex)
                {
                    return MiniResponse.Json(JsonSerializer.Serialize(new { ok = false, ports = Array.Empty<string>(), error = ex.Message }));
                }
            }

            case "/api/ping":
                return MiniResponse.Json("{\"ok\":true,\"app\":\"" + AppConfig.ProgramName + "\"}");

            // Палитра блоков — то же, что видит редактор: по ней проверяют паспорта
            // и наполнение полей-выборов (например, список экранов устройства).
            case "/api/palette":
                return MiniResponse.Json(JsonSerializer.Serialize(new
                {
                    ok = true,
                    blocks = PaletteService.Load(AppContext.BaseDirectory)
                }));

            // Вторая копия просит показать окно первой (директива 6, пункт 4).
            case "/api/window":
                ShowWindow?.Invoke();
                return MiniResponse.Json("{\"ok\":true}");

            // Вторая копия без аргументов: закрыть диспетчер, показать схему.
            case "/api/show-scheme":
                ShowScheme?.Invoke();
                return MiniResponse.Json("{\"ok\":true}");

            // Открыть диспетчер проектов (кнопка из SiaPLC-AiStudio).
            case "/api/projects":
                ShowProjects?.Invoke();
                return MiniResponse.Json("{\"ok\":true}");

            // Открыть схему проекта (кнопка «Схема FBD» из SiaPLC-AiStudio).
            case "/api/open":
            {
                var schemePath = QueryValue(query, "path");
                if (string.IsNullOrWhiteSpace(schemePath) || !File.Exists(schemePath))
                {
                    return MiniResponse.Json(404, "{\"ok\":false,\"error\":\"схема не найдена\"}");
                }

                OpenProject?.Invoke(schemePath);
                return MiniResponse.Json("{\"ok\":true}");
            }

            default:
                return MiniResponse.Json(404, "{\"ok\":false,\"error\":\"нет такого метода\"}");
        }
    }

    private string StateJson()
    {
        var scheme = _projects.CurrentSchemeJson();
        var blocks = 0;
        var wires = 0;
        try
        {
            using var doc = JsonDocument.Parse(scheme);
            if (doc.RootElement.TryGetProperty("blocks", out var blocksElement) && blocksElement.ValueKind == JsonValueKind.Array)
            {
                blocks = blocksElement.GetArrayLength();
            }

            if (doc.RootElement.TryGetProperty("wires", out var wiresElement) && wiresElement.ValueKind == JsonValueKind.Array)
            {
                wires = wiresElement.GetArrayLength();
            }
        }
        catch (Exception ex)
        {
            SessionLog.System("API state: " + ex.Message);
        }

        return JsonSerializer.Serialize(BuildState(blocks, wires));
    }

    /// <summary>
    /// Состояние программы. Если задан <see cref="ExtraState"/> (симулятор устройства),
    /// его поля подмешиваются в тот же JSON — редактор панели читает их в «живом» режиме.
    /// </summary>
    private Dictionary<string, object?> BuildState(int blocks, int wires)
    {
        var state = new Dictionary<string, object?>
        {
            ["ok"] = true,
            ["app"] = AppConfig.ProgramName,
            ["version"] = AppConfig.Version,
            ["theme"] = ThemeManager.Current.Id,
            ["themes"] = ThemeManager.Themes.Select(t => t.Id).ToList(),
            ["api"] = "http://127.0.0.1:" + AppConfig.ApiPort + "/",
            ["user"] = new
            {
                name = UserProfile.LoadName(AppContext.BaseDirectory)
            },
            ["scheme"] = new
            {
                blocks,
                wires,
                path = _projects.CurrentProjectPath ?? string.Empty,
                readOnly = _projects.IsCurrentReadOnly
            },
            ["serial"] = SerialState?.Invoke() ?? new
            {
                open = false,
                port = (string?)null,
                baud = SerialSettingsStore.DefaultBaud,
                state = "idle"
            },
            ["firmware"] = System.IO.Path.Combine(AppContext.BaseDirectory, "firmware")
        };

        try
        {
            var extra = ExtraState?.Invoke();
            if (!string.IsNullOrWhiteSpace(extra))
            {
                using var doc = JsonDocument.Parse(extra);
                foreach (var property in doc.RootElement.EnumerateObject())
                {
                    state[property.Name] = JsonSerializer.Deserialize<object?>(property.Value.GetRawText());
                }
            }
        }
        catch (Exception ex)
        {
            SessionLog.System("API state (симулятор): " + ex.Message);
        }

        return state;
    }

    private static string QueryValue(string query, string key)
    {
        foreach (var part in (query ?? string.Empty).Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = part.IndexOf('=');
            var name = equals >= 0 ? part[..equals] : part;
            if (!name.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var value = equals >= 0 ? part[(equals + 1)..] : string.Empty;
            return Uri.UnescapeDataString(value.Replace('+', ' '));
        }

        return string.Empty;
    }

    public void Dispose() => _api.Dispose();
}
