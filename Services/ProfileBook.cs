/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.Text.Json;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Цель сборки: то, во что реально компилируется схема. Один источник истины —
/// Standards\Targets\&lt;id&gt;.json. Отсюда композер берёт платформу, board и опции
/// PlatformIO, а будущий бейдж — человеческое название цели.
/// </summary>
public sealed record TargetProfile(
    string Id,
    string Name,
    string Mcu,
    string Board,
    string Platform,
    string Framework,
    IReadOnlyDictionary<string, string> Pio,
    IReadOnlyList<string> Features)
{
    /// <summary>Строка для журнала: «ESP32-S3 (esp32-s3-devkitc-1, espressif32@6.13.0)».</summary>
    public string Describe() => Name + " (" + Board + ", " + Platform + ")";
}

/// <summary>
/// Плата проекта из scheme.json: что именно изображает проект. Может не совпадать
/// с целью сборки: плакат промышленного ПЛК собирается под ESP32-S3.
/// </summary>
public sealed record BoardProfile(
    string Id,
    string Label,
    string TargetId,
    string Kind,
    string? ModelMcu,
    string? Note);

/// <summary>
/// Загрузчик профилей плат и целей сборки. Файлы маленькие, но читаются на каждый
/// проект и сборку — держим кэш по корню и времени правки файлов профилей.
/// </summary>
public sealed class ProfileBook
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, (string Signature, ProfileBook Book)> Cache = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, TargetProfile> _targets;
    private readonly Dictionary<string, BoardProfile> _boards;

    private ProfileBook(Dictionary<string, TargetProfile> targets, Dictionary<string, BoardProfile> boards)
    {
        _targets = targets;
        _boards = boards;
    }

    public IReadOnlyCollection<TargetProfile> Targets => _targets.Values;

    /// <summary>Профили для корня программы; перечитываются, если файлы поменялись.</summary>
    public static ProfileBook For(string root)
    {
        var targetsDir = Path.Combine(root, "Standards", "Targets");
        var boardsFile = Path.Combine(root, "Standards", "Boards", "boards.json");
        var signature = Signature(targetsDir, boardsFile);

        lock (Gate)
        {
            if (Cache.TryGetValue(root, out var cached) && cached.Signature == signature)
            {
                return cached.Book;
            }

            var book = Load(targetsDir, boardsFile);
            Cache[root] = (signature, book);
            return book;
        }
    }

    /// <summary>
    /// Подпись кэша — имя и время правки КАЖДОГО файла профилей, а не время каталога:
    /// правка содержимого существующего esp32-s3.json не меняет каталог, и по его
    /// времени кэш остался бы старым. Новый или удалённый файл тоже меняет подпись.
    /// </summary>
    private static string Signature(string targetsDir, string boardsFile)
    {
        var parts = new List<string>();
        if (Directory.Exists(targetsDir))
        {
            foreach (var file in Directory.EnumerateFiles(targetsDir, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                parts.Add(Path.GetFileName(file) + "@" + File.GetLastWriteTimeUtc(file).Ticks);
            }
        }

        parts.Add("boards@" + (File.Exists(boardsFile) ? File.GetLastWriteTimeUtc(boardsFile).Ticks : 0));
        return string.Join(";", parts);
    }

    private static ProfileBook Load(string targetsDir, string boardsFile)
    {
        var targets = new Dictionary<string, TargetProfile>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(targetsDir))
        {
            foreach (var file in Directory.EnumerateFiles(targetsDir, "*.json"))
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(file));
                    var root = doc.RootElement;
                    var id = Text(root, "id");
                    if (id.Length == 0)
                    {
                        continue;
                    }

                    var pio = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    if (root.TryGetProperty("pio", out var pioElement) && pioElement.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var property in pioElement.EnumerateObject())
                        {
                            pio[property.Name] = property.Value.ValueKind == JsonValueKind.String
                                ? property.Value.GetString() ?? string.Empty
                                : property.Value.ToString();
                        }
                    }

                    var features = new List<string>();
                    if (root.TryGetProperty("features", out var featuresElement) && featuresElement.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in featuresElement.EnumerateArray())
                        {
                            if (item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 } feature)
                            {
                                features.Add(feature);
                            }
                        }
                    }

                    targets[id] = new TargetProfile(
                        id,
                        Text(root, "name") is { Length: > 0 } name ? name : id,
                        Text(root, "mcu"),
                        Text(root, "board"),
                        Text(root, "platform"),
                        Text(root, "framework") is { Length: > 0 } framework ? framework : "arduino",
                        pio,
                        features);
                }
                catch (Exception ex)
                {
                    SessionLog.System("профиль цели не прочитан: " + file + " — " + ex.Message);
                }
            }
        }

        var boards = new Dictionary<string, BoardProfile>(StringComparer.OrdinalIgnoreCase);
        if (File.Exists(boardsFile))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(boardsFile));
                if (doc.RootElement.TryGetProperty("boards", out var array) && array.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in array.EnumerateArray())
                    {
                        var id = Text(item, "id");
                        if (id.Length == 0)
                        {
                            continue;
                        }

                        var modelMcu = Text(item, "modelMcu");
                        boards[id] = new BoardProfile(
                            id,
                            Text(item, "label") is { Length: > 0 } label ? label : id,
                            Text(item, "target"),
                            Text(item, "kind"),
                            modelMcu.Length > 0 ? modelMcu : null,
                            Text(item, "note") is { Length: > 0 } note ? note : null);
                    }
                }
            }
            catch (Exception ex)
            {
                SessionLog.System("реестр плат не прочитан: " + boardsFile + " — " + ex.Message);
            }
        }

        return new ProfileBook(targets, boards);
    }

    public TargetProfile? Target(string targetId) =>
        !string.IsNullOrWhiteSpace(targetId) && _targets.TryGetValue(targetId.Trim(), out var target) ? target : null;

    public BoardProfile? Board(string boardId) =>
        !string.IsNullOrWhiteSpace(boardId) && _boards.TryGetValue(boardId.Trim(), out var board) ? board : null;

    /// <summary>
    /// Цель сборки для платы из scheme.json. Если id совпадает с целью напрямую —
    /// тоже годится: старые проекты могли писать сюда board из PlatformIO.
    /// </summary>
    public TargetProfile? TargetForBoard(string boardId)
    {
        var board = Board(boardId);
        if (board is not null)
        {
            return Target(board.TargetId);
        }

        return Target(boardId);
    }

    /// <summary>Название платы проекта для каталога и бейджа; неизвестный id показываем как есть.</summary>
    public string BoardLabel(string boardId)
    {
        if (string.IsNullOrWhiteSpace(boardId))
        {
            return "не задана";
        }

        return Board(boardId)?.Label ?? boardId.Trim();
    }

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}
