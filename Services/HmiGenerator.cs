/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;

namespace SiaPLC.FbdMini.Services;

/// <summary>Итог сборки панели для устройства.</summary>
public sealed record HmiResult(bool Ok, string Message, int Files, long Bytes);

/// <summary>
/// Собирает панель оператора для ESP32: папка <c>firmware\data</c> уезжает в LittleFS.
/// Внутри — те же файлы, что открывает пульт на ПК: страница (web\hmi), panel.json проекта
/// и файлы только тех виджетов, которые реально стоят на панели.
/// </summary>
public static class HmiGenerator
{
    public const string DataFolder = "data";

    public static HmiResult Build(string root, string? projectDir)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(projectDir))
            {
                return new HmiResult(false, "проект не открыт — панель не собрать", 0, 0);
            }

            var panelFile = Path.Combine(projectDir, "panel.json");
            if (!File.Exists(panelFile))
            {
                return new HmiResult(false, "panel.json не найден: " + panelFile, 0, 0);
            }

            var pageDir = Path.Combine(root, "web", "hmi");
            foreach (var required in new[] { "index.html", "hmi.css", "hmi.js" })
            {
                if (!File.Exists(Path.Combine(pageDir, required)))
                {
                    return new HmiResult(false, "нет файла страницы панели: web\\hmi\\" + required, 0, 0);
                }
            }

            // Справочник экранов обязателен: по нему страница на плате знает
            // размеры panel.mode. Нет файла — панель собралась бы без выбора экрана.
            var presetsFile = Path.Combine(root, "Standards", "screen_presets.json");
            if (!File.Exists(presetsFile))
            {
                return new HmiResult(false, "нет справочника экранов: Standards\\screen_presets.json", 0, 0);
            }

            var dataDir = Path.Combine(root, "firmware", DataFolder);
            if (Directory.Exists(dataDir))
            {
                Directory.Delete(dataDir, true);
            }

            Directory.CreateDirectory(dataDir);
            var files = 0;
            long bytes = 0;

            void Copy(string from, string to)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(from, to, true);
                files++;
                bytes += new FileInfo(to).Length;
            }

            // Начальную тему подставляет генератор до записи на LittleFS:
            // страница получает её в атрибуте до подключения CSS и не мигает.
            var pageHtml = File.ReadAllText(Path.Combine(pageDir, "index.html"), System.Text.Encoding.UTF8)
                .Replace("{{HMI_DEFAULT_THEME}}", HmiThemeDefaults.InitialTheme(panelFile));
            var pageTarget = Path.Combine(dataDir, "index.html");
            File.WriteAllText(pageTarget, pageHtml, new System.Text.UTF8Encoding(false));
            files++;
            bytes += new FileInfo(pageTarget).Length;
            Copy(Path.Combine(pageDir, "hmi.css"), Path.Combine(dataDir, "hmi.css"));
            Copy(Path.Combine(pageDir, "hmi.js"), Path.Combine(dataDir, "hmi.js"));
            // Панель собирается только из штатных виджетов HMI-Mini по
            // panel.json: атомарные приборы, кнопки, lamps, programs_board,
            // hmi_settings, wifi_setup и текстовые подписи. Рукописных
            // страниц-обёрток в прошивке нет.
            // Аудиторные палитры: необязательный слой поверх hmi.css. Старые проекты
            // без data-hmi-audience видят прежний вид; страница без файла тоже работает.
            var audienceCss = Path.Combine(pageDir, "hmi-audience.css");
            if (File.Exists(audienceCss)) Copy(audienceCss, Path.Combine(dataDir, "hmi-audience.css"));
            Copy(panelFile, Path.Combine(dataDir, "panel.json"));
            // Имя фиксированное: страница запрашивает screen-presets.json рядом с собой.
            Copy(presetsFile, Path.Combine(dataDir, "screen-presets.json"));

            // Язык страницы: index.html подключает i18n.js и lang/current.js из корня,
            // поэтому они обязаны лежать в LittleFS рядом со страницей, а не в web\hmi.
            var i18n = Path.Combine(root, "web", "i18n.js");
            if (File.Exists(i18n))
            {
                Copy(i18n, Path.Combine(dataDir, "i18n.js"));
            }

            var langRoot = Path.Combine(root, "web", "lang");
            if (Directory.Exists(langRoot))
            {
                foreach (var file in Directory.EnumerateFiles(langRoot))
                {
                    Copy(file, Path.Combine(dataDir, "lang", Path.GetFileName(file)));
                }
            }

            // Конфиги проекта — обычными статическими файлами: их разбирает браузер планшета
            // (GET /programs.json, /settings.json), микроконтроллер JSON не парсит вовсе.
            foreach (var name in new[] { "programs.json", "settings.json", "device-settings.json" })
            {
                var file = Path.Combine(projectDir, name);
                if (File.Exists(file))
                {
                    Copy(file, Path.Combine(dataDir, name));
                }
            }

            var used = UsedWidgetTypes(panelFile);
            WarnUnnamedWebCubes(projectDir);
            var copied = new List<string>();

            foreach (var type in used)
            {
                var source = WidgetCatalog.FindDir(root, type);
                if (source is null)
                {
                    // Виджет пропал из набора — панель соберётся без него, но причину пишем.
                    SessionLog.Build("панель: нет виджета " + type + " в " + WidgetCatalog.Root(root));
                    continue;
                }

                var copiedFiles = 0;
                foreach (var name in new[] { "widget.html", "widget.css", "widget.js", "widget.json" })
                {
                    var file = Path.Combine(source, name);
                    if (File.Exists(file))
                    {
                        Copy(file, Path.Combine(dataDir, "widgets", type, name));
                        copiedFiles++;
                    }
                }

                if (copiedFiles > 0) copied.Add(type);
                else SessionLog.Build("панель: виджет " + type + " пуст — нет widget.html/css/js/json в " + source);
            }

            SessionLog.Build("панель: собрана в firmware\\data — " + copied.Count + " виджет(ов), " +
                             files + " файл(ов), " + Math.Round(bytes / 1024.0, 1) + " КБ");

            return new HmiResult(true,
                "Панель собрана: " + copied.Count + " виджет(ов), " + Math.Round(bytes / 1024.0, 1) + " КБ",
                files, bytes);
        }
        catch (Exception ex)
        {
            SessionLog.Build("панель: ошибка сборки — " + ex.Message);
            return new HmiResult(false, "Панель не собрана: " + ex.Message, 0, 0);
        }
    }

    /// <summary>Типы виджетов, которые реально стоят на панели (все страницы плюс общие).</summary>
    private static List<string> UsedWidgetTypes(string panelFile)
    {
        var types = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            var panel = JsonNode.Parse(File.ReadAllText(panelFile)) as JsonObject;
            if (panel is null)
            {
                return types.ToList();
            }

            void Take(JsonArray? array)
            {
                if (array is null)
                {
                    return;
                }

                foreach (var item in array.OfType<JsonObject>())
                {
                    var type = item["type"]?.GetValue<string>();
                    if (!string.IsNullOrWhiteSpace(type))
                    {
                        types.Add(type);
                    }
                }
            }

            Take(panel["sharedWidgets"] as JsonArray);
            Take(panel["widgets"] as JsonArray);

            if (panel["pages"] is JsonObject pages)
            {
                foreach (var page in pages)
                {
                    Take((page.Value as JsonObject)?["widgets"] as JsonArray);
                }
            }
        }
        catch (Exception ex)
        {
            SessionLog.Build("панель: panel.json не разобран — " + ex.Message);
        }

        return types.ToList();
    }

    /// <summary>
    /// Веб-кубики без своего названия: на схеме из десяти «Веб-табло» непонятно, что где.
    /// Это предупреждение в журнале сборки, а не отказ: панель соберётся, но человек увидит сигнал.
    /// </summary>
    private static void WarnUnnamedWebCubes(string projectDir)
    {
        try
        {
            var schemeFile = Path.Combine(projectDir, "scheme.json");
            if (!File.Exists(schemeFile))
            {
                return;
            }

            if (JsonNode.Parse(File.ReadAllText(schemeFile)) is not JsonObject scheme
                || scheme["blocks"] is not JsonArray blocks)
            {
                return;
            }

            var unnamed = new List<string>();
            foreach (var block in blocks.OfType<JsonObject>())
            {
                var passport = block["passport"]?.GetValue<string>() ?? string.Empty;
                if (!passport.StartsWith("hmi.web_", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var parameters = block["params"] as JsonObject;
                if (!string.IsNullOrWhiteSpace(parameters?["title"]?.GetValue<string>()))
                {
                    continue;
                }

                unnamed.Add(parameters?["key"]?.GetValue<string>()
                            ?? block["id"]?.GetValue<string>()
                            ?? "?");
            }

            if (unnamed.Count > 0)
            {
                SessionLog.Build("панель: у " + unnamed.Count + " веб-кубик(ов) нет названия — " +
                                 "на схеме непонятно, что это: " + string.Join(", ", unnamed) +
                                 ". Откройте кубик в схеме и заполните «Название в схеме».");
            }
        }
        catch (Exception ex)
        {
            SessionLog.Build("панель: проверка названий кубиков не удалась — " + ex.Message);
        }
    }
}
