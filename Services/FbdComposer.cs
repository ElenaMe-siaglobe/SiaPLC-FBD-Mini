/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text.Json.Nodes;
using Microsoft.Win32;
using SiaPLC.FbdMini.Services;

namespace SiaPLC.FbdMini;

internal sealed record PortInfo(string Id, string Type, string Method, JsonNode? Default, string? DefaultParam = null);

/// <summary>
/// Сервис, который блок-владелец предоставляет другим блокам схемы (codegen.services).
/// Например, веб-панель принимает переключатели (switches) и функцию живого монитора
/// (signals). Имя сервиса — общий контракт: владелец объявляет, как подключить,
/// участник — как себя отдать.
/// </summary>
internal sealed record ServiceInfo(string Attach, int Capacity);

/// <summary>
/// Роль блока-участника в сервисе (codegen.registry): какие методы отдать владельцу
/// и из какого параметра брать ключ.
/// </summary>
internal sealed record RegistryInfo(string Toggle, string Value, string KeyParam, string Pulse = "", string State = "");

/// <summary>Один тег device-settings, который C++-блок умеет читать и менять во время работы.</summary>
internal sealed record RuntimeSettingInfo(string Tag, string Get, string Set, string Kind, double Min, double Max);

/// <summary>
/// Блок отдаёт владельцу сервиса журнал записей (codegen.provider.log):
/// сколько записей и как читать время, код события и ключ по номеру.
/// Имена методов — из паспорта: композер не знает ни одного блока по ID.
/// </summary>
internal sealed record LogProviderInfo(string Count, string TimeAt, string EventAt, string KeyAt, string WhenAt = "");

internal sealed class PassportInfo
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Kind { get; init; }
    public required string ClassName { get; init; }
    public required string Snippet { get; init; }
    public required string Constructor { get; init; }
    public required string UpdateMethod { get; init; }
    public required string BeginMethod { get; init; }
    public required Dictionary<string, PortInfo> Inputs { get; init; }
    public required Dictionary<string, PortInfo> Outputs { get; init; }
    public required JsonObject Parameters { get; init; }

    /// <summary>Журналирование смены булева выхода (codegen.changeLog): какой выход
    /// печатать и какими словами. Паспорт просит — композер печатает, не зная ID блока.</summary>
    public string? LogPort { get; init; }
    public string LogOn { get; init; } = "ON";
    public string LogOff { get; init; } = "OFF";

    public bool HasChangeLog => !string.IsNullOrWhiteSpace(LogPort);

    /// <summary>Блок задерживает входы на такт (задержка/ПЛК): входы не участвуют
    /// в топологической сортировке, а читаются в конце скана.</summary>
    public bool BreaksCycle { get; init; }

    /// <summary>Сервисы, которые этот блок предоставляет другим (codegen.services).</summary>
    public Dictionary<string, ServiceInfo> Services { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Роли этого блока в чужих сервисах (codegen.registry).</summary>
    public Dictionary<string, RegistryInfo> Registry { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Журнал записей, который блок отдаёт владельцу сервиса «log»
    /// (codegen.provider.log): имена методов чтения кольца.</summary>
    public LogProviderInfo? LogProvider { get; init; }

    /// <summary>Методы HTTP-контракта рецептов у блока-поставщика (codegen.programs).</summary>
    public string ProgramsRead { get; set; } = string.Empty;
    public string ProgramsCommand { get; set; } = string.Empty;

    /// <summary>Поля device-settings, которые блок принимает на лету (codegen.runtimeSettings).</summary>
    public List<RuntimeSettingInfo> RuntimeSettings { get; } = new();

    /// <summary>Зависимости PlatformIO из codegen.libraries паспорта.</summary>
    public List<string> Libraries { get; } = new();

    /// <summary>Паспорт из контура Visual: только схема/монтаж, в C++ не попадает.</summary>
    public bool VisualOnly { get; init; }
}

internal sealed record BlockInfo(string Id, string PassportId, PassportInfo Passport, JsonObject Parameters, double X, double Y);

internal sealed record WireInfo(string From, string To);

internal sealed record BuildOutcome(bool Ok, string Message, string Log);

/// <summary>Итог проверки схемы без сборки прошивки (валидатор для API).</summary>
internal sealed record CheckOutcome(bool Ok, string Message, int Blocks, int Wires);

/// <summary>
/// Разобранные декларации взаимодействия: владельцы сервисов и участники реестра.
/// Собраны один раз до генерации кода, чтобы ошибки контракта останавливали сборку.
/// </summary>
internal sealed record ServicesPlan(
    BlockInfo? SignalsHost,
    BlockInfo? SwitchesHost,
    List<(BlockInfo Block, RegistryInfo Role)> Switches,
    int SwitchCapacity,
    BlockInfo? NumbersHost,
    List<(BlockInfo Block, RegistryInfo Role)> Numbers,
    int NumberCapacity,
    BlockInfo? WifiHost,
    List<(BlockInfo Block, RegistryInfo Role)> Wifi,
    int WifiCapacity,
    BlockInfo? SettingsHost,
    List<(BlockInfo Block, RegistryInfo Role)> Settings,
    int SettingsCapacity,
    BlockInfo? LogHost);

internal static class FbdComposer
{
    /// <summary>
    /// Предел длины пути до автономного комплекта tools\platformio.
    /// Комплект работает из короткого корня (C:\SiaPLC-FBD-Mini); на длинном пути
    /// xtensa-компилятор падает с «CreateProcess: No such file or directory».
    /// </summary>
    private const int MaxPortableKitPath = 48;

    /// <summary>
    /// Цель сборки для платы проекта: реестр Standards\Boards говорит, во что
    /// компилируется плата из scheme.json. Неизвестная плата — не повод угадывать.
    /// </summary>
    private static TargetProfile? TargetForBoard(string root, string boardId) =>
        ProfileBook.For(root).TargetForBoard(boardId);

    /// <summary>
    /// Целостность веб-проекта: сервер требует шапку (блок + виджет), а сеть —
    /// парный виджет Wi-Fi. Иначе страница остаётся без системных элементов.
    /// На экране, который живёт без Веб-шапки (встроенный дисплей 480×480),
    /// шапка не требуется: там её место занимают кубики самой панели.
    /// </summary>
    private static void ValidatePanelCompleteness(string root, JsonObject scheme, string? projectDir)
    {
        if (string.IsNullOrWhiteSpace(projectDir))
        {
            return;
        }

        var blocks = scheme["blocks"] as JsonArray;
        if (blocks is null)
        {
            return;
        }

        var hasWifi = false;
        var hasServer = false;
        var hasHeaderBlock = false;
        var wifiKey = string.Empty;
        foreach (var block in blocks.OfType<JsonObject>())
        {
            var passport = block["passport"]?.GetValue<string>()?.Trim() ?? string.Empty;
            if (passport.Equals("net.wifi", StringComparison.OrdinalIgnoreCase))
            {
                hasWifi = true;
                wifiKey = (block["params"] as JsonObject)?["key"]?.GetValue<string>()?.Trim() ?? string.Empty;
                if (wifiKey.Length == 0)
                {
                    wifiKey = "wifi";
                }
            }
            if (passport.Equals("web.server", StringComparison.OrdinalIgnoreCase)) hasServer = true;
            if (passport.Equals("hmi.web_header", StringComparison.OrdinalIgnoreCase)) hasHeaderBlock = true;
        }

        if (!hasServer)
        {
            return;
        }

        var hasWifiWidget = false;
        var hasHeaderWidget = false;
        var wifiWidgetKeys = new List<string>();
        var panelFile = Path.Combine(projectDir, "panel.json");
        if (File.Exists(panelFile)
            && JsonNode.Parse(File.ReadAllText(panelFile)) is JsonObject panel)
        {
            wifiWidgetKeys = PanelWidgetKeys(panel, "wifi_setup");
            hasWifiWidget = wifiWidgetKeys.Count > 0;
            hasHeaderWidget = PanelHasWidget(panel["pages"] as JsonObject, "web_header")
                || PanelHasWidget(panel["sharedWidgets"] as JsonArray, "web_header")
                || PanelHasWidget(panel["widgets"] as JsonArray, "web_header");

            // Экран без шапки (собственный дисплей платы): связка шапки не нужна.
            if (!PresetShowsHeader(root, panel["mode"]?.GetValue<string>()))
            {
                hasHeaderBlock = true;
                hasHeaderWidget = true;
            }
        }

        if (hasWifiWidget && !hasWifi)
        {
            throw new InvalidOperationException(
                "Проект неполный: на панели есть виджет «Домашняя сеть» (wifi_setup), но в схеме нет блока " +
                "WiFi STA/AP (net.wifi). Добавьте блок WiFi STA/AP — иначе виджету нечем управлять. " +
                "Сборка и прошивка заблокированы.");
        }

        if (hasWifi && !hasWifiWidget)
        {
            throw new InvalidOperationException(
                "Проект неполный: в схеме есть WiFi STA/AP и Веб-сервер, но на панели нет виджета Wi-Fi. " +
                "Добавьте на Панель HMI виджет настройки и статуса Wi-Fi (wifi_setup) — иначе сеть " +
                "и адрес платы нечем настроить и увидеть. Сборка и прошивка заблокированы.");
        }

        if (hasWifi && hasWifiWidget)
        {
            if (!wifiWidgetKeys.Any(key => string.Equals(key, wifiKey, StringComparison.OrdinalIgnoreCase)))
            {
                var found = wifiWidgetKeys.Count == 0 ? "пусто" : string.Join(", ", wifiWidgetKeys);
                throw new InvalidOperationException(
                    "Проект неполный: ключ виджета «Домашняя сеть» (" + found + ") не совпадает с ключом блока " +
                    "WiFi STA/AP («" + wifiKey + "»). Привяжите виджет к блоку в «Параметрах» панели. " +
                    "Сборка и прошивка заблокированы.");
            }
        }

        if (!hasHeaderBlock || !hasHeaderWidget)
        {
            throw new InvalidOperationException(
                "Проект неполный: с Веб-сервером нужна связка «Веб-шапка ↔ виджет шапки». " +
                "Добавьте на схему блок hmi.web_header и разместите на панели штатный виджет " +
                "«Веб-шапка» (web_header): заголовок, связь, часы, вид и симуляция живут только там. " +
                "Сборка и прошивка заблокированы.");
        }
    }

    /// <summary>
    /// Показывает ли экран Веб-шапку: поле header в Standards\screen_presets.json.
    /// Нет справочника, пресета или поля — шапка нужна (прежнее поведение):
    /// молча разрешать проект без шапки нельзя.
    /// </summary>
    private static bool PresetShowsHeader(string root, string? mode)
    {
        var id = (mode ?? string.Empty).Trim();
        if (id.Length == 0)
        {
            return true;
        }

        try
        {
            var file = Path.Combine(root, "Standards", "screen_presets.json");
            if (!File.Exists(file) || JsonNode.Parse(File.ReadAllText(file)) is not JsonObject doc)
            {
                return true;
            }

            if (doc["presets"] is not JsonArray presets)
            {
                return true;
            }

            foreach (var preset in presets.OfType<JsonObject>())
            {
                if (!string.Equals(preset["id"]?.GetValue<string>()?.Trim(), id, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                return !(preset["header"] is JsonValue value
                    && value.TryGetValue<bool>(out var shows)
                    && !shows);
            }
        }
        catch
        {
            return true;
        }

        return true;
    }

    private static bool PanelHasWidget(JsonObject? pages, string type)
    {
        if (pages is null)
        {
            return false;
        }

        foreach (var page in pages)
        {
            if (page.Value is JsonObject pageObject && PanelHasWidget(pageObject["widgets"] as JsonArray, type))
            {
                return true;
            }
        }

        return false;
    }

    private static bool PanelHasWidget(JsonArray? widgets, string type)
    {
        if (widgets is null)
        {
            return false;
        }

        return widgets.OfType<JsonObject>().Any(widget =>
            string.Equals(widget["type"]?.GetValue<string>()?.Trim(), type, StringComparison.OrdinalIgnoreCase));
    }

    private static List<string> PanelWidgetKeys(JsonObject panel, string type)
    {
        var keys = new List<string>();

        void Collect(JsonArray? widgets)
        {
            if (widgets is null)
            {
                return;
            }

            foreach (var widget in widgets.OfType<JsonObject>())
            {
                if (!string.Equals(widget["type"]?.GetValue<string>()?.Trim(), type, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var props = widget["props"] as JsonObject;
                var key = props?["targetKey"]?.GetValue<string>()?.Trim() ?? string.Empty;
                if (key.Length == 0)
                {
                    key = props?["bind"]?.GetValue<string>()?.Trim() ?? string.Empty;
                }

                keys.Add(key.Length == 0 ? "(пусто)" : key);
            }
        }

        if (panel["pages"] is JsonObject pages)
        {
            foreach (var page in pages)
            {
                Collect((page.Value as JsonObject)?["widgets"] as JsonArray);
            }
        }

        Collect(panel["sharedWidgets"] as JsonArray);
        Collect(panel["widgets"] as JsonArray);
        return keys;
    }

    /// <summary>
    /// Проверка схемы без сборки прошивки: те же шаги, что у Build до вызова
    /// PlatformIO — плата, целостность панели, паспорта, провода, шаблоны C++.
    /// Нужна API и приёмке: «валидатор пропускает» проверяется без компилятора.
    /// </summary>
    public static CheckOutcome Check(string schemeJson, string root, string? projectDir = null)
    {
        try
        {
            var scheme = JsonNode.Parse(schemeJson) as JsonObject
                ?? throw new InvalidOperationException("scheme.json — не JSON-объект");

            var projectBoard = scheme["board"]?.GetValue<string>()?.Trim() ?? string.Empty;
            var target = TargetForBoard(root, projectBoard)
                ?? throw new InvalidOperationException(
                    "не знаю цель сборки для платы проекта «" + (projectBoard.Length > 0 ? projectBoard : "не задана") +
                    "»: нет записи в Standards\\Boards\\boards.json с полем target (или нет самого профиля в Standards\\Targets)");

            ValidatePanelCompleteness(root, scheme, projectDir);

            var passports = LoadPassports(root);
            var blocks = ReadBlocks(scheme, passports);
            var wires = BypassVisualBlocks(scheme, ReadWires(scheme), passports);
            var order = OrderBlocks(blocks, wires);
            var code = Compose(blocks, wires, order, passports, root, projectDir);
            code = ApplySecrets(code, root, scheme);
            _ = ApplyProjectData(code, projectDir);

            return new CheckOutcome(true,
                "схема проходит проверку: " + target.Describe() + ", " + blocks.Count + " блоков, " + wires.Count + " проводов",
                blocks.Count, wires.Count);
        }
        catch (Exception ex)
        {
            return new CheckOutcome(false, ex.Message, 0, 0);
        }
    }

    public static BuildOutcome Build(string schemeJson, string root, string? requestedPort, Action<string> progress, string? projectDir = null)
    {
        try
        {
            SessionLog.Build("сборка: старт, корень " + root + ", проект " + (projectDir ?? "—") + ", порт " + (requestedPort ?? "—"));

            var scheme = JsonNode.Parse(schemeJson) as JsonObject
                ?? throw new InvalidOperationException("scheme.json — не JSON-объект");

            // Цель сборки берём из профиля платы проекта, а не из константы:
            // плата проекта (что изображает схема) и цель сборки (во что компилируем) —
            // разные вещи, и совпадают они не всегда.
            var projectBoard = scheme["board"]?.GetValue<string>()?.Trim() ?? string.Empty;
            var target = TargetForBoard(root, projectBoard)
                ?? throw new InvalidOperationException(
                    "не знаю цель сборки для платы проекта «" + (projectBoard.Length > 0 ? projectBoard : "не задана") +
                    "»: нет записи в Standards\\Boards\\boards.json с полем target (или нет самого профиля в Standards\\Targets)");
            SessionLog.Build("сборка: цель " + target.Describe() + ", плата проекта " + projectBoard);

            // Целостность проекта: сеть + сервер живут вместе с парным виджетом Wi-Fi.
            ValidatePanelCompleteness(root, scheme, projectDir);

            // Отдельный замер генерации C++: на контрасте с работой компилятора видно,
            // что сама студия собирает код прошивки практически мгновенно.
            var composeClock = Stopwatch.StartNew();

            var passports = LoadPassports(root);
            var blocks = ReadBlocks(scheme, passports);
            var wires = BypassVisualBlocks(scheme, ReadWires(scheme), passports);
            var order = OrderBlocks(blocks, wires);
            var code = Compose(blocks, wires, order, passports, root, projectDir);
            code = ApplySecrets(code, root, scheme);
            code = ApplyProjectData(code, projectDir);
            var firmware = Path.Combine(root, "firmware");
            var src = Path.Combine(firmware, "src");
            Directory.CreateDirectory(src);
            File.WriteAllText(Path.Combine(src, "main.cpp"), code);
            // Библиотеки — только из паспортов использованных блоков (ничего не зашито в код).
            var libraries = blocks
                .SelectMany(block => block.Passport.Libraries)
                .Where(library => !string.IsNullOrWhiteSpace(library))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            // Что уже лежит в кэше libs\, берём оттуда (LDF находит по lib_extra_dirs) и не
            // тянем из реестра: иначе PlatformIO качает библиотеку при каждой сборке и офлайн не собрать.
            var cached = new List<string>();
            var remote = new List<string>();
            foreach (var library in libraries)
            {
                var local = LocalLibraryPath(root, library);
                if (local is null)
                {
                    remote.Add(library);
                }
                else
                {
                    cached.Add(LocalLibraryLabel(local));
                }
            }

            SessionLog.Build("сборка: библиотек из паспортов: " + libraries.Count +
                      (libraries.Count > 0 ? " — " + string.Join(", ", libraries) : " (зависимостей нет)"));
            if (cached.Count > 0)
            {
                SessionLog.Build("сборка: из кэша libs: " + string.Join(", ", cached));
            }

            if (remote.Count > 0)
            {
                SessionLog.Build("сборка: из реестра (в кэше нет): " + string.Join(", ", remote));
            }

            File.WriteAllText(Path.Combine(firmware, "platformio.ini"), PlatformIoIni(root, target, remote));
            SessionLog.Build("сборка: код сгенерирован " + Path.Combine(src, "main.cpp") + " (" + blocks.Count + " блоков, " + wires.Count + " проводов)");
            progress("код собран: " + Path.Combine(src, "main.cpp"));

            // Панель оператора → firmware\data (уедет в LittleFS). Без panel.json панели нет,
            // сборка прошивки от этого не страдает.
            var panel = HmiGenerator.Build(root, projectDir);
            progress(panel.Message);

            composeClock.Stop();
            SessionLog.Build("C++ сгенерирован за " +
                             composeClock.Elapsed.TotalSeconds.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) +
                             " с (" + blocks.Count + " блоков, " + wires.Count + " проводов, " +
                             (remote.Count == 0 ? "всё из кэша libs" : "из реестра: " + remote.Count) + ")");

            var port = requestedPort ?? FindComPort();
            var pio = FindPio();
            if (pio is null)
            {
                SessionLog.Build("сборка: PlatformIO не найден — установите pio или python -m platformio (подробности в журнале выше)");
                progress("PlatformIO не найден");
                return new BuildOutcome(false,
                    "PlatformIO не найден: нет pio.exe, модуль python -m platformio не отвечает. Журнал: " +
                    Path.Combine(AppContext.BaseDirectory, "SiaPLC-FBD-Mini.log"), "");
            }

            SessionLog.Build("сборка: PlatformIO = " + pio.Display + ", порт " + (port ?? "не выбран"));

            var log = new StringBuilder();
            var build = RunPio(pio, new[] { "run", "-d", firmware }, log, progress);
            SaveBuildLog(firmware, log);
            if (!build)
            {
                SessionLog.Build("сборка: ошибка PlatformIO Build");
                return new BuildOutcome(false, "Сборка не удалась. Смотрите лог: " + Path.Combine(firmware, "build.log"), log.ToString());
            }

            // Файловая система панели: собираем образ LittleFS, чтобы ошибка была видна до заливки.
            var hasPanel = Directory.Exists(Path.Combine(firmware, HmiGenerator.DataFolder));
            if (hasPanel)
            {
                progress("собираю образ LittleFS с панелью…");
                if (!RunPio(pio, new[] { "run", "-d", firmware, "-t", "buildfs" }, log, progress))
                {
                    SaveBuildLog(firmware, log);
                    SessionLog.Build("сборка: образ LittleFS не собран");
                    return new BuildOutcome(false,
                        "Панель: образ LittleFS не собран. Смотрите лог: " + Path.Combine(firmware, "build.log"),
                        log.ToString());
                }
            }

            if (string.IsNullOrWhiteSpace(port))
            {
                SessionLog.Build("сборка: готово без прошивки (порт не выбран)");
                return new BuildOutcome(true, "Собрано. Порт не выбран — прошивка не заливалась.", log.ToString());
            }

            progress("прошиваю " + port + "…");
            var upload = RunPio(pio, new[] { "run", "-d", firmware, "-t", "upload", "--upload-port", port }, log, progress);
            SaveBuildLog(firmware, log);
            if (!upload)
            {
                SessionLog.Build("сборка: ошибка прошивки " + port);
                return new BuildOutcome(false, "Прошивка не удалась. Смотрите лог: " + Path.Combine(firmware, "build.log"), log.ToString());
            }

            // Панель заливаем отдельным образом — она живёт в LittleFS, а не в прошивке.
            if (hasPanel)
            {
                progress("заливаю панель в LittleFS…");
                if (!RunPio(pio, new[] { "run", "-d", firmware, "-t", "uploadfs", "--upload-port", port }, log, progress))
                {
                    SaveBuildLog(firmware, log);
                    SessionLog.Build("сборка: панель не залита в LittleFS");
                    return new BuildOutcome(false,
                        "Прошивка залита, но панель не залита. Смотрите лог: " + Path.Combine(firmware, "build.log"),
                        log.ToString());
                }

                SessionLog.Build("сборка: собрано, прошито и панель в LittleFS — " + port);
                return new BuildOutcome(true, "Собрано и прошито: " + port + " (панель в LittleFS)", log.ToString());
            }

            SessionLog.Build("сборка: собрано и прошито в " + port);
            return new BuildOutcome(true, "Собрано и прошито: " + port, log.ToString());
        }
        catch (Exception ex)
        {
            SessionLog.Build("сборка: исключение — " + ex);
            return new BuildOutcome(false, ex.Message, "");
        }
    }

    /// <summary>
    /// Все внешние библиотеки из паспортов: codegen.libraries по мастер-Standards\Passports и USER-STANDART.
    /// Нужны, чтобы один раз закачать общий кэш libs\ под текущий набор блоков.
    /// </summary>
    public static List<string> CollectPassportLibraries(string root)
    {
        var passports = LoadPassports(root);
        return passports.Values
            .SelectMany(passport => passport.Libraries)
            .Where(library => !string.IsNullOrWhiteSpace(library))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(library => library, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Синхронизация локального кэша библиотек (libs\ рядом с программой).
    /// PlatformIO сам пропускает уже установленные версии, поэтому повторный запуск безопасен.
    /// </summary>
    public static BuildOutcome SyncLibraries(string root, Action<string> progress)
    {
        var log = new StringBuilder();
        string libs;
        List<string> libraries;
        try
        {
            libraries = CollectPassportLibraries(root);
            libs = Path.Combine(root, "libs");
            Directory.CreateDirectory(libs);
        }
        catch (Exception ex)
        {
            SessionLog.Build("библиотеки: не удалось прочитать паспорта — " + ex.Message);
            return new BuildOutcome(false, "Библиотеки: " + ex.Message, "");
        }

        SessionLog.Build("библиотеки: в паспортах " + libraries.Count +
                  (libraries.Count > 0 ? " — " + string.Join(", ", libraries) : " (внешних нет)"));
        if (libraries.Count == 0)
        {
            return new BuildOutcome(true, "В паспортах нет внешних библиотек", "");
        }

        var pio = FindPio();
        if (pio is null)
        {
            return new BuildOutcome(false,
                "PlatformIO не найден: нет tools\\platformio, pio.exe или модуля python -m platformio", "");
        }

        SessionLog.Build("библиотеки: PlatformIO = " + pio.Display + ", кэш " + libs);
        var installed = 0;
        var present = 0;

        for (var index = 0; index < libraries.Count; index++)
        {
            var library = libraries[index];
            progress("проверяю " + (index + 1) + " из " + libraries.Count + ": " + LibraryName(library));
            var before = log.Length;
            var args = new[] { "pkg", "install", "--global", "--no-save", "--storage-dir", libs, "--library", library };
            if (!RunPio(pio, args, log, progress))
            {
                SessionLog.Build("библиотеки: ошибка на " + library);
                return new BuildOutcome(false, "Не удалось закачать: " + library, log.ToString());
            }

            var chunk = log.ToString(before, log.Length - before);
            if (chunk.Contains("already installed", StringComparison.OrdinalIgnoreCase))
            {
                present++;
            }
            else
            {
                installed++;
            }
        }

        var message = "Библиотеки: проверено " + libraries.Count + ", закачано " + installed +
                      (present > 0 ? ", уже было " + present : string.Empty);
        SessionLog.Build("библиотеки: " + message);
        return new BuildOutcome(true, message, log.ToString());
    }

    /// <summary>Библиотека из паспорта: что просит паспорт и какой блок за этим стоит.</summary>
    public sealed record LibraryUsage(string Library, string PassportId, string PassportName);

    /// <summary>Итог закачки одной библиотеки.</summary>
    public sealed record LibraryInstallResult(bool Ok, bool AlreadyInstalled, string Message);

    /// <summary>
    /// Все библиотеки из паспортов вместе с блоками-потребителями: окно «Библиотеки»
    /// показывает не просто список имён, а кому каждая нужна.
    /// </summary>
    public static List<LibraryUsage> CollectLibraryUsage(string root)
    {
        var passports = LoadPassports(root);
        var usage = new List<LibraryUsage>();
        foreach (var passport in passports.Values)
        {
            foreach (var library in passport.Libraries)
            {
                var spec = library.Trim();
                if (spec.Length == 0)
                {
                    continue;
                }

                usage.Add(new LibraryUsage(spec, passport.Id, passport.Name));
            }
        }

        return usage
            .OrderBy(item => LibraryName(item.Library), StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.PassportId, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>«adafruit/Adafruit NeoPixel@^1.12.3» → «Adafruit NeoPixel».</summary>
    public static string ShortLibraryName(string specification) => LibraryName(specification);

    /// <summary>
    /// Закачать одну библиотеку в общий кэш libs\ и отдать ход построчно.
    /// PlatformIO печатает «Unpacking 0% 10% … 90%» — из этой строки берётся доля
    /// внутри одной библиотеки, чтобы шкала не стояла на месте на больших пакетах.
    /// </summary>
    public static LibraryInstallResult InstallLibraryPackage(
        string root,
        string specification,
        Action<string>? onLine,
        Action<double>? onFraction,
        CancellationToken token)
    {
        var pio = FindPio();
        if (pio is null)
        {
            return new LibraryInstallResult(false, false,
                "PlatformIO не найден: нет tools\\platformio, pio.exe или python -m platformio");
        }

        var libs = Path.Combine(root, "libs");
        Directory.CreateDirectory(libs);

        var log = new StringBuilder();
        var done = false;
        var already = false;
        var ok = RunPioStream(pio,
            new[] { "pkg", "install", "--global", "--no-save", "--storage-dir", libs, "--library", specification },
            line =>
            {
                log.AppendLine(line);
                onLine?.Invoke(line);
                if (line.Contains("Unpacking", StringComparison.OrdinalIgnoreCase))
                {
                    onFraction?.Invoke(UnpackFraction(line));
                    return;
                }

                if (line.Contains("has been installed", StringComparison.OrdinalIgnoreCase))
                {
                    done = true;
                    onFraction?.Invoke(1);
                    return;
                }

                if (line.Contains("already installed", StringComparison.OrdinalIgnoreCase))
                {
                    done = true;
                    already = true;
                    onFraction?.Invoke(1);
                }
            },
            token);

        var message = ok
            ? already ? "уже в кэше" : done ? "закачано" : "готово"
            : LastLogLine(log);
        return new LibraryInstallResult(ok, already, message);
    }

    /// <summary>Доля из строки «Unpacking 0% 10% 20%»: берём наибольший процент.</summary>
    private static double UnpackFraction(string line)
    {
        var best = 0.0;
        for (var index = 0; index < line.Length; index++)
        {
            if (line[index] != '%')
            {
                continue;
            }

            var start = index - 1;
            while (start >= 0 && char.IsDigit(line[start]))
            {
                start--;
            }

            if (int.TryParse(line.AsSpan(start + 1, index - start - 1), out var number)
                && number >= 0 && number <= 100)
            {
                best = Math.Max(best, number / 100.0);
            }
        }

        return best;
    }

    /// <summary>Последняя непустая строка вывода — ею PlatformIO и объясняет отказ.</summary>
    private static string LastLogLine(StringBuilder log)
    {
        var lines = log.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return lines.Length == 0 ? "PlatformIO не ответил" : lines[^1];
    }

    /// <summary>Запуск PlatformIO с построчным чтением и возможностью отмены.</summary>
    private static bool RunPioStream(PioLaunch pio, string[] args, Action<string> onLine, CancellationToken token)
    {
        var psi = new ProcessStartInfo(pio.FileName)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            CreateNoWindow = true
        };
        foreach (var arg in pio.Prefix)
        {
            psi.ArgumentList.Add(arg);
        }

        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        SessionLog.Build("pio: запуск " + pio.Display + " " + string.Join(' ', args));
        var core = pio.CoreDir ?? PioCoreDir();
        if (core is not null)
        {
            psi.Environment["PLATFORMIO_CORE_DIR"] = core;
        }

        using var process = new Process { StartInfo = psi };
        process.OutputDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
            {
                onLine(e.Data.TrimEnd());
            }
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
            {
                onLine(e.Data.TrimEnd());
            }
        };

        try
        {
            process.Start();
            process.StandardInput.Close();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            while (!process.WaitForExit(200))
            {
                if (!token.IsCancellationRequested)
                {
                    continue;
                }

                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                    // процесс уже завершился — отменять нечего
                }

                SessionLog.Build("pio: отменено человеком");
                return false;
            }

            return process.ExitCode == 0;
        }
        catch (Exception ex)
        {
            SessionLog.Build("pio: не удалось запустить — " + ex.Message);
            return false;
        }
    }

    /// <summary>Лог PlatformIO — в файл рядом с прошивкой, чтобы ошибки сборки не терялись.</summary>
    private static void SaveBuildLog(string firmware, StringBuilder log)
    {
        try
        {
            File.WriteAllText(Path.Combine(firmware, "build.log"), log.ToString());
        }
        catch (Exception ex)
        {
            SessionLog.Build("сборка: лог не записан: " + ex.Message);
        }
    }

    private static Dictionary<string, PassportInfo> LoadPassports(string root)
    {
        var result = new Dictionary<string, PassportInfo>(StringComparer.OrdinalIgnoreCase);
        var files = UserStandart.PassportFiles(root);
        if (files.Count == 0)
        {
            throw new InvalidOperationException("нет паспортов: " + Path.Combine(root, "Standards", "Passports"));
        }

        foreach (var file in files)
        {
            try
            {
                var node = JsonNode.Parse(File.ReadAllText(file)) as JsonObject;
                if (node is null) continue;

                var id = node["id"]?.GetValue<string>();
                var kind = node["kind"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(id)) continue;

                // Визуальный контур задаёт папка, а не префикс id: пассивные
                // power.*, level.*, safety.*, storage.* сохраняют свои имена.
                // Держим их в карте с VisualOnly, чтобы обход проводов тоже
                // понимал, сквозь какие блоки он проходит.
                if (UserStandart.IsVisualPassportFile(root, file))
                {
                    result[id] = new PassportInfo
                    {
                        Id = id,
                        Name = node["name"]?.GetValue<string>() ?? id,
                        Kind = kind ?? "ui",
                        VisualOnly = true,
                        ClassName = string.Empty,
                        Snippet = string.Empty,
                        Constructor = "()",
                        UpdateMethod = string.Empty,
                        BeginMethod = string.Empty,
                        Inputs = new Dictionary<string, PortInfo>(StringComparer.OrdinalIgnoreCase),
                        Outputs = new Dictionary<string, PortInfo>(StringComparer.OrdinalIgnoreCase),
                        Parameters = new JsonObject()
                    };
                    continue;
                }
                // Пользовательский паспорт с тем же id перекрывает мастер-визуал.
                result.Remove(id);
                if (kind is not ("logic" or "hardware")) continue;

                var codegen = node["codegen"] as JsonObject ?? new JsonObject();
                var className = codegen["class"]?.GetValue<string>() ?? string.Empty;
                var snippet = codegen["snippet"]?.GetValue<string>() ?? string.Empty;
                if (className.Length == 0 || snippet.Length == 0)
                {
                    continue;
                }

                var inputs = ReadPorts(codegen["inputs"], node["inputs"], true);
                var outputs = ReadPorts(codegen["outputs"], node["outputs"], false);
                var changeLog = codegen["changeLog"] as JsonObject;
                var logProvider = ReadLogProvider(codegen["provider"]);
                var info = new PassportInfo
                {
                    Id = id,
                    Name = node["name"]?.GetValue<string>() ?? id,
                    Kind = kind,
                    ClassName = className,
                    Snippet = snippet,
                    Constructor = codegen["constructor"]?.GetValue<string>() ?? "()",
                    UpdateMethod = codegen["update"]?.GetValue<string>() ?? "update",
                    BeginMethod = codegen["init"]?.GetValue<string>() ?? "begin",
                    Inputs = inputs,
                    Outputs = outputs,
                    Parameters = node["parameters"] as JsonObject ?? new JsonObject(),
                    BreaksCycle = codegen["breaksCycle"]?.GetValue<bool>() == true,
                    LogPort = changeLog?["port"]?.GetValue<string>()?.Trim(),
                    LogOn = changeLog?["on"]?.GetValue<string>() ?? "ON",
                    LogOff = changeLog?["off"]?.GetValue<string>() ?? "OFF",
                    LogProvider = logProvider
                };

                // Зависимости берутся из паспорта: codegen.libraries → lib_deps в platformio.ini.
                ReadLibraries(codegen["libraries"], info.Libraries);
                ReadServices(codegen, info);
                ReadRuntimeSettings(codegen, info);
                result[id] = info;
            }
            catch (Exception ex)
            {
                Log.Write("паспорт " + file + ": " + ex.Message);
            }
        }

        return result;
    }

    /// <summary>
    /// codegen.provider.log из паспорта: блок умеет отдать журнал записей владельцу
    /// сервиса «log». Все четыре метода обязательны — иначе считается, что не умеет.
    /// </summary>
    private static LogProviderInfo? ReadLogProvider(JsonNode? node)
    {
        if (node is not JsonObject provider || provider["log"] is not JsonObject log)
        {
            return null;
        }

        var count = log["count"]?.GetValue<string>()?.Trim() ?? string.Empty;
        var timeAt = log["timeAt"]?.GetValue<string>()?.Trim() ?? string.Empty;
        var eventAt = log["eventAt"]?.GetValue<string>()?.Trim() ?? string.Empty;
        var keyAt = log["keyAt"]?.GetValue<string>()?.Trim() ?? string.Empty;
        if (count.Length == 0 || timeAt.Length == 0 || eventAt.Length == 0 || keyAt.Length == 0)
        {
            return null;
        }

        var whenAt = log["whenAt"]?.GetValue<string>()?.Trim() ?? string.Empty;
        return new LogProviderInfo(count, timeAt, eventAt, keyAt, whenAt);
    }

    /// <summary>
    /// codegen.services / codegen.registry: декларации взаимодействия блоков.
    /// Разбор общий — композер не знает имён конкретных блоков.
    /// </summary>
    private static void ReadServices(JsonObject codegen, PassportInfo info)
    {
        if (codegen["services"] is JsonObject services)
        {
            foreach (var (name, node) in services)
            {
                if (node is not JsonObject service)
                {
                    continue;
                }

                var attach = service["attach"]?.GetValue<string>()?.Trim() ?? string.Empty;
                var capacity = service["capacity"] is JsonValue value && value.TryGetValue<int>(out var declared)
                    ? declared
                    : 0;
                info.Services[name] = new ServiceInfo(attach, capacity);
            }
        }

        if (codegen["registry"] is JsonObject registry)
        {
            foreach (var (name, node) in registry)
            {
                if (node is not JsonObject role)
                {
                    continue;
                }

                info.Registry[name] = new RegistryInfo(
                    role["toggle"]?.GetValue<string>()?.Trim() ?? string.Empty,
                    role["value"]?.GetValue<string>()?.Trim() ?? string.Empty,
                    role["keyParam"]?.GetValue<string>()?.Trim() ?? string.Empty,
                    role["pulse"]?.GetValue<string>()?.Trim() ?? string.Empty,
                    role["state"]?.GetValue<string>()?.Trim() ?? string.Empty);
            }
        }
    }

    /// <summary>Разбирает летучие настройки блока и его роль поставщика рецептов.</summary>
    private static void ReadRuntimeSettings(JsonObject codegen, PassportInfo info)
    {
        if (codegen["runtimeSettings"] is JsonArray settings)
        {
            foreach (var node in settings.OfType<JsonObject>())
            {
                var tag = node["tag"]?.GetValue<string>()?.Trim() ?? string.Empty;
                var get = node["get"]?.GetValue<string>()?.Trim() ?? string.Empty;
                var set = node["set"]?.GetValue<string>()?.Trim() ?? string.Empty;
                if (tag.Length == 0 || get.Length == 0 || set.Length == 0)
                {
                    throw new InvalidOperationException("runtimeSettings: нужны tag, get и set (" + info.Id + ")");
                }

                var kind = node["type"]?.GetValue<string>()?.Trim().ToLowerInvariant() ?? "number";
                var min = node["min"]?.GetValue<double>() ?? 0;
                var max = node["max"]?.GetValue<double>() ?? 0;
                info.RuntimeSettings.Add(new RuntimeSettingInfo(tag, get, set, kind, min, max));
            }
        }

        if (codegen["programs"] is JsonObject programs)
        {
            info.ProgramsRead = programs["read"]?.GetValue<string>()?.Trim() ?? string.Empty;
            info.ProgramsCommand = programs["command"]?.GetValue<string>()?.Trim() ?? string.Empty;
            if (info.ProgramsRead.Length == 0 || info.ProgramsCommand.Length == 0)
            {
                throw new InvalidOperationException("codegen.programs: нужны read и command (" + info.Id + ")");
            }
        }
    }

    /// <summary>
    /// codegen.libraries из паспорта → список зависимостей PlatformIO.
    /// Паспорта встречаются в двух формах: массив строк («adafruit/DHT sensor library@^1.4.6»)
    /// и объект «имя: версия» (пустой объект = зависимостей нет). Обе поддерживаем:
    /// список попадает в platformio.ini как lib_deps, код программы о библиотеках не знает.
    /// </summary>
    private static void ReadLibraries(JsonNode? node, List<string> into)
    {
        switch (node)
        {
            case JsonArray array:
                foreach (var entry in array)
                {
                    var value = entry is JsonValue jsonValue && jsonValue.TryGetValue<string>(out var text) ? text : null;
                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        into.Add(value.Trim());
                    }
                }

                break;

            case JsonObject map:
                foreach (var pair in map)
                {
                    var name = pair.Key?.Trim() ?? string.Empty;
                    if (name.Length == 0)
                    {
                        continue;
                    }

                    var version = pair.Value switch
                    {
                        JsonValue scalar when scalar.TryGetValue<string>(out var text) => text,
                        JsonObject described when described["version"]?.GetValue<string>() is { } describedVersion => describedVersion,
                        _ => null
                    };

                    into.Add(string.IsNullOrWhiteSpace(version) ? name : name + "@" + version.Trim());
                }

                break;
        }
    }

    private static Dictionary<string, PortInfo> ReadPorts(JsonNode? codegenPorts, JsonNode? passportPorts, bool input)
    {
        var result = new Dictionary<string, PortInfo>(StringComparer.OrdinalIgnoreCase);
        var source = codegenPorts as JsonObject ?? passportPorts as JsonObject;
        if (source is not null && source.Count > 0 && source.First().Value is JsonObject)
        {
            foreach (var (key, value) in source)
            {
                if (value is not JsonObject port) continue;
                var type = port["type"]?.GetValue<string>() ?? "any";
                var method = port["method"]?.GetValue<string>()
                    ?? (input ? "set" + Capitalize(key) : key);
                result[key] = new PortInfo(key, type, method, port["default"],
                    port["defaultParam"]?.GetValue<string>());
            }

            return result;
        }

        if (passportPorts is JsonArray array)
        {
            foreach (var item in array.OfType<JsonObject>())
            {
                var key = item["id"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(key)) continue;
                var type = item["type"]?.GetValue<string>() ?? "any";
                result[key] = new PortInfo(key, type, input ? "set" + Capitalize(key) : key, null);
            }
        }

        return result;
    }

    private static List<BlockInfo> ReadBlocks(JsonObject scheme, Dictionary<string, PassportInfo> passports)
    {
        var result = new List<BlockInfo>();
        if (scheme["blocks"] is not JsonArray blocks) return result;

        foreach (var item in blocks.OfType<JsonObject>())
        {
            var id = item["id"]?.GetValue<string>();
            var passportId = item["passport"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(passportId)) continue;
            // Встроенная заметка холста: паспорта у неё нет, в C++ не входит.
            if (passportId.Equals("ui.note", StringComparison.OrdinalIgnoreCase)) continue;
            if (!passports.TryGetValue(passportId, out var passport))
            {
                throw new InvalidOperationException("нет паспорта для блока " + passportId);
            }
            // Визуальные заметки, монтаж и аппаратная инфографика живут только
            // в scheme.json: их контур определён папкой Visual, а не префиксом id.
            if (passport.VisualOnly) continue;

            result.Add(new BlockInfo(
                id,
                passportId,
                passport,
                item["params"] as JsonObject ?? new JsonObject(),
                item["x"]?.GetValue<double>() ?? 0,
                item["y"]?.GetValue<double>() ?? 0));
        }

        if (result.Count == 0)
        {
            throw new InvalidOperationException("схема пустая — добавьте блоки");
        }

        return result;
    }

    private static List<WireInfo> BypassVisualBlocks(
        JsonObject scheme, List<WireInfo> wires, Dictionary<string, PassportInfo> passports)
    {
        var visuals = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (scheme["blocks"] is JsonArray blocks)
        {
            foreach (var block in blocks.OfType<JsonObject>())
            {
                var id = block["id"]?.GetValue<string>();
                var passport = block["passport"]?.GetValue<string>() ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(id)
                    && passports.TryGetValue(passport, out var info)
                    && info.VisualOnly)
                {
                    visuals.Add(id);
                }
            }
        }

        if (visuals.Count == 0) return wires;

        static string BlockOf(string endpoint) => endpoint.Split('.')[0];
        static string PortOf(string endpoint)
        {
            var dot = endpoint.IndexOf('.');
            return dot < 0 ? string.Empty : endpoint[(dot + 1)..];
        }
        static int ChannelOf(string port)
        {
            if (port.Equals("in", StringComparison.OrdinalIgnoreCase)
                || port.Equals("out", StringComparison.OrdinalIgnoreCase))
            {
                return 1;
            }
            var digits = new string(port.Where(char.IsDigit).ToArray());
            return int.TryParse(digits, out var channel) ? channel : 1;
        }

        var outgoing = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var wire in wires.Where(w => visuals.Contains(BlockOf(w.From))))
        {
            var key = BlockOf(wire.From) + "#" + ChannelOf(PortOf(wire.From));
            if (!outgoing.TryGetValue(key, out var list))
            {
                list = new List<string>();
                outgoing[key] = list;
            }
            list.Add(wire.To);
        }

        var result = new List<WireInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string from, string to)
        {
            var key = from + " → " + to;
            if (seen.Add(key)) result.Add(new WireInfo(from, to));
        }

        void Walk(string visual, int channel, string source, HashSet<string> visited)
        {
            var key = visual + "#" + channel;
            if (!visited.Add(key)) return;
            if (outgoing.TryGetValue(key, out var targets))
            {
                foreach (var target in targets)
                {
                    var targetBlock = BlockOf(target);
                    if (visuals.Contains(targetBlock))
                    {
                        Walk(targetBlock, ChannelOf(PortOf(target)), source, visited);
                    }
                    else
                    {
                        Add(source, target);
                    }
                }
            }
            visited.Remove(key);
        }

        foreach (var wire in wires)
        {
            var targetBlock = BlockOf(wire.To);
            if (!visuals.Contains(targetBlock)) continue;
            if (visuals.Contains(BlockOf(wire.From))) continue;
            Walk(targetBlock, ChannelOf(PortOf(wire.To)), wire.From,
                new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        }

        result.AddRange(wires.Where(w => !visuals.Contains(BlockOf(w.From)) && !visuals.Contains(BlockOf(w.To))));
        return result;
    }

    private static List<WireInfo> ReadWires(JsonObject scheme)
    {
        var result = new List<WireInfo>();
        if (scheme["wires"] is not JsonArray wires) return result;
        foreach (var item in wires.OfType<JsonObject>())
        {
            var from = item["from"]?.GetValue<string>();
            var to = item["to"]?.GetValue<string>();
            if (!string.IsNullOrWhiteSpace(from) && !string.IsNullOrWhiteSpace(to))
            {
                result.Add(new WireInfo(from, to));
            }
        }

        return result;
    }

    private static List<BlockInfo> OrderBlocks(List<BlockInfo> blocks, List<WireInfo> wires)
    {
        var byId = blocks.ToDictionary(b => b.Id, StringComparer.OrdinalIgnoreCase);
        var incoming = blocks.ToDictionary(b => b.Id, _ => 0, StringComparer.OrdinalIgnoreCase);
        var outgoing = blocks.ToDictionary(b => b.Id, _ => new List<string>(), StringComparer.OrdinalIgnoreCase);

        foreach (var wire in wires)
        {
            var fromBlock = wire.From.Split('.')[0];
            var toBlock = wire.To.Split('.')[0];
            if (!byId.ContainsKey(fromBlock) || !byId.ContainsKey(toBlock))
            {
                throw new InvalidOperationException("провод ссылается на несуществующий блок: " + wire.From + " → " + wire.To);
            }

            if (fromBlock.Equals(toBlock, StringComparison.OrdinalIgnoreCase))
            {
                // Внутренний шлейф аппаратного блока (X0 → Y2) — не цикл FBD:
                // вход и выход принадлежат одному паспорту ПЛК.
                continue;
            }

            // Обратная связь: входы блока-задержки и hardware-блока не участвуют
            // в топологической сортировке. Задержка объявляет разрыв цикла в своём
            // паспорте (codegen.breaksCycle), поэтому имён блоков здесь нет.
            if (byId.TryGetValue(toBlock, out var targetBlock)
                && (targetBlock.Passport.Kind.Equals("hardware", StringComparison.OrdinalIgnoreCase)
                    || targetBlock.Passport.BreaksCycle))
            {
                continue;
            }

            outgoing[fromBlock].Add(toBlock);
            incoming[toBlock]++;
        }

        var queue = new Queue<string>(blocks.Where(b => incoming[b.Id] == 0).Select(b => b.Id));
        var order = new List<BlockInfo>();
        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            order.Add(byId[id]);
            foreach (var next in outgoing[id])
            {
                if (--incoming[next] == 0) queue.Enqueue(next);
            }
        }

        if (order.Count != blocks.Count)
        {
            throw new InvalidOperationException("в схеме есть цикл из блоков — FBD-композер такое не собирает");
        }

        return order;
    }

    /// <summary>
    /// Проверка контракта сервисов: один владелец, у участников объявлены роли и параметр
    /// ключа, ключи не повторяются, участников не больше вместимости владельца.
    /// Возвращает разобранный план; при нарушении — исключение с понятным текстом.
    /// </summary>
    private static ServicesPlan PlanServices(List<BlockInfo> blocks)
    {
        BlockInfo? UniqueHost(string service)
        {
            var hosts = blocks
                .Where(b => b.Passport.Services.ContainsKey(service))
                .ToList();
            if (hosts.Count > 1)
            {
                throw new InvalidOperationException(
                    "сервис «" + service + "» объявлен у нескольких блоков (" +
                    string.Join(", ", hosts.Select(b => b.Id)) + "): владелец должен быть один");
            }

            var host = hosts.FirstOrDefault();
            if (host is not null && host.Passport.Services[service].Attach.Length == 0)
            {
                throw new InvalidOperationException(
                    "блок " + host.Id + ": у сервиса «" + service + "» не указан attach");
            }

            return host;
        }

        var signalsHost = UniqueHost("signals");
        var switchesHost = UniqueHost("switches");
        var logHost = UniqueHost("log");

        var participants = new List<(BlockInfo Block, RegistryInfo Role)>();
        foreach (var block in blocks)
        {
            if (!block.Passport.Registry.TryGetValue("switches", out var role))
            {
                continue;
            }

            if (switchesHost is null)
            {
                throw new InvalidOperationException(
                    "блок " + block.Id + " объявляет участие в сервисе «switches», но владельца в схеме нет: " +
                    "нужен блок с codegen.services.switches");
            }

            if (role.Toggle.Length == 0 || role.Value.Length == 0)
            {
                throw new InvalidOperationException(
                    "блок " + block.Id + ": в codegen.registry.switches нужны toggle и value");
            }

            if (role.KeyParam.Length == 0 || !block.Passport.Parameters.ContainsKey(role.KeyParam))
            {
                throw new InvalidOperationException(
                    "блок " + block.Id + ": keyParam «" + role.KeyParam + "» не объявлен в parameters паспорта");
            }

            participants.Add((block, role));
        }

        // Ключ — адрес тумблера в команде: повтор означал бы «нажми не тот».
        var duplicate = participants
            .Select(p => SwitchKey(p.Block, p.Role.KeyParam))
            .GroupBy(key => key, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
        {
            throw new InvalidOperationException("ключ переключателя «" + duplicate.Key + "» повторяется в схеме");
        }

        var capacity = switchesHost?.Passport.Services["switches"].Capacity ?? 0;
        if (participants.Count > capacity)
        {
            throw new InvalidOperationException(
                "переключателей " + participants.Count + ", а владелец " + switchesHost!.Id + " вмещает " +
                (capacity > 0 ? capacity.ToString() : "0 (вместимость не объявлена)") +
                " — увеличьте codegen.services.switches.capacity или уберите лишние тумблеры");
        }

        // Числовые органы панели (слайдер, ввод числа): у сервера свой список.
        var numbersHost = UniqueHost("numbers");
        var numbers = new List<(BlockInfo Block, RegistryInfo Role)>();
        foreach (var block in blocks)
        {
            if (!block.Passport.Registry.TryGetValue("numbers", out var numberRole))
            {
                continue;
            }

            if (numbersHost is null)
            {
                throw new InvalidOperationException(
                    "блок " + block.Id + " объявляет участие в сервисе «numbers», но владельца в схеме нет: " +
                    "нужен блок с codegen.services.numbers");
            }

            if (numberRole.Toggle.Length == 0 || numberRole.Value.Length == 0)
            {
                throw new InvalidOperationException(
                    "блок " + block.Id + ": в codegen.registry.numbers нужны toggle (запись) и value (чтение)");
            }

            if (numberRole.KeyParam.Length == 0 || !block.Passport.Parameters.ContainsKey(numberRole.KeyParam))
            {
                throw new InvalidOperationException(
                    "блок " + block.Id + ": keyParam «" + numberRole.KeyParam + "» не объявлен в parameters паспорта");
            }

            numbers.Add((block, numberRole));
        }

        var numberCapacity = numbersHost?.Passport.Services["numbers"].Capacity ?? 0;
        if (numbers.Count > numberCapacity)
        {
            throw new InvalidOperationException(
                "числовых органов " + numbers.Count + ", а владелец " + numbersHost!.Id + " вмещает " +
                (numberCapacity > 0 ? numberCapacity.ToString() : "0 (вместимость не объявлена)") +
                " — увеличьте codegen.services.numbers.capacity");
        }

        // Wi-Fi: ключ блока net.wifi регистрируется у веб-сервера. Команды wifi.save/
        // wifi.forget принимаются только для ключа, который есть в схеме.
        var wifiHost = UniqueHost("wifi");
        var wifi = new List<(BlockInfo Block, RegistryInfo Role)>();
        foreach (var block in blocks)
        {
            if (!block.Passport.Registry.TryGetValue("wifi", out var wifiRole))
            {
                continue;
            }

            if (wifiHost is null)
            {
                throw new InvalidOperationException(
                    "блок " + block.Id + " объявляет участие в сервисе «wifi», но владельца в схеме нет: " +
                    "нужен блок с codegen.services.wifi");
            }

            if (wifiRole.KeyParam.Length == 0 || !block.Passport.Parameters.ContainsKey(wifiRole.KeyParam))
            {
                throw new InvalidOperationException(
                    "блок " + block.Id + ": keyParam «" + wifiRole.KeyParam + "» не объявлен в parameters паспорта");
            }

            wifi.Add((block, wifiRole));
        }

        var wifiCapacity = wifiHost?.Passport.Services["wifi"].Capacity ?? 0;
        if (wifi.Count > wifiCapacity)
        {
            throw new InvalidOperationException(
                "Wi-Fi блоков " + wifi.Count + ", а веб-сервер вмещает " +
                (wifiCapacity > 0 ? wifiCapacity.ToString() : "0 (вместимость не объявлена)") +
                " — увеличьте codegen.services.wifi.capacity");
        }

        // Настройки блоков с веб-панели (например, часы): ключ регистрируется у сервера,
        // команды settings.set / settings.reset принимаются только для ключа из схемы.
        var settingsHost = UniqueHost("settings");
        var settings = new List<(BlockInfo Block, RegistryInfo Role)>();
        foreach (var block in blocks)
        {
            if (!block.Passport.Registry.TryGetValue("settings", out var settingsRole))
            {
                continue;
            }

            if (settingsHost is null)
            {
                throw new InvalidOperationException(
                    "блок " + block.Id + " объявляет участие в сервисе «settings», но владельца в схеме нет: " +
                    "нужен блок с codegen.services.settings");
            }

            if (settingsRole.Toggle.Length == 0 || settingsRole.Value.Length == 0 || settingsRole.Pulse.Length == 0)
            {
                throw new InvalidOperationException(
                    "блок " + block.Id + ": в codegen.registry.settings нужны toggle (запись), value (чтение) и pulse (сброс)");
            }

            if (settingsRole.KeyParam.Length == 0 || !block.Passport.Parameters.ContainsKey(settingsRole.KeyParam))
            {
                throw new InvalidOperationException(
                    "блок " + block.Id + ": keyParam «" + settingsRole.KeyParam + "» не объявлен в parameters паспорта");
            }

            settings.Add((block, settingsRole));
        }

        var duplicateSettings = settings
            .Select(p => SwitchKey(p.Block, p.Role.KeyParam))
            .GroupBy(key => key, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicateSettings is not null)
        {
            throw new InvalidOperationException("ключ настроек «" + duplicateSettings.Key + "» повторяется в схеме");
        }

        var settingsCapacity = settingsHost?.Passport.Services["settings"].Capacity ?? 0;
        if (settings.Count > settingsCapacity)
        {
            throw new InvalidOperationException(
                "блоков настроек " + settings.Count + ", а веб-сервер вмещает " +
                (settingsCapacity > 0 ? settingsCapacity.ToString() : "0 (вместимость не объявлена)") +
                " — увеличьте codegen.services.settings.capacity");
        }

        return new ServicesPlan(signalsHost, switchesHost, participants, capacity,
            numbersHost, numbers, numberCapacity, wifiHost, wifi, wifiCapacity,
            settingsHost, settings, settingsCapacity, logHost);
    }

    /// <summary>
    /// Ключ переключателя для панели: значение параметра, объявленного в паспорте
    /// (например key), иначе id блока. В ключе только буквы, цифры, «_» и «-».
    /// </summary>
    private static string SwitchKey(BlockInfo block, string keyParam)
    {
        var raw = keyParam.Length > 0
                  && block.Parameters[keyParam] is JsonValue value
                  && value.TryGetValue<string>(out var text)
            ? text.Trim()
            : string.Empty;
        if (raw.Length == 0
            && keyParam.Length > 0
            && block.Passport.Parameters[keyParam] is JsonObject parameter
            && parameter["default"] is JsonValue fallback
            && fallback.TryGetValue<string>(out var defaultText))
        {
            raw = defaultText.Trim();
        }

        var clean = new string(raw.Where(c => char.IsLetterOrDigit(c) || c == '_' || c == '-').ToArray());
        return clean.Length > 0 ? clean : block.Id;
    }

    private static string Compose(
        List<BlockInfo> blocks,
        List<WireInfo> wires,
        List<BlockInfo> order,
        Dictionary<string, PassportInfo> passports,
        string root,
        string? projectDir)
    {
        var templateByClass = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var blocksByKey = blocks.ToDictionary(b => b.Id, StringComparer.OrdinalIgnoreCase);
        var wiresByTarget = wires
            .GroupBy(w => w.To.Split('.')[0], StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        foreach (var block in blocks)
        {
            var passport = block.Passport;
            // Паспорт без генерации — визуальный эталон (например, новые Веб-кубики):
            // говорим это прямо, а не проваливаемся в «нет шаблона» с путём к папке.
            if (string.IsNullOrWhiteSpace(passport.Snippet))
            {
                throw new InvalidOperationException(
                    "блок " + passport.Id + " — визуальный эталон: генерация кода для него ещё не сделана");
            }

            var snippetPath = UserStandart.FindTemplate(root, passport.Snippet);
            if (snippetPath is null)
            {
                var masterPath = Path.Combine(root, "Codegen", "Templates",
                    passport.Snippet.Replace('/', Path.DirectorySeparatorChar));
                throw new InvalidOperationException("нет шаблона для " + passport.Id + ": " + masterPath +
                    " (или в " + UserStandart.TemplatesFolder(root) + ")");
            }

            var snippetText = File.ReadAllText(snippetPath);
            if (snippetText.Contains("@@PROGRAM_DEFAULTS@@", StringComparison.Ordinal))
            {
                snippetText = snippetText.Replace("@@PROGRAM_DEFAULTS@@", BuildProgramDefaultsCpp(projectDir));
            }

            templateByClass[passport.ClassName] = snippetText;
        }

        // Декларации взаимодействия блоков проверяем до генерации кода:
        // ошибка должна остановить сборку, а не молча отбросить переключатель.
        var services = PlanServices(blocks);

        var sb = new StringBuilder();
        sb.AppendLine("/* Сгенерировано SiaPLC-FBD-Mini · " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " */");
        sb.AppendLine("#include <Arduino.h>");
        // Журналу нужны часы: после синхронизации NTP время берётся из системных,
        // до неё — честный счёт от запуска платы.
        sb.AppendLine("#include <time.h>");
        sb.AppendLine();
        sb.AppendLine("#define FBD_DEVICE_NS " + CppString(StorageNamespace(projectDir)));
        // Версия прошивки — версия собранного FBD-Mini, время — реальный момент
        // компиляции этого main.cpp компилятором (макросы C++), а не время старта.
        sb.AppendLine("#define FBD_FIRMWARE_VERSION " + CppString(BuildInfo.Semver));
        sb.AppendLine("#define FBD_FIRMWARE_BUILD_DATE __DATE__");
        sb.AppendLine("#define FBD_FIRMWARE_BUILD_TIME __TIME__");
        sb.AppendLine();
        sb.AppendLine(HalCode());

        // Вместимость реестра — один источник истины: паспорт владельца сервиса.
        // Шаблон панели берёт число отсюда и не держит своего лимита.
        if (services.SwitchCapacity > 0)
        {
            sb.AppendLine("#define FBD_MAX_SWITCHES " + services.SwitchCapacity);
            sb.AppendLine();
        }

        // WebPage объявляет publishRaw; шапка и другие блоки пользуются им,
        // поэтому этот шаблон всегда идёт первым в собранном main.cpp.
        var templatesToEmit = new List<KeyValuePair<string, string>>();
        if (templateByClass.TryGetValue("WebPage", out var webPageTemplate))
        {
            templatesToEmit.Add(new KeyValuePair<string, string>("WebPage", webPageTemplate));
        }
        templatesToEmit.AddRange(templateByClass.Where(pair =>
            !pair.Key.Equals("WebPage", StringComparison.OrdinalIgnoreCase)));

        foreach (var (_, template) in templatesToEmit)
        {
            sb.AppendLine(template.Trim());
            sb.AppendLine();
        }

        foreach (var block in blocks)
        {
            sb.AppendLine($"{block.Passport.ClassName}* {Var(block.Id)} = nullptr;");
            if (block.Passport.HasChangeLog)
            {
                sb.AppendLine($"bool {Var(block.Id)}_last = false;");
            }
        }

        sb.AppendLine();
        sb.AppendLine("static uint32_t g_now = 0;");
        sb.AppendLine();

        // Настройки устройства: летучая запись в NVS + чтение для /api/settings.
        // Код собирается из runtimeSettings паспортов блоков и текущего device-settings.json.
        var runtimeSettingsCode = BuildRuntimeSettingsCpp(blocks, projectDir);
        if (runtimeSettingsCode.Length > 0)
        {
            sb.AppendLine(runtimeSettingsCode);
            sb.AppendLine();
        }

        // Функция значений выходов блоков для живого монитора на холсте.
        if (services.SignalsHost is not null)
        {
            // Хелперы JSON: собираем по одному полю, без operator+ между String и char*.
            sb.AppendLine("static void jsonAddBool(String& s, const char* key, bool v) {");
            sb.AppendLine("  s += '\\\"'; s += key; s += \"\\\":\"; s += (v ? '1' : '0'); s += ',';");
            sb.AppendLine("}");
            sb.AppendLine("static void jsonAddFloat(String& s, const char* key, float v) {");
            sb.AppendLine("  s += '\\\"'; s += key; s += \"\\\":\";");
            // В JSON нет ни NAN, ни бесконечностей: любое неконечное число — «значения нет».
            sb.AppendLine("  if (!isfinite(v)) { s += \"null\"; } else { s += String(v, 2); }");
            sb.AppendLine("  s += ',';");
            sb.AppendLine("}");
            sb.AppendLine("static void jsonAddString(String& s, const char* key, const String& v) {");
            sb.AppendLine("  s += '\\\"'; s += key; s += \"\\\":\\\"\";");
            sb.AppendLine("  for (size_t i = 0; i < v.length(); i++) {");
            sb.AppendLine("    char c = v[i];");
            sb.AppendLine("    if (c == '\\\"' || c == '\\\\') s += '\\\\';");
            sb.AppendLine("    s += c;");
            sb.AppendLine("  }");
            sb.AppendLine("  s += \"\\\",\";");
            sb.AppendLine("}");
            sb.AppendLine();
            sb.AppendLine("static String fbdSignals() {");
            sb.AppendLine("  String json = \"{\";");
            foreach (var block in blocks)
            {
                // Методы выходов берём из паспорта: имена выходов и методов могут не совпадать
                // (например, выход «celsius», а метод «temperature»).
                foreach (var port in block.Passport.Outputs.Values)
                {
                    if (string.IsNullOrWhiteSpace(port.Method))
                    {
                        continue;
                    }

                    var type = port.Type.ToLowerInvariant();
                    var key = "\"" + block.Id + "." + port.Id + "\"";
                    var call = Var(block.Id) + "->" + port.Method + "()";

                    sb.AppendLine(type switch
                    {
                        "string" => "  jsonAddString(json, " + key + ", " + call + ");",
                        "bool" => "  jsonAddBool(json, " + key + ", " + call + ");",
                        _ => "  jsonAddFloat(json, " + key + ", " + call + ");"
                    });
                }
            }

            sb.AppendLine("  if (json.endsWith(\",\")) { json.remove(json.length() - 1); }");
            sb.AppendLine("  json += \",\\\"done\\\":1}\";");
            sb.AppendLine("  return json;");
            sb.AppendLine("}");
            sb.AppendLine();
        }

        // Журнал событий: владельцу сервиса «log» отдаём функцию с массивом записей.
        // Блок-поставщик и имена методов читаются из паспорта (codegen.provider.log):
        // композер не ищет журнал по ID и не знает его класса.
        var logProviders = blocks.Where(b => b.Passport.LogProvider is not null).ToList();
        if (logProviders.Count > 1)
        {
            throw new InvalidOperationException(
                "журнал событий объявлен у нескольких блоков (" +
                string.Join(", ", logProviders.Select(b => b.Id)) + "): поставщик должен быть один");
        }

        var logProvider = logProviders.FirstOrDefault();
        if (services.LogHost is not null && logProvider?.Passport.LogProvider is { } log)
        {
            var logVar = Var(logProvider.Id);
            sb.AppendLine("// Журнал событий для панели: время (настоящее, если часы синхронизированы,");
            sb.AppendLine("// иначе +ЧЧ:ММ:СС от запуска), код события и код ключа.");
            sb.AppendLine("static String fbdLog() {");
            sb.AppendLine("  String json = \"[\";");
            sb.AppendLine("  time_t epoch = time(nullptr);");
            sb.AppendLine("  bool clockReady = epoch > 1600000000;");
            sb.AppendLine("  uint32_t uptime = millis() / 1000;");
            sb.AppendLine($"  int total = {logVar}->{log.Count}();");
            sb.AppendLine("  for (int i = 0; i < total; i++) {");
            sb.AppendLine("    if (i) json += ',';");
            sb.AppendLine($"    uint32_t at = {logVar}->{log.TimeAt}(i) / 1000;");
            sb.AppendLine($"    int code = {logVar}->{log.EventAt}(i);");
            sb.AppendLine($"    long key = {logVar}->{log.KeyAt}(i);");
            sb.AppendLine("    char clock[12];");
            if (log.WhenAt.Length > 0)
            {
                sb.AppendLine($"    int32_t when = {logVar}->{log.WhenAt}(i);");
            }
            else
            {
                sb.AppendLine("    int32_t when = 0;");
            }

            sb.AppendLine("    if (when > 1600000000) {");
            sb.AppendLine("      // Время записи сохранено вместе с событием (журнал пережил перезагрузку).");
            sb.AppendLine("      time_t stamp = static_cast<time_t>(when);");
            sb.AppendLine("      struct tm local;");
            sb.AppendLine("      localtime_r(&stamp, &local);");
            sb.AppendLine("      snprintf(clock, sizeof(clock), \"%02d:%02d:%02d\", local.tm_hour, local.tm_min, local.tm_sec);");
            sb.AppendLine("    } else if (at == 0) {");
            sb.AppendLine("      // Запись из прошлой жизни платы, без времени: не выдумываем.");
            sb.AppendLine("      snprintf(clock, sizeof(clock), \"--:--:--\");");
            sb.AppendLine("    } else if (clockReady && at <= uptime) {");
            sb.AppendLine("      // Запись сделана at секунд назад: отнимаем возраст от текущего времени.");
            sb.AppendLine("      uint32_t age = uptime - at;");
            sb.AppendLine("      time_t stamp = epoch - static_cast<time_t>(age);");
            sb.AppendLine("      struct tm local;");
            sb.AppendLine("      localtime_r(&stamp, &local);");
            sb.AppendLine("      snprintf(clock, sizeof(clock), \"%02d:%02d:%02d\", local.tm_hour, local.tm_min, local.tm_sec);");
            sb.AppendLine("    } else if (at <= uptime) {");
            sb.AppendLine("      snprintf(clock, sizeof(clock), \"+%02u:%02u:%02u\",");
            sb.AppendLine("               (unsigned)(at / 3600), (unsigned)((at / 60) % 60), (unsigned)(at % 60));");
            sb.AppendLine("    } else {");
            sb.AppendLine("      snprintf(clock, sizeof(clock), \"--:--:--\");");
            sb.AppendLine("    }");
            sb.AppendLine("    json += \"{\\\"time\\\":\\\"\"; json += clock;");
            sb.AppendLine("    json += \"\\\",\\\"level\\\":\\\"\";");
            sb.AppendLine("    json += (code == 3 || code == 9 || code == 11 || code == 14) ? \"bad\" : ((code == 1 || code == 2 || code == 7 || code == 8) ? \"ok\" : \"info\");");
            sb.AppendLine("    json += \"\\\",\\\"text\\\":\\\"\";");
            sb.AppendLine("    json += (code == 1) ? \"Открыто картой\" : (code == 2) ? \"Открыто кнопкой\"");
            sb.AppendLine("          : (code == 3) ? \"Отказ\" : (code == 4) ? \"Ключ добавлен\"");
            sb.AppendLine("          : (code == 5) ? \"Ключ удалён\" : (code == 6) ? \"Вызов квартиры\"");
            sb.AppendLine("          : (code == 7) ? \"Трубку взяли\" : (code == 8) ? \"Открыто из квартиры\"");
            sb.AppendLine("          : (code == 9) ? \"Обрыв линии\" : (code == 10) ? \"Линия занята\"");
            sb.AppendLine("          : (code == 11) ? \"Вызов не пошёл\" : (code == 12) ? \"Разговор окончен\"");
            sb.AppendLine("          : (code == 13) ? \"Трубку положили\" : (code == 14) ? \"Замыкание линии\" : \"Событие\";");
            sb.AppendLine("    if (code != 2 && key != 0) { json += \" \"; json += String(key); }");
            sb.AppendLine("    json += \"\\\",\\\"key\\\":\";");
            sb.AppendLine("    json += String(code == 2 ? 0 : key);");
            sb.AppendLine("    json += \"}\";");
            sb.AppendLine("  }");
            sb.AppendLine("  json += \"]\";");
            sb.AppendLine("  return json;");
            sb.AppendLine("}");
            sb.AppendLine();
        }

        sb.AppendLine("void setup() {");
        sb.AppendLine("  Serial.begin(115200);");
        sb.AppendLine("  Serial.println(\"SiaPLC-FBD-Mini ready\");");
        foreach (var block in order)
        {
            var args = ConstructorArgs(block);
            sb.AppendLine($"  {Var(block.Id)} = new {block.Passport.ClassName}({args});");
            sb.AppendLine($"  {Var(block.Id)}->{block.Passport.BeginMethod}();");
        }

        if (runtimeSettingsCode.Length > 0)
        {
            sb.AppendLine("  fbdRuntimeSettingsBegin();");
        }

        // Сервисы: участники регистрируются у владельца и получают функцию монитора.
        // Кто здесь владелец и кто участник — решают только паспорта.
        if (services.SignalsHost is not null)
        {
            var attach = services.SignalsHost.Passport.Services["signals"].Attach;
            sb.AppendLine($"  {Var(services.SignalsHost.Id)}->{attach}(fbdSignals);");
        }

        if (services.LogHost is not null && logProvider?.Passport.LogProvider is not null)
        {
            var attachLog = services.LogHost.Passport.Services["log"].Attach;
            sb.AppendLine($"  {Var(services.LogHost.Id)}->{attachLog}(fbdLog);");
        }

        if (services.SwitchesHost is not null)
        {
            var attach = services.SwitchesHost.Passport.Services["switches"].Attach;
            foreach (var (block, role) in services.Switches)
            {
                // Ключ переключателя — из параметра, объявленного в паспорте (params.key),
                // иначе id блока: по нему команда находит нужный тумблер, когда их несколько.
                sb.AppendLine($"  {Var(services.SwitchesHost.Id)}->{attach}(\"{SwitchKey(block, role.KeyParam)}\", {Var(block.Id)},");
                sb.AppendLine($"      [](void* p) {{ static_cast<{block.Passport.ClassName}*>(p)->{role.Toggle}(); }},");
                sb.AppendLine($"      [](void* p) {{ return static_cast<{block.Passport.ClassName}*>(p)->{role.Value}(); }},");
                // Импульс объявляется паспортом (registry.switches.pulse), а не догадкой
                // композера: кнопка получает свою функцию, переключатель — nullptr.
                sb.AppendLine(role.Pulse.Length > 0
                    ? $"      [](void* p) {{ static_cast<{block.Passport.ClassName}*>(p)->{role.Pulse}(); }});"
                    : "      nullptr);");
            }
        }

        if (services.NumbersHost is not null)
        {
            var attachNumber = services.NumbersHost.Passport.Services["numbers"].Attach;
            foreach (var (block, role) in services.Numbers)
            {
                // Ключ числа — из параметра паспорта: по нему команда находит нужный орган.
                sb.AppendLine($"  {Var(services.NumbersHost.Id)}->{attachNumber}(\"{SwitchKey(block, role.KeyParam)}\", {Var(block.Id)},");
                sb.AppendLine($"      [](void* p, float v) {{ static_cast<{block.Passport.ClassName}*>(p)->{role.Toggle}(v); }},");
                sb.AppendLine($"      [](void* p) {{ return static_cast<{block.Passport.ClassName}*>(p)->{role.Value}(); }});");
            }
        }

        if (services.WifiHost is not null)
        {
            var attachWifi = services.WifiHost.Passport.Services["wifi"].Attach;
            foreach (var (block, role) in services.Wifi)
            {
                // Wi-Fi: ключ и состояние (SSID, AP, IP) отдаёт сам блок сети.
                var status = role.State.Length > 0
                    ? $"[](void* p) {{ return static_cast<{block.Passport.ClassName}*>(p)->{role.State}(); }}"
                    : "nullptr";
                sb.AppendLine($"  {Var(services.WifiHost.Id)}->{attachWifi}(\"{SwitchKey(block, role.KeyParam)}\", {Var(block.Id)}, {status});");
            }
        }

        if (services.SettingsHost is not null)
        {
            var attachSettings = services.SettingsHost.Passport.Services["settings"].Attach;
            foreach (var (block, role) in services.Settings)
            {
                // Настройки блока: чтение JSON, запись одного поля и сброс к умолчаниям.
                sb.AppendLine($"  {Var(services.SettingsHost.Id)}->{attachSettings}(\"{SwitchKey(block, role.KeyParam)}\", {Var(block.Id)},");
                sb.AppendLine($"      [](void* p) {{ return static_cast<{block.Passport.ClassName}*>(p)->{role.Value}(); }},");
                sb.AppendLine($"      [](void* p, const String& field, const String& value) {{ return static_cast<{block.Passport.ClassName}*>(p)->{role.Toggle}(field, value); }},");
                sb.AppendLine($"      [](void* p) {{ return static_cast<{block.Passport.ClassName}*>(p)->{role.Pulse}(); }});");
            }

            if (runtimeSettingsCode.Length > 0)
            {
                sb.AppendLine($"  {Var(services.SettingsHost.Id)}->attachRuntimeSettings(fbdRuntimeSettingsJson, fbdRuntimeSettingsCommand);");
            }

            var programsProvider = blocks.FirstOrDefault(block =>
                block.Passport.ProgramsRead.Length > 0 && block.Passport.ProgramsCommand.Length > 0);
            if (programsProvider is not null)
            {
                var providerClass = programsProvider.Passport.ClassName;
                var providerVar = Var(programsProvider.Id);
                var hostVar = Var(services.SettingsHost.Id);
                sb.AppendLine($"  {hostVar}->attachPrograms({providerVar},");
                sb.AppendLine($"      [](void* p) {{ return static_cast<{providerClass}*>(p)->{programsProvider.Passport.ProgramsRead}(); }},");
                sb.AppendLine($"      [](void* p, const String& action, const String& body) {{ return static_cast<{providerClass}*>(p)->{programsProvider.Passport.ProgramsCommand}(action, body); }});");
            }
        }

        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("void loop() {");
        sb.AppendLine("  g_now = millis();");
        foreach (var block in order)
        {
            // Есть ли у блока вообще входящие провода: от этого зависит, показывать
            // ли «значение по умолчанию» экранного блока. Как только данные пришли,
            // дефолт уступает живому значению.
            var blockHasIncoming = wiresByTarget.TryGetValue(block.Id, out var incomingAny)
                && incomingAny.Count > 0;
            // значения по умолчанию для неподключённых входов
            foreach (var port in block.Passport.Inputs.Values)
            {
                var wired = wiresByTarget.TryGetValue(block.Id, out var list)
                    && list.Any(w => w.To.Split('.').ElementAtOrDefault(1) == port.Id);
                if (!wired)
                {
                    // Пустой String("") — особый «сброс на живое значение» только для
                    // текстовых экранных входов (hmi.web_display.text). Числовые defaultParam
                    // (hysteresis.target, time.split.gmtOffset) остаются значением параметра.
                    var literal = port.DefaultParam is { Length: > 0 } && blockHasIncoming && port.Type == "string"
                        ? "String(\"\")"
                        : DefaultLiteral(port, block);
                    sb.AppendLine($"  {Var(block.Id)}->{port.Method}({literal});");
                }
            }

            if (!block.Passport.BreaksCycle && wiresByTarget.TryGetValue(block.Id, out var incoming))
            {
                foreach (var wire in incoming)
                {
                    var partsFrom = wire.From.Split('.');
                    var partsTo = wire.To.Split('.');
                    if (partsFrom.Length != 2 || partsTo.Length != 2) continue;
                    if (!blocksByKey.TryGetValue(partsFrom[0], out var source)) continue;
                    if (!source.Passport.Outputs.TryGetValue(partsFrom[1], out var sourcePort)) continue;
                    if (!block.Passport.Inputs.TryGetValue(partsTo[1], out var targetPort)) continue;
                    sb.AppendLine($"  {Var(block.Id)}->{targetPort.Method}({Var(source.Id)}->{sourcePort.Method}());");
                }
            }

            sb.AppendLine($"  {Var(block.Id)}->{block.Passport.UpdateMethod}(g_now);");
            // Журнал смены выхода: что печатать и какими словами, решает паспорт
            // (codegen.changeLog). Композер не ищет конкретные блоки по ID.
            if (block.Passport.HasChangeLog
                && block.Passport.Outputs.TryGetValue(block.Passport.LogPort!, out var logged))
            {
                var value = Var(block.Id) + "_value";
                var on = JsonSerializer.Serialize(block.Passport.LogOn);
                var off = JsonSerializer.Serialize(block.Passport.LogOff);
                sb.AppendLine($"  bool {value} = {Var(block.Id)}->{logged.Method}();");
                sb.AppendLine($"  if ({value} != {Var(block.Id)}_last) {{ Serial.println({value} ? {on} : {off}); {Var(block.Id)}_last = {value}; }}");
            }
        }

        // ── фаза захвата задержек ──────────────────────────────────────────
        // Вход блока-задержки читается после того, как отработали все блоки скана.
        // Поэтому out() задержки всегда равен значению источника с прошлого скана —
        // ровно один такт, независимо от порядка блоков в scheme.json.
        var lateWires = new List<string>();
        foreach (var block in order)
        {
            if (!block.Passport.BreaksCycle || !wiresByTarget.TryGetValue(block.Id, out var incoming))
            {
                continue;
            }

            foreach (var wire in incoming)
            {
                var partsFrom = wire.From.Split('.');
                var partsTo = wire.To.Split('.');
                if (partsFrom.Length != 2 || partsTo.Length != 2) continue;
                if (!blocksByKey.TryGetValue(partsFrom[0], out var source)) continue;
                if (!source.Passport.Outputs.TryGetValue(partsFrom[1], out var sourcePort)) continue;
                if (!block.Passport.Inputs.TryGetValue(partsTo[1], out var targetPort)) continue;

                var call = "  " + Var(block.Id) + "->" + targetPort.Method + "(" +
                           Var(source.Id) + "->" + sourcePort.Method + "());";
                if (!lateWires.Contains(call))
                {
                    lateWires.Add(call);
                }
            }
        }

        if (lateWires.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("  // Задержки: захват входов в конце скана (значение уйдёт в следующий скан).");
            foreach (var call in lateWires)
            {
                sb.AppendLine(call);
            }
        }

        sb.AppendLine("}");
        return sb.ToString();
    }

    private static string HalCode() => string.Join(Environment.NewLine, new[]
    {
        "#include <Wire.h>",
        "class FbdHal {",
        " public:",
        "  void pinModeInput(int pin, bool pullup) { pinMode(pin, pullup ? INPUT_PULLUP : INPUT); }",
        "  void pinModeOutput(int pin) { pinMode(pin, OUTPUT); }",
        "  int digitalRead(int pin) { return ::digitalRead(pin); }",
        "  void digitalWrite(int pin, int value) { ::digitalWrite(pin, value); }",
        "  int analogRead(int pin) { return ::analogRead(pin); }",
        "  void analogReadResolution(int bits) { ::analogReadResolution(bits); }",
        "  void i2cBegin() { Wire.begin(); }",
        "  uint32_t millis() { return ::millis(); }",
        "  void delayMicroseconds(uint32_t us) { ::delayMicroseconds(us); }",
        "  void uartBegin(int port, int rxPin, int txPin, uint32_t baud) {",
        "    if (port == 0) { Serial.begin(baud); return; }",
        "    if (port == 1) { Serial1.begin(baud, SERIAL_8N1, rxPin, txPin); return; }",
        "    Serial2.begin(baud, SERIAL_8N1, rxPin, txPin);",
        "  }",
        "  int uartAvailable(int port) {",
        "    if (port == 0) return Serial.available();",
        "    if (port == 1) return Serial1.available();",
        "    return Serial2.available();",
        "  }",
        "  int uartRead(int port) {",
        "    if (port == 0) return Serial.read();",
        "    if (port == 1) return Serial1.read();",
        "    return Serial2.read();",
        "  }",
        "  void uartWrite(int port, uint8_t value) {",
        "    if (port == 0) { Serial.write(value); return; }",
        "    if (port == 1) { Serial1.write(value); return; }",
        "    Serial2.write(value);",
        "  }",
        "  void oneWireBegin(int) {}",
        "};",
        "static FbdHal g_hal_object;",
        "static FbdHal* g_hal = &g_hal_object;",
        ""
    });

    private static string ConstructorArgs(BlockInfo block)
    {
        var constructor = block.Passport.Constructor.Trim();
        if (constructor.Length == 0) return string.Empty;
        if (constructor.StartsWith('(')) constructor = constructor[1..];
        if (constructor.EndsWith(')')) constructor = constructor[..^1];
        if (string.IsNullOrWhiteSpace(constructor)) return string.Empty;

        var parts = constructor.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var args = new List<string>();
        foreach (var raw in parts)
        {
            var token = raw.TrimStart('@');
            JsonNode? value = block.Parameters[token];
            if (value is null)
            {
                value = block.Passport.Parameters[token] is JsonObject parameter
                    ? parameter["default"]
                    : null;
            }

            args.Add(Literal(value, block.Passport.Parameters[token]?["type"]?.GetValue<string>()));
        }

        return string.Join(", ", args);
    }

    private static string ParamLiteral(BlockInfo block, string key, string fallback)
    {
        var value = block.Parameters[key];
        if (value is null && block.Passport.Parameters[key] is JsonObject parameter)
        {
            value = parameter["default"];
        }

        if (value is null) return fallback;
        var kind = value.GetValueKind();
        if (kind == JsonValueKind.String && value.GetValue<string>() is { Length: > 0 } text)
        {
            if (text is "true" or "false" || double.TryParse(text, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out _))
            {
                return text;
            }

            return JsonSerializer.Serialize(text);
        }

        return kind switch
        {
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Number => value.ToJsonString(),
            _ => fallback
        };
    }

    private static string DefaultLiteral(PortInfo port, BlockInfo block)
    {
        if (port.DefaultParam is { Length: > 0 } parameterName
            && block.Parameters[parameterName] is JsonNode parameterValue)
        {
            return Literal(parameterValue, block.Passport.Parameters[parameterName]?["type"]?.GetValue<string>());
        }
        if (port.Default is not null) return Literal(port.Default, port.Type);
        return port.Type switch
        {
            "bool" => "false",
            "float" or "real" or "number" or "double" => "0.0f",
            "int" or "integer" => "0",
            "string" => "\"\"",
            _ => "0"
        };
    }

    private static string Literal(JsonNode? value, string? type)
    {
        if (value is null) return type is "string" ? "\"\"" : "0";
        var kind = value.GetValueKind();
        if (kind == JsonValueKind.String)
        {
            var text = value.GetValue<string>();
            if (type == "bool" && text is "true" or "false") return text;
            // NAN в паспорте — законное значение для числового входа: «команды нет».
            if (type is "float" or "real" or "number" or "double" && text.Equals("NAN", StringComparison.OrdinalIgnoreCase))
            {
                return "NAN";
            }

            if (type is "int" or "integer" or "float" or "real" or "number" or "double"
                && double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _))
            {
                return text;
            }

            return JsonSerializer.Serialize(text);
        }

        return kind switch
        {
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Number => value.ToJsonString(),
            _ => value.ToJsonString()
        };
    }

    private static string Var(string id)
    {
        var safe = new string(id.Select(ch => char.IsLetterOrDigit(ch) || ch == '_' ? ch : '_').ToArray());
        if (safe.Length == 0 || char.IsDigit(safe[0])) safe = "b_" + safe;
        return "b_" + safe;
    }

    private static string Capitalize(string value) =>
        value.Length == 0 ? value : char.ToUpperInvariant(value[0]) + value[1..];

    private static string ApplyProjectData(string code, string? projectDir)
    {
        var title = "SiaPLC Mini · NTC";
        var threshold = 40.0;
        var period = 2000;
        var refresh = 2000;
        var alarmSnippet = "static const AlarmDef kAlarmDefaults[1] = { AlarmDef() };\nstatic const int kAlarmDefaultsCount = 0;";

        // Настройки часов по умолчанию: settings.json → clock. Значения подставляются
        // в шаблон ClockFace, а на плате их можно менять с веб-панели (NVS).
        var clockBrightness = 8;
        var clockShowSeconds = true;
        var clockSecondsSmall = true;
        var clockBlinkColon = true;
        var clockAlternate = true;
        var clockTimeSeconds = 55;
        var clockDateSeconds = 5;
        var clockDateFormat = "date_word";
        var clockShowYear = false;
        var clockPadHour = true;

        if (!string.IsNullOrWhiteSpace(projectDir))
        {
            try
            {
                var settingsPath = Path.Combine(projectDir, "settings.json");
                if (File.Exists(settingsPath)
                    && JsonNode.Parse(File.ReadAllText(settingsPath)) is JsonObject settings)
                {
                    if (settings["title"]?.GetValue<string>() is { Length: > 0 } configuredTitle)
                    {
                        title = configuredTitle;
                    }
                    if (settings["thresholds"] is JsonObject thresholds
                        && thresholds["temperature"] is JsonNode thresholdNode
                        && thresholdNode.AsValue().TryGetValue<double>(out var configuredThreshold))
                    {
                        threshold = configuredThreshold;
                    }
                    if (settings["web"] is JsonObject web)
                    {
                        if (web["periodMs"] is JsonNode periodNode
                            && periodNode.AsValue().TryGetValue<int>(out var configuredPeriod))
                        {
                            period = Math.Max(500, configuredPeriod);
                        }
                        if (web["refreshMs"] is JsonNode refreshNode
                            && refreshNode.AsValue().TryGetValue<int>(out var configuredRefresh))
                        {
                            refresh = Math.Max(500, configuredRefresh);
                        }
                    }
                    if (settings["clock"] is JsonObject clock)
                    {
                        clockBrightness = ReadIntSetting(clock["brightness"], clockBrightness, 0, 15);
                        clockShowSeconds = ReadBoolSetting(clock["showSeconds"], clockShowSeconds);
                        clockSecondsSmall = ReadBoolSetting(clock["secondsSmall"], clockSecondsSmall);
                        clockBlinkColon = ReadBoolSetting(clock["blinkColon"], clockBlinkColon);
                        clockAlternate = ReadBoolSetting(clock["alternate"], clockAlternate);
                        clockTimeSeconds = ReadIntSetting(clock["timeSeconds"], clockTimeSeconds, 1, 3600);
                        clockDateSeconds = ReadIntSetting(clock["dateSeconds"], clockDateSeconds, 1, 3600);
                        if (clock["dateFormat"]?.GetValue<string>() is { } configuredDateFormat)
                        {
                            var format = configuredDateFormat.Trim();
                            if (format is "date_dot" or "date_space" or "date_word" or "weekday" or "weekday_short")
                            {
                                clockDateFormat = format;
                            }
                        }
                        clockShowYear = ReadBoolSetting(clock["showYear"], clockShowYear);
                        clockPadHour = ReadBoolSetting(clock["padHour"], clockPadHour);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("settings.json: " + ex.Message);
            }

            try
            {
                var programsPath = Path.Combine(projectDir, "programs.json");
                if (File.Exists(programsPath)
                    && JsonNode.Parse(File.ReadAllText(programsPath)) is JsonObject programs
                    && programs["programs"] is JsonArray list)
                {
                    alarmSnippet = BuildAlarmCpp(list, out _);
                }
            }
            catch (Exception ex)
            {
                Log.Write("programs.json: " + ex.Message);
            }
        }

        return code
            .Replace("@@DEVICE_TITLE@@", System.Net.WebUtility.HtmlEncode(title))
            .Replace("@@DEFAULT_THRESHOLD@@", threshold.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture))
            .Replace("@@DEFAULT_PERIOD@@", period.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Replace("@@REFRESH_MS@@", refresh.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Replace("@@CLOCK_DEFAULT_BRIGHTNESS@@", clockBrightness.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Replace("@@CLOCK_DEFAULT_SHOW_SECONDS@@", clockShowSeconds ? "true" : "false")
            .Replace("@@CLOCK_DEFAULT_SECONDS_SMALL@@", clockSecondsSmall ? "true" : "false")
            .Replace("@@CLOCK_DEFAULT_BLINK_COLON@@", clockBlinkColon ? "true" : "false")
            .Replace("@@CLOCK_DEFAULT_ALTERNATE@@", clockAlternate ? "true" : "false")
            .Replace("@@CLOCK_DEFAULT_TIME_SECONDS@@", clockTimeSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Replace("@@CLOCK_DEFAULT_DATE_SECONDS@@", clockDateSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Replace("@@CLOCK_DEFAULT_DATE_FORMAT@@", CppString(clockDateFormat))
            .Replace("@@CLOCK_DEFAULT_SHOW_YEAR@@", clockShowYear ? "true" : "false")
            .Replace("@@CLOCK_DEFAULT_PAD_HOUR@@", clockPadHour ? "true" : "false")
            .Replace("@@ALARMS_CPP@@", alarmSnippet);
    }

    private static bool ReadBoolSetting(JsonNode? node, bool fallback)
    {
        if (node is JsonValue value)
        {
            if (value.TryGetValue<bool>(out var flag))
            {
                return flag;
            }
            if (value.TryGetValue<string>(out var text))
            {
                var normalized = (text ?? string.Empty).Trim().ToLowerInvariant();
                if (normalized is "true" or "1" or "on" or "yes")
                {
                    return true;
                }
                if (normalized is "false" or "0" or "off" or "no")
                {
                    return false;
                }
            }
        }
        return fallback;
    }

    private static int ReadIntSetting(JsonNode? node, int fallback, int min, int max)
    {
        if (node is JsonValue value)
        {
            if (value.TryGetValue<int>(out var number))
            {
                return Math.Clamp(number, min, max);
            }
            if (value.TryGetValue<double>(out var real))
            {
                return Math.Clamp((int)Math.Round(real), min, max);
            }
            if (value.TryGetValue<string>(out var text)
                && int.TryParse(text, System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture, out var parsed))
            {
                return Math.Clamp(parsed, min, max);
            }
        }
        return fallback;
    }

    private static string BuildAlarmCpp(JsonArray programs, out int count)
    {
        var lines = new List<string>();
        foreach (var item in programs.OfType<JsonObject>())
        {
            var name = item["name"]?.GetValue<string>() is { Length: > 0 } configured
                ? configured
                : "Будильник";
            var enabled = item["enabled"] is JsonNode enabledNode
                && enabledNode.GetValueKind() == JsonValueKind.True;
            var minutes = TryParseMinutes(item["time"]?.GetValue<string>(), out var parsedMinutes)
                ? parsedMinutes
                : 7 * 60;
            var days = DaysMask(item["days"] as JsonArray);
            var target = item["targetTemp"] is JsonNode targetNode
                && targetNode.AsValue().TryGetValue<double>(out var parsedTarget)
                ? parsedTarget
                : 22.0;
            var duration = item["durationMin"] is JsonNode durationNode
                && durationNode.AsValue().TryGetValue<int>(out var parsedDuration)
                ? Math.Clamp(parsedDuration, 1, 1440)
                : 60;
            lines.Add($"  {{ {CppString(name)}, {(enabled ? "true" : "false")}, {minutes}, {days}, {target.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture)}f, {duration} }},");
        }

        count = lines.Count;
        if (count == 0)
        {
            return "static const AlarmDef kAlarmDefaults[1] = { AlarmDef() };\nstatic const int kAlarmDefaultsCount = 0;";
        }

        var builder = new StringBuilder();
        builder.AppendLine("static const AlarmDef kAlarmDefaults[] = {");
        foreach (var line in lines)
        {
            builder.AppendLine(line);
        }
        builder.AppendLine("};");
        builder.AppendLine($"static const int kAlarmDefaultsCount = {count};");
        return builder.ToString();
    }

    private static bool TryParseMinutes(string? value, out int minutes)
    {
        minutes = 0;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }
        var parts = value.Split(':');
        if (parts.Length != 2
            || !int.TryParse(parts[0], out var hour)
            || !int.TryParse(parts[1], out var minute)
            || hour < 0 || hour > 23 || minute < 0 || minute > 59)
        {
            return false;
        }
        minutes = hour * 60 + minute;
        return true;
    }

    private static int DaysMask(JsonArray? days)
    {
        if (days is null || days.Count == 0)
        {
            return 0x7F;
        }
        var mask = 0;
        foreach (var day in days.OfType<JsonValue>())
        {
            if (!day.TryGetValue<string>(out var text))
            {
                continue;
            }
            mask |= text.ToLowerInvariant() switch
            {
                "mon" => 1,
                "tue" => 2,
                "wed" => 4,
                "thu" => 8,
                "fri" => 16,
                "sat" => 32,
                "sun" => 64,
                _ => 0
            };
        }
        return mask == 0 ? 0x7F : mask;
    }

    private static string CppString(string value) =>
        "\"" + value
            .Replace("\\", "\\\\")
            .Replace("\"", "\\\"")
            .Replace("\r", "")
            .Replace("\n", "\\n")
        + "\"";

    private static string StorageNamespace(string? projectDir)
    {
        var name = string.Empty;
        try
        {
            if (!string.IsNullOrWhiteSpace(projectDir))
            {
                var trimmed = projectDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                name = Path.GetFileName(trimmed);
            }
        }
        catch
        {
            // ниже — безопасное имя по умолчанию
        }

        var clean = new string((name ?? string.Empty).ToLowerInvariant()
            .Where(ch => (ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch == '_')
            .ToArray());
        if (clean.Length == 0) return "fbd-device";
        if (char.IsDigit(clean[0])) clean = "p" + clean;
        return clean.Length > 15 ? clean[..15] : clean;
    }

    private static uint Fnv1a32(string text)
    {
        var hash = 2166136261u;
        foreach (var value in Encoding.UTF8.GetBytes(text))
        {
            hash ^= value;
            hash *= 16777619u;
        }

        return hash;
    }

    private static string TruncateUtf8(string text, int maxBytes)
    {
        var bytes = Encoding.UTF8.GetBytes(text ?? string.Empty);
        if (bytes.Length <= maxBytes) return text ?? string.Empty;
        var length = maxBytes;
        while (length > 0 && (bytes[length] & 0xC0) == 0x80) length--;
        return Encoding.UTF8.GetString(bytes, 0, length);
    }

    private static string ProgramNumber(double value) =>
        value.ToString("0.0###", System.Globalization.CultureInfo.InvariantCulture) + "f";

    /// <summary>
    /// C++-умолчания рецептов из programs.json формата siaplc/programs/2.
    /// Другие файлы (например, расписания будильников) сюда не относятся.
    /// </summary>
    private static string BuildProgramDefaultsCpp(string? projectDir)
    {
        const string empty =
            "static const ProgramRecipeDefault FBD_PROGRAM_DEFAULTS[1] = { { \"\", \"\", 0.0f, 0u, 0.0f, 0u } };\n" +
            "static const int FBD_PROGRAM_DEFAULTS_COUNT = 0;\n" +
            "static const int FBD_PROGRAM_DEFAULT_QUEUE[1] = { 0 };\n" +
            "static const int FBD_PROGRAM_DEFAULT_QUEUE_COUNT = 0;\n" +
            "static const bool FBD_PROGRAM_DEFAULT_QUEUE_ENABLED = false;\n" +
            "static const ProgramPurgeProfileDefault FBD_PROGRAM_PURGE_PROFILES[1] = { { \"\", 0.0f, 0u } };\n" +
            "static const int FBD_PROGRAM_PURGE_PROFILES_COUNT = 0;\n" +
            "static const uint32_t FBD_PROGRAM_DEFAULTS_HASH = 0u;\n";
        if (string.IsNullOrWhiteSpace(projectDir)) return empty;
        var path = Path.Combine(projectDir, "programs.json");
        if (!File.Exists(path)) return empty;

        var root = JsonNode.Parse(File.ReadAllText(path, Encoding.UTF8)) as JsonObject
                   ?? throw new InvalidOperationException("programs.json — не JSON-объект");
        if (!string.Equals(root["format"]?.GetValue<string>(), "siaplc/programs/2", StringComparison.OrdinalIgnoreCase))
        {
            return empty;
        }

        static bool TryNumber(JsonNode? node, out double value)
        {
            value = 0;
            if (node is null || node.GetValueKind() != JsonValueKind.Number) return false;
            return double.TryParse(node.ToJsonString(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out value);
        }

        static string GetText(JsonNode? node) =>
            node is JsonValue value && value.TryGetValue<string>(out var text) ? text ?? string.Empty : string.Empty;

        var profiles = new Dictionary<string, (double Temp, uint HoldSec)>(StringComparer.OrdinalIgnoreCase);
        if (root["purgeProfiles"] is JsonArray profileList)
        {
            foreach (var profile in profileList.OfType<JsonObject>())
            {
                var id = GetText(profile["id"]).Trim();
                if (id.Length == 0) continue;
                var cutoff = TryNumber(profile["cutoff"], out var profileTemp) ? profileTemp : 0;
                double profileHoldSec = 0;
                if (TryNumber(profile["holdSec"], out var directSec)) profileHoldSec = directSec;
                else if (TryNumber(profile["holdMin"], out var holdMin)) profileHoldSec = holdMin * 60;
                profiles[id] = (cutoff, static_castUInt(Math.Round(profileHoldSec)));
            }
        }

        var entries = new List<(string Id, string Name, double Temp, uint HoldSec, double PurgeTemp, uint PurgeSec)>();
        if (root["programs"] is JsonArray programList)
        {
            foreach (var entry in programList.OfType<JsonObject>())
            {
                var id = GetText(entry["id"]).Trim();
                var name = TruncateUtf8(GetText(entry["name"]).Trim(), 63);
                if (id.Length == 0) throw new InvalidOperationException("programs.json: у программы нет id");
                if (Encoding.UTF8.GetByteCount(id) > 11) throw new InvalidOperationException("programs.json: id «" + id + "» длиннее 11 байт");
                if (name.Length == 0) throw new InvalidOperationException("programs.json: у программы " + id + " нет названия");
                if (entries.Any(item => item.Id.Equals(id, StringComparison.Ordinal))) throw new InvalidOperationException("programs.json: повторяется id " + id);

                double temp;
                if (TryNumber(entry["tempC"], out var explicitTemp)) temp = explicitTemp;
                else if (TryNumber(entry["temp"], out var recipeTemp)) temp = recipeTemp;
                else throw new InvalidOperationException("programs.json: у программы " + id + " нет температуры");
                if (temp < 0 || temp > 140) throw new InvalidOperationException("programs.json: " + id + ": температура 0…140 °C");

                double holdSec;
                if (TryNumber(entry["holdSec"], out var explicitHold)) holdSec = explicitHold;
                else if (TryNumber(entry["holdMin"], out var holdMin)) holdSec = holdMin * 60;
                else throw new InvalidOperationException("programs.json: у программы " + id + " нет выдержки");
                if (holdSec < 0 || holdSec > 86400) throw new InvalidOperationException("programs.json: " + id + ": выдержка 0…86400 с");
                var holdRounded = static_castUInt(Math.Round(holdSec));

                double purgeTemp = 0;
                double purgeSec = 0;
                var hasNumericPurgeTemp = TryNumber(entry["purgeTempC"], out var numericPurgeTemp);
                var hasNumericPurgeSec = TryNumber(entry["purgeSec"], out var numericPurgeSec);
                if (hasNumericPurgeTemp) purgeTemp = numericPurgeTemp;
                if (hasNumericPurgeSec) purgeSec = numericPurgeSec;
                if (!hasNumericPurgeTemp && !hasNumericPurgeSec)
                {
                    var profileId = GetText(entry["purge"]).Trim();
                    if (profileId.Length > 0 && profiles.TryGetValue(profileId, out var profile))
                    {
                        purgeTemp = profile.Temp;
                        purgeSec = profile.HoldSec;
                    }
                    else if (TryNumber(entry["purgeTemperatureC"], out var namedTemp) && TryNumber(entry["purgeSeconds"], out var namedSec))
                    {
                        purgeTemp = namedTemp;
                        purgeSec = namedSec;
                    }
                }

                var purgeRounded = static_castUInt(Math.Round(purgeSec));
                if (purgeRounded == 0)
                {
                    purgeTemp = 0;
                }
                else if (!(purgeTemp > 0 && purgeTemp <= 140))
                {
                    throw new InvalidOperationException("programs.json: " + id + ": температура продувки 1…140 °C");
                }
                if (purgeRounded > 86400) throw new InvalidOperationException("programs.json: " + id + ": продувка длиннее 24 ч");
                entries.Add((id, name, temp, holdRounded, purgeTemp, purgeRounded));
            }
        }

        if (entries.Count == 0) throw new InvalidOperationException("programs.json: нет ни одной программы");
        if (entries.Count > 16) throw new InvalidOperationException("programs.json: не больше 16 программ");

        var queue = new List<int>();
        if (root["queue"] is JsonArray queueList)
        {
            foreach (var step in queueList.OfType<JsonObject>())
            {
                var kind = GetText(step["kind"]).Trim().ToLowerInvariant();
                if (kind != "program") continue;
                var programId = GetText(step["programId"]).Trim();
                var index = entries.FindIndex(item => item.Id.Equals(programId, StringComparison.OrdinalIgnoreCase));
                if (index < 0) throw new InvalidOperationException("programs.json: в очереди нет программы " + programId);
                queue.Add(index);
            }
        }
        var queueEnabled = root["queueEnabled"] is JsonValue qe && qe.TryGetValue<bool>(out var enabled)
            ? enabled
            : false;
        if (queue.Count == 0) queueEnabled = false;

        var builder = new StringBuilder();
        builder.AppendLine("static const ProgramRecipeDefault FBD_PROGRAM_DEFAULTS[] = {");
        foreach (var entry in entries)
        {
            builder.AppendLine($"  {{ {CppString(entry.Id)}, {CppString(entry.Name)}, {ProgramNumber(entry.Temp)}, {entry.HoldSec}u, {ProgramNumber(entry.PurgeTemp)}, {entry.PurgeSec}u }},");
        }
        builder.AppendLine("};");
        builder.AppendLine("static const int FBD_PROGRAM_DEFAULTS_COUNT = " + entries.Count + ";");
        builder.AppendLine("static const int FBD_PROGRAM_DEFAULT_QUEUE[] = { " +
                           (queue.Count > 0 ? string.Join(", ", queue) : "0") + " };");
        builder.AppendLine("static const int FBD_PROGRAM_DEFAULT_QUEUE_COUNT = " + queue.Count + ";");
        builder.AppendLine("static const bool FBD_PROGRAM_DEFAULT_QUEUE_ENABLED = " + (queueEnabled ? "true" : "false") + ";");
        builder.AppendLine("static const ProgramPurgeProfileDefault FBD_PROGRAM_PURGE_PROFILES[] = {");
        if (profiles.Count == 0)
        {
            builder.AppendLine("  { \"\", 0.0f, 0u },");
        }
        else
        {
            foreach (var pair in profiles)
            {
                builder.AppendLine($"  {{ {CppString(pair.Key)}, {ProgramNumber(pair.Value.Temp)}, {pair.Value.HoldSec}u }},");
            }
        }
        builder.AppendLine("};");
        builder.AppendLine("static const int FBD_PROGRAM_PURGE_PROFILES_COUNT = " + profiles.Count + ";");

        var canonical = new StringBuilder();
        foreach (var entry in entries)
        {
            canonical.Append(entry.Id).Append('\u001f').Append(entry.Name).Append('\u001f')
                .Append(entry.Temp.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append('\u001f')
                .Append(entry.HoldSec).Append('\u001f')
                .Append(entry.PurgeTemp.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append('\u001f')
                .Append(entry.PurgeSec).Append('\u001e');
        }
        canonical.Append('\u001d').Append(queueEnabled ? '1' : '0').Append('\u001f').Append(string.Join(",", queue));
        foreach (var pair in profiles.OrderBy(item => item.Key, StringComparer.Ordinal))
        {
            canonical.Append('\u001e').Append(pair.Key).Append('\u001f')
                .Append(pair.Value.Temp.ToString("R", System.Globalization.CultureInfo.InvariantCulture))
                .Append('\u001f').Append(pair.Value.HoldSec);
        }
        builder.AppendLine("static const uint32_t FBD_PROGRAM_DEFAULTS_HASH = 0x" +
                           Fnv1a32(canonical.ToString()).ToString("x8", System.Globalization.CultureInfo.InvariantCulture) + "u;");
        return builder.ToString();
    }

    private static uint static_castUInt(double value) =>
        value <= 0 ? 0u : value >= uint.MaxValue ? uint.MaxValue : (uint)Math.Round(value);

    /// <summary>
    /// C++-обвязка плоских настроек из device-settings.json: применяет умолчания,
    /// отдаёт значения в /api/state → settings и сохраняет правки в NVS.
    /// </summary>
    private static string BuildRuntimeSettingsCpp(List<BlockInfo> blocks, string? projectDir)
    {
        if (string.IsNullOrWhiteSpace(projectDir)) return string.Empty;
        var path = Path.Combine(projectDir, "device-settings.json");
        if (!File.Exists(path)) return string.Empty;
        var root = JsonNode.Parse(File.ReadAllText(path, Encoding.UTF8)) as JsonObject;
        if (root?["settings"] is not JsonArray settings || settings.Count == 0) return string.Empty;

        static bool TryNumber(JsonNode? node, out double value)
        {
            value = 0;
            if (node is null || node.GetValueKind() != JsonValueKind.Number) return false;
            return double.TryParse(node.ToJsonString(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out value);
        }

        static string GetText(JsonNode? node) =>
            node is JsonValue value && value.TryGetValue<string>(out var text) ? text ?? string.Empty : string.Empty;

        var values = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var setting in settings.OfType<JsonObject>())
        {
            var tag = GetText(setting["tag"]).Trim();
            if (tag.Length == 0 || !TryNumber(setting["value"], out var value)) continue;
            values[tag] = value;
        }
        if (values.Count == 0) return string.Empty;

        var bindings = new List<(BlockInfo Block, RuntimeSettingInfo Setting, double Default)>();
        foreach (var pair in values)
        {
            var matches = blocks
                .SelectMany(block => block.Passport.RuntimeSettings
                    .Where(setting => setting.Tag.Equals(pair.Key, StringComparison.OrdinalIgnoreCase))
                    .Select(setting => (Block: block, Setting: setting)))
                .ToList();
            if (matches.Count == 0) continue;
            if (matches.Count > 1)
            {
                throw new InvalidOperationException("device-settings: тег " + pair.Key + " объявлен у нескольких блоков");
            }
            var binding = matches[0];
            if (pair.Value < binding.Setting.Min || pair.Value > binding.Setting.Max)
            {
                throw new InvalidOperationException("device-settings: " + pair.Key + "=" + pair.Value +
                                                    " вне диапазона " + binding.Setting.Min + "…" + binding.Setting.Max);
            }
            if (binding.Setting.Kind.StartsWith("int", StringComparison.OrdinalIgnoreCase)
                && Math.Abs(pair.Value - Math.Round(pair.Value)) > 0.000001)
            {
                throw new InvalidOperationException("device-settings: " + pair.Key + " должно быть целым");
            }
            bindings.Add((binding.Block, binding.Setting, pair.Value));
        }
        if (bindings.Count == 0) return string.Empty;

        var count = bindings.Count;
        var sb = new StringBuilder();
        sb.AppendLine("static const int FBD_RUNTIME_SETTINGS_COUNT = " + count + ";");
        sb.AppendLine("static const char* const FBD_RUNTIME_SETTINGS_TAGS[] = { " +
                      string.Join(", ", bindings.Select(item => CppString(item.Setting.Tag))) + " };");
        sb.AppendLine("static const float FBD_RUNTIME_SETTINGS_DEFAULTS[] = { " +
                      string.Join(", ", bindings.Select(item => ProgramNumber(item.Default))) + " };");
        sb.AppendLine("static const float FBD_RUNTIME_SETTINGS_MIN[] = { " +
                      string.Join(", ", bindings.Select(item => ProgramNumber(item.Setting.Min))) + " };");
        sb.AppendLine("static const float FBD_RUNTIME_SETTINGS_MAX[] = { " +
                      string.Join(", ", bindings.Select(item => ProgramNumber(item.Setting.Max))) + " };");
        sb.AppendLine("static const bool FBD_RUNTIME_SETTINGS_INTEGER[] = { " +
                      string.Join(", ", bindings.Select(item => item.Setting.Kind.StartsWith("int", StringComparison.OrdinalIgnoreCase) ? "true" : "false")) + " };");
        var hashText = string.Join(";", bindings.Select(item =>
            item.Setting.Tag + "|" + item.Default.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "|" + item.Setting.Kind));
        sb.AppendLine("static const uint32_t FBD_RUNTIME_SETTINGS_HASH = 0x" +
                      Fnv1a32(hashText).ToString("x8", System.Globalization.CultureInfo.InvariantCulture) + "u;");
        sb.AppendLine();

        sb.AppendLine("static float fbdRuntimeSettingRead(int index) {");
        sb.AppendLine("  switch (index) {");
        for (var i = 0; i < count; i++)
        {
            var binding = bindings[i];
            var read = Var(binding.Block.Id) + "->" + binding.Setting.Get + "()";
            if (binding.Setting.Kind.StartsWith("int", StringComparison.OrdinalIgnoreCase)) read = "static_cast<float>(" + read + ")";
            sb.AppendLine($"    case {i}: return {read};");
        }
        sb.AppendLine("    default: return NAN;");
        sb.AppendLine("  }");
        sb.AppendLine("}");
        sb.AppendLine();

        sb.AppendLine("static bool fbdRuntimeSettingApply(int index, float value) {");
        sb.AppendLine("  switch (index) {");
        for (var i = 0; i < count; i++)
        {
            var binding = bindings[i];
            var target = Var(binding.Block.Id) + "->" + binding.Setting.Set;
            var call = binding.Setting.Kind.StartsWith("int", StringComparison.OrdinalIgnoreCase)
                ? target + "(static_cast<uint32_t>(lroundf(value)));"
                : target + "(value);";
            sb.AppendLine($"    case {i}: {call} return true;");
        }
        sb.AppendLine("    default: return false;");
        sb.AppendLine("  }");
        sb.AppendLine("}");
        sb.AppendLine();

        sb.AppendLine("static String fbdRuntimeSettingsJson() {");
        sb.AppendLine("  String s = \"{\";");
        for (var i = 0; i < count; i++)
        {
            var integer = bindings[i].Setting.Kind.StartsWith("int", StringComparison.OrdinalIgnoreCase);
            var number = integer
                ? "String(static_cast<unsigned long>(lroundf(fbdRuntimeSettingRead(" + i + "))))"
                : "String(fbdRuntimeSettingRead(" + i + "), 4)";
            sb.AppendLine("  s += " + CppString((i > 0 ? "," : string.Empty) + "\"" + bindings[i].Setting.Tag + "\":") + ";");
            sb.AppendLine("  s += " + number + ";");
        }
        sb.AppendLine("  s += \"}\";");
        sb.AppendLine("  return s;");
        sb.AppendLine("}");
        sb.AppendLine();

        sb.AppendLine("static bool fbdRuntimeSettingPersist(int index, float value) {");
        sb.AppendLine("  if (index < 0 || index >= FBD_RUNTIME_SETTINGS_COUNT) return false;");
        sb.AppendLine("  Preferences prefs;");
        sb.AppendLine("  if (!prefs.begin(FBD_DEVICE_NS, false)) return false;");
        sb.AppendLine("  String key = \"st\" + String(index);");
        sb.AppendLine("  bool ok = prefs.putFloat(key.c_str(), value) > 0;");
        sb.AppendLine("  if (ok) prefs.putUInt(\"settingsVer\", FBD_RUNTIME_SETTINGS_HASH);");
        sb.AppendLine("  prefs.end();");
        sb.AppendLine("  return ok;");
        sb.AppendLine("}");
        sb.AppendLine();

        sb.AppendLine("static void fbdRuntimeSettingsBegin() {");
        sb.AppendLine("  Preferences prefs;");
        sb.AppendLine("  bool ok = prefs.begin(FBD_DEVICE_NS, false);");
        sb.AppendLine("  bool fresh = !ok || !prefs.isKey(\"settingsVer\") || prefs.getUInt(\"settingsVer\", 0) != FBD_RUNTIME_SETTINGS_HASH;");
        sb.AppendLine("  for (int i = 0; i < FBD_RUNTIME_SETTINGS_COUNT; i++) {");
        sb.AppendLine("    float value = FBD_RUNTIME_SETTINGS_DEFAULTS[i];");
        sb.AppendLine("    String key = \"st\" + String(i);");
        sb.AppendLine("    if (!fresh && prefs.isKey(key.c_str())) {");
        sb.AppendLine("      float stored = prefs.getFloat(key.c_str(), value);");
        sb.AppendLine("      bool valid = isfinite(stored) && stored >= FBD_RUNTIME_SETTINGS_MIN[i] && stored <= FBD_RUNTIME_SETTINGS_MAX[i];");
        sb.AppendLine("      if (valid && FBD_RUNTIME_SETTINGS_INTEGER[i]) valid = fabs(stored - roundf(stored)) <= 0.0001f;");
        sb.AppendLine("      if (valid) value = stored;");
        sb.AppendLine("    }");
        sb.AppendLine("    fbdRuntimeSettingApply(i, value);");
        sb.AppendLine("    if (ok) prefs.putFloat(key.c_str(), value);");
        sb.AppendLine("  }");
        sb.AppendLine("  if (ok) prefs.putUInt(\"settingsVer\", FBD_RUNTIME_SETTINGS_HASH);");
        sb.AppendLine("  if (ok) prefs.end();");
        sb.AppendLine("}");
        sb.AppendLine();

        const string errorReply = "\"{\\\"ok\\\":false,\\\"error\\\":\\\"настройки не сохранены\\\"}\"";
        sb.AppendLine("static String fbdRuntimeSettingsCommand(const String& action, const String& body) {");
        sb.AppendLine("  if (action == \"reset\") {");
        sb.AppendLine("    for (int i = 0; i < FBD_RUNTIME_SETTINGS_COUNT; i++) {");
        sb.AppendLine("      fbdRuntimeSettingApply(i, FBD_RUNTIME_SETTINGS_DEFAULTS[i]);");
        sb.AppendLine($"      if (!fbdRuntimeSettingPersist(i, FBD_RUNTIME_SETTINGS_DEFAULTS[i])) return {errorReply};");
        sb.AppendLine("    }");
        sb.AppendLine("    return String(\"{\\\"ok\\\":true,\\\"settings\\\":\") + fbdRuntimeSettingsJson() + \"}\";");
        sb.AppendLine("  }");
        sb.AppendLine("  if (action != \"save\") return \"{\\\"ok\\\":false,\\\"error\\\":\\\"неизвестное действие настроек\\\"}\";");
        sb.AppendLine("  JsonDocument doc;");
        sb.AppendLine("  if (deserializeJson(doc, body) != DeserializationError::Ok || !doc.is<JsonObjectConst>()) return \"{\\\"ok\\\":false,\\\"error\\\":\\\"нужен JSON-объект настроек\\\"}\";");
        sb.AppendLine("  JsonObjectConst root = doc.as<JsonObjectConst>();");
        sb.AppendLine("  JsonObjectConst values = root[\"values\"].is<JsonObjectConst>() ? root[\"values\"].as<JsonObjectConst>() : root;");
        sb.AppendLine("  float next[FBD_RUNTIME_SETTINGS_COUNT];");
        sb.AppendLine("  bool changed[FBD_RUNTIME_SETTINGS_COUNT] = {};");
        sb.AppendLine("  for (int i = 0; i < FBD_RUNTIME_SETTINGS_COUNT; i++) next[i] = fbdRuntimeSettingRead(i);");
        sb.AppendLine("  bool any = false;");
        sb.AppendLine("  for (int i = 0; i < FBD_RUNTIME_SETTINGS_COUNT; i++) {");
        sb.AppendLine("    JsonVariantConst node = values[FBD_RUNTIME_SETTINGS_TAGS[i]];");
        sb.AppendLine("    if (node.isNull()) continue;");
        sb.AppendLine("    if (!(node.is<float>() || node.is<double>() || node.is<int>() || node.is<long>())) return \"{\\\"ok\\\":false,\\\"error\\\":\\\"настройка должна быть числом\\\"}\";");
        sb.AppendLine("    float value = node.as<float>();");
        sb.AppendLine("    if (!isfinite(value) || value < FBD_RUNTIME_SETTINGS_MIN[i] || value > FBD_RUNTIME_SETTINGS_MAX[i]) return \"{\\\"ok\\\":false,\\\"error\\\":\\\"значение настройки вне диапазона\\\"}\";");
        sb.AppendLine("    if (FBD_RUNTIME_SETTINGS_INTEGER[i] && fabs(value - roundf(value)) > 0.0001f) return \"{\\\"ok\\\":false,\\\"error\\\":\\\"настройка должна быть целой\\\"}\";");
        sb.AppendLine("    next[i] = value; changed[i] = true; any = true;");
        sb.AppendLine("  }");
        sb.AppendLine("  if (!any) return \"{\\\"ok\\\":false,\\\"error\\\":\\\"нет известных настроек\\\"}\";");
        sb.AppendLine("  for (int i = 0; i < FBD_RUNTIME_SETTINGS_COUNT; i++) {");
        sb.AppendLine("    if (!changed[i]) continue;");
        sb.AppendLine("    fbdRuntimeSettingApply(i, next[i]);");
        sb.AppendLine($"    if (!fbdRuntimeSettingPersist(i, next[i])) return {errorReply};");
        sb.AppendLine("  }");
        sb.AppendLine("  return String(\"{\\\"ok\\\":true,\\\"settings\\\":\") + fbdRuntimeSettingsJson() + \"}\";");
        sb.AppendLine("}");
        return sb.ToString();
    }

    private static string ApplySecrets(string code, string root, JsonObject scheme)
    {
        // Wi-Fi берём из приватного файла сети (Network.private.json, запасной —
        // secrets.json): приоритет источников живёт в Services\Secrets.cs,
        // здесь только подстановка в сгенерированный код.
        var (ssid, password) = Secrets.Wifi(root);
        if (string.IsNullOrWhiteSpace(ssid))
        {
            ssid = "MyHomeWiFi";
        }

        var host = "siaplc-mini";
        var apSsid = "SiaPLC-Mini";
        var apPass = "mini12345";
        if (scheme["blocks"] is JsonArray blocks)
        {
            foreach (var block in blocks.OfType<JsonObject>())
            {
                if (!string.Equals(block["passport"]?.GetValue<string>(), "net.wifi", StringComparison.OrdinalIgnoreCase)
                    || block["params"] is not JsonObject parameters)
                {
                    continue;
                }

                if (parameters["hostname"]?.GetValue<string>() is { Length: > 0 } configuredHost)
                {
                    host = configuredHost;
                }

                if (parameters["apSsid"]?.GetValue<string>() is { Length: > 0 } configuredAp)
                {
                    apSsid = configuredAp;
                }

                if (parameters["apPass"] is JsonValue passNode
                    && passNode.TryGetValue<string>(out var configuredPass))
                {
                    apPass = configuredPass;
                }
            }
        }

        // WPA2: пароль либо пустой (открытая сеть), либо не короче 8 символов.
        if (apPass.Length is > 0 and < 8)
        {
            throw new InvalidOperationException(
                "WiFi STA/AP: пароль резервной точки доступа короче 8 символов. " +
                "Задайте пароль WPA2 (8+ символов) или оставьте поле пустым для открытой сети.");
        }

        return code
            .Replace("@@WIFI_SSID@@", Escape(ssid))
            .Replace("@@WIFI_PASS@@", Escape(password))
            .Replace("@@WIFI_HOST@@", Escape(host))
            .Replace("@@WIFI_AP_SSID@@", Escape(apSsid))
            .Replace("@@WIFI_AP_PASS@@", Escape(apPass));
    }

    private static string Escape(string value) =>
        value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", string.Empty).Replace("\n", string.Empty);

    /// <summary>
    /// Локальная копия библиотеки в кэше libs\, если она уже там.
    /// Спецификация реестра «owner/Name@^1.2.3» → папка libs\Name.
    /// </summary>
    private static string? LocalLibraryPath(string root, string specification)
    {
        var name = LibraryName(specification);
        if (name.Length == 0)
        {
            return null;
        }

        var path = Path.Combine(root, "libs", name);
        return Directory.Exists(path) ? path : null;
    }

    /// <summary>«adafruit/Adafruit NeoPixel@^1.12.3» → «Adafruit NeoPixel».</summary>
    private static string LibraryName(string specification)
    {
        var name = specification;
        var at = name.IndexOf('@');
        if (at > 0)
        {
            name = name[..at];
        }

        var slash = name.LastIndexOf('/');
        if (slash >= 0)
        {
            name = name[(slash + 1)..];
        }

        return name.Trim();
    }

    /// <summary>«Adafruit NeoPixel 1.15.6» — для журнала сборки.</summary>
    private static string LocalLibraryLabel(string path)
    {
        var name = Path.GetFileName(path);
        try
        {
            var manifest = Path.Combine(path, "library.json");
            if (File.Exists(manifest) && JsonNode.Parse(File.ReadAllText(manifest)) is JsonObject json
                && json["version"]?.GetValue<string>() is { Length: > 0 } version)
            {
                return name + " " + version;
            }

            var properties = Path.Combine(path, "library.properties");
            if (File.Exists(properties))
            {
                foreach (var line in File.ReadLines(properties))
                {
                    if (line.StartsWith("version=", StringComparison.OrdinalIgnoreCase))
                    {
                        return name + " " + line["version=".Length..].Trim();
                    }
                }
            }
        }
        catch
        {
            // манифест библиотеки битый — покажем хотя бы имя папки
        }

        return name;
    }

    private static string PlatformIoIni(string root, TargetProfile target, IReadOnlyList<string> libraries)
    {
        // Абсолютный путь к кэшу библиотек: генерация идёт от текущего корня программы,
        // поэтому после переезда проекта путь в ini пересчитывается, а не остаётся старым.
        var libs = Path.GetFullPath(Path.Combine(root, "libs")).Replace('\\', '/');
        var lines = new List<string>
        {
            "[platformio]",
            "src_dir = src",
            "",
            "[env:" + target.Board + "]",
            "platform = " + target.Platform,
            "board = " + target.Board,
            "framework = " + target.Framework,
            // Локальный кэш библиотек рядом с программой: libs\.
            // Опция из секции [env]; в [platformio] PlatformIO её игнорирует.
            "lib_extra_dirs = " + libs
        };

        // lib_deps — только то, чего нет в кэше libs\. Остальное LDF берёт из lib_extra_dirs.
        lines.Add("lib_deps =");
        if (libraries.Count == 0)
        {
            lines.Add("    ; внешних зависимостей нет: всё уже в кэше libs или паспорта их не требуют");
        }
        else
        {
            foreach (var library in libraries)
            {
                lines.Add("    " + library);
            }
        }

        // Остальные опции — из профиля цели (Standards\Targets): LittleFS, режим флеша,
        // PSRAM, скорость порта. Второго списка настроек в коде нет.
        foreach (var (key, value) in target.Pio)
        {
            lines.Add(key + " = " + value);
        }

        lines.Add(string.Empty);
        return string.Join(Environment.NewLine, lines);
    }

    private static string? FindComPort()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DEVICEMAP\SERIALCOMM");
            if (key is null) return null;
            foreach (var name in key.GetValueNames())
            {
                var value = key.GetValue(name) as string;
                if (!string.IsNullOrWhiteSpace(value) && value.StartsWith("COM", StringComparison.OrdinalIgnoreCase))
                {
                    return value;
                }
            }
        }
        catch
        {
            // порт не найден — соберём без прошивки
        }

        return null;
    }

    /// <summary>Чем запускать PlatformIO: pio.exe или python с модулем (-m platformio).</summary>
    private sealed class PioLaunch
    {
        public PioLaunch(string fileName, params string[] prefix)
        {
            FileName = fileName;
            Prefix = prefix;
        }

        public string FileName { get; }

        public string[] Prefix { get; }

        /// <summary>Рабочий кэш PlatformIO (PLATFORMIO_CORE_DIR): своя папка у комплекта.</summary>
        public string? CoreDir { get; init; }

        public string Display => Prefix.Length == 0 ? FileName : FileName + " " + string.Join(' ', Prefix);
    }

    private static PioLaunch? FindPio()
    {
        Log.Write("pio: ищу PlatformIO (портативный, PATH, ~/.platformio, python -m platformio)");

        // 1. Папка, выбранная человеком в окне PlatformIO (pio.json рядом с программой).
        //    Приоритет — свой Python из этой папки: комплект должен быть самодостаточным.
        var savedRoot = PlatformIoSetup.SavedRoot();
        if (!string.IsNullOrWhiteSpace(savedRoot))
        {
            Log.Write("pio: выбранная папка " + savedRoot);
            foreach (var launch in LaunchersIn(savedRoot!))
            {
                var probe = RunCapture(launch.FileName, launch.Prefix.Concat(new[] { "--version" }).ToArray(), launch.CoreDir);
                Log.Write("pio: проверяю " + launch.Display + " — " +
                          (probe.Ok ? probe.Text.Trim() : "не отвечает" + (probe.Text.Length > 0 ? ": " + probe.Text.Trim() : "")));
                if (probe.Text.Contains("PlatformIO", StringComparison.OrdinalIgnoreCase))
                {
                    return launch;
                }
            }
        }

        // 2. Автономный комплект рядом с программой: tools\platformio.
        //    pio.exe в комплекте бывает нерабочей заглушкой, поэтому кандидат
        //    принимается только когда отвечает «PlatformIO Core».
        var portableRoot = Path.Combine(AppContext.BaseDirectory, "tools", "platformio");
        var portable = new List<PioLaunch>();
        if (!Directory.Exists(portableRoot))
        {
            Log.Write("pio: комплекта " + portableRoot + " нет");
        }
        else if (portableRoot.Length > MaxPortableKitPath)
        {
            // Комплект рассчитан на короткий корень (C:\SiaPLC-FBD-Mini): на длинном пути
            // xtensa-компилятор падает с «CreateProcess: No such file or directory».
            Log.Write("pio: комплект " + portableRoot + " пропущен — путь " + portableRoot.Length +
                      " символов, предел " + MaxPortableKitPath + " (нужен короткий корень программы)");
        }
        else
        {
            foreach (var relative in new[]
                     {
                         Path.Combine("penv", "Scripts", "pio.exe"),
                         Path.Combine("Scripts", "pio.exe"),
                         "pio.exe"
                     })
            {
                var candidate = Path.Combine(portableRoot, relative);
                Log.Write("pio: портативный " + candidate + " — " + (File.Exists(candidate) ? "есть" : "нет"));
                if (File.Exists(candidate)) portable.Add(new PioLaunch(candidate));
            }

            // Свой Python комплекта лежит в корне penv: запуск через -m platformio.
            foreach (var relative in new[] { Path.Combine("penv", "python.exe"), Path.Combine("penv", "Scripts", "python.exe") })
            {
                var candidate = Path.Combine(portableRoot, relative);
                if (File.Exists(candidate)) portable.Add(new PioLaunch(candidate, "-m", "platformio"));
            }
        }

        foreach (var launch in portable)
        {
            var probe = RunCapture(launch.FileName, launch.Prefix.Concat(new[] { "--version" }).ToArray(), launch.CoreDir);
            Log.Write("pio: проверяю " + launch.Display + " — " +
                      (probe.Ok ? probe.Text.Trim() : "не отвечает" + (probe.Text.Length > 0 ? ": " + probe.Text.Trim() : "")));
            if (probe.Text.Contains("PlatformIO", StringComparison.OrdinalIgnoreCase))
            {
                return launch;
            }
        }

        // 3. PATH.
        foreach (var name in new[] { "pio.exe", "pio" })
        {
            var onPath = FindOnPath(name);
            Log.Write("pio: PATH " + name + " — " + (onPath ?? "нет"));
            if (onPath is not null) return new PioLaunch(onPath);
        }

        // 4. Виртуальное окружение PlatformIO в профиле пользователя.
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var venv = Path.Combine(profile, ".platformio", "penv", "Scripts", "pio.exe");
        Log.Write("pio: профиль " + venv + " — " + (File.Exists(venv) ? "есть" : "нет"));
        if (File.Exists(venv)) return new PioLaunch(venv);

        // 4б. pio.exe рядом с найденным Python (Scripts\pio.exe): обычная установка
        // через pip. Проверяем до «python -m platformio»: модуль может молчать,
        // ждать сеть или чужой замок, а pio.exe из той же папки отвечает сразу.
        foreach (var python in PythonCandidates())
        {
            var dir = Path.GetDirectoryName(python.FileName);
            if (string.IsNullOrWhiteSpace(dir)) continue;
            foreach (var candidate in new[]
                     {
                         Path.Combine(dir, "pio.exe"),
                         Path.Combine(dir, "Scripts", "pio.exe")
                     })
            {
                if (!File.Exists(candidate)) continue;
                // Проверка «--version» у pio.exe иногда молчит: PlatformIO в это время
                // тянет проверку обновлений. Найденный рядом с Python исполняемый файл
                // принимаем как есть — сборка сама скажет, если он негодный.
                Log.Write("pio: рядом с Python " + candidate + " — есть, принимаю без проверки");
                return new PioLaunch(candidate);
            }
        }

        // 5. PlatformIO как модуль Python: pio.exe может отсутствовать, а модуль — работать.
        //    Системный Python — только запасной вариант, без жёстких путей к версиям.
        foreach (var python in PythonCandidates())
        {
            var version = RunCapture(python.FileName, python.Prefix.Concat(new[] { "--version" }).ToArray());
            Log.Write("pio: python " + python.Display + " — " + (version.Ok ? version.Text.Trim() : "не запускается"));

            var probe = RunCapture(python.FileName, python.Prefix.Concat(new[] { "-m", "platformio", "--version" }).ToArray());
            if (probe.Ok && probe.Text.Contains("PlatformIO", StringComparison.OrdinalIgnoreCase))
            {
                Log.Write("pio: найден модуль PlatformIO через " + python.Display + ": " + probe.Text.Trim());
                return new PioLaunch(python.FileName, python.Prefix.Concat(new[] { "-m", "platformio" }).ToArray());
            }

            if (probe.Ok)
            {
                Log.Write("pio: " + python.Display + " -m platformio — " + probe.Text.Trim());
            }
        }

        SessionLog.Build("pio: PlatformIO не найден (нет pio.exe, модуль platformio не отвечает)");
        return null;
    }

    /// <summary>Чем запускать PlatformIO из конкретной папки (pio.exe или свой python).</summary>
    private static List<PioLaunch> LaunchersIn(string root)
    {
        // Комплект из релиза tools-v1 лежит как <корень>\tools\platformio.
        var kit = Path.Combine(root, "tools", "platformio");
        if (Directory.Exists(kit))
        {
            root = kit;
        }

        var result = new List<PioLaunch>();
        foreach (var relative in new[]
                 {
                     Path.Combine("penv", "Scripts", "pio.exe"),
                     Path.Combine("Scripts", "pio.exe"),
                     "pio.exe"
                 })
        {
            var candidate = Path.Combine(root, relative);
            if (File.Exists(candidate)) result.Add(new PioLaunch(candidate) { CoreDir = root });
        }

        foreach (var relative in new[] { Path.Combine("penv", "python.exe"), Path.Combine("penv", "Scripts", "python.exe") })
        {
            var candidate = Path.Combine(root, relative);
            if (File.Exists(candidate)) result.Add(new PioLaunch(candidate, "-m", "platformio") { CoreDir = root });
        }

        return result;
    }

    /// <summary>Что нашлось для запуска PlatformIO — для окна настроек и журнала.</summary>
    public static string? FindPioDisplay() => FindPio()?.Display;

    /// <summary>Кандидаты Python: PATH, py -3, стандартные папки установки.</summary>
    private static List<PioLaunch> PythonCandidates()
    {
        var result = new List<PioLaunch>();

        foreach (var name in new[] { "python.exe", "python3.exe" })
        {
            var onPath = FindOnPath(name);
            if (onPath is not null) result.Add(new PioLaunch(onPath));
        }

        var py = FindOnPath("py.exe");
        if (py is not null) result.Add(new PioLaunch(py, "-3"));

        // Стандартные папки установки Python ищем по маске, без жёстких версий:
        // C:\PythonXX, %LOCALAPPDATA%\Programs\Python\PythonXX, профиль пользователя.
        foreach (var root in new[]
                 {
                     @"C:\",
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Python")
                 })
        {
            try
            {
                foreach (var dir in Directory.EnumerateDirectories(root, "Python*"))
                {
                    var candidate = Path.Combine(dir, "python.exe");
                    if (File.Exists(candidate) && !result.Any(r => string.Equals(r.FileName, candidate, StringComparison.OrdinalIgnoreCase)))
                    {
                        result.Add(new PioLaunch(candidate));
                    }
                }
            }
            catch
            {
                // каталог недоступен — пропускаем
            }
        }

        try
        {
            foreach (var user in Directory.EnumerateDirectories(@"C:\Users"))
            {
                var pythonRoot = Path.Combine(user, "AppData", "Local", "Programs", "Python");
                if (!Directory.Exists(pythonRoot)) continue;
                foreach (var python in Directory.EnumerateDirectories(pythonRoot, "Python*"))
                {
                    var candidate = Path.Combine(python, "python.exe");
                    if (File.Exists(candidate)) result.Add(new PioLaunch(candidate));
                }
            }
        }
        catch
        {
            // нет доступа к профилям — не критично
        }

        return result;
    }

    /// <summary>Короткий запуск процесса с захватом вывода: проверка python и модуля platformio.</summary>
    private static (bool Ok, string Text) RunCapture(string fileName, string[] args, string? coreDir = null)
    {
        try
        {
            var psi = new ProcessStartInfo(fileName)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            foreach (var arg in args) psi.ArgumentList.Add(arg);
            if (!string.IsNullOrWhiteSpace(coreDir))
            {
                // Проверка должна идти с тем же PLATFORMIO_CORE_DIR, с которым потом
                // работает сборка; иначе pio из комплекта может вернуть код 1.
                psi.Environment["PLATFORMIO_CORE_DIR"] = coreDir;
            }

            using var process = Process.Start(psi);
            if (process is null) return (false, string.Empty);
            // Читаем потоки асинхронно: ReadToEnd до WaitForExit блокировал проверку
            // навсегда, если процесс не закрывал вывод (pio --version ждал сеть).
            var outputTask = process.StandardOutput.ReadToEndAsync();
            var errorTask = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(8_000))
            {
                try { process.Kill(true); } catch { /* уже закрылся */ }
                return (false, "таймаут");
            }

            var text = string.Empty;
            try
            {
                Task.WaitAll(new Task[] { outputTask, errorTask }, 2_000);
                if (outputTask.IsCompletedSuccessfully) text += outputTask.Result;
                if (errorTask.IsCompletedSuccessfully) text += " " + errorTask.Result;
            }
            catch
            {
                // поток не закрылся — отдаём то, что успели прочитать
            }

            if (process.ExitCode != 0)
            {
                Log.Write("pio: проверка завершилась с кодом " + process.ExitCode + " — " + text.Trim());
            }

            return (process.ExitCode == 0, text.Trim());
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    /// <summary>Ядро PlatformIO: локальное рядом с программой, иначе домашнее.</summary>
    private static string? PioCoreDir()
    {
        var local = Path.Combine(AppContext.BaseDirectory, "tools", "platformio");
        if (local.Length <= MaxPortableKitPath && Directory.Exists(local)) return local;
        var home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".platformio");
        return Directory.Exists(home) ? home : null;
    }

    private static string? FindOnPath(string name)
    {
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            try
            {
                var candidate = Path.Combine(dir, name);
                if (File.Exists(candidate)) return candidate;
            }
            catch
            {
                // пропускаем битую запись PATH
            }
        }

        return null;
    }

    private static bool RunPio(PioLaunch pio, string[] args, StringBuilder log, Action<string> progress)
    {
        var psi = new ProcessStartInfo(pio.FileName)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            CreateNoWindow = true
        };
        foreach (var arg in pio.Prefix) psi.ArgumentList.Add(arg);
        foreach (var arg in args) psi.ArgumentList.Add(arg);
        SessionLog.Build("pio: запуск " + pio.Display + " " + string.Join(' ', args));
        var core = pio.CoreDir ?? PioCoreDir();
        if (core is not null) psi.Environment["PLATFORMIO_CORE_DIR"] = core;

        using var process = new Process { StartInfo = psi };
        process.OutputDataReceived += (_, e) => Append(e.Data);
        process.ErrorDataReceived += (_, e) => Append(e.Data);
        process.Start();
        process.StandardInput.Close();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        process.WaitForExit(600_000);
        return process.HasExited && process.ExitCode == 0;

        void Append(string? line)
        {
            if (string.IsNullOrWhiteSpace(line)) return;
            log.AppendLine(line);
            if (line.Contains("Compiling", StringComparison.OrdinalIgnoreCase)
                || line.Contains("Linking", StringComparison.OrdinalIgnoreCase)
                || line.Contains("Uploading", StringComparison.OrdinalIgnoreCase)
                || line.Contains("Writing", StringComparison.OrdinalIgnoreCase)
                || line.Contains("SUCCESS", StringComparison.OrdinalIgnoreCase)
                || line.Contains("FAILED", StringComparison.OrdinalIgnoreCase)
                || line.Contains("error", StringComparison.OrdinalIgnoreCase))
            {
                progress(line.Trim());
            }
        }
    }
}
