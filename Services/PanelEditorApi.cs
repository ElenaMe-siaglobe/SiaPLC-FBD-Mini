/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.Text.Json;
using System.Text.Json.Nodes;
using SiaPLC.FbdMini.Services;

namespace SiaPLC.FbdMini;

/// <summary>
/// Данные панели для самой схемы: сколько виджетов ссылается на каждый веб-кубик,
/// сведения о панели проекта (&lt;папка программы&gt;\Projects\&lt;id&gt;\panel.json).
/// Сам редактор панели — отдельная программа SiaPLC-HMI-Mini: у неё свой выпуск,
/// и второй такой же внутри редактора схем не нужен.
/// </summary>
public sealed class PanelEditorApi
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>Файлы программы пишутся в UTF-8 без BOM: так их читают и сборка, и плата.</summary>
    private static readonly System.Text.UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Ошибка API одним ответом: код и понятная причина.</summary>
    private static MiniResponse Error(int status, string message) =>
        MiniResponse.Json(status, JsonSerializer.Serialize(new { ok = false, error = message }, JsonOptions));

    private readonly string _root;
    private readonly string _projectsDir;
    private readonly Func<string> _activeProjectId;
    private readonly Action<string> _log;

    public PanelEditorApi(string root, string projectsDir, Func<string> activeProjectId, Action<string> log)
    {
        _root = root;
        _projectsDir = projectsDir;
        _activeProjectId = activeProjectId;
        _log = log;
    }

    /// <summary>GET|POST /api/panel-editor и GET /api/panel-editor/info; null — маршрут не наш.</summary>
    public MiniResponse? Handle(string method, string path, string query, string body)
    {
        var isPanel = path.Equals("/api/panel-editor", StringComparison.OrdinalIgnoreCase);
        var isInfo = path.Equals("/api/panel-editor/info", StringComparison.OrdinalIgnoreCase);
        var isWebCube = path.Equals("/api/panel-editor/web-cube", StringComparison.OrdinalIgnoreCase);
        var isLinks = path.Equals("/api/panel-editor/links", StringComparison.OrdinalIgnoreCase);
        if (!isPanel && !isInfo && !isWebCube && !isLinks)
        {
            return null;
        }

        if (method is not ("GET" or "POST" or "PUT"))
        {
            return Error(405, "Нужен GET или POST");
        }

        var caseId = QueryValue(query, "case");
        if (caseId.Length == 0 && method == "GET")
        {
            // Чтение без ?case= — активный проект; запись без case проект не угадывает.
            caseId = _activeProjectId();
        }

        var directory = FindProjectDirectory(caseId);
        if (directory is null)
        {
            return Error(404, "проект не найден: " + (caseId.Length == 0 ? "не указан" : caseId));
        }

        var projectPath = Path.GetFullPath(directory);
        var projectId = Path.GetFileName(projectPath);
        var file = Path.Combine(projectPath, "panel.json");
        var isSystemExample = SystemExamples.IsSystemPath(_projectsDir, projectPath);
        var relative = Path.Combine("Projects", projectId, "panel.json");
        // Папка проекта и файл схемы — для info-ответа редактору: пути всегда реальные
        // для этого case, редактор показывает их в заголовке и в подсказках.
        var schemePath = Path.Combine(projectPath, "scheme.json");

        if (isWebCube)
        {
            if (isSystemExample)
            {
                return Error(403, SystemExamples.ReadOnlyMessage);
            }

            return CreateWebCube(method, schemePath, body);
        }

        if (isLinks)
        {
            return PanelLinks(file);
        }

        if (isInfo)
        {
            var exists = File.Exists(file);
            return MiniResponse.Json(JsonSerializer.Serialize(new
            {
                ok = true,
                caseId = projectId,
                name = projectId,
                device = "ESP32-S3",
                file,
                relative,
                projectPath,
                schemePath,
                exists,
                webCubes = WebCubes(schemePath),
                savedAt = exists ? File.GetLastWriteTime(file).ToString("HH:mm:ss") : string.Empty
            }, JsonOptions));
        }

        if (isSystemExample && method != "GET")
        {
            return Error(403, SystemExamples.ReadOnlyMessage);
        }

        if (method == "GET")
        {
            if (!File.Exists(file))
            {
                if (isSystemExample)
                {
                    // Даже чтение отсутствующей панели раньше создавало файл. Канон не трогаем.
                    return Error(404, "У учебного примера нет panel.json; создайте свою копию для работы с панелью.");
                }

                // Панели ещё нет: кладём пустую по образцу Projects\blink\panel.json и отдаём её же.
                var empty = BuildEmptyPanel(projectId, schemePath);
                Directory.CreateDirectory(directory);
                File.WriteAllText(file, empty, Utf8NoBom);
                _log("панель проекта создана: " + file);
                return MiniResponse.Json(empty);
            }

            return MiniResponse.File("application/json; charset=utf-8", File.ReadAllBytes(file));
        }

        try
        {
            if (JsonNode.Parse(body) is not JsonObject)
            {
                return Error(400, "Ожидается JSON-объект панели");
            }

            // Пишем через .tmp: недописанный файл не затрёт рабочую панель, прежняя уходит в .bak.
            if (File.Exists(file))
            {
                File.Copy(file, file + ".bak", overwrite: true);
            }

            var temp = file + ".tmp";
            File.WriteAllText(temp, body, Utf8NoBom);
            File.Move(temp, file, overwrite: true);
            _log("панель сохранена: " + file);
            return MiniResponse.Json(JsonSerializer.Serialize(new
            {
                ok = true,
                file,
                relative,
                savedAt = DateTime.Now.ToString("HH:mm:ss")
            }, JsonOptions));
        }
        catch (JsonException ex)
        {
            return Error(400, "Некорректный JSON панели: " + ex.Message);
        }
        catch (Exception ex)
        {
            _log("API panel-editor: " + ex.Message);
            return Error(500, "Не удалось сохранить панель: " + ex.Message);
        }
    }

    /// <summary>
    /// Обратный счётчик для редактора схемы: сколько виджетов панели ссылается на каждый
    /// веб-кубик. Связь живёт в панели, поэтому схема спрашивает панель, а не наоборот.
    /// </summary>
    private MiniResponse PanelLinks(string panelFile) => MiniResponse.Json(BuildLinksJson(panelFile));

    /// <summary>
    /// JSON связей для моста WebView2: страница схемы живёт на виртуальном хосте,
    /// где /api/* отдан файлам, поэтому цифру она просит сообщением, а не fetch.
    /// </summary>
    public string? LinksJson(string caseId)
    {
        var name = (caseId ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            name = _activeProjectId();
        }

        var directory = FindProjectDirectory(name);
        return directory is null ? null : BuildLinksJson(Path.Combine(directory, "panel.json"));
    }

    private string BuildLinksJson(string panelFile)
    {
        if (!File.Exists(panelFile))
        {
            return "{\"ok\":true,\"counts\":{},\"widgets\":[]}";
        }

        try
        {
            if (JsonNode.Parse(File.ReadAllText(panelFile)) is not JsonObject panel)
            {
                return "{\"ok\":false,\"error\":\"panel.json не разобран\"}";
            }

            var counts = new JsonObject();
            var widgets = new JsonArray();

            void Visit(JsonArray? list, string pageName, string? pageId)
            {
                if (list is null)
                {
                    return;
                }

                foreach (var item in list.OfType<JsonObject>())
                {
                    var props = item["props"] as JsonObject;
                    var targetKey = props?["targetKey"]?.GetValue<string>()?.Trim() ?? string.Empty;
                    var bind = props?["bind"]?.GetValue<string>()?.Trim() ?? string.Empty;
                    var key = targetKey.Length > 0 ? targetKey : bind;
                    if (key.Length == 0)
                    {
                        continue;
                    }

                    var current = counts[key]?.GetValue<int>() ?? 0;
                    counts[key] = current + 1;

                    widgets.Add(new JsonObject
                    {
                        ["id"] = item["id"]?.GetValue<string>() ?? string.Empty,
                        ["type"] = item["type"]?.GetValue<string>() ?? string.Empty,
                        ["name"] = WidgetName(item),
                        ["key"] = key,
                        ["bind"] = bind,
                        ["targetKey"] = targetKey,
                        ["page"] = pageName,
                        ["pageId"] = pageId
                    });
                }
            }

            if (panel["pages"] is JsonObject pages)
            {
                foreach (var page in pages)
                {
                    if (page.Value is not JsonObject pageObject)
                    {
                        continue;
                    }

                    var pageId = pageObject["id"]?.GetValue<string>() ?? page.Key;
                    var pageName = pageObject["name"]?.GetValue<string>() ?? pageId;
                    Visit(pageObject["widgets"] as JsonArray, pageName, pageId);
                }
            }

            Visit(panel["sharedWidgets"] as JsonArray, "общие", null);

            return JsonSerializer.Serialize(new
            {
                ok = true,
                counts,
                widgets
            }, JsonOptions);
        }
        catch (Exception ex)
        {
            _log("API panel-editor: связи панели не прочитаны — " + ex.Message);
            return "{\"ok\":false,\"error\":" + JsonSerializer.Serialize("Не удалось прочитать связи: " + ex.Message, JsonOptions) + "}";
        }
    }

    /// <summary>
    /// Имя виджета для подсказки на карточке: то же правило, что в обзоре связей
    /// редактора панели, — title, затем label, затем text, иначе тип виджета.
    /// </summary>
    private static string WidgetName(JsonObject widget)
    {
        var props = widget["props"] as JsonObject;
        foreach (var field in new[] { "title", "label", "text" })
        {
            if (props?[field] is JsonValue value && value.TryGetValue<string>(out var text))
            {
                var trimmed = text.Trim();
                if (trimmed.Length > 0)
                {
                    return trimmed;
                }
            }
        }

        return widget["type"]?.GetValue<string>() ?? string.Empty;
    }

    /// <summary>
    /// Быстрое создание веб-кубика из редактора панели: добавляет блок в scheme.json,
    /// чтобы его сразу можно было выбрать в «Связи со схемой».
    /// </summary>
    private MiniResponse CreateWebCube(string method, string schemePath, string body)
    {
        if (method != "POST")
        {
            return Error(405, "Нужен POST");
        }

        if (!File.Exists(schemePath))
        {
            return Error(404, "scheme.json не найден");
        }

        JsonObject? payload;
        try
        {
            payload = JsonNode.Parse(body) as JsonObject;
        }
        catch (JsonException)
        {
            return Error(400, "Некорректный JSON");
        }
        if (payload is null)
        {
            return Error(400, "Ожидается JSON-объект");
        }

        var passportId = payload["passport"]?.GetValue<string>()?.Trim() ?? string.Empty;
        if (!passportId.StartsWith("hmi.web_", StringComparison.OrdinalIgnoreCase))
        {
            return Error(400, "Нужен веб-кубик hmi.web_*");
        }

        var passport = ReadPassport(passportId);
        if (passport is null)
        {
            return Error(404, "Паспорт не найден: " + passportId);
        }

        try
        {
            if (JsonNode.Parse(File.ReadAllText(schemePath)) is not JsonObject scheme)
            {
                return Error(500, "scheme.json не разобран");
            }

            if (scheme["blocks"] is not JsonArray blocks)
            {
                blocks = new JsonArray();
                scheme["blocks"] = blocks;
            }

            var usedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var block in blocks.OfType<JsonObject>())
            {
                var existingKey = (block["params"] as JsonObject)?["key"]?.GetValue<string>()?.Trim();
                if (!string.IsNullOrWhiteSpace(existingKey))
                {
                    usedKeys.Add(existingKey);
                }

                var existingId = block["id"]?.GetValue<string>()?.Trim();
                if (!string.IsNullOrWhiteSpace(existingId))
                {
                    usedIds.Add(existingId);
                }
            }

            var requested = payload["key"]?.GetValue<string>()?.Trim() ?? string.Empty;
            var baseKey = SanitizeKey(string.IsNullOrWhiteSpace(requested)
                ? PassportDefaultKey(passport)
                : requested);
            var key = baseKey;
            var n = 2;
            while (usedKeys.Contains(key))
            {
                key = baseKey + "_" + n;
                n++;
            }

            var baseId = "web_" + key;
            var id = baseId;
            n = 2;
            while (usedIds.Contains(id))
            {
                id = baseId + "_" + n;
                n++;
            }

            blocks.Add(new JsonObject
            {
                ["id"] = id,
                ["passport"] = passportId,
                ["params"] = new JsonObject { ["key"] = key }
            });

            File.Copy(schemePath, schemePath + ".bak", overwrite: true);
            File.WriteAllText(
                schemePath,
                scheme.ToJsonString(new JsonSerializerOptions { WriteIndented = true }),
                Utf8NoBom);
            _log("панель: создан веб-кубик " + passportId + " · " + key + " в scheme.json");

            return MiniResponse.Json(JsonSerializer.Serialize(new
            {
                ok = true,
                key,
                blockId = id,
                passport = passportId
            }, JsonOptions));
        }
        catch (Exception ex)
        {
            _log("API panel-editor: веб-кубик не создан — " + ex.Message);
            return Error(500, "Не удалось создать кубик: " + ex.Message);
        }
    }

    private static string PassportDefaultKey(JsonObject passport) =>
        passport["parameters"]?["key"]?["default"]?.GetValue<string>()?.Trim() ?? "web";

    private static string SanitizeKey(string value)
    {
        var clean = new string(value
            .Where(c => char.IsLetterOrDigit(c) || c is '_' or '-')
            .ToArray())
            .Trim('_', '-');
        return clean.Length == 0 ? "web" : clean;
    }

    /// <summary>
    /// Веб-кубики схемы для редактора панели: ключ, тип, совместимость и действия.
    /// Связь хранится в виджете панели, поэтому здесь только справочник для выпадающих списков.
    /// </summary>
    private List<object> WebCubes(string schemePath)
    {
        var result = new List<object>();
        if (!File.Exists(schemePath))
        {
            return result;
        }

        try
        {
            if (JsonNode.Parse(File.ReadAllText(schemePath)) is not JsonObject scheme ||
                scheme["blocks"] is not JsonArray blocks)
            {
                return result;
            }

            foreach (var node in blocks.OfType<JsonObject>())
            {
                var passportId = node["passport"]?.GetValue<string>() ?? string.Empty;
                var passport = ReadPassport(passportId);
                var hasBinding = passport?["binding"] is JsonObject;
                var widget = passport?["widget"]?.GetValue<string>() ?? string.Empty;
                // Веб-кубики и блоки со своим виджетом (например, WiFi STA/AP) —
                // все они участвуют в связях панели по ключу.
                if (!passportId.StartsWith("hmi.web_", StringComparison.OrdinalIgnoreCase)
                    && !(hasBinding && widget.Length > 0))
                {
                    continue;
                }

                var key = (node["params"] as JsonObject)?["key"]?.GetValue<string>()?.Trim() ?? string.Empty;
                if (key.Length == 0
                    && passport?["parameters"]?["key"]?["default"]?.GetValue<string>() is { Length: > 0 } fallback)
                {
                    key = fallback.Trim();
                }
                if (key.Length == 0)
                {
                    key = node["id"]?.GetValue<string>() ?? string.Empty;
                }
                if (key.Length == 0)
                {
                    continue;
                }

                var binding = passport?["binding"] as JsonObject;
                var role = binding?["role"]?.GetValue<string>() ?? DefaultWebRole(passportId);
                var kind = binding?["kind"]?.GetValue<string>() ?? DefaultWebKind(passportId);
                var valueType = binding?["valueType"]?.GetValue<string>() ?? DefaultWebValueType(passportId);
                var actions = new List<string>();
                if (binding?["actions"] is JsonArray actionArray)
                {
                    foreach (var action in actionArray)
                    {
                        if (action is not null)
                        {
                            actions.Add(action.GetValue<string>());
                        }
                    }
                }
                if (actions.Count == 0)
                {
                    actions.AddRange(DefaultWebActions(passportId));
                }

                result.Add(new
                {
                    key,
                    blockId = node["id"]?.GetValue<string>() ?? string.Empty,
                    passport = passportId,
                    // Имя экземпляра: человек пишет «Веб-часы», а тип остаётся «Веб-табло».
                    title = (node["params"] as JsonObject)?["title"]?.GetValue<string>()?.Trim() ?? string.Empty,
                    name = passport?["name"]?.GetValue<string>() ?? passportId,
                    purpose = passport?["purpose"]?.GetValue<string>() ?? string.Empty,
                    role,
                    kind,
                    valueType,
                    actions,
                    defaultAction = actions.Count > 0 ? actions[0] : string.Empty,
                    widget = passport?["widget"]?.GetValue<string>() ?? string.Empty
                });
            }
        }
        catch (Exception ex)
        {
            _log("API panel-editor: веб-кубики не прочитаны — " + ex.Message);
        }

        return result;
    }

    private JsonObject? ReadPassport(string id)
    {
        try
        {
            var path = UserStandart.FindUserPassportFile(_root, id);
            if (path is not null)
            {
                return JsonNode.Parse(File.ReadAllText(path)) as JsonObject;
            }

            // Паспорта разложены по контурам (standard/hardware, standard/logic,
            // Visual, hmi, user), поэтому ищем по всему дереву, а не по
            // прежнему жёсткому пути logic. Последний совпавший файл уважает
            // перекрытие из USER-STANDART.
            string? found = null;
            foreach (var file in UserStandart.PassportFiles(_root))
            {
                if (Path.GetFileName(file).Equals(id + ".json", StringComparison.OrdinalIgnoreCase))
                {
                    found = file;
                }
            }
            return found is not null ? JsonNode.Parse(File.ReadAllText(found)) as JsonObject : null;
        }
        catch
        {
            return null;
        }
    }

    private static string DefaultWebRole(string id) => id switch
    {
        "hmi.web_button" => "input",
        "hmi.web_switch" or "hmi.web_slider" or "hmi.web_number" or "hmi.web_control" => "both",
        _ => "output"
    };

    private static string DefaultWebKind(string id) => id switch
    {
        "hmi.web_display" or "hmi.web_gauge" or "hmi.web_indicator" or "hmi.web_power" => "source",
        _ => "control"
    };

    private static string DefaultWebValueType(string id) => id switch
    {
        "hmi.web_display" or "hmi.web_control" => "any",
        "hmi.web_indicator" => "bool",
        _ => "real"
    };

    private static string[] DefaultWebActions(string id) => id switch
    {
        "hmi.web_button" => new[] { "pulse" },
        "hmi.web_switch" => new[] { "toggle" },
        "hmi.web_slider" or "hmi.web_number" => new[] { "setNumber" },
        "hmi.web_control" => new[] { "toggle", "setNumber" },
        _ => Array.Empty<string>()
    };

    /// <summary>Значение параметра строки запроса (?case=…), уже раскодированное.</summary>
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

    /// <summary>Папка проекта по id (можно с вложенными папками); за пределы Projects\ не выпускаем.</summary>
    private string? FindProjectDirectory(string caseId)
    {
        var name = (caseId ?? string.Empty).Trim().Replace('\\', '/').Trim('/');
        if (name.Length == 0 || name.Contains(".."))
        {
            return null;
        }

        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            var segments = name.Split('/');
            if (segments.Any(segment =>
                    segment.Length == 0 ||
                    segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
            {
                return null;
            }
        }

        var root = Path.GetFullPath(_projectsDir);
        var directory = Path.GetFullPath(Path.Combine(root, name));
        var prefix = root.EndsWith(Path.DirectorySeparatorChar)
            ? root
            : root + Path.DirectorySeparatorChar;
        if (!directory.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return Directory.Exists(directory) ? directory : null;
    }

    /// <summary>Пустая панель по образцу Projects\blink\panel.json: одна страница без виджетов.</summary>
    private string BuildEmptyPanel(string name, string? schemePath)
    {
        // Плата с собственным экраном начинает с готового шаблона под этот экран:
        // настенной панели нужна раскладка 480×480 без прокрутки, а не пустое поле телефона.
        var preset = BoardScreenPreset(schemePath);
        if (!string.IsNullOrWhiteSpace(preset))
        {
            var template = Path.Combine(_root, "Standards", "panel_templates", preset + ".json");
            if (File.Exists(template))
            {
                try
                {
                    if (JsonNode.Parse(File.ReadAllText(template)) is JsonObject panel)
                    {
                        panel.Remove("license");
                        panel.Remove("note");
                        panel["name"] = name;
                        _log("панель проекта создана по шаблону: " + template);
                        return panel.ToJsonString(JsonOptions);
                    }
                }
                catch (Exception ex)
                {
                    _log("панель: шаблон " + template + " не прочитан — " + ex.Message);
                }
            }
        }

        var emptyPanel = new JsonObject
        {
            ["format"] = "sia-panel/2",
            ["name"] = name,
            ["mode"] = string.IsNullOrWhiteSpace(preset) ? "phone" : preset,
            ["settings"] = new JsonObject
            {
                ["grid"] = true,
                ["snap"] = true,
                ["gridSize"] = 10,
                ["editMode"] = true,
                ["autoSave"] = false
            },
            ["activePageId"] = "main",
            ["pageOrder"] = new JsonArray { JsonValue.Create("main") },
            ["pages"] = new JsonObject
            {
                ["main"] = new JsonObject
                {
                    ["id"] = "main",
                    ["name"] = "Пульт",
                    ["widgets"] = new JsonArray()
                }
            },
            ["sharedWidgets"] = new JsonArray(),
            ["selectedId"] = null,
            ["widgets"] = new JsonArray()
        };

        return emptyPanel.ToJsonString(JsonOptions);
    }

    /// <summary>
    /// Экран платы проекта: поле screenPreset в Standards\Boards\boards.json.
    /// Нет схемы, платы или записи — null, панель строится как раньше.
    /// </summary>
    private string? BoardScreenPreset(string? schemePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(schemePath) || !File.Exists(schemePath))
            {
                return null;
            }

            var board = JsonNode.Parse(File.ReadAllText(schemePath))?["board"]?.GetValue<string>()?.Trim();
            if (string.IsNullOrWhiteSpace(board))
            {
                return null;
            }

            var file = Path.Combine(_root, "Standards", "Boards", "boards.json");
            if (!File.Exists(file) || JsonNode.Parse(File.ReadAllText(file))?["boards"] is not JsonArray list)
            {
                return null;
            }

            foreach (var item in list.OfType<JsonObject>())
            {
                if (!string.Equals(item["id"]?.GetValue<string>(), board, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var preset = item["screenPreset"]?.GetValue<string>()?.Trim();
                return string.IsNullOrWhiteSpace(preset) ? null : preset;
            }
        }
        catch (Exception ex)
        {
            _log("панель: экран платы не прочитан — " + ex.Message);
        }

        return null;
    }
}
