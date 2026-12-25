/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Палитра блоков: паспорта из Standards\Passports превращаются в элементы списка
/// (id, имя, иконка, группа, порты, параметры, help). Группировка — по смыслу:
/// визуальные блоки, входы/выходы, датчики, таймеры, математика, остальное — логика.
/// </summary>
public static class PaletteService
{
    public static List<object> Load(string root)
    {
        var loaded = new Dictionary<string, Dictionary<string, object?>>(StringComparer.OrdinalIgnoreCase);
        var files = UserStandart.PassportFiles(root);
        if (files.Count == 0)
        {
            SessionLog.System("паспорта не найдены: " + Path.Combine(root, "Standards", "Passports"));
            return new List<object>();
        }

        foreach (var file in files)
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                var element = doc.RootElement;
                if (!element.TryGetProperty("id", out var idElement))
                {
                    continue;
                }

                var id = idElement.GetString();
                var kind = element.TryGetProperty("kind", out var kindElement) ? kindElement.GetString() : null;
                if (string.IsNullOrWhiteSpace(id) || kind is not ("logic" or "hardware" or "ui"))
                {
                    continue;
                }
                var fromUser = UserStandart.IsUserFile(root, file);
                var visual = UserStandart.IsVisualPassportFile(root, file);
                var contour = ContourOf(id!, fromUser, visual);

                var name = element.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : id;
                var symbol = element.TryGetProperty("symbol", out var symbolElement) ? symbolElement.GetString() : null;
                var shortName = element.TryGetProperty("short", out var shortElement) ? shortElement.GetString() : null;
                var compactWidth = element.TryGetProperty("compactWidth", out var widthElement)
                    && widthElement.TryGetInt32(out var widthValue)
                    && widthValue > 0
                        ? widthValue
                        : 0;
                var category = element.TryGetProperty("category", out var categoryElement)
                    ? categoryElement.GetString()
                    : null;
                // Устаревший паспорт (deprecated) остаётся для старых схем, но в палитру не предлагается.
                var hidden = element.TryGetProperty("deprecated", out var deprecatedElement)
                    && deprecatedElement.ValueKind == JsonValueKind.True;
                var icon = "◈";
                var humanData = default(JsonElement);
                if (element.TryGetProperty("human", out var human))
                {
                    humanData = human.Clone();
                    if (human.TryGetProperty("icon", out var iconElement))
                    {
                        icon = iconElement.GetString() ?? icon;
                    }
                }

                var inputs = ReadArray(element, "inputs");
                var outputs = ReadArray(element, "outputs");
                if (element.TryGetProperty("codegen", out var codegenPorts))
                {
                    if (inputs.GetArrayLength() == 0)
                    {
                        inputs = ReadArray(codegenPorts, "inputs");
                    }

                    if (outputs.GetArrayLength() == 0)
                    {
                        outputs = ReadArray(codegenPorts, "outputs");
                    }
                }

                if (id == "net.wifi" && outputs.GetArrayLength() == 0)
                {
                    outputs = JsonSerializer.SerializeToElement(new[]
                    {
                        new { id = "staConnected", type = "bool" },
                        new { id = "apActive", type = "bool" },
                        new { id = "ip", type = "string" }
                    });
                }

                var parameters = element.TryGetProperty("parameters", out var parametersElement)
                    ? parametersElement.Clone()
                    : default;

                // Список экранов — данные, а не паспорт: поле с source=screen-presets
                // наполняется здесь из Standards\screen_presets.json.
                parameters = FillScreenPresets(parameters, root);
                // Подписи полей и вариантов выбора тоже показываем на языке
                // интерфейса, а не только имя блока и его справку.
                parameters = LocalizeParameters(parameters);

                // Языковой пакет может переопределить подписи блока по его id.
                name = Loc.BlockText(id, "name", name ?? id ?? string.Empty);
                if (humanData.ValueKind == JsonValueKind.Object
                    && JsonNode.Parse(humanData.GetRawText()) is JsonObject humanNode)
                {
                    foreach (var field in new[] { "problem", "how", "tip" })
                    {
                        var current = humanNode[field]?.GetValue<string>() ?? string.Empty;
                        humanNode[field] = Loc.BlockText(id, field, current);
                    }
                    humanData = JsonSerializer.SerializeToElement(humanNode);
                }

                // Сводка для карточки на холсте: состав задаёт паспорт, рисует страница.
                // Программа это поле не разбирает — просто передаёт как есть.
                var card = element.TryGetProperty("card", out var cardElement)
                    ? cardElement.Clone()
                    : default;

                if (Loc.CardLines(id) is { } localizedCard)
                {
                    card = JsonSerializer.SerializeToElement(new { lines = localizedCard });
                }

                loaded[id!] = new Dictionary<string, object?>
                {
                    ["id"] = id,
                    ["name"] = name,
                    ["contour"] = contour,
                    ["symbol"] = symbol,
                    ["short"] = shortName,
                    ["compactWidth"] = compactWidth > 0 ? compactWidth : null,
                    ["kind"] = kind,
                    ["icon"] = icon,
                    ["human"] = humanData.ValueKind == JsonValueKind.Undefined ? null : humanData,
                    ["group"] = GroupOf(id, kind, category, fromUser),
                    ["hidden"] = hidden ? (object?)true : null,
                    ["inputs"] = inputs,
                    ["outputs"] = outputs,
                    ["parameters"] = parameters.ValueKind == JsonValueKind.Undefined ? null : parameters,
                    ["card"] = card.ValueKind == JsonValueKind.Undefined ? null : card
                };
            }
            catch (Exception ex)
            {
                SessionLog.System("паспорт не прочитан: " + file + " — " + ex.Message);
            }
        }

        var result = loaded.Values.ToList();
        Log.Write("паспортов в палитре: " + result.Count);
        return result
            .OrderBy(item => item["group"] as string)
            .ThenBy(item => item["name"] as string)
            .Cast<object>()
            .ToList();
    }

    /// <summary>
    /// Переводит подписи параметров и вариантов выбора из phrases языкового
    /// пакета. Значения options не меняются — только их человеческие label.
    /// </summary>
    private static JsonElement LocalizeParameters(JsonElement parameters)
    {
        if (parameters.ValueKind != JsonValueKind.Object)
        {
            return parameters;
        }

        try
        {
            if (JsonNode.Parse(parameters.GetRawText()) is not JsonObject obj)
            {
                return parameters;
            }

            foreach (var pair in obj)
            {
                if (pair.Value is not JsonObject def)
                {
                    continue;
                }

                if (def["title"] is JsonValue titleValue
                    && titleValue.TryGetValue<string>(out var title)
                    && !string.IsNullOrWhiteSpace(title))
                {
                    def["title"] = Loc.T(title);
                }

                if (def["unit"] is JsonValue unitValue
                    && unitValue.TryGetValue<string>(out var unit)
                    && !string.IsNullOrWhiteSpace(unit))
                {
                    def["unit"] = Loc.T(unit);
                }

                if (def["options"] is not JsonArray opts)
                {
                    continue;
                }

                foreach (var option in opts)
                {
                    if (option is JsonObject optionNode
                        && optionNode["label"] is JsonValue labelValue
                        && labelValue.TryGetValue<string>(out var label)
                        && !string.IsNullOrWhiteSpace(label))
                    {
                        optionNode["label"] = Loc.T(label);
                    }
                }
            }

            return JsonSerializer.SerializeToElement(obj);
        }
        catch
        {
            return parameters;
        }
    }

    /// <summary>
    /// Поле-выбор экрана (parameters.* с source=screen-presets) наполняется из
    /// справочника Standards\screen_presets.json: новый пресет — строка в данных,
    /// а не правка паспорта. Умолчание паспорта остаётся, если такой пресет есть.
    /// </summary>
    private static JsonElement FillScreenPresets(JsonElement parameters, string root)
    {
        if (parameters.ValueKind != JsonValueKind.Object)
        {
            return parameters;
        }

        string? field = null;
        foreach (var property in parameters.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.Object
                && property.Value.TryGetProperty("source", out var source)
                && source.ValueKind == JsonValueKind.String
                && source.GetString() == "screen-presets")
            {
                field = property.Name;
                break;
            }
        }

        if (field is null)
        {
            return parameters;
        }

        var file = Path.Combine(root, "Standards", "screen_presets.json");
        if (!File.Exists(file))
        {
            SessionLog.System("справочник экранов не найден: " + file);
            return parameters;
        }

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            if (!doc.RootElement.TryGetProperty("presets", out var presets)
                || presets.ValueKind != JsonValueKind.Array
                || presets.GetArrayLength() == 0)
            {
                return parameters;
            }

            var fallback = doc.RootElement.TryGetProperty("default", out var def)
                && def.ValueKind == JsonValueKind.String
                    ? def.GetString()
                    : null;

            var options = new JsonArray();
            var ids = new List<string>();
            foreach (var preset in presets.EnumerateArray())
            {
                var id = preset.TryGetProperty("id", out var idElement) ? idElement.GetString() : null;
                if (string.IsNullOrWhiteSpace(id))
                {
                    continue;
                }

                var label = preset.TryGetProperty("label", out var labelElement)
                    ? labelElement.GetString() ?? id
                    : id;
                var width = preset.TryGetProperty("width", out var w) && w.TryGetInt32(out var wv) ? wv : 0;
                var height = preset.TryGetProperty("height", out var h) && h.TryGetInt32(out var hv) ? hv : 0;
                // Размеры добавляем к подписи, только если их там ещё нет:
                // «Баннер 800×200» не должен читаться как «Баннер 800×200 800×200».
                var dims = width > 0 && height > 0 ? $"{width}×{height}" : string.Empty;
                options.Add(new JsonObject
                {
                    ["value"] = id,
                    ["label"] = dims.Length == 0 || label.Contains(dims, StringComparison.Ordinal)
                        ? label
                        : $"{label} {dims}"
                });
                ids.Add(id!);
            }

            if (ids.Count == 0 || JsonNode.Parse(parameters.GetRawText()) is not JsonObject node)
            {
                return parameters;
            }

            var choice = node[field] as JsonObject ?? new JsonObject();
            choice["options"] = options;
            var current = choice["default"] is JsonValue value && value.TryGetValue<string>(out var text)
                ? text
                : null;
            if (current is null || !ids.Contains(current))
            {
                choice["default"] = fallback is not null && ids.Contains(fallback) ? fallback : ids[0];
            }

            node[field] = choice;
            return JsonSerializer.SerializeToElement(node);
        }
        catch (Exception ex)
        {
            SessionLog.System("справочник экранов не прочитан: " + file + " — " + ex.Message);
            return parameters;
        }
    }

    private static JsonElement ReadArray(JsonElement element, string name)
    {
        if (element.TryGetProperty(name, out var value))
        {
            if (value.ValueKind == JsonValueKind.Array)
            {
                return value.Clone();
            }

            if (value.ValueKind == JsonValueKind.Object)
            {
                var list = new List<Dictionary<string, object?>>();
                foreach (var property in value.EnumerateObject())
                {
                    var type = property.Value.ValueKind == JsonValueKind.Object
                        && property.Value.TryGetProperty("type", out var typeElement)
                        ? typeElement.GetString() ?? "any"
                        : "any";
                    list.Add(new Dictionary<string, object?>
                    {
                        ["id"] = property.Name,
                        ["type"] = type
                    });
                }

                return JsonSerializer.SerializeToElement(list);
            }
        }

        using var empty = JsonDocument.Parse("[]");
        return empty.RootElement.Clone();
    }

    /// <summary>
    /// Категории палитры. Набор из 12 групп по назначению блока — единственное место,
    /// где он задан; резервная web/palette.js собирается из той же таблицы.
    /// Блок попадает ровно в одну группу, порты и параметры группировка не трогает.
    /// </summary>
    private static readonly Dictionary<string, string> GroupById = BuildGroupMap();

    private static Dictionary<string, string> BuildGroupMap()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        void Add(string group, params string[] ids)
        {
            foreach (var id in ids)
            {
                map[id] = group;
            }
        }

        Add("ПЛК (визуал)",
            "ui.analog_front", "ui.hmi_panel", "ui.mcu_esp32s3", "ui.optocoupler", "ui.power_rtc",
            "ui.relay_out", "ui.rs485", "ui.terminal", "ui.transistor_out",
            "power.5v", "power.mains", "level.3v3-5v",
            "safety.pressure-relief", "safety.thermal-cutoff", "plc.siaplc_16mr_hmi");

        Add("Входы",
            "input.button", "input.encoder", "input.keypad", "input.touch",
            "io.adc", "io.digital_input", "io.expander_mcp23017",
            "logic.button", "logic.bounce");

        Add("Датчики",
            "sensor.ads1115", "sensor.bh1750", "sensor.bme280", "sensor.dht22", "sensor.ds18b20",
            "sensor.hcsr04", "sensor.ntc", "sensor.rfid_rc522", "sensor.rtc_ds3231",
            "logic.ntc");

        Add("Дисплеи и индикация",
            "ui.screen_panel",
            "display.lcd1602_i2c", "display.max7219", "display.oled_ssd1306", "display.seg_595",
            "display.seg_gpio", "display.tm1637",
            "output.rgb_led", "output.ws2812b-strip", "status.rgb_led",
            "output.buzzer", "output.piezo",
            "logic.lcd", "logic.seven_seg", "logic.clock_display", "logic.clock_face", "logic.clock_face_io", "logic.effects",
            "logic.buzzer", "logic.tone",
            "load.lamp", "load.alarm");

        Add("Исполнительные устройства",
            "actuator.relay", "actuator.ssr",
            "load.heater", "load.fan", "load.dc_motor", "load.stepper",
            "io.digital_output", "io.pwm", "io.servo",
            "output.gpio", "dac.mcp4725", "pwm.pca9685", "io.expander_74hc595",
            "logic.relay");

        Add("Связь и сеть",
            "net.wifi", "net.ntp", "net.web_client", "io.can",
            "io.can_tx", "io.can_rx", "io.can_tx_data", "io.can_rx_data",
            "io.can_float_to_bytes", "io.can_bytes_to_float",
            "io.can_bool_to_byte", "io.can_byte_to_bool",
            "io.can_string_to_bytes", "io.can_bytes_to_string",
            "io.can_text_part", "io.can_text_collector",
            "logic.uart", "logic.modbus_master", "logic.modbus_slave",
            "logic.wifi", "logic.wifi-fallback", "system.ntp_schedule", "web.server");

        Add("Логические операции",
            "logic.and", "logic.or", "logic.not", "logic.xor",
            "logic.eq", "logic.ne", "logic.lt", "logic.le", "logic.gt", "logic.ge",
            "logic.mux", "logic.mux_bool", "logic.mux_float", "logic.demux",
            "logic.select", "logic.switch_case",
            "logic.hysteresis", "logic.safety", "logic.program", "logic.purge");

        Add("Триггеры и счётчики",
            "logic.r_trig", "logic.f_trig", "logic.rs", "logic.sr",
            "logic.change_bool", "logic.change_number",
            "logic.ctu", "logic.ctd", "logic.ctud", "logic.speed_counter",
            "logic.menu");

        Add("Таймеры",
            "logic.ton", "logic.tof", "logic.tp", "logic.pulse",
            "logic.soft_start", "logic.blink",
            "logic.delay_bool", "logic.delay_float");

        Add("Математика",
            "logic.constant",
            "logic.add", "logic.sub", "logic.mul", "logic.div", "logic.mod",
            "logic.abs", "logic.min", "logic.max",
            "logic.scale", "logic.limit", "logic.in_range", "logic.calibration",
            "logic.sin", "logic.cos", "logic.pid", "logic.filter", "logic.random",
            "logic.sim_thermal");

        Add("Строки и данные",
            "logic.string_array_find", "logic.string_at", "logic.string_case",
            "logic.string_char_at", "logic.string_compare", "logic.string_concat",
            "logic.string_find", "logic.string_length", "logic.string_list",
            "logic.string_substring", "logic.string_to_number", "logic.string_trim",
            "logic.array_find", "logic.array_get", "logic.array_push",
            "logic.array_sum", "logic.array_values",
            "logic.number_to_string", "logic.record_make", "logic.record_split",
            "logic.ring_buffer",
            "storage.eeprom", "storage.sd", "storage.nvs",
            "logic.nvs", "system.nvs_value");

        // Прикладные блоки: узкоспециализированные алгоритмы домофонии.
        // Паспорта лежат в Standards\Passports\user; принадлежность — по префиксу id.
        Add("Прикладные блоки",
            "user.call", "user.line", "user.sim_line",
            "user.decode", "user.keybase", "user.event_log");

        // Только HMI-кубики (id hmi.*). Системный web.server — стандартный сетевой блок.
        Add("Веб-кубики",
            "hmi.web_switch", "hmi.web_button", "hmi.web_slider", "hmi.web_number",
            "hmi.web_display", "hmi.web_indicator", "hmi.web_gauge", "hmi.web_power",
            "hmi.web_control", "hmi.web_header");

        return map;
    }

    /// <summary>
    /// Контур левой палитры: папка Visual → «Визуал», файл из USER-STANDART → User,
    /// затем hmi.* → HMI, user.* → User, остальное → Стандарт. Папка Visual важнее
    /// префикса id: монтажные power.*/level.*/safety.*/storage.* сохраняют свои id.
    /// </summary>
    public static string ContourOf(string id, bool fromUser = false, bool visual = false)
    {
        if (fromUser) return "user";
        if (visual) return "visual";
        var value = id ?? string.Empty;
        if (value.StartsWith("hmi.", StringComparison.OrdinalIgnoreCase)) return "hmi";
        if (value.StartsWith("user.", StringComparison.OrdinalIgnoreCase)) return "user";
        return "standard";
    }

    /// <summary>Группа блока: явная таблица, для новых паспортов — по категории.</summary>
    private static string GroupOf(string id, string kind, string? category, bool fromUser = false)
    {
        if (fromUser)
        {
            return "Прикладные блоки";
        }

        if (id.StartsWith("hmi.", StringComparison.OrdinalIgnoreCase))
        {
            return "Веб-кубики";
        }

        if (id.StartsWith("user.", StringComparison.OrdinalIgnoreCase))
        {
            return "Прикладные блоки";
        }

        if (GroupById.TryGetValue(id, out var group))
        {
            return group;
        }

        if (kind == "ui")
        {
            return "ПЛК (визуал)";
        }

        return category switch
        {
            "sensor" => "Датчики",
            "display" => "Дисплеи и индикация",
            "input" => "Входы",
            "actuator" or "load" or "output" or "pwm" or "dac" => "Исполнительные устройства",
            "network" or "time" => "Связь и сеть",
            "storage" => "Строки и данные",
            "power" or "level" or "plc" or "safety" or "hardware-ui" => "ПЛК (визуал)",
            _ => kind == "logic" ? "Логические операции" : "Исполнительные устройства"
        };
    }
}
