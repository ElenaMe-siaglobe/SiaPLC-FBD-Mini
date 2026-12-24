/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.IO;
using System.Text.Json.Nodes;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Начальная тема операторского пульта. Она нужна HTML до первой отрисовки,
/// поэтому считается здесь, а не после асинхронной загрузки panel.json.
/// Приоритет: тема проекта appearance.theme → тема первой страницы → QUBIT-11.
/// Старые страницы с garden/lab/cockpit не получают чужую тему поверх своей.
/// </summary>
internal static class HmiThemeDefaults
{
    public const string Fallback = "qubit-11";

    private static readonly string[] Standard = { "luma-1", "vectra-9", "kiber-7", "qubit-11" };

    public static bool IsStandard(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        foreach (var known in Standard)
        {
            if (string.Equals(known, id, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    public static string InitialTheme(string panelFile)
    {
        try
        {
            if (!File.Exists(panelFile)
                || JsonNode.Parse(File.ReadAllText(panelFile)) is not JsonObject panel)
            {
                return Fallback;
            }

            var configured = (panel["appearance"] as JsonObject)?["theme"]?.GetValue<string>();
            if (IsStandard(configured))
            {
                return configured!;
            }

            if (panel["pages"] is JsonObject pages)
            {
                string? firstId = null;
                if (panel["pageOrder"] is JsonArray order)
                {
                    foreach (var item in order)
                    {
                        var candidate = item?.GetValue<string>();
                        if (!string.IsNullOrWhiteSpace(candidate) && pages.ContainsKey(candidate))
                        {
                            firstId = candidate;
                            break;
                        }
                    }
                }

                if (firstId is null)
                {
                    foreach (var pair in pages)
                    {
                        firstId = pair.Key;
                        break;
                    }
                }

                var page = firstId is null ? null : pages[firstId] as JsonObject;
                var pageTheme = page?["theme"]?.GetValue<string>();
                if (!string.IsNullOrWhiteSpace(pageTheme))
                {
                    // Аудиторная тема старой страницы применяется после разбора
                    // panel.json; не подменяем её стандартной темой до загрузки.
                    return string.Empty;
                }
            }

            return Fallback;
        }
        catch (Exception)
        {
            return Fallback;
        }
    }
}
