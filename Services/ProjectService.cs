/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Encodings.Web;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Работа с файлами проекта: последний проект, открыть, сохранить, сохранить как,
/// список проектов, создать/дублировать/удалить. Диалоги приходят снаружи
/// (делегаты), поэтому сервис не знает про окно и его StorageProvider.
/// </summary>
public sealed class ProjectService
{
    // Корень проектов — один на все сборки. Когда EXE запущен из publish/publish-debug,
    // проекты всё равно берутся из папки проекта, а не из копии рядом со сборкой:
    // иначе правки схемы и снимки расходятся между двумя папками.
    private readonly string _root;
    private readonly string _stateDir;

    /// <summary>Файлы проекта пишем с отступами: их читает человек.</summary>
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public ProjectService(string? root = null, string? projectsDir = null, string? stateDir = null)
    {
        _root = string.IsNullOrWhiteSpace(root) ? ResolveRoot() : Path.GetFullPath(root);
        _stateDir = string.IsNullOrWhiteSpace(stateDir) ? _root : Path.GetFullPath(stateDir);
        ProjectsDir = string.IsNullOrWhiteSpace(projectsDir)
            ? Path.Combine(_root, "Projects")
            : Path.GetFullPath(projectsDir);
        AtlasExamplesDir = SystemExamples.AtlasExamplesDir(ProjectsDir);
        SystemExamples.MigrateLegacy(ProjectsDir);
    }

    private static string ResolveRoot()
    {
        var baseDir = AppContext.BaseDirectory.TrimEnd('\\', '/');
        var name = Path.GetFileName(baseDir);
        if (name.Equals("publish-debug", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("publish", StringComparison.OrdinalIgnoreCase))
        {
            var parent = Directory.GetParent(baseDir)?.FullName;
            if (!string.IsNullOrEmpty(parent))
            {
                return parent;
            }
        }

        return baseDir;
    }

    /// <summary>Папка проектов рядом с программой.</summary>
    public string ProjectsDir { get; }

    /// <summary>Стандартные примеры Атласа рядом с FBD (null — Атлас ещё не установлен).</summary>
    public string? AtlasExamplesDir { get; }

    /// <summary>Путь принадлежит системной библиотеке примеров Атласа.</summary>
    public bool IsReadOnlyPath(string? path) => SystemExamples.IsSystemPath(ProjectsDir, path);

    /// <summary>Открытый сейчас пример Атласа редактировать и сохранять на месте нельзя.</summary>
    public bool IsCurrentReadOnly => IsReadOnlyPath(CurrentProjectPath);

    /// <summary>
    /// Пользователь — это головная папка проектов: Projects\&lt;Имя&gt;\&lt;проект&gt;.
    /// Проект любой глубины всегда лежит под папкой пользователя, поэтому имя
    /// пользователя читается с диска, а не из настроек окна.
    /// </summary>
    public string UserOf(string? projectPath)
    {
        if (string.IsNullOrWhiteSpace(projectPath))
        {
            return string.Empty;
        }

        var dir = Path.GetDirectoryName(projectPath);
        return string.IsNullOrWhiteSpace(dir) ? string.Empty : UserOfFolder(dir);
    }

    /// <summary>Головная папка пользователя для папки проекта (пусто — проект в корне).</summary>
    public string UserOfFolder(string folder)
    {
        try
        {
            if (IsReadOnlyPath(folder))
            {
                return string.Empty;
            }

            var rel = Path.GetRelativePath(ProjectsDir, folder);
            if (rel.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(rel))
            {
                return string.Empty;
            }

            var parts = rel.Split(
                new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= 2 ? parts[0] : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>Пользователь открытого проекта — для панели программы.</summary>
    public string CurrentUser => UserOf(CurrentProjectPath);

    /// <summary>Папка пользователя, которую «Новый проект» получит по умолчанию.</summary>
    public string SuggestedUserFolder
    {
        get
        {
            try
            {
                return NormalizeUser(string.Empty);
            }
            catch
            {
                return UserProfile.DefaultName;
            }
        }
    }

    /// <summary>Все папки пользователей в корне проектов, по алфавиту.</summary>
    public List<string> ListUsers()
    {
        try
        {
            Directory.CreateDirectory(ProjectsDir);
            return Directory.EnumerateDirectories(ProjectsDir)
                .Select(dir => Path.GetFileName(dir))
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Where(name => !SystemExamples.IsReservedName(name))
                .Select(name => name!)
                .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }
        catch (Exception ex)
        {
            SessionLog.System("папки пользователей: " + ex.Message);
            return new List<string>();
        }
    }

    /// <summary>Текущий файл схемы (абсолютный путь).</summary>
    public string? CurrentProjectPath { get; private set; }

    /// <summary>Куда писать, если проект ни разу не сохраняли.</summary>
    public string SchemePath => Path.Combine(_stateDir, "scheme.json");

    public string ConfigPath => Path.Combine(_stateDir, "last-project.txt");

    /// <summary>Схема, прочитанная при старте: отдаётся странице на её «ready».</summary>
    public string? StartupSchemeJson { get; private set; }

    private string _boardCacheKey = string.Empty;
    private string _boardCache = string.Empty;

    /// <summary>
    /// Плата проекта из открытой схемы (сырой id из scheme.json, например
    /// plc-siaplc-16mr-hmi). Это НЕ цель сборки: цель берётся из ProfileBook.
    /// Кэш по пути и времени правки файла, чтобы не читать схему на каждый размер окна.
    /// </summary>
    public string CurrentBoardId
    {
        get
        {
            var path = CurrentProjectPath;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return string.Empty;
            }

            var key = path + "@" + File.GetLastWriteTimeUtc(path).Ticks;
            if (key == _boardCacheKey)
            {
                return _boardCache;
            }

            _boardCache = ReadBoardId(path);
            _boardCacheKey = key;
            return _boardCache;
        }
    }

    private static string ReadBoardId(string path)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            return doc.RootElement.TryGetProperty("board", out var board) && board.ValueKind == JsonValueKind.String
                ? board.GetString() ?? string.Empty
                : string.Empty;
        }
        catch (Exception ex)
        {
            SessionLog.System("плата проекта не прочитана: " + ex.Message);
            return string.Empty;
        }
    }

    /// <summary>Загружена новая схема — её нужно отправить в редактор.</summary>
    public event Action<string>? SchemeReady;

    /// <summary>Ответы странице (те же сообщения, что слал старый MainWindow).</summary>
    public event Action<Dictionary<string, object?>>? Message;

    /// <summary>Изменился текущий проект (путь, имя).</summary>
    public event Action<string?>? ProjectChanged;

    // ── последний проект ───────────────────────────────────────────────────
    /// <summary>
    /// Открыть тот проект, с которым работали в прошлый раз. Нет записи или файл
    /// пропал — открывается самый свежий проект папки: программа всегда показывает
    /// работу человека, а не пустой холст.
    /// </summary>
    public void LoadLastProject()
    {
        try
        {
            if (!File.Exists(ConfigPath))
            {
                OpenNewestProject();
                return;
            }

            var path = File.ReadAllText(ConfigPath).Trim();
            if (path.Length == 0 || !File.Exists(path))
            {
                SessionLog.System("последний проект не найден: " + path);
                OpenNewestProject();
                return;
            }

            // Учебный пример нельзя закрепить как последний редактируемый проект:
            // после перезапуска человек должен вернуться к своей работе или чистому листу.
            if (IsReadOnlyPath(path))
            {
                SessionLog.System("последний проект указывает на системный пример — пропущен: " + path);
                OpenNewestProject();
                return;
            }

            CurrentProjectPath = path;
            StartupSchemeJson = File.ReadAllText(path);
            SessionLog.System("последний проект: " + path);
            ProjectChanged?.Invoke(path);
        }
        catch (Exception ex)
        {
            SessionLog.System("последний проект не прочитан: " + ex.Message);
            OpenNewestProject();
        }
    }

    /// <summary>Самый свежий по времени правки проект папки — запасной вход без записи.</summary>
    private bool OpenNewestProject()
    {
        try
        {
            if (!Directory.Exists(ProjectsDir))
            {
                return false;
            }

            string? newest = null;
            var newestTime = DateTime.MinValue;
            foreach (var file in Directory.EnumerateFiles(ProjectsDir, "scheme.json", SearchOption.AllDirectories))
            {
                if (IsReadOnlyPath(file))
                {
                    continue;
                }

                var time = File.GetLastWriteTimeUtc(file);
                if (time > newestTime)
                {
                    newest = file;
                    newestTime = time;
                }
            }

            if (newest is null)
            {
                return false;
            }

            CurrentProjectPath = newest;
            StartupSchemeJson = File.ReadAllText(newest);
            SessionLog.System("самый свежий проект: " + newest);

            // Запоминаем выбор: следующий запуск откроет то же самое без догадок.
            RememberProject(newest);
            return true;
        }
        catch (Exception ex)
        {
            SessionLog.System("свежий проект не открыт: " + ex.Message);
            return false;
        }
    }

    public void RememberProject(string path)
    {
        if (IsReadOnlyPath(path))
        {
            // Просмотр примера не меняет last-project.txt: его содержимое — только
            // пользовательские проекты. Текущий путь при этом нужен редактору.
            CurrentProjectPath = path;
            ProjectChanged?.Invoke(path);
            return;
        }

        try
        {
            File.WriteAllText(ConfigPath, path);
        }
        catch (Exception ex)
        {
            SessionLog.System("последний проект не сохранён: " + ex.Message);
        }

        CurrentProjectPath = path;
        ProjectChanged?.Invoke(path);
    }

    /// <summary>Имя проекта для плашки и статус-бара.</summary>
    public string CurrentProjectName
    {
        get
        {
            if (string.IsNullOrWhiteSpace(CurrentProjectPath))
            {
                return "проект не открыт";
            }

            var dir = Path.GetDirectoryName(CurrentProjectPath);
            var name = dir is null ? Path.GetFileNameWithoutExtension(CurrentProjectPath) : Path.GetFileName(dir);
            return string.IsNullOrWhiteSpace(name) ? "проект" : name;
        }
    }

    /// <summary>
    /// Подпись проекта для панели: имя папки и заголовок из settings.json.
    /// Если заголовок пуст или совпадает с именем — показываем один раз.
    /// Пример: «Industrial-Oven-SSR · печь полимеризации».
    /// </summary>
    public string CurrentProjectLabel
    {
        get
        {
            var name = CurrentProjectName;
            if (name == "проект не открыт")
            {
                return name;
            }

            // Заголовок из settings.json уже содержит имя проекта
            // («Industrial-Oven-SSR · печь полимеризации») — показываем его как есть.
            var title = CurrentProjectTitle();
            return string.IsNullOrWhiteSpace(title) ? name : title;
        }
    }

    /// <summary>Заголовок проекта из settings.json (пусто, если файла или поля нет).</summary>
    public string CurrentProjectTitle()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(CurrentProjectPath))
            {
                return string.Empty;
            }

            var dir = Path.GetDirectoryName(CurrentProjectPath);
            if (string.IsNullOrWhiteSpace(dir))
            {
                return string.Empty;
            }

            var settings = Path.Combine(dir, "settings.json");
            if (!File.Exists(settings))
            {
                return string.Empty;
            }

            if (JsonNode.Parse(File.ReadAllText(settings)) is JsonObject node)
            {
                return node["title"]?.GetValue<string>() ?? string.Empty;
            }
        }
        catch (Exception ex)
        {
            Log.Write("заголовок проекта: " + ex.Message);
        }

        return string.Empty;
    }

    /// <summary>
    /// Записать новое имя проекта в settings.json. Меняется только заголовок:
    /// папка проекта, схема, панель и путь последнего проекта остаются на месте —
    /// иначе поехали бы снимки, панель устройства и каталог сайта.
    /// </summary>
    public bool SaveTitle(string title)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(CurrentProjectPath) || string.IsNullOrWhiteSpace(title))
            {
                return false;
            }

            if (IsReadOnlyPath(CurrentProjectPath))
            {
                Error(SystemExamples.ReadOnlyMessage);
                return false;
            }

            var dir = Path.GetDirectoryName(CurrentProjectPath);
            if (string.IsNullOrWhiteSpace(dir))
            {
                return false;
            }

            var settings = Path.Combine(dir, "settings.json");
            JsonObject node;
            if (File.Exists(settings) && JsonNode.Parse(File.ReadAllText(settings)) is JsonObject existing)
            {
                node = existing;
            }
            else
            {
                node = new JsonObject
                {
                    ["format"] = "siaplc/fbd-mini/settings/1",
                    ["project"] = Path.GetFileName(dir)
                };
            }

            node["title"] = title.Trim();
            File.WriteAllText(settings, node.ToJsonString(JsonOptions), new System.Text.UTF8Encoding(false));
            return true;
        }
        catch (Exception ex)
        {
            Log.Write("переименование проекта: " + ex.Message);
            return false;
        }
    }
    // ── открыть / сохранить ────────────────────────────────────────────────
    /// <summary>Открыть проект диалогом; pickOpen возвращает выбранный путь.</summary>
    public async Task OpenProjectAsync(Func<Task<string?>> pickOpen)
    {
        try
        {
            var path = await pickOpen();
            if (!string.IsNullOrWhiteSpace(path))
            {
                LoadProject(path);
            }
        }
        catch (Exception ex)
        {
            Error("Открытие: " + ex.Message);
        }
    }

    public void LoadProject(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                Error("Проект не найден: " + path);
                return;
            }

            var json = File.ReadAllText(path);
            RememberProject(path);
            StartupSchemeJson = null;
            NotifyScheme(json);
            Message?.Invoke(new Dictionary<string, object?>
            {
                ["type"] = "project",
                ["path"] = path,
                ["readOnly"] = IsReadOnlyPath(path)
            });
        }
        catch (Exception ex)
        {
            Error("Открытие: " + ex.Message);
        }
    }

    /// <summary>Сохранить схему (saveAs — спросить путь диалогом).</summary>
    /// <summary>
    /// Сохранить схему. Возвращает true только если файл реально записан:
    /// отказ от выбора пути, ошибка записи или исключение — false (окно не должно
    /// закрываться и проект не должен переключаться).
    /// </summary>
    public async Task<bool> SaveAsync(string schemeJson, bool saveAs, Func<string, Task<string?>> pickSave)
    {
        try
        {
            var path = CurrentProjectPath;

            // Канон не перезаписываем даже присланной из редактора схемой.
            // Обычное сохранение — отказ; «Сохранить как» создаёт пользовательскую
            // копию с уже сделанными в памяти правками и дальше работает с ней.
            if (IsReadOnlyPath(path))
            {
                if (!saveAs)
                {
                    Error(SystemExamples.ReadOnlyMessage);
                    return false;
                }

                return !string.IsNullOrWhiteSpace(CopyExampleToUser(path!, null, schemeJson));
            }

            if (saveAs || string.IsNullOrWhiteSpace(path))
            {
                path = await pickSave(string.IsNullOrWhiteSpace(path) ? "project.json" : Path.GetFileName(path));
            }

            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            File.WriteAllText(path, schemeJson);
            RememberProject(path);
            Message?.Invoke(new Dictionary<string, object?>
            {
                ["type"] = "saved",
                ["path"] = path
            });
            Message?.Invoke(new Dictionary<string, object?>
            {
                ["type"] = "project",
                ["path"] = path,
                ["readOnly"] = IsReadOnlyPath(path)
            });
            SessionLog.System("схема сохранена: " + path);
            return true;
        }
        catch (Exception ex)
        {
            Error("Сохранение: " + ex.Message);
            return false;
        }
    }

    /// <summary>Синхронное сохранение — для сборки.</summary>
    public string SaveScheme(JsonElement document)
    {
        var scheme = document.TryGetProperty("scheme", out var element) ? element.GetRawText() : "{}";
        var path = CurrentProjectPath ?? SchemePath;
        if (IsReadOnlyPath(path))
        {
            throw new InvalidOperationException(SystemExamples.ReadOnlyMessage);
        }

        File.WriteAllText(path, scheme);
        RememberProject(path);
        SessionLog.System("схема сохранена: " + path);
        return path;
    }

    /// <summary>
    /// Создать принадлежащий пользователю проект из системного примера Атласа.
    /// Без <paramref name="owner"/> владелец берётся из UserProfile (не из открытого
    /// примера). Копируются только исходники верхнего уровня папки project:
    /// схема, настройки, панель, программы и настройки устройства. Медиа, снимки,
    /// журналы и сборки остаются в библиотеке и в копию не попадают.
    /// Возвращает путь scheme.json копии; она уже открыта как обычный проект.
    /// </summary>
    public string? CopyExampleToUser(string sourceSchemePath, string? owner = null, string? editedSchemeJson = null)
    {
        string? created = null;
        try
        {
            if (string.IsNullOrWhiteSpace(sourceSchemePath) || !File.Exists(sourceSchemePath))
            {
                throw new InvalidOperationException("Исходный пример не найден.");
            }

            var sourceScheme = Path.GetFullPath(sourceSchemePath);
            if (!IsReadOnlyPath(sourceScheme))
            {
                throw new InvalidOperationException("Это не системный пример библиотеки Атласа.");
            }

            var sourceDir = Path.GetDirectoryName(sourceScheme)
                            ?? throw new InvalidOperationException("Не найдена папка примера.");
            var slug = Path.GetFileName(Path.GetDirectoryName(sourceDir))
                           ?? throw new InvalidOperationException("Не найдено имя примера.");
            if (string.IsNullOrWhiteSpace(slug))
            {
                throw new InvalidOperationException("Пустое имя примера.");
            }

            var ownerName = ResolveCopyOwner(owner);
            var ownerDir = Path.Combine(ProjectsDir, ownerName);
            if (!Directory.Exists(ownerDir))
            {
                throw new InvalidOperationException("Папка пользователя не найдена: " + ownerName);
            }

            var destination = UniqueFolder(slug, ownerDir);
            Directory.CreateDirectory(destination);
            created = destination;

            var allowed = new[]
            {
                "scheme.json", "settings.json", "panel.json", "programs.json", "device-settings.json"
            };
            foreach (var name in allowed)
            {
                var source = Path.Combine(sourceDir, name);
                if (File.Exists(source))
                {
                    File.Copy(source, Path.Combine(destination, name), overwrite: false);
                }
            }

            var copiedScheme = Path.Combine(destination, "scheme.json");
            if (!File.Exists(copiedScheme))
            {
                throw new InvalidOperationException("В примере нет scheme.json.");
            }

            if (editedSchemeJson is not null)
            {
                File.WriteAllText(copiedScheme, editedSchemeJson, new System.Text.UTF8Encoding(false));
            }

            created = null;
            LoadProject(copiedScheme);
            return copiedScheme;
        }
        catch (Exception ex)
        {
            if (created is not null)
            {
                try
                {
                    Directory.Delete(created, recursive: true);
                }
                catch
                {
                    // Уборка не должна скрыть исходную ошибку копирования.
                }
            }

            Error("Создание копии примера: " + ex.Message);
            return null;
        }
    }

    private string ResolveCopyOwner(string? requested)
    {
        var raw = (requested ?? string.Empty).Trim();
        if (raw.Length == 0)
        {
            raw = UserProfile.LoadName(_root);
        }

        if (raw.Length == 0)
        {
            throw new InvalidOperationException("Не удалось определить пользователя для копии.");
        }

        var safe = Sanitize(raw).Trim().TrimEnd('.', ' ');
        if (!safe.Equals(raw, StringComparison.OrdinalIgnoreCase)
            || safe is "." or ".."
            || SystemExamples.IsReservedName(safe)
            || !Directory.Exists(Path.Combine(ProjectsDir, safe)))
        {
            throw new InvalidOperationException("Владелец копии не найден среди пользователей: " + raw);
        }

        return safe;
    }

    /// <summary>Схема текущего проекта для страницы редактора.</summary>
    public string CurrentSchemeJson()
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(CurrentProjectPath) && File.Exists(CurrentProjectPath))
            {
                return File.ReadAllText(CurrentProjectPath);
            }

            if (File.Exists(SchemePath))
            {
                return File.ReadAllText(SchemePath);
            }
        }
        catch (Exception ex)
        {
            SessionLog.System("схема не прочитана: " + ex.Message);
        }

        return "{\"format\":\"siaplc/fbd-mini/1\",\"board\":\"esp32-s3-devkitc-1\",\"blocks\":[],\"wires\":[]}";
    }

    /// <summary>Отдать странице схему и сообщить счётчики окну.</summary>
    public void NotifyScheme(string json)
    {
        SchemeReady?.Invoke(json);
    }

    // ── список проектов ────────────────────────────────────────────────────
    /// <summary>
    /// Каталог проектов для формы: имя, заголовок из settings.json, описание,
    /// плата, компоненты, счётчики и <b>preview</b> — позиции блоков для миниатюры.
    /// Миниатюру рисует страница редактора (renderProjects), поэтому preview обязателен:
    /// без него карточка показывает «Нет блоков», даже когда схема не пустая.
    /// </summary>
    public List<object> ListProjects() => ListProjectsCore(ProjectsDir, ProjectsDir, false);

    /// <summary>Стандартные примеры Атласа для режима «Атлас» в диспетчере проектов.</summary>
    public List<object> ListAtlasProjects() =>
        AtlasExamplesDir is null ? new List<object>() : ListProjectsCore(AtlasExamplesDir, AtlasExamplesDir, true);

    private List<object> ListProjectsCore(string scanRoot, string relRoot, bool atlas)
    {
        var passportNames = LoadPassportNames();
        var result = new List<(string SortName, object Item)>();
        try
        {
            if (!atlas)
            {
                Directory.CreateDirectory(ProjectsDir);
            }
            var scanOptions = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
            };
            foreach (var dir in Directory.EnumerateDirectories(scanRoot, "*", scanOptions))
            {
                var scheme = Path.Combine(dir, "scheme.json");
                if (!File.Exists(scheme))
                {
                    continue;
                }

                var isSystemExample = atlas || IsReadOnlyPath(scheme);
                var exampleSlug = isSystemExample ? SystemExamples.ExampleSlugForProject(ProjectsDir, dir) : null;
                var name = exampleSlug ?? Path.GetFileName(dir);
                var title = name;
                var board = string.Empty;
                var description = string.Empty;
                var settingsDescription = string.Empty;
                var components = new List<string>();
                var preview = new List<object>();
                var previewPoints = new Dictionary<string, (double X, double Y)>(StringComparer.Ordinal);
                var wireLinks = new List<object>();
                var sensorNames = new List<string>();
                var hasSim = false;
                var blocks = 0;
                var wires = 0;
                var programs = 0;
                var status = "draft";
                var updated = File.GetLastWriteTime(scheme);

                try
                {
                    if (JsonNode.Parse(File.ReadAllText(scheme)) is JsonObject node)
                    {
                        board = node["board"]?.GetValue<string>() ?? string.Empty;
                        if (node["blocks"] is JsonArray blockArray)
                        {
                            blocks = blockArray.Count;
                            foreach (var block in blockArray.OfType<JsonObject>())
                            {
                                var passportId = block["passport"]?.GetValue<string>() ?? string.Empty;
                                // Виджет панели — тоже блок-карточка: в списке компонентов
                                // показывает имя виджета, а не служебный passport.
                                var component = passportNames.TryGetValue(passportId, out var passportName)
                                    ? passportName
                                    : passportId == "ui.widget"
                                        ? WidgetTitle(block)
                                        : passportId == "ui.note" ? "Заметка" : passportId;

                                if (component.Length > 0 && !components.Contains(component))
                                {
                                    components.Add(component);
                                }

                                if (passportId.StartsWith("sensor.", StringComparison.OrdinalIgnoreCase))
                                {
                                    hasSim = true;
                                    if (component.Length > 0 && !sensorNames.Contains(component))
                                    {
                                        sensorNames.Add(component);
                                    }
                                }
                                else if (passportId == "logic.sim_thermal")
                                {
                                    hasSim = true;
                                }

                                if (passportId == "ui.note" && description.Length == 0)
                                {
                                    description = block["params"]?["text"]?.GetValue<string>() ?? string.Empty;
                                }

                                var blockId = block["id"]?.GetValue<string>() ?? string.Empty;
                                var blockX = block["x"]?.GetValue<double>() ?? 0;
                                var blockY = block["y"]?.GetValue<double>() ?? 0;
                                if (blockId.Length > 0)
                                {
                                    previewPoints[blockId] = (blockX, blockY);
                                }

                                preview.Add(new
                                {
                                    id = blockId,
                                    x = blockX,
                                    y = blockY,
                                    label = component
                                });
                            }
                        }

                        if (node["wires"] is JsonArray wireArray)
                        {
                            wires = wireArray.Count;
                            foreach (var wire in wireArray.OfType<JsonObject>())
                            {
                                var from = wire["from"]?.GetValue<string>() ?? string.Empty;
                                var to = wire["to"]?.GetValue<string>() ?? string.Empty;
                                var fromId = from.Split('.')[0];
                                var toId = to.Split('.')[0];
                                if (fromId.Length > 0 && toId.Length > 0
                                    && previewPoints.TryGetValue(fromId, out var start)
                                    && previewPoints.TryGetValue(toId, out var end))
                                {
                                    // Миниатюре нужны только концы провода: точные порты
                                    // не читаются, линия идёт от карточки к карточке.
                                    wireLinks.Add(new
                                    {
                                        from = fromId,
                                        to = toId,
                                        x1 = start.X + 105,
                                        y1 = start.Y + 36,
                                        x2 = end.X + 105,
                                        y2 = end.Y + 36
                                    });
                                }
                            }
                        }

                        status = blocks > 0 ? "ready" : "draft";
                    }
                }
                catch (Exception ex)
                {
                    SessionLog.System("проект не разобран: " + scheme + " — " + ex.Message);
                    status = "draft";
                }

                try
                {
                    var settings = Path.Combine(dir, "settings.json");
                    if (File.Exists(settings) && JsonNode.Parse(File.ReadAllText(settings)) is JsonObject node)
                    {
                        title = node["title"]?.GetValue<string>() is { Length: > 0 } configured ? configured : title;
                        settingsDescription = node["description"]?.GetValue<string>() ?? string.Empty;
                        // Явное описание из settings.json — главное для карточки проекта.
                        // Текст заметки ui.note остаётся запасным вариантом для старых проектов.
                        if (!atlas && settingsDescription.Length > 0)
                        {
                            description = settingsDescription;
                        }
                        else if (!atlas && description.Length == 0)
                        {
                            description = settingsDescription;
                        }

                        updated = MaxTime(updated, File.GetLastWriteTime(settings));
                    }
                }
                catch (Exception ex)
                {
                    Log.Write("settings.json " + dir + ": " + ex.Message);
                }

                if (atlas)
                {
                    try
                    {
                        var examplePath = Path.Combine(Path.GetDirectoryName(dir) ?? string.Empty, "example.json");
                        if (File.Exists(examplePath)
                            && JsonNode.Parse(File.ReadAllText(examplePath)) is JsonObject example)
                        {
                            var exampleTitle = example["title"]?["ru"]?.GetValue<string>();
                            if (!string.IsNullOrWhiteSpace(exampleTitle))
                            {
                                title = exampleTitle;
                            }
                            var exampleSummary = example["summary"]?["ru"]?.GetValue<string>();
                            if (!string.IsNullOrWhiteSpace(exampleSummary))
                            {
                                description = exampleSummary;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Write("example.json " + dir + ": " + ex.Message);
                    }
                }

                try
                {
                    var programsPath = Path.Combine(dir, "programs.json");
                    if (File.Exists(programsPath))
                    {
                        if (JsonNode.Parse(File.ReadAllText(programsPath)) is JsonObject node && node["programs"] is JsonArray list)
                        {
                            programs = list.Count;
                        }

                        updated = MaxTime(updated, File.GetLastWriteTime(programsPath));
                    }
                }
                catch (Exception ex)
                {
                    Log.Write("programs.json " + dir + ": " + ex.Message);
                }

                var boardLabel = BoardLabel(board);
                var target = TargetFor(board);

                if (description.Length == 0)
                {
                    // В карточке проекта честно два разных факта: что изображает схема
                    // и под что она собирается.
                    description = "Проект SiaPLC-FBD-Mini · плата проекта " + boardLabel +
                                  (target is not null ? " · сборка " + target.Name : " · цель сборки не найдена");
                }

                var panel = PanelSummary(dir);
                var panelUpdated = Path.Combine(dir, "panel.json");
                if (File.Exists(panelUpdated))
                {
                    updated = MaxTime(updated, File.GetLastWriteTime(panelUpdated));
                }

                var files = DescribeFiles(dir);
                var relPath = Path.GetRelativePath(relRoot, dir).Replace('\\', '/');
                var folderPath = Path.GetDirectoryName(relPath)?.Replace('\\', '/') ?? string.Empty;
                var depth = folderPath.Length == 0 ? 0 : folderPath.Split('/').Length;
                // Головная папка — пользователь: Projects\<Имя>\<проект>.
                // Системная библиотека Атласа пользователем не является.
                var user = !isSystemExample && relPath.Contains('/') ? relPath.Split('/')[0] : string.Empty;

                result.Add((name, new
                {
                    name,
                    title,
                    path = scheme,
                    folder = name,
                    dir,
                    relPath,
                    folderPath,
                    depth,
                    user,
                    userLabel = atlas ? "Стандартные примеры Атласа" : isSystemExample ? "Учебные примеры Атласа" : user.Length > 0 ? user : "без пользователя",
                    systemExample = isSystemExample,
                    readOnly = isSystemExample,
                    atlasExample = atlas,
                    source = atlas ? "atlas" : "fbd",
                    displayPath = atlas ? "Атлас · Стандартные примеры · " + name : scheme,
                    board = boardLabel,
                    boardRaw = board,
                    target = target?.Name ?? string.Empty,
                    targetId = target?.Id ?? string.Empty,
                    targetMcu = target?.Mcu ?? string.Empty,
                    targetBoard = target?.Board ?? string.Empty,
                    description = Truncate(description, 260),
                    settingsDescription = Truncate(settingsDescription, 4000),
                    components = components.Take(12).ToArray(),
                    blocks,
                    wires,
                    programs,
                    updated = updated.ToString("dd.MM.yyyy HH:mm"),
                    status,
                    statusLabel = status == "ready" ? "Готов к открытию" : "Черновик",
                    preview = preview.Take(40).ToArray(),
                    wireLinks = wireLinks.Take(40).ToArray(),
                    panel,
                    hasPanel = panel is not null,
                    files = files.Files,
                    folders = files.Folders,
                    filesCount = files.Count,
                    sizeTotal = files.Total,
                    sensors = sensorNames.Take(12).ToArray(),
                    hasSim,
                    shotFbd = ShotInfo(dir, ShotFbdFolder),
                    shotHmi = ShotInfo(dir, ShotHmiFolder),
                    hasWeb = components.Any(item => item.Contains("Веб", StringComparison.OrdinalIgnoreCase))
                }));
            }
        }
        catch (Exception ex)
        {
            Log.Write("список проектов: " + ex.Message);
        }

        Log.Write("каталог: проектов " + result.Count + (atlas ? " (Атлас)" : string.Empty));
        return result
            .OrderBy(item => item.SortName, StringComparer.CurrentCultureIgnoreCase)
            .Select(item => item.Item)
            .ToList();
    }

    /// <summary>Папка со снимком холста FBD внутри проекта — для карточки в диспетчере.</summary>
    public const string ShotFbdFolder = ShotStore.FbdFolderName;

    /// <summary>Папка со снимком панели оператора внутри проекта.</summary>
    public const string ShotHmiFolder = ShotStore.HmiFolderName;

    /// <summary>
    /// Снимок проекта для карточки: имя файла и время. В папке может лежать несколько
    /// кадров — показываем самый свежий, человеку важен актуальный вид, а не история.
    /// </summary>
    private static object? ShotInfo(string dir, string folderName)
    {
        var file = ShotFile(dir, folderName);
        if (file is null)
        {
            return null;
        }

        try
        {
            var info = new FileInfo(file);
            return new
            {
                name = info.Name,
                size = info.Length,
                updated = info.LastWriteTime.ToString("dd.MM.yyyy HH:mm")
            };
        }
        catch (Exception ex)
        {
            Log.Write("снимок проекта: " + ex.Message);
            return null;
        }
    }

    /// <summary>Путь к самому свежему снимку в папке проекта (null — папки или файла нет).</summary>
    public static string? ShotFile(string dir, string folderName)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(dir))
            {
                return null;
            }

            var folder = Path.Combine(dir, folderName);
            if (!Directory.Exists(folder))
            {
                return null;
            }

            return Directory.EnumerateFiles(folder)
                .Where(IsImageFile)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
        }
        catch (Exception ex)
        {
            Log.Write("папка снимков " + folderName + ": " + ex.Message);
            return null;
        }
    }

    /// <summary>Картинка ли это: карточка показывает только изображения, прочее — не снимок.</summary>
    private static bool IsImageFile(string path)
    {
        var ext = Path.GetExtension(path);
        return ext.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
               ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
               ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
               ext.Equals(".webp", StringComparison.OrdinalIgnoreCase) ||
               ext.Equals(".gif", StringComparison.OrdinalIgnoreCase) ||
               ext.Equals(".bmp", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Имена паспортов по id — подписи блоков на миниатюре проекта.</summary>
    private Dictionary<string, string> LoadPassportNames()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var file in UserStandart.PassportFiles(AppContext.BaseDirectory))
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(file));
                    var id = doc.RootElement.TryGetProperty("id", out var idNode) ? idNode.GetString() : null;
                    var name = doc.RootElement.TryGetProperty("name", out var nameNode) ? nameNode.GetString() : null;
                    if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(name))
                    {
                        result[id] = name;
                    }
                }
                catch
                {
                    // битый паспорт не ломает каталог
                }
            }
        }
        catch (Exception ex)
        {
            Log.Write("имена паспортов: " + ex.Message);
        }

        return result;
    }

    /// <summary>
    /// Название платы проекта — из реестра Standards\Boards. Это то, что схема
    /// изображает; цель сборки узнаётся отдельно (см. TargetFor).
    /// </summary>
    private string BoardLabel(string board) => ProfileBook.For(_root).BoardLabel(board);

    /// <summary>Цель сборки для платы проекта: ESP32-S3 и параметры PlatformIO.</summary>
    private TargetProfile? TargetFor(string board) => ProfileBook.For(_root).TargetForBoard(board);

    private static DateTime MaxTime(DateTime left, DateTime right) => left > right ? left : right;

    private static string Truncate(string value, int limit) =>
        value.Length <= limit ? value : value[..(limit - 1)].TrimEnd() + "…";
    // ── создать / дублировать / удалить ────────────────────────────────────
    /// <summary>
    /// Новый проект. Пользователь — головная папка: не указан явно, берём
    /// пользователя открытого проекта, иначе папку по умолчанию.
    /// </summary>
    public string? CreateProject(string requestedName, string requestedUser = "", string requestedDescription = "")
    {
        try
        {
            var name = string.IsNullOrWhiteSpace(requestedName)
                ? "Проект " + DateTime.Now.ToString("HH:mm")
                : requestedName.Trim();
            var user = NormalizeUser(requestedUser);
            var parent = Path.Combine(ProjectsDir, user);
            Directory.CreateDirectory(parent);
            var folder = UniqueFolder(name, parent);
            Directory.CreateDirectory(folder);
            var scheme = Path.Combine(folder, "scheme.json");
            File.WriteAllText(scheme, EmptyScheme());
            var settings = new JsonObject
            {
                ["format"] = "siaplc/fbd-mini/settings/1",
                ["project"] = Path.GetFileName(folder),
                ["title"] = Path.GetFileName(folder),
                ["description"] = (requestedDescription ?? string.Empty).Trim()
            };
            File.WriteAllText(Path.Combine(folder, "settings.json"),
                settings.ToJsonString(JsonOptions), new System.Text.UTF8Encoding(false));
            LoadProject(scheme);
            return scheme;
        }
        catch (Exception ex)
        {
            Error("Новый проект: " + ex.Message);
            return null;
        }
    }

    /// <summary>
    /// Редактировать папку проекта: пользователь, имя папки и описание.
    /// При смене пользователя или имени папка переносится/переименовывается
    /// вместе со всем содержимым; открытый проект получает новый путь.
    /// </summary>
    public string? EditProject(string path, string requestedName, string requestedUser, string requestedDescription)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                Error("Проект не найден: " + path);
                return null;
            }

            var source = Path.GetFullPath(path);
            if (IsReadOnlyPath(source))
            {
                Error(SystemExamples.ReadOnlyMessage);
                return null;
            }

            var sourceDir = Path.GetDirectoryName(source);
            if (string.IsNullOrWhiteSpace(sourceDir) || !Directory.Exists(sourceDir))
            {
                Error("Не найдена папка проекта.");
                return null;
            }

            var oldFolder = Path.GetFileName(sourceDir);
            var newFolder = Sanitize((requestedName ?? string.Empty).Trim()).TrimEnd('.', ' ');
            if (newFolder is "." or ".." || newFolder.Length == 0)
            {
                Error("Имя папки проекта не может быть пустым.");
                return null;
            }

            var oldUser = UserOf(source);
            var newUser = NormalizeUser(requestedUser);
            var userChanged = !string.Equals(newUser, oldUser, StringComparison.OrdinalIgnoreCase);
            var folderChanged = !string.Equals(newFolder, oldFolder, StringComparison.OrdinalIgnoreCase);
            var targetDir = sourceDir;
            if (userChanged || folderChanged)
            {
                var targetParent = userChanged
                    ? Path.Combine(ProjectsDir, newUser)
                    : Path.GetDirectoryName(sourceDir) ?? ProjectsDir;
                targetDir = Path.Combine(targetParent, newFolder);
                var targetFull = Path.GetFullPath(targetDir);
                var sameExact = string.Equals(targetFull, sourceDir, StringComparison.Ordinal);
                var sameIgnoreCase = string.Equals(targetFull, sourceDir, StringComparison.OrdinalIgnoreCase);
                Directory.CreateDirectory(targetParent);
                if (!sameIgnoreCase && Directory.Exists(targetDir))
                {
                    Error("Папка уже существует: " + targetDir);
                    return null;
                }

                if (!sameExact)
                {
                    if (sameIgnoreCase)
                    {
                        var temporary = Path.Combine(targetParent, ".fbd-rename-" + Guid.NewGuid().ToString("N"));
                        Directory.Move(sourceDir, temporary);
                        Directory.Move(temporary, targetDir);
                    }
                    else
                    {
                        Directory.Move(sourceDir, targetDir);
                    }
                }
            }

            var settingsPath = Path.Combine(targetDir, "settings.json");
            JsonObject node;
            if (File.Exists(settingsPath) && JsonNode.Parse(File.ReadAllText(settingsPath)) is JsonObject existing)
            {
                node = existing;
            }
            else
            {
                node = new JsonObject { ["format"] = "siaplc/fbd-mini/settings/1" };
            }

            if (!node.ContainsKey("format"))
            {
                node["format"] = "siaplc/fbd-mini/settings/1";
            }
            var oldTitle = node["title"]?.GetValue<string>() ?? string.Empty;
            if (oldTitle.Length == 0 || string.Equals(oldTitle, oldFolder, StringComparison.OrdinalIgnoreCase))
            {
                node["title"] = newFolder;
            }
            node["project"] = newFolder;
            node["description"] = (requestedDescription ?? string.Empty).Trim();
            File.WriteAllText(settingsPath, node.ToJsonString(JsonOptions), new System.Text.UTF8Encoding(false));

            var newScheme = Path.Combine(targetDir, "scheme.json");
            if (!string.IsNullOrWhiteSpace(CurrentProjectPath)
                && string.Equals(Path.GetFullPath(CurrentProjectPath), source, StringComparison.OrdinalIgnoreCase))
            {
                RememberProject(newScheme);
            }

            return newScheme;
        }
        catch (Exception ex)
        {
            Error("Редактирование проекта: " + ex.Message);
            return null;
        }
    }

    public void DuplicateProject(string sourcePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
            {
                Error("Проект не найден: " + sourcePath);
                return;
            }

            if (IsReadOnlyPath(sourcePath))
            {
                // «Дублировать» системного примера — это всегда пользовательская копия,
                // а не новая папка внутри канона.
                CopyExampleToUser(sourcePath);
                return;
            }

            var sourceDir = Path.GetDirectoryName(sourcePath)!;
            // Копия живёт рядом с оригиналом: в той же папке пользователя.
            var parent = Path.GetDirectoryName(sourceDir) ?? ProjectsDir;
            var folder = UniqueFolder(Path.GetFileName(sourceDir) + " — копия", parent);
            Directory.CreateDirectory(folder);
            foreach (var file in Directory.EnumerateFiles(sourceDir))
            {
                File.Copy(file, Path.Combine(folder, Path.GetFileName(file)), true);
            }

            LoadProject(Path.Combine(folder, "scheme.json"));
        }
        catch (Exception ex)
        {
            Error("Дублирование: " + ex.Message);
        }
    }

    public void DeleteProject(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return;
            }

            if (IsReadOnlyPath(path))
            {
                Error(SystemExamples.ReadOnlyMessage);
                return;
            }

            var dir = Path.GetDirectoryName(path);
            var wasCurrent = !string.IsNullOrWhiteSpace(CurrentProjectPath)
                             && !string.IsNullOrWhiteSpace(dir)
                             && CurrentProjectPath.StartsWith(
                                 dir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            if (dir is not null && Directory.Exists(dir))
            {
                Directory.Delete(dir, true);
            }

            // Удалили открытый проект — редактор не должен остаться с путём в пустоту:
            // открываем первый оставшийся проект, а если их нет — чистый лист.
            if (wasCurrent)
            {
                try
                {
                    // Ищем следующий проект по всем папкам пользователей: папка
                    // пользователя сама проектом не является, scheme.json в ней нет.
                    var next = Directory.EnumerateFiles(ProjectsDir, "scheme.json", SearchOption.AllDirectories)
                        .Where(file => !IsReadOnlyPath(file))
                        .FirstOrDefault();
                    if (next is not null)
                    {
                        LoadProject(next);
                        return;
                    }

                    CurrentProjectPath = null;
                    if (File.Exists(ConfigPath))
                    {
                        File.Delete(ConfigPath);
                    }

                    NotifyScheme("{\"format\":\"siaplc/fbd-mini/1\",\"board\":\"esp32-s3-devkitc-1\",\"blocks\":[],\"wires\":[]}");
                    Message?.Invoke(new Dictionary<string, object?>
                    {
                        ["type"] = "project",
                        ["path"] = string.Empty,
                        ["readOnly"] = false
                    });
                }
                catch (Exception ex)
                {
                    SessionLog.System("проект после удаления не открыт: " + ex.Message);
                }
            }

            Message?.Invoke(new Dictionary<string, object?>
            {
                ["type"] = "projects",
                ["projects"] = ListProjects()
            });
        }
        catch (Exception ex)
        {
            Error("Удаление: " + ex.Message);
        }
    }

    // ── панель и файлы для диспетчера проектов ─────────────────────────────
    private readonly Dictionary<string, string> _widgetTitles = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Панель проекта для миниатюры: имя, страницы и виджеты по планшетной
    /// раскладке. Нет panel.json — null, диспетчер честно покажет «панели нет».
    /// </summary>
    private object? PanelSummary(string dir)
    {
        var path = Path.Combine(dir, "panel.json");
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            if (JsonNode.Parse(File.ReadAllText(path)) is not JsonObject panel)
            {
                return null;
            }

            var widgets = new List<object>();
            var pages = 0;
            if (panel["pageOrder"] is JsonArray order)
            {
                pages = order.Count;
            }

            void Collect(JsonArray? source)
            {
                if (source is null)
                {
                    return;
                }

                foreach (var widget in source.OfType<JsonObject>())
                {
                    var type = widget["type"]?.GetValue<string>() ?? string.Empty;
                    var props = widget["props"] as JsonObject;
                    var layout = (widget["layout"]?["tablet"] as JsonObject)
                                 ?? (widget["layout"]?["phone"] as JsonObject);
                    var label = props?["title"]?.GetValue<string>()
                                ?? props?["label"]?.GetValue<string>()
                                ?? WidgetTypeTitle(type);
                    if (string.IsNullOrWhiteSpace(label))
                    {
                        label = type;
                    }

                    widgets.Add(new
                    {
                        type,
                        label = Truncate(label.Trim(), 28),
                        key = props?["bind"]?.GetValue<string>()
                              ?? props?["targetKey"]?.GetValue<string>()
                              ?? string.Empty,
                        x = layout?["x"]?.GetValue<double>() ?? 0,
                        y = layout?["y"]?.GetValue<double>() ?? 0,
                        w = layout?["w"]?.GetValue<double>() ?? 240,
                        h = layout?["h"]?.GetValue<double>() ?? 80
                    });
                }
            }

            if (panel["pages"] is JsonObject pagesObj && panel["pageOrder"] is JsonArray pageOrder)
            {
                foreach (var pageNode in pageOrder)
                {
                    var pageId = pageNode?.GetValue<string>() ?? string.Empty;
                    if (pageId.Length > 0 && pagesObj[pageId] is JsonObject page)
                    {
                        Collect(page["widgets"] as JsonArray);
                    }
                }
            }

            Collect(panel["sharedWidgets"] as JsonArray);

            return new
            {
                name = panel["name"]?.GetValue<string>() ?? string.Empty,
                pages,
                widgets = widgets.Take(60).ToArray(),
                widgetsTotal = widgets.Count,
                updated = File.GetLastWriteTime(path).ToString("dd.MM.yyyy HH:mm")
            };
        }
        catch (Exception ex)
        {
            Log.Write("panel.json " + dir + ": " + ex.Message);
            return null;
        }
    }

    /// <summary>
    /// Сводка файлов проекта для правой панели диспетчера: верхние файлы с размером
    /// и подпапки с числом файлов. Огромные подпапки считаются до 5000 файлов —
    /// этого хватает для честной подписи и не подвешивает окно.
    /// </summary>
    private (List<object> Files, List<object> Folders, int Count, long Total) DescribeFiles(string dir)
    {
        var files = new List<object>();
        var folders = new List<object>();
        var count = 0;
        var total = 0L;

        try
        {
            foreach (var file in Directory.EnumerateFiles(dir).OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
            {
                var info = new FileInfo(file);
                count++;
                total += info.Length;
                if (files.Count < 30)
                {
                    files.Add(new
                    {
                        name = info.Name,
                        kind = FileKind(info.Name),
                        size = info.Length,
                        updated = info.LastWriteTime.ToString("dd.MM.yyyy HH:mm")
                    });
                }
            }

            foreach (var sub in Directory.EnumerateDirectories(dir))
            {
                var subInfo = new DirectoryInfo(sub);
                long size = 0;
                var filesIn = 0;
                try
                {
                    foreach (var file in subInfo.EnumerateFiles("*", SearchOption.AllDirectories))
                    {
                        filesIn++;
                        size += file.Length;
                        if (filesIn >= 5000)
                        {
                            break;
                        }
                    }
                }
                catch
                {
                    // недоступная подпапка не ломает сводку
                }

                count += filesIn;
                total += size;
                folders.Add(new
                {
                    name = subInfo.Name,
                    files = filesIn,
                    size
                });
            }
        }
        catch (Exception ex)
        {
            Log.Write("файлы проекта " + dir + ": " + ex.Message);
        }

        return (files, folders, count, total);
    }

    private static string FileKind(string name)
    {
        var lower = name.ToLowerInvariant();
        return lower switch
        {
            "scheme.json" => "схема",
            "panel.json" => "панель",
            "settings.json" => "настройки",
            "device-settings.json" => "настройки",
            "programs.json" => "программы",
            _ when lower.EndsWith(".json", StringComparison.Ordinal) => "данные",
            _ when lower.EndsWith(".md", StringComparison.Ordinal) => "описание",
            _ when lower.EndsWith(".bin", StringComparison.Ordinal)
                || lower.EndsWith(".uf2", StringComparison.Ordinal)
                || lower.EndsWith(".elf", StringComparison.Ordinal)
                || lower.EndsWith(".hex", StringComparison.Ordinal) => "прошивка",
            _ when lower.EndsWith(".zip", StringComparison.Ordinal) => "архив",
            _ when lower.EndsWith(".csv", StringComparison.Ordinal)
                || lower.EndsWith(".log", StringComparison.Ordinal) => "журнал",
            _ => "файл"
        };
    }

    /// <summary>Подпись типа виджета из мастер-стандарта (Standards\widgets).</summary>
    private string WidgetTypeTitle(string type)
    {
        if (type.Length == 0)
        {
            return string.Empty;
        }

        if (_widgetTitles.TryGetValue(type, out var cached))
        {
            return cached;
        }

        var title = type;
        try
        {
            var file = WidgetCatalog.FindFile(AppContext.BaseDirectory, type, "widget.json");
            if (file is not null && JsonNode.Parse(File.ReadAllText(file)) is JsonObject json)
            {
                title = json["name"]?.GetValue<string>() ?? type;
            }
        }
        catch
        {
            // битый widget.json — остаётся id
        }

        _widgetTitles[type] = title;
        return title;
    }

    private string UniqueFolder(string name, string? parent = null)
    {
        var safe = Sanitize(name);
        if (safe.Length == 0)
        {
            safe = "Проект";
        }

        var baseDir = string.IsNullOrWhiteSpace(parent) ? ProjectsDir : parent;
        var folder = Path.Combine(baseDir, safe);
        var index = 2;
        while (Directory.Exists(folder))
        {
            folder = Path.Combine(baseDir, safe + " (" + index + ")");
            index++;
        }

        return folder;
    }

    /// <summary>Имя папки без того, что Windows в имени не разрешает.</summary>
    private static string Sanitize(string name) =>
        string.Concat((name ?? string.Empty)
            .Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch)).Trim();

    /// <summary>
    /// Папка пользователя для нового проекта: не указана — открытый проект,
    /// потом имя пользователя программы, потом папка по умолчанию.
    /// </summary>
    private string NormalizeUser(string requested)
    {
        var raw = (requested ?? string.Empty).Trim();
        if (raw.Length == 0)
        {
            raw = CurrentUser;
        }

        if (raw.Length == 0)
        {
            raw = UserProfile.LoadName(_root);
        }

        var safe = Sanitize(raw).TrimEnd('.', ' ');
        if (safe is "." or ".." || SystemExamples.IsReservedName(safe))
        {
            throw new InvalidOperationException(
                "Имя «" + raw + "» зарезервировано системной библиотекой учебных примеров. Выберите другого пользователя.");
        }

        return safe.Length == 0 ? UserProfile.DefaultName : safe;
    }

    private static string EmptyScheme() =>
        JsonSerializer.Serialize(new
        {
            format = "siaplc/fbd-mini/1",
            board = "esp32-s3-devkitc-1",
            blocks = Array.Empty<object>(),
            wires = Array.Empty<object>()
        });

    /// <summary>
    /// Имя виджета панели по id из блока (ui.widget): подпись для списка компонентов
    /// проекта. widget.json нет — показываем «виджет &lt;id&gt;», это не ошибка.
    /// </summary>
    private static string WidgetTitle(JsonObject block)
    {
        var id = block["params"]?["widget"]?.GetValue<string>() ?? string.Empty;
        if (id.Length == 0)
        {
            return "Виджет панели";
        }

        try
        {
            var file = WidgetCatalog.FindFile(AppContext.BaseDirectory, id, "widget.json");
            if (file is not null)
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                if (doc.RootElement.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String)
                {
                    return name.GetString() ?? id;
                }
            }
        }
        catch
        {
            // битый widget.json — показываем id
        }

        return "виджет " + id;
    }

    private void Error(string message)
    {
        Message?.Invoke(new Dictionary<string, object?>
        {
            ["type"] = "error",
            ["message"] = message
        });
        Log.Write(message);
    }
}
