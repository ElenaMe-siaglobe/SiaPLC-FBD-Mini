/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Справка программы: читается из папки <c>Справка</c> рядом с EXE.
/// Текст — данные, а не код: <c>help.json</c> можно править и дополнять без пересборки.
/// Дерево разделов строится из вложенных <c>children</c>, картинки ищутся в
/// <c>Справка\images</c> по имени из поля <c>image</c>. Нет файла картинки —
/// остаётся рамка-заполнитель с подписью, чтобы текст не прыгал.
/// </summary>
public static class HelpCatalog
{
    /// <summary>Имя папки справки рядом с программой.</summary>
    public const string FolderName = "Справка";

    /// <summary>Имя файла с содержимым справки.</summary>
    public const string FileName = "help.json";

    /// <summary>Полный путь к help.json для папки программы.</summary>
    public static string PathFor(string baseDir) =>
        Path.Combine(baseDir, FolderName, FileName);

    /// <summary>
    /// Прочитать справку. Файла нет или он битый — возвращается короткая
    /// встроенная памятка: человек должен увидеть, где лежит help.json,
    /// а не пустое окно.
    /// </summary>
    public static HelpDocument Load(string baseDir)
    {
        var path = PathFor(baseDir);
        try
        {
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path, System.Text.Encoding.UTF8);
                var options = new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true,
                    ReadCommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true
                };
                var document = JsonSerializer.Deserialize<HelpDocument>(json, options);
                if (document is not null && document.Sections.Count > 0)
                {
                    document.Program = string.IsNullOrWhiteSpace(document.Program)
                        ? DefaultProgramName()
                        : document.Program;
                    document.Title = string.IsNullOrWhiteSpace(document.Title)
                        ? "Справка по программе"
                        : document.Title;
                    return document;
                }
            }
        }
        catch (Exception ex)
        {
            return Missing(path, "не удалось прочитать справку: " + ex.Message);
        }

        return Missing(path, "файл справки не найден");
    }

    /// <summary>
    /// Имя программы для справки берётся из собственного EXE, а не из конфига:
    /// один и тот же файл справки работает в FBD-Mini и в HMI-Mini.
    /// </summary>
    private static string DefaultProgramName()
    {
        try
        {
            var name = Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? string.Empty);
            return string.IsNullOrWhiteSpace(name) ? "SiaPLC" : name;
        }
        catch
        {
            return "SiaPLC";
        }
    }

    /// <summary>
    /// Запасной текст, если данных нет. Он же объясняет, как вернуть настоящую справку.
    /// </summary>
    private static HelpDocument Missing(string path, string reason)
    {
        return new HelpDocument
        {
            Format = "sia-help/1",
            Program = DefaultProgramName(),
            Title = "Справка по программе",
            Subtitle = "Данные справки не загрузились",
            Sections =
            {
                new HelpNode
                {
                    Id = "missing",
                    Title = "Справка не найдена",
                    Text =
                    {
                        "Программа не смогла прочитать файл справки: " + reason + ".",
                        "Ожидаемый файл: " + path,
                        "Рядом с программой должна лежать папка «Справка», а в ней — help.json и папка images для картинок.",
                        "Пока файла нет, эта короткая памятка заменяет всю справку. Остальные разделы появятся, как только файл вернётся на место."
                    }
                }
            }
        };
    }
}

/// <summary>Вся справка: заголовок и дерево разделов.</summary>
public sealed class HelpDocument
{
    /// <summary>Формат файла — на будущее, если структура изменится.</summary>
    [JsonPropertyName("format")]
    public string Format { get; set; } = "sia-help/1";

    /// <summary>Имя программы, для которой написана справка.</summary>
    [JsonPropertyName("program")]
    public string Program { get; set; } = "";

    /// <summary>Заголовок окна справки.</summary>
    [JsonPropertyName("title")]
    public string Title { get; set; } = "Справка по программе";

    /// <summary>Подпись под заголовком.</summary>
    [JsonPropertyName("subtitle")]
    public string Subtitle { get; set; } = "";

    /// <summary>Версия пакета справки (приходит с сайта, например 2026.12.12).</summary>
    public string Version { get; set; } = "";

    /// <summary>Дата пакета справки: 12.12.2026 — её видно в окне справки.</summary>
    public string Updated { get; set; } = "";

    /// <summary>Верхние разделы дерева.</summary>
    [JsonPropertyName("sections")]
    public List<HelpNode> Sections { get; set; } = new();
}

/// <summary>Раздел справки: заголовок, абзацы, картинки и вложенные разделы.</summary>
public sealed class HelpNode
{
    /// <summary>Устойчивый ключ раздела: по нему восстанавливается выбор при перестройке окна.</summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    /// <summary>Название в дереве и заголовок статьи.</summary>
    [JsonPropertyName("title")]
    public string Title { get; set; } = "";

    /// <summary>
    /// Абзацы статьи. Строка, начинающаяся с «• », рисуется пунктом списка,
    /// с «! » — предупреждением, остальные — обычным текстом.
    /// </summary>
    [JsonPropertyName("text")]
    public List<string> Text { get; set; } = new();

    /// <summary>Картинки статьи: имя файла и подпись под рамкой.</summary>
    [JsonPropertyName("figures")]
    public List<HelpFigure> Figures { get; set; } = new();

    /// <summary>Вложенные разделы — следующий уровень дерева.</summary>
    [JsonPropertyName("children")]
    public List<HelpNode> Children { get; set; } = new();
}

/// <summary>Одна картинка справки. Файла нет — показывается рамка с подписью.</summary>
public sealed class HelpFigure
{
    /// <summary>Путь относительно папки «Справка»: например, images/01-window.png.</summary>
    [JsonPropertyName("image")]
    public string Image { get; set; } = "";

    /// <summary>Подпись под картинкой. Обязательна: по ней понятно, что будет на рисунке.</summary>
    [JsonPropertyName("caption")]
    public string Caption { get; set; } = "";
}
