/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SiaPLC.FbdMini;
using SiaPLC.FbdMini.Services;

namespace SiaPLC.FbdMini.ExampleSmoke;

/// <summary>
/// Сервисный smoke-тест библиотеки примеров. Работает с временной копией Projects,
/// не трогает рабочие last-project.txt, каталог и пользовательские проекты.
/// Запуск: dotnet run --project tools\ExampleSmoke -- &lt;папка SiaPLC-FBD-Mini&gt;.
/// </summary>
internal static class Program
{
    private static int _passed;

    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        if (args.Length == 0)
        {
            Console.Error.WriteLine("Укажите папку SiaPLC-FBD-Mini.");
            return 2;
        }

        var root = Path.GetFullPath(args[0]);
        var temp = Path.Combine(Path.GetTempPath(), "SiaFbdExamplesSmoke-" + Guid.NewGuid().ToString("N"));
        try
        {
            await RunAsync(root, temp);
            Console.WriteLine("ИТОГ: OK, проверок пройдено " + _passed);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("ИТОГ: FAIL после " + _passed + " проверок: " + ex.Message);
            Console.Error.WriteLine(ex);
            return 1;
        }
        finally
        {
            try
            {
                if (Directory.Exists(temp))
                {
                    Directory.Delete(temp, recursive: true);
                }
            }
            catch
            {
                // Временная папка не должна скрывать результат теста.
            }
        }
    }

    private static async Task RunAsync(string root, string temp)
    {
        Require(Directory.Exists(Path.Combine(root, "Standards", "Passports")), "корень FBD со Standards");
        var sourceLibrary = Path.Combine(root, "Projects", SystemExamples.FolderName);
        Require(Directory.Exists(sourceLibrary), "исходная системная библиотека существует");

        var exampleDirs = Directory.GetDirectories(Path.Combine(sourceLibrary, "examples"))
            .OrderBy(dir => dir, StringComparer.OrdinalIgnoreCase).ToList();
        Require(exampleDirs.Count >= 4, "не менее четырёх канонических примеров");
        var required = new HashSet<string>(StringComparer.Ordinal)
        {
            "can-transmitter-value-256", "can-receiver-value-256", "and-two-buttons-relay", "blink-relay"
        };
        var publishedSlugs = new HashSet<string>(StringComparer.Ordinal);
        var skippedStates = new List<string>();
        var linkedBlocks = new HashSet<string>(StringComparer.Ordinal);

        foreach (var dir in exampleDirs)
        {
            var slug = Path.GetFileName(dir) ?? string.Empty;
            var manifestPath = Path.Combine(dir, "example.json");
            var schemePath = Path.Combine(dir, "project", "scheme.json");
            if (!File.Exists(manifestPath))
            {
                skippedStates.Add(slug + " — нет example.json: не опубликован или ещё готовится");
                continue;
            }

            JsonDocument manifest;
            try
            {
                manifest = JsonDocument.Parse(File.ReadAllText(manifestPath));
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                // Параллельная фабрика могла ещё не дописать файл. Это состояние, а не
                // опубликованный пример; не редактируем чужой пакет и не считаем его в контракте.
                skippedStates.Add(slug + " — example.json пока не читается (" + ex.Message + ")");
                continue;
            }

            using var manifestScope = manifest;
            var m = manifest.RootElement;
            if (m.ValueKind != JsonValueKind.Object)
            {
                skippedStates.Add(slug + " — example.json ещё не объект: не опубликован");
                continue;
            }

            var publication = Text(m, "publication");
            if (publication != "published")
            {
                skippedStates.Add(slug + " — publication="
                    + (publication.Length > 0 ? publication : "<не указана>")
                    + ": не опубликован, контракт не применяется");
                continue;
            }

            Require(File.Exists(schemePath), "у опубликованного примера есть project/scheme.json: " + slug);
            Require(Text(m, "schema") == "siaplc/fbd-mini/example/1", "schema примера: " + slug);
            Require(Text(m, "id") == slug && Text(m, "slug") == slug, "id и slug совпадают с папкой: " + slug);
            Require(Text(m, "contentVersion").Split('.').Length == 3, "SemVer contentVersion: " + slug);
            Require(Text(m, "difficulty") is "basic" or "practice" or "project", "difficulty допустим: " + slug);
            foreach (var lang in new[] { "ru", "en", "zh" })
            {
                Require(!string.IsNullOrWhiteSpace(Text(m.GetProperty("title"), lang)), "title." + lang + ": " + slug);
                Require(!string.IsNullOrWhiteSpace(Text(m.GetProperty("summary"), lang)), "summary." + lang + ": " + slug);
                var learn = m.GetProperty("learn").GetProperty(lang);
                Require(learn.ValueKind == JsonValueKind.Array && learn.GetArrayLength() > 0, "learn." + lang + ": " + slug);
                Require(learn.EnumerateArray().All(item => !string.IsNullOrWhiteSpace(item.GetString())),
                    "learn." + lang + " без пустых строк: " + slug);
            }

            using var scheme = JsonDocument.Parse(File.ReadAllText(schemePath));
            Require(Text(scheme.RootElement, "format") == "siaplc/fbd-mini/1", "формат схемы: " + slug);
            var used = scheme.RootElement.GetProperty("blocks").EnumerateArray()
                .Select(block => Text(block, "passport"))
                .Where(id => !id.StartsWith("ui.", StringComparison.Ordinal))
                .ToHashSet(StringComparer.Ordinal);
            var related = m.GetProperty("relatedBlocks").EnumerateArray().Select(item => item.GetString() ?? "").ToList();
            Require(related.Count > 0 && related.All(used.Contains), "relatedBlocks входят в фактические блоки: " + slug);
            linkedBlocks.UnionWith(used);

            var check = FbdComposer.Check(File.ReadAllText(schemePath), root, Path.GetDirectoryName(schemePath)!);
            Require(check.Ok, "FbdComposer.Check(" + slug + "): " + check.Message);
            publishedSlugs.Add(slug);
            Console.WriteLine("  Check OK: " + slug + " — " + check.Message);
        }

        foreach (var skipState in skippedStates)
        {
            Console.WriteLine("  СОСТОЯНИЕ (пропущен, не опубликован): " + skipState);
        }
        Console.WriteLine("  Состояние библиотеки: папок " + exampleDirs.Count
                          + ", опубликовано и проверено " + publishedSlugs.Count
                          + ", пропущено неопубликованных/неполных " + skippedStates.Count + ".");
        Require(publishedSlugs.Count >= 4, "опубликовано и проверено не менее четырёх примеров");
        Require(required.IsSubsetOf(publishedSlugs), "четыре утверждённых канонических примера опубликованы и проверены");
        foreach (var block in new[]
                 {
                     "io.can_tx_data", "io.can_rx_data", "logic.and", "logic.blink", "logic.constant", "logic.number_to_string"
                 })
        {
            Require(linkedBlocks.Contains(block), "блок имеет пример: " + block);
        }

        var projects = Path.Combine(temp, "Projects");
        var state = Path.Combine(temp, "state");
        Directory.CreateDirectory(Path.Combine(projects, "ElenaMe"));
        Directory.CreateDirectory(Path.Combine(projects, "User1"));
        Directory.CreateDirectory(state);
        var library = Path.Combine(projects, SystemExamples.FolderName);
        CopyDirectory(sourceLibrary, library);

        var txScheme = Path.Combine(library, "examples", "can-transmitter-value-256", "project", "scheme.json");
        var rxScheme = Path.Combine(library, "examples", "can-receiver-value-256", "project", "scheme.json");
        var andScheme = Path.Combine(library, "examples", "and-two-buttons-relay", "project", "scheme.json");
        var blinkScheme = Path.Combine(library, "examples", "blink-relay", "project", "scheme.json");
        var service = new ProjectService(root, projects, state);

        var users = service.ListUsers();
        Require(users.Contains("ElenaMe") && users.Contains("User1"), "обычные пользователи видны");
        Require(!users.Any(SystemExamples.IsReservedName), "ListUsers не содержит системный id");
        Pass("ListUsers исключает системную библиотеку");

        var catalogPath = UserCatalog.Build(projects, "Smoke", projects);
        Require(!string.IsNullOrWhiteSpace(catalogPath) && File.Exists(catalogPath), "UserCatalog.Build записал временный каталог");
        using (var catalog = JsonDocument.Parse(File.ReadAllText(catalogPath!)))
        {
            var catalogUsers = catalog.RootElement.GetProperty("users").EnumerateArray().Select(x => x.GetString()).ToList();
            Require(!catalogUsers.Any(SystemExamples.IsReservedName), "users каталога без системного id");
            var catalogProjects = catalog.RootElement.GetProperty("projects").EnumerateArray()
                .Select(node => node.GetProperty("name").GetString()).ToList();
            Require(catalogProjects.Count == 2 && !catalogProjects.Any(SystemExamples.IsReservedName),
                "библиотека не попала в проекты каталога; в нём только ElenaMe и User1");
            Require(catalog.RootElement.GetProperty("images").GetArrayLength() == 0, "библиотека не попала в снимки каталога");
        }
        Pass("UserCatalog исключает библиотеку из users/projects/images");

        var expectedListed = exampleDirs
            .Where(dir => File.Exists(Path.Combine(dir, "project", "scheme.json")))
            .Select(dir => Path.GetFileName(dir) ?? string.Empty)
            .ToHashSet(StringComparer.Ordinal);
        var canonicalSchemeCount = expectedListed.Count;
        var listed = service.ListProjects().Cast<object>().ToList();
        Require(listed.Count == expectedListed.Count,
            "диспетчер видит все системные проекты: ожидалось " + expectedListed.Count + ", получено " + listed.Count);
        Require(listed.All(item => Prop<bool>(item, "readOnly") && Prop<bool>(item, "systemExample")
                                   && Prop<string>(item, "user") == string.Empty),
            "все примеры помечены readOnly/systemExample и не имеют пользователя-владельца");
        Require(listed.Select(item => Prop<string>(item, "folder")).ToHashSet().SetEquals(expectedListed),
            "в диспетчере слаги, а не имя project");
        Pass("ListProjects показывает примеры отдельными read-only объектами");

        // Добавляем в ВРЕМЕННУЮ копию канона мусор, чтобы проверить белый список копирования.
        var txDir = Path.GetDirectoryName(txScheme)!;
        Directory.CreateDirectory(Path.Combine(txDir, "Скриншоты"));
        File.WriteAllBytes(Path.Combine(txDir, "Скриншоты", "history.png"), new byte[] { 1, 2, 3 });
        File.WriteAllText(Path.Combine(txDir, "build.log"), "history");
        File.WriteAllBytes(Path.Combine(txDir, "extra.bin"), new byte[] { 4, 5, 6 });
        File.WriteAllText(Path.Combine(library, "media.txt"), "library-only");
        var canonBefore = Snapshot(library);

        var exampleCase = SystemExamples.FolderName + "/examples/can-transmitter-value-256/project";
        var panelApi = new PanelEditorApi(root, projects, () => exampleCase, _ => { });
        var panelQuery = "case=" + exampleCase;
        Require(panelApi.Handle("POST", "/api/panel-editor", panelQuery, "{}")?.Status == 403,
            "POST панели канона запрещён");
        Require(panelApi.Handle("GET", "/api/panel-editor", panelQuery, string.Empty)?.Status == 404,
            "GET отсутствующей панели канона не создаёт panel.json");
        Require(panelApi.Handle("POST", "/api/panel-editor/web-cube", panelQuery, "{}")?.Status == 403,
            "создание веб-кубика в каноне запрещено");
        Require(!File.Exists(Path.Combine(txDir, "panel.json"))
                && !Directory.EnumerateFiles(txDir, "*.bak").Any()
                && !Directory.EnumerateFiles(txDir, "*.tmp").Any(), "PanelEditorApi не оставил файлов в каноне");
        Require(Snapshot(library).SequenceEqual(canonBefore), "PanelEditorApi не изменил канон");
        Pass("PanelEditorApi: чтение отсутствующей панели и запись в канон отклонены без файлов");

        File.WriteAllText(service.ConfigPath, txScheme);
        service.LoadLastProject();
        Require(!service.IsCurrentReadOnly, "LoadLastProject не открывает пример из last-project.txt");
        Require(File.ReadAllText(service.ConfigPath).Trim() == txScheme, "отклонённый пример не переписывает last-project.txt");
        Pass("автооткрытие отвергает системный пример");

        var sentinelConfig = "C:\\user-owned-sentinel\\scheme.json";
        File.WriteAllText(service.ConfigPath, sentinelConfig);
        var beforeOpen = Snapshot(library);
        service.LoadProject(txScheme);
        Require(service.IsCurrentReadOnly && service.CurrentUser == string.Empty, "пример открыт только для чтения, без владельца");
        Require(File.ReadAllText(service.ConfigPath) == sentinelConfig, "LoadProject примера не меняет last-project.txt");
        Require(Snapshot(library).SequenceEqual(beforeOpen), "открытие примера не меняет его файлы");
        Pass("пример открывается read-only и не запоминается как последний проект");

        var txBytes = File.ReadAllBytes(txScheme);
        Require(!service.SaveTitle("Нельзя переименовать канон"), "SaveTitle отклонён");
        Require(!await service.SaveAsync(File.ReadAllText(txScheme), false, _ =>
        {
            throw new Exception("диалог сохранения не должен вызываться для read-only");
        }), "SaveAsync(false) отклонён без диалога");
        var saveSchemeBlocked = false;
        try
        {
            using var payload = JsonDocument.Parse("{\"scheme\":" + File.ReadAllText(txScheme) + "}");
            service.SaveScheme(payload.RootElement);
        }
        catch (InvalidOperationException)
        {
            saveSchemeBlocked = true;
        }
        Require(saveSchemeBlocked, "SaveScheme перед сборкой отклонён исключением");
        service.DeleteProject(txScheme);
        Require(Directory.Exists(txDir), "DeleteProject не удалил канон");

        var blockedZip = Path.Combine(temp, "blocked.zip");
        var packBlocked = false;
        try
        {
            ProjectPackager.Pack(temp, txScheme, blockedZip);
        }
        catch (UnauthorizedAccessException)
        {
            packBlocked = true;
        }
        Require(packBlocked && !File.Exists(blockedZip), "ProjectPackager не создаёт ZIP канона");
        var mismatchZip = Path.Combine(temp, "blocked-mismatch.zip");
        var mismatchBlocked = false;
        try
        {
            // Даже если root относится к другому запуску, путь с Projects\USER-STANDART-Projects
            // распознаётся упаковщиком по самой схеме.
            ProjectPackager.Pack(root, txScheme, mismatchZip);
        }
        catch (UnauthorizedAccessException)
        {
            mismatchBlocked = true;
        }
        Require(mismatchBlocked && !File.Exists(mismatchZip), "ProjectPackager защищает канон при несовпавшем root");
        Require(txBytes.SequenceEqual(File.ReadAllBytes(txScheme)), "после отказов допустимые байты схемы не изменились");
        Require(Snapshot(library).SequenceEqual(canonBefore), "после отказов весь канон побайтно неизменен");
        Pass("SaveAsync/SaveScheme/SaveTitle/Delete/Pack защищают канон");

        service.CreateProject("Запрещённый владелец", SystemExamples.FolderName);
        Require(Snapshot(library).SequenceEqual(canonBefore), "нельзя создать проект с системным владельцем");
        service.CreateProject("Мой проект");
        Require(service.CurrentProjectPath is not null && !service.IsCurrentReadOnly, "новый проект после просмотра примера — обычный");
        Require(service.CurrentUser == "ElenaMe", "владелец нового проекта взят из UserProfile, а не из примера");
        Pass("системный id нельзя выбрать владельцем; профиль даёт ElenaMe");

        Require(UserProfile.LoadName(root) == "ElenaMe", "UserProfile.LoadName(root) возвращает ElenaMe");
        var txCopy = service.CopyExampleToUser(txScheme);
        Require(!string.IsNullOrWhiteSpace(txCopy) && File.Exists(txCopy), "CopyExampleToUser создал копию");
        var txCopyDir = Path.GetDirectoryName(txCopy!)!;
        var txOwner = Path.GetFileName(Path.GetDirectoryName(txCopyDir)!);
        Require(txOwner == "ElenaMe" && txCopyDir.StartsWith(Path.Combine(projects, "ElenaMe"),
            StringComparison.OrdinalIgnoreCase), "копия по умолчанию лежит в Projects\\ElenaMe");
        Require(!service.IsReadOnlyPath(txCopy) && service.IsCurrentReadOnly == false && service.CurrentProjectPath == txCopy,
            "копия стала обычным открытым проектом");
        Require(File.ReadAllText(service.ConfigPath).Trim() == txCopy, "копия запомнена как последний проект");
        var copiedNames = Directory.GetFileSystemEntries(txCopyDir).Select(Path.GetFileName).OrderBy(x => x).ToList();
        Require(copiedNames.SequenceEqual(new[] { "scheme.json", "settings.json" }),
            "копия содержит только scheme.json и settings.json, без истории и мусора");
        var txCopyCheck = FbdComposer.Check(File.ReadAllText(txCopy!), root, txCopyDir);
        Require(txCopyCheck.Ok, "Check копии CAN TX: " + txCopyCheck.Message);
        Pass("CopyExampleToUser → ElenaMe/can-transmitter-value-256, Check OK");

        Require(service.SaveTitle("Моя копия CAN"), "копию можно переименовать");
        var editedCopy = File.ReadAllText(txCopy!) + Environment.NewLine;
        Require(await service.SaveAsync(editedCopy, false, _ => Task.FromResult<string?>(null)), "копию можно сохранить на месте");
        Require(File.ReadAllText(txCopy!) == editedCopy, "изменение записано именно в копию");
        Require(Snapshot(library).SequenceEqual(canonBefore), "редактирование копии не изменило канон");
        Pass("пользовательская копия редактируется и сохраняется");

        var andCopy = service.CopyExampleToUser(andScheme, "User1");
        Require(!string.IsNullOrWhiteSpace(andCopy) && File.Exists(andCopy), "копия AND создана явному владельцу User1");
        var andCopyDir = Path.GetDirectoryName(andCopy!)!;
        Require(Path.GetFileName(Path.GetDirectoryName(andCopyDir)!) == "User1", "AND-копия лежит в Projects\\User1");
        var andCheck = FbdComposer.Check(File.ReadAllText(andCopy!), root, andCopyDir);
        Require(andCheck.Ok, "Check копии AND: " + andCheck.Message);
        Require(Snapshot(library).SequenceEqual(canonBefore), "AND-копия не изменила канон");
        Pass("CopyExampleToUser → User1/and-two-buttons-relay, Check OK");

        service.LoadProject(rxScheme);
        var rxBefore = File.ReadAllText(rxScheme);
        var rxEdited = rxBefore + Environment.NewLine;
        var pickerCalled = false;
        var savedAs = await service.SaveAsync(rxEdited, true, _ =>
        {
            pickerCalled = true;
            return Task.FromResult<string?>(Path.Combine(temp, "must-not-be-used.json"));
        });
        Require(savedAs && !pickerCalled, "Save As на примере = копия у пользователя без диалога");
        Require(service.CurrentProjectPath is not null && !service.IsCurrentReadOnly, "после Save As открыт обычный проект");
        Require(File.ReadAllText(service.CurrentProjectPath!) == rxEdited, "Save As сохранил переданную схему в копию");
        Require(File.ReadAllText(rxScheme) == rxBefore, "Save As не тронул канон RX");
        var rxPath = service.CurrentProjectPath!;
        Require(Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(rxPath)!)!) == "ElenaMe", "RX-копия у ElenaMe");
        Require(FbdComposer.Check(rxEdited, root, Path.GetDirectoryName(rxPath)!).Ok, "Check RX-копии после Save As");
        Pass("Save As на системном примере создаёт редактируемую копию");

        service.LoadProject(blinkScheme);
        service.DuplicateProject(blinkScheme);
        Require(service.CurrentProjectPath is not null && !service.IsCurrentReadOnly, "Duplicate системного примера создал обычную копию");
        Require(FbdComposer.Check(File.ReadAllText(service.CurrentProjectPath!), root, Path.GetDirectoryName(service.CurrentProjectPath!)!).Ok,
            "Check копии блика");
        Require(Directory.GetDirectories(library, "*", SearchOption.AllDirectories)
            .Count(dir => File.Exists(Path.Combine(dir, "scheme.json"))) == canonicalSchemeCount,
            "Duplicate не добавил схему в канон: проектов по-прежнему " + canonicalSchemeCount);
        Require(Snapshot(library).SequenceEqual(canonBefore), "Duplicate не изменил канон");
        Pass("Duplicate системного примера перенаправлен в пользовательскую копию");

        File.WriteAllText(service.ConfigPath, txScheme);
        service.LoadLastProject();
        Require(!service.IsCurrentReadOnly && service.CurrentProjectPath is not null, "LoadLastProject открыл пользовательский проект вместо примера");
        Require(File.ReadAllText(service.ConfigPath).Trim() != txScheme, "last-project.txt исправлен на пользовательский проект");
        File.Delete(service.ConfigPath);
        service.LoadLastProject();
        Require(!service.IsCurrentReadOnly && service.CurrentProjectPath is not null, "OpenNewestProject не выбрал пример из библиотеки");
        Pass("автооткрытие выбирает только пользовательские проекты");

        Require(Snapshot(library).SequenceEqual(canonBefore), "итоговый канон побайтно не изменён");
        Pass("канонические файлы не изменены ни одной операцией");
    }

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    private static T Prop<T>(object item, string name)
    {
        var property = item.GetType().GetProperty(name)
                       ?? throw new Exception("нет свойства " + name + " у " + item.GetType().Name);
        return (T)(property.GetValue(item) ?? throw new Exception("свойство " + name + " = null"));
    }

    private static void Require(bool condition, string name)
    {
        if (!condition)
        {
            throw new Exception(name);
        }
    }

    private static void Pass(string name)
    {
        _passed++;
        Console.WriteLine("PASS " + _passed.ToString("00") + ": " + name);
    }

    private static Dictionary<string, string> Snapshot(string dir) =>
        Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(path => Path.GetRelativePath(dir, path), path =>
                Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))), StringComparer.OrdinalIgnoreCase);

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
        }
        foreach (var dir in Directory.EnumerateDirectories(source))
        {
            CopyDirectory(dir, Path.Combine(target, Path.GetFileName(dir)));
        }
    }
}
