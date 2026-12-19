/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.Text;
using System.Text.Json.Nodes;

namespace SiaPLC.FbdMini.Services;

/// <summary>Блок (паспорт), которому нужна библиотека.</summary>
public sealed record LibraryBlock(string PassportId, string Name);

/// <summary>
/// Что известно про одну библиотеку: её просят паспорта, и/или она уже лежит в libs\.
/// Имя, версия и описание берутся из самой библиотеки (.piopm, library.properties, README),
/// поэтому окно показывает то, что действительно лежит на диске, а не только текст паспорта.
/// </summary>
public sealed record LibraryInfo(
    string Spec,
    string Name,
    string Required,
    string? Version,
    string Summary,
    string Details,
    IReadOnlyList<LibraryBlock> Blocks)
{
    /// <summary>Папка уже есть в кэше и версия прочитана.</summary>
    public bool Installed => !string.IsNullOrWhiteSpace(Version);

    /// <summary>Лежит в кэше, но версия ниже той, что просит паспорт.</summary>
    public bool Outdated
    {
        get
        {
            if (!Installed)
            {
                return false;
            }

            var min = LibraryService.MinimumVersion(Required);
            return min is not null
                   && LibraryService.CompareVersions(Version!, min) is { } order
                   && order < 0;
        }
    }

    /// <summary>Нужна хотя бы одному паспорту.</summary>
    public bool Needed => Blocks.Count > 0;

    /// <summary>Строка состояния для списка.</summary>
    public string StateText => !Needed
        ? "в кэше, паспортам не нужна"
        : !Installed
            ? "нет в кэше"
            : Outdated
                ? "версия ниже требуемой"
                : "в кэше";

    /// <summary>Короткое описание: одна строка из library.properties или README.</summary>
    public string Description => Details.Length > 0 ? Details : Summary.Length > 0 ? Summary : "описания нет";
}

/// <summary>Шаг закачки: какая библиотека, из скольких и насколько она уже распакована.</summary>
public sealed record LibraryProgress(int Step, int Total, string Name, double? Fraction, string? Stage);

/// <summary>
/// Состояние закачки, общее для окна и API: по нему рисуется шкала и им же
/// проверяют работу снаружи (GET /api/libraries), не тыкая мышкой в форму.
/// </summary>
public sealed record LibraryRunStatus(
    bool Busy,
    int Step,
    int Total,
    string Current,
    double Percent,
    string Message,
    string Stage,
    IReadOnlyList<string> Errors);

/// <summary>Итог закачки пачки библиотек.</summary>
public sealed record LibraryInstallReport(
    bool Ok,
    int Installed,
    int Already,
    int Failed,
    string Message,
    IReadOnlyList<string> Errors);

/// <summary>
/// Кэш библиотек PlatformIO рядом с программой (libs\): что просят паспорта,
/// что уже скачано, что докачать и с каким текстом показать это человеку.
/// </summary>
public static class LibraryService
{
    /// <summary>Папка кэша, откуда PlatformIO берёт библиотеки при сборке.</summary>
    public static string LibsPath(string root) => Path.Combine(root, "libs");

    /// <summary>
    /// Текущая закачка. Читается и формой, и API: одна правда о том, что качается
    /// и сколько осталось, — иначе окно и внешняя проверка расходились бы.
    /// </summary>
    public static LibraryRunStatus Status { get; private set; } =
        new(false, 0, 0, string.Empty, 0, string.Empty, string.Empty, Array.Empty<string>());

    /// <summary>О любом изменении состояния: форма перерисовывает шкалу, API отвечает свежим.</summary>
    public static event Action<LibraryRunStatus>? Changed;

    private static readonly object RunGate = new();
    private static CancellationTokenSource? _runCts;

    /// <summary>
    /// Начать закачку переданных библиотек в фоне. Повторный вызов во время работы
    /// ничего не делает: возвращает false, чтобы кнопка и API не запускали две закачки.
    /// </summary>
    public static bool StartInstall(string root, IReadOnlyList<LibraryInfo> items)
    {
        lock (RunGate)
        {
            if (Status.Busy)
            {
                return false;
            }

            _runCts?.Dispose();
            _runCts = new CancellationTokenSource();
        }

        var token = _runCts!.Token;
        Publish(new LibraryRunStatus(true, 0, items.Count, string.Empty, 0, "старт", string.Empty, Array.Empty<string>()));

        _ = Task.Run(() =>
        {
            try
            {
                var report = Install(
                    root,
                    items,
                    step => Publish(new LibraryRunStatus(
                        true,
                        step.Step,
                        step.Total,
                        step.Name,
                        step.Fraction ?? 0,
                        step.Stage ?? string.Empty,
                        step.Stage ?? string.Empty,
                        Array.Empty<string>())),
                    token);

                Publish(new LibraryRunStatus(false, items.Count, items.Count, string.Empty, 1,
                    report.Message, string.Empty, report.Errors));
            }
            catch (OperationCanceledException)
            {
                Publish(new LibraryRunStatus(false, 0, 0, string.Empty, 0, "остановлено", string.Empty, Array.Empty<string>()));
            }
            catch (Exception ex)
            {
                SessionLog.Build("библиотеки: сбой — " + ex);
                Publish(new LibraryRunStatus(false, 0, 0, string.Empty, 0, "ошибка: " + ex.Message,
                    string.Empty, new[] { ex.Message }));
            }
        });

        return true;
    }

    /// <summary>Остановить закачку: PlatformIO получает kill, состояние — «остановлено».</summary>
    public static void CancelInstall()
    {
        try
        {
            _runCts?.Cancel();
        }
        catch
        {
            // отменять нечего
        }
    }

    private static void Publish(LibraryRunStatus status)
    {
        Status = status;
        try
        {
            Changed?.Invoke(status);
        }
        catch (Exception ex)
        {
            SessionLog.System("библиотеки: подписчик упал — " + ex.Message);
        }
    }

    /// <summary>Чем запускается PlatformIO — или null, если его нет.</summary>
    public static string? PioDisplay => FbdComposer.FindPioDisplay();

    /// <summary>
    /// Список библиотек для окна: объявленные паспортами (с блоками) и всё,
    /// что уже лежит в libs. Совпадение — по имени без владельца и версии.
    /// </summary>
    public static IReadOnlyList<LibraryInfo> Scan(string root)
    {
        var installed = ReadInstalled(LibsPath(root));
        var usage = FbdComposer.CollectLibraryUsage(root);

        var required = usage
            .GroupBy(item => item.Library, StringComparer.OrdinalIgnoreCase)
            .Select(group => new
            {
                Spec = group.First().Library,
                Name = FbdComposer.ShortLibraryName(group.First().Library),
                Blocks = group
                    .Select(item => new LibraryBlock(item.PassportId, item.PassportName))
                    .Distinct()
                    .OrderBy(block => block.PassportId, StringComparer.Ordinal)
                    .ToList()
            })
            .ToList();

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rows = new List<LibraryInfo>();
        foreach (var item in required)
        {
            var found = installed.FirstOrDefault(library => SameName(library.Name, item.Name));
            if (found is not null)
            {
                used.Add(found.Name);
            }

            rows.Add(new LibraryInfo(
                item.Spec,
                found?.Name ?? item.Name,
                RequiredRange(item.Spec),
                found?.Version,
                found?.Summary ?? string.Empty,
                found?.Details ?? string.Empty,
                item.Blocks));
        }

        foreach (var extra in installed.Where(library => !used.Contains(library.Name)))
        {
            rows.Add(new LibraryInfo(extra.Name, extra.Name, string.Empty, extra.Version,
                extra.Summary, extra.Details, Array.Empty<LibraryBlock>()));
        }

        return rows
            .OrderByDescending(row => row.Needed)
            .ThenByDescending(row => !row.Installed)
            .ThenBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Закачать переданные библиотеки по очереди. Каждая — один шаг шкалы;
    /// внутри шага доля приходит из строки PlatformIO «Unpacking …%».
    /// </summary>
    public static LibraryInstallReport Install(
        string root,
        IReadOnlyList<LibraryInfo> items,
        Action<LibraryProgress> progress,
        CancellationToken token)
    {
        var installed = 0;
        var already = 0;
        var failed = 0;
        var errors = new List<string>();

        for (var index = 0; index < items.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            var item = items[index];
            var step = index + 1;
            progress(new LibraryProgress(step, items.Count, item.Name, 0, "начинаю"));

            var result = FbdComposer.InstallLibraryPackage(
                root,
                item.Spec,
                line => progress(new LibraryProgress(step, items.Count, item.Name, null, line)),
                fraction => progress(new LibraryProgress(step, items.Count, item.Name, fraction, null)),
                token);

            if (!result.Ok)
            {
                failed++;
                errors.Add(item.Name + ": " + result.Message);
                progress(new LibraryProgress(step, items.Count, item.Name, null, "ошибка: " + result.Message));
                continue;
            }

            if (result.AlreadyInstalled)
            {
                already++;
            }
            else
            {
                installed++;
            }

            progress(new LibraryProgress(step, items.Count, item.Name, 1, result.Message));
        }

        var message = items.Count == 0
            ? "нечего закачивать: все библиотеки уже в кэше"
            : "проверено " + items.Count + ", закачано " + installed +
              (already > 0 ? ", уже было " + already : string.Empty) +
              (failed > 0 ? ", ошибок " + failed : string.Empty);
        SessionLog.Build("библиотеки: " + message);
        return new LibraryInstallReport(failed == 0, installed, already, failed, message, errors);
    }

    /// <summary>Одна скачанная библиотека: папка, имя, версия и описание.</summary>
    private sealed record InstalledLibrary(string Folder, string Name, string Version, string Summary, string Details);

    /// <summary>Скачанные библиотеки: имя, версия и описание из самой папки.</summary>
    private static List<InstalledLibrary> ReadInstalled(string libs)
    {
        var result = new List<InstalledLibrary>();
        if (!Directory.Exists(libs))
        {
            return result;
        }

        foreach (var folder in Directory.EnumerateDirectories(libs))
        {
            var name = Path.GetFileName(folder);
            var version = string.Empty;
            var summary = string.Empty;
            var details = string.Empty;
            try
            {
                var piopm = Path.Combine(folder, ".piopm");
                if (File.Exists(piopm) && JsonNode.Parse(File.ReadAllText(piopm)) is JsonObject json)
                {
                    name = json["name"]?.GetValue<string>() ?? name;
                    version = json["version"]?.GetValue<string>() ?? version;
                }

                var props = Path.Combine(folder, "library.properties");
                if (File.Exists(props))
                {
                    foreach (var line in File.ReadLines(props))
                    {
                        var eq = line.IndexOf('=');
                        if (eq <= 0)
                        {
                            continue;
                        }

                        var key = line[..eq].Trim();
                        var value = line[(eq + 1)..].Trim();
                        if (key.Equals("name", StringComparison.OrdinalIgnoreCase) && value.Length > 0)
                        {
                            name = value;
                        }
                        else if (key.Equals("version", StringComparison.OrdinalIgnoreCase) && value.Length > 0)
                        {
                            version = value;
                        }
                        else if (key.Equals("sentence", StringComparison.OrdinalIgnoreCase) && value.Length > 0)
                        {
                            summary = value;
                        }
                        else if (key.Equals("paragraph", StringComparison.OrdinalIgnoreCase) && value.Length > 0)
                        {
                            details = value;
                        }
                    }
                }

                if (details.Length == 0)
                {
                    details = ReadmeSummary(folder);
                }
            }
            catch
            {
                // манифест библиотеки битый — покажем хотя бы папку
            }

            result.Add(new InstalledLibrary(Path.GetFileName(folder), name, version, summary, details));
        }

        return result;
    }

    /// <summary>Первый абзац README.md — описание, если library.properties его не дал.</summary>
    private static string ReadmeSummary(string folder)
    {
        foreach (var file in new[] { "README.md", "readme.md", "README.txt" })
        {
            var path = Path.Combine(folder, file);
            if (!File.Exists(path))
            {
                continue;
            }

            var text = new StringBuilder();
            try
            {
                foreach (var line in File.ReadLines(path))
                {
                    var trimmed = line.Trim();
                    if (trimmed.Length == 0)
                    {
                        if (text.Length > 0)
                        {
                            break;
                        }

                        continue;
                    }

                    // Заголовки, картинки и бейджи описанием не считаем.
                    if (trimmed.StartsWith('#') || trimmed.StartsWith("![", StringComparison.Ordinal)
                        || trimmed.StartsWith("|", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (text.Length > 0)
                    {
                        text.Append(' ');
                    }

                    text.Append(trimmed);
                    if (text.Length > 360)
                    {
                        break;
                    }
                }
            }
            catch
            {
                return string.Empty;
            }

            return text.ToString();
        }

        return string.Empty;
    }

    /// <summary>«^1.1.4» из «marcoschwartz/LiquidCrystal_I2C@^1.1.4»; без @ — пусто.</summary>
    internal static string RequiredRange(string specification)
    {
        var at = specification.IndexOf('@');
        return at < 0 ? string.Empty : specification[(at + 1)..].Trim();
    }

    /// <summary>Минимальная версия из диапазона: «^1.1.4» → «1.1.4»; «>=2.0» → «2.0».</summary>
    internal static string? MinimumVersion(string range)
    {
        var text = range.Trim().TrimStart('^', '~', '>', '=', 'v', ' ');
        if (text.Length == 0)
        {
            return null;
        }

        var digits = new StringBuilder();
        foreach (var symbol in text)
        {
            if (char.IsDigit(symbol) || symbol == '.')
            {
                digits.Append(symbol);
            }
            else
            {
                break;
            }
        }

        var value = digits.ToString().Trim('.');
        return value.Length == 0 ? null : value;
    }

    /// <summary>Сравнение версий по числам: -1, 0, 1. Нечисловая версия — null (не судим).</summary>
    internal static int? CompareVersions(string left, string right)
    {
        var first = Parse(left);
        var second = Parse(right);
        if (first is null || second is null)
        {
            return null;
        }

        for (var index = 0; index < Math.Max(first.Length, second.Length); index++)
        {
            var a = index < first.Length ? first[index] : 0;
            var b = index < second.Length ? second[index] : 0;
            if (a != b)
            {
                return a < b ? -1 : 1;
            }
        }

        return 0;
    }

    private static int[]? Parse(string version)
    {
        var parts = version.Trim().Split('.');
        var numbers = new List<int>();
        foreach (var part in parts)
        {
            var digits = new StringBuilder();
            foreach (var symbol in part)
            {
                if (char.IsDigit(symbol))
                {
                    digits.Append(symbol);
                }
                else
                {
                    break;
                }
            }

            if (digits.Length == 0)
            {
                return numbers.Count > 0 ? numbers.ToArray() : null;
            }

            if (!int.TryParse(digits.ToString(), out var number))
            {
                return null;
            }

            numbers.Add(number);
        }

        return numbers.ToArray();
    }

    private static bool SameName(string left, string right) =>
        string.Equals(left.Trim(), right.Trim(), StringComparison.OrdinalIgnoreCase);
}
