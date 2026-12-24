/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using SiaPLC.FbdMini.Controls;
using SiaPLC.FbdMini.Services;

namespace SiaPLC.FbdMini.Views;

/// <summary>
/// Окно PlatformIO: где лежит комплект, куда его поставить и скачивание с прогрессом.
///
/// Верх окна — «куда поставить»: список дисков, поле пути (можно поправить) и кнопка
/// «Установить» справа. Диск выбрали — путь сразу показан текстом; рекомендуемый —
/// C:\PlatformIO, короткий путь без прав администратора. Длинный путь блокируется
/// до скачивания, чтобы 690 МБ не качались впустую.
///
/// Шрифт и цвета — из кита настроек («Оформление»), своих размеров не задаём.
/// </summary>
public sealed class PlatformIoDialog : ChromeWindow
{
    private readonly string _firmwareDir;
    private readonly UiSettings _ui;
    private readonly TextBlock _status;
    private readonly TextBlock _notes;
    private readonly TextBlock _hint;
    private readonly TextBlock _downloadHint;
    private readonly TextBlock _primarySourceHead;
    private readonly TextBlock _primarySourceInfo;
    private readonly TextBlock _fallbackSourceHead;
    private readonly TextBlock _fallbackSourceInfo;
    private readonly CheckBox _fallbackToggle;
    private readonly ComboBox _disk;
    private readonly TextBox _target;
    private readonly ProgressBar _partBar;
    private readonly TextBlock _partText;
    private readonly ProgressBar _bar;
    private readonly TextBlock _progressText;
    private Button? _install;
    private Button? _pause;
    private Button? _fix;
    private bool _busy;
    private bool _saved;
    private bool _paused;
    private CancellationTokenSource? _cts;

    public PlatformIoDialog(string firmwareDir)
    {
        _firmwareDir = firmwareDir;
        _ui = UiSettingsStore.Current;

        Title = "PlatformIO";
        AutomationProperties.SetAutomationId(this, "PlatformIoDialog");
        AutomationProperties.SetName(this, "PlatformIO");
        Width = 1280;
        Height = 780;
        MinWidth = 1080;
        MinHeight = 680;
        CanResize = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        // Шрифт, цвета и роли — из настроек «Оформление», один в один как в программе.
        UiSettingsStore.ApplyToWindow(this, _ui);
        // Контрастная акцентная рамка и тень: в светлой LUMA-1 белое окно не сливается с фоном.
        SquareWindowFrame = true;
        FrameMargin = new Thickness(10, 6, 10, 14);
        FrameShadow = new BoxShadows(new BoxShadow
        {
            OffsetX = 0,
            OffsetY = 6,
            Blur = 24,
            Spread = 0,
            Color = Color.FromArgb(95, 0, 0, 0)
        });
        var baseSize = _ui.FontSize;

        HeaderLeft = new TextBlock
        {
            Text = "PlatformIO",
            FontSize = baseSize + 1,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(14, 0, 12, 0)
        };

        var stack = new StackPanel { Spacing = 12 };

        _status = new TextBlock
        {
            FontSize = baseSize + 1,
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap
        };

        // ── Куда поставить: диск, путь, кнопка ────────────────────────────────
        var targetHead = new TextBlock
        {
            Text = "Куда поставить PlatformIO",
            FontSize = baseSize + 2,
            FontWeight = FontWeight.Bold,
            Margin = new Thickness(0, 6, 0, 0)
        };
        if (Resources["HeadingBrush"] is IBrush heading)
        {
            targetHead.Foreground = heading;
        }

        _disk = new ComboBox
        {
            FontSize = baseSize,
            MinWidth = 120,
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetAutomationId(_disk, "pioDisk");

        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady)
                {
                    continue;
                }

                if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable))
                {
                    continue;
                }

                _disk.Items.Add(drive.RootDirectory.FullName);
            }
            catch
            {
                // диск отвалился — пропускаем
            }
        }

        var saved = PlatformIoSetup.SavedRoot() ?? PlatformIoSetup.RecommendedRoot;
        var savedRoot = saved.Length >= 3 ? saved[..3] : @"C:\";
        _disk.SelectedItem = _disk.Items.Contains(savedRoot) ? savedRoot : @"C:\";
        _disk.SelectionChanged += (_, _) => ApplyDisk();

        _target = new TextBox
        {
            Text = saved,
            FontSize = baseSize + 1,
            MinWidth = 560,
            VerticalAlignment = VerticalAlignment.Center,
            Watermark = PlatformIoSetup.RecommendedRoot
        };
        AutomationProperties.SetAutomationId(_target, "pioTargetPath");
        _target.TextChanged += (_, _) => UpdateTargetHint();

        var install = MakeButton("Установить", "pioInstall", "primary");
        install.MinWidth = 160;
        install.IsEnabled = PlatformIoSetup.InstallAvailable;
        ToolTip.SetTip(install, PlatformIoSetup.InstallAvailable
            ? "Скачать PlatformIO в эту папку с GitHub. Запасной склад сайта используется только если он отдельно разрешён ниже"
            : PlatformIoSetup.InstallBlockedReason);
        install.Click += async (_, _) => await InstallAsync();
        _install = install;

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center
        };
        row.Children.Add(new TextBlock
        {
            Text = "Диск:",
            FontSize = baseSize,
            VerticalAlignment = VerticalAlignment.Center
        });
        row.Children.Add(_disk);
        row.Children.Add(_target);
        row.Children.Add(install);

        var why = new TextBlock
        {
            FontSize = baseSize,
            TextWrapping = TextWrapping.Wrap,
            Text = "Советуем " + PlatformIoSetup.RecommendedRoot + ": путь короткий и не требует прав администратора. " +
                   "Компилятор ESP32 плохо переносит длинные пути — при длине больше " + PlatformIoSetup.PracticalPathLimit +
                   " символов сборка падает с «CreateProcess: No such file or directory». " +
                   "Поэтому ставим близко к корню диска; если нужно, поправьте путь в поле."
        };
        if (Resources["MutedBrush"] is IBrush muted)
        {
            why.Foreground = muted;
        }

        _hint = new TextBlock
        {
            FontSize = baseSize + 1,
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false,
            Foreground = Brushes.OrangeRed
        };
        AutomationProperties.SetAutomationId(_hint, "pioHint");

        _downloadHint = new TextBlock
        {
            FontSize = baseSize,
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap
        };
        AutomationProperties.SetAutomationId(_downloadHint, "pioDownloadHint");

        // Источники — отдельными смысловыми блоками. По умолчанию включён GitHub;
        // запасной склад с сайта виден по ссылке, но его скачивание выключено.
        _primarySourceHead = new TextBlock
        {
            FontSize = baseSize + 1,
            FontWeight = FontWeight.Bold,
            TextWrapping = TextWrapping.Wrap,
            Text = "1 · ОСНОВНОЙ ИСТОЧНИК — GITHUB RELEASES · ВКЛЮЧЁН",
            Margin = new Thickness(0, 4, 0, 0)
        };
        AutomationProperties.SetAutomationId(_primarySourceHead, "pioPrimarySourceHead");
        if (Resources["HeadingBrush"] is IBrush primaryBrush)
        {
            _primarySourceHead.Foreground = primaryBrush;
        }

        _primarySourceInfo = new TextBlock
        {
            FontSize = baseSize,
            TextWrapping = TextWrapping.Wrap,
            Text = "Откуда: GitHub Releases → тег tools-v4 → репозиторий ElenaMe-siaglobe/SiaPLC-FBD-Mini.\n" +
                   "Ссылка: https://github.com/ElenaMe-siaglobe/SiaPLC-FBD-Mini/releases/tag/tools-v4\n" +
                   "GitHub — основной путь: 15 частей архива PlatformIO 6.2.0 закреплены в pio-tools.lock.json."
        };
        AutomationProperties.SetAutomationId(_primarySourceInfo, "pioPrimarySourceInfo");

        _fallbackToggle = new CheckBox
        {
            Content = "Разрешить запасной склад с сайта — только в крайнем случае, если GitHub недоступен",
            IsChecked = false,
            FontSize = baseSize,
            Margin = new Thickness(0, 4, 0, 0)
        };
        AutomationProperties.SetAutomationId(_fallbackToggle, "pioAllowFallback");
        AutomationProperties.SetName(_fallbackToggle, "Разрешить запасной склад с сайта");
        _fallbackToggle.IsCheckedChanged += (_, _) => RefreshSourceState();

        _fallbackSourceHead = new TextBlock
        {
            FontSize = baseSize + 1,
            FontWeight = FontWeight.Bold,
            TextWrapping = TextWrapping.Wrap,
            Text = "2 · ЗАПАСНОЙ ИСТОЧНИК — СКЛАД НА САЙТЕ · ВЫКЛЮЧЕН",
            Margin = new Thickness(0, 4, 0, 0)
        };
        AutomationProperties.SetAutomationId(_fallbackSourceHead, "pioFallbackSourceHead");
        if (Resources["MutedBrush"] is IBrush fallbackBrush)
        {
            _fallbackSourceHead.Foreground = fallbackBrush;
        }

        _fallbackSourceInfo = new TextBlock
        {
            FontSize = baseSize,
            TextWrapping = TextWrapping.Wrap
        };
        AutomationProperties.SetAutomationId(_fallbackSourceInfo, "pioFallbackSourceInfo");

        _notes = new TextBlock
        {
            FontSize = baseSize,
            TextWrapping = TextWrapping.Wrap
        };

        _bar = new ProgressBar
        {
            Minimum = 0,
            Maximum = 1,
            Value = 0,
            Height = 20,
            IsVisible = false,
            Margin = new Thickness(0, 6, 0, 0)
        };
        AutomationProperties.SetAutomationId(_bar, "pioProgressBar");

        _partText = new TextBlock
        {
            FontSize = baseSize + 1,
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false
        };
        AutomationProperties.SetAutomationId(_partText, "pioPartText");

        _partBar = new ProgressBar
        {
            Minimum = 0,
            Maximum = 1,
            Value = 0,
            Height = 14,
            IsVisible = false
        };
        AutomationProperties.SetAutomationId(_partBar, "pioPartBar");

        _progressText = new TextBlock
        {
            FontSize = baseSize + 1,
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false
        };
        AutomationProperties.SetAutomationId(_progressText, "pioProgressText");

        // ── кнопки окна ───────────────────────────────────────────────────────
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 10, 0, 0)
        };

        var pause = MakeButton("Пауза", "pioPause", "soft");
        pause.IsVisible = false;
        pause.Click += (_, _) => TogglePause();
        _pause = pause;

        var choose = MakeButton("Выбрать папку…", "pioChoose", "soft");
        choose.Click += async (_, _) => await ChooseAsync();

        var fix = MakeButton("Поставить в " + PlatformIoSetup.RecommendedRoot, "pioFix", "soft");
        fix.IsVisible = false;
        fix.Click += (_, _) => UseRecommendedRoot();
        _fix = fix;

        var verify = MakeButton("Проверить комплект", "pioVerify", "soft");
        verify.Click += async (_, _) => await VerifyAsync();

        var cancel = MakeButton("Отмена", "pioCancel", "soft");
        cancel.Click += (_, _) => Close(_saved);

        buttons.Children.Add(pause);
        buttons.Children.Add(choose);
        buttons.Children.Add(fix);
        buttons.Children.Add(verify);
        buttons.Children.Add(cancel);

        stack.Children.Add(_status);
        stack.Children.Add(targetHead);
        stack.Children.Add(row);
        stack.Children.Add(why);
        stack.Children.Add(_hint);
        stack.Children.Add(_primarySourceHead);
        stack.Children.Add(_primarySourceInfo);
        stack.Children.Add(_downloadHint);
        stack.Children.Add(_fallbackSourceHead);
        stack.Children.Add(_fallbackToggle);
        stack.Children.Add(_fallbackSourceInfo);
        stack.Children.Add(_notes);
        stack.Children.Add(_partText);
        stack.Children.Add(_partBar);
        stack.Children.Add(_progressText);
        stack.Children.Add(_bar);
        stack.Children.Add(buttons);

        Body = new Border
        {
            Padding = new Thickness(24, 18, 24, 20),
            Child = stack
        };

        BuildChrome();
        UiLocalizer.Attach(this);
        RefreshStatus();
        UpdateTargetHint();
        RefreshSourceState();
    }

    /// <summary>Выбрали диск — в поле сразу путь, который получится: &lt;диск&gt;PlatformIO.</summary>
    private void ApplyDisk()
    {
        if (_disk.SelectedItem is not string root)
        {
            return;
        }

        var current = (_target.Text ?? string.Empty).Trim();
        var tail = "PlatformIO";

        // Если человек правил путь на этом же диске — оставляем его хвост, меняем только диск.
        if (current.Length > 3 && current[..3].Equals(root, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (current.Length > 3 && (current[1] == ':' || current[1] == '\\'))
        {
            tail = current[3..].TrimStart('\\');
            if (tail.Length == 0)
            {
                tail = "PlatformIO";
            }
        }

        _target.Text = root + tail;
    }

    private void RefreshStatus()
    {
        var saved = PlatformIoSetup.SavedRoot();
        var found = FbdComposer.FindPioDisplay();

        if (!string.IsNullOrWhiteSpace(found))
        {
            _status.Text = "PlatformIO найден: " + found + ".";
            _notes.Text = "Сборка работает. Другую папку можно указать здесь же и нажать «Установить» — установка перезапишет только пустую папку.";
            return;
        }

        _status.Text = "PlatformIO не найден: pio.exe, python -m platformio и комплект tools\\platformio не отвечают.";
        _notes.Text = PlatformIoSetup.InstallAvailable
            ? "Выберите диск, проверьте путь и нажмите «Установить»: в комплект войдут Core, свой penv\\python.exe, платформа espressif32, компилятор xtensa и загрузчик esptool."
            : PlatformIoSetup.InstallBlockedReason;
    }

    /// <summary>Годится ли путь: длинный видно сразу, ещё до скачивания.</summary>
    private void UpdateTargetHint()
    {
        RefreshDownloadHint();
        var root = CurrentTarget();
        var limit = PlatformIoSetup.PracticalPathLimit;

        if (root.Length > limit)
        {
            _hint.IsVisible = true;
            _hint.Text = "Сюда не поставлю: путь «" + root + "» — " + root.Length + " символов, предел " + limit +
                         ". Нажмите «Поставить в " + PlatformIoSetup.RecommendedRoot + "» или поправьте путь.";
            if (_fix is not null)
            {
                _fix.IsVisible = true;
            }

            RefreshInstallState();
            return;
        }

        _hint.IsVisible = false;
        _hint.Text = string.Empty;
        if (_fix is not null)
        {
            _fix.IsVisible = false;
        }

        RefreshInstallState();
    }

    private string CurrentTarget()
    {
        var text = (_target.Text ?? string.Empty).Trim().TrimEnd('\\');
        return text.Length == 0 ? PlatformIoSetup.RecommendedRoot : text;
    }

    /// <summary>Перед скачиванием человек видит: что, откуда и куда ставится.</summary>
    private void RefreshDownloadHint()
    {
        var root = CurrentTarget();
        _downloadHint.Text =
            "Что скачается: PlatformIO Core 6.2.0, Python, платформа espressif32 6.13.0, компилятор xtensa и esptool — " +
            "15 частей, около 692 МБ. Части сверяются по SHA-256 и склеиваются в один архив при распаковке.\n" +
            "Куда: " + root + " — внутри появятся tools\\platformio и drivers. Недокачанное лежит в " + root +
            ".partial: можно нажать «Пауза» и продолжить позже.";
    }

    /// <summary>Показывает, какой источник включён: GitHub всегда основной, сайт — только резерв по выбору.</summary>
    private void RefreshSourceState()
    {
        var allowed = _fallbackToggle.IsChecked == true;
        _fallbackSourceHead.Text = allowed
            ? "2 · ЗАПАСНОЙ ИСТОЧНИК — СКЛАД НА САЙТЕ · ВКЛЮЧЁН КАК РЕЗЕРВ"
            : "2 · ЗАПАСНОЙ ИСТОЧНИК — СКЛАД НА САЙТЕ · ВЫКЛЮЧЕН";
        _fallbackSourceInfo.Text =
            "Ссылка: https://siaplc.ru/siaplc (раздел о комплекте PlatformIO)\n" +
            (allowed
                ? "Скачивание с сайта разрешено только как резерв: оно начнётся, если GitHub не отдаст часть. Контрольные суммы те же."
                : "Скачивание с сайта по умолчанию заблокировано. Включайте этот пункт только в крайнем случае, если GitHub действительно не работает.");
    }

    private void RefreshInstallState()
    {
        if (_install is null)
        {
            return;
        }

        var fits = CurrentTarget().Length <= PlatformIoSetup.PracticalPathLimit;
        _install.IsEnabled = !_busy && PlatformIoSetup.InstallAvailable && fits;
        _fallbackToggle.IsEnabled = !_busy;
    }

    private void UseRecommendedRoot()
    {
        _target.Text = PlatformIoSetup.RecommendedRoot;
        UpdateTargetHint();
    }

    private async Task InstallAsync()
    {
        UpdateTargetHint();
        var root = CurrentTarget();

        // Длинный путь проверяем ДО скачивания: незачем качать 690 МБ, если ставить некуда.
        if (root.Length > PlatformIoSetup.PracticalPathLimit)
        {
            _notes.Text = "Сюда не поставлю: путь " + root.Length + " символов при пределе " +
                          PlatformIoSetup.PracticalPathLimit + ". Скачивание не начиналось.";
            return;
        }

        if (!Directory.Exists(root))
        {
            try
            {
                Directory.CreateDirectory(root);
            }
            catch (Exception ex)
            {
                _notes.Text = "Не удалось создать папку " + root + ": " + ex.Message;
                return;
            }
        }

        var (ok, lines) = PlatformIoSetup.CheckFolder(root, _firmwareDir);
        _notes.Text = string.Join("\n", lines);
        if (!ok)
        {
            return;
        }

        PlatformIoSetup.SaveRoot(root);

        var lockPath = Path.Combine(AppContext.BaseDirectory, "pio-tools.lock.json");
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        _paused = false;

        SetBusy(true);
        _bar.IsVisible = true;
        _bar.Value = 0;
        _partText.IsVisible = false;
        _partBar.IsVisible = false;
        _progressText.IsVisible = true;
        var allowFallback = _fallbackToggle.IsChecked == true;
        _progressText.Text = allowFallback
            ? "Начинаю с GitHub; если часть не отдаст — запасной склад сайта (включён). Куда: " + root
            : "Начинаю с GitHub. Запасной склад сайта выключен. Куда: " + root;

        var report = new Progress<PlatformIoDownload.Progress>(ShowProgress);
        var result = await PlatformIoDownload.RunAsync(lockPath, root, report, _cts.Token, allowFallback);

        SetBusy(false);

        if (!result.Ok)
        {
            _partText.IsVisible = false;
            _partBar.IsVisible = false;
            _progressText.Text = _paused ? "Пауза. Продолжим с того же места." : result.Message;
            if (_install is not null)
            {
                _install.Content = _paused ? "Продолжить" : "Установить";
            }

            _notes.Text = _paused
                ? "Скачанное не потеряно: следующий запуск продолжит с того же места."
                : string.Join("\n", result.Lines.Take(8));
            return;
        }

        _saved = true;
        _bar.Value = 1;
        _partText.IsVisible = false;
        _partBar.IsVisible = false;
        _progressText.Text = "Готово. PlatformIO установлен в " + root + ".";
        _status.Text = "PlatformIO установлен: " + root + ".";
        _notes.Text = PlatformIoSetup.DescribeKit(root);
        if (_install is not null)
        {
            _install.Content = "Установить";
        }

        UpdateTargetHint();
    }

    /// <summary>Два индикатора: верхний — текущая часть, нижний — весь комплект.</summary>
    private void ShowProgress(PlatformIoDownload.Progress p)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            var total = Math.Max(1, p.Total);
            _bar.Value = Math.Clamp((double)p.Done / total, 0, 1);

            var percent = (int)Math.Round(100.0 * p.Done / total);
            var doneMb = p.Done / 1024.0 / 1024.0;
            var totalMb = p.Total / 1024.0 / 1024.0;

            var tail = string.Empty;
            if (p.BytesPerSecond > 0)
            {
                tail += " · " + (p.BytesPerSecond / 1024.0 / 1024.0).ToString("0.0") + " МБ/с";
            }

            if (p.Eta is { } eta && eta.TotalMinutes < 600)
            {
                tail += " · осталось " + Human(eta);
            }

            var partVisible = p.PartCount > 0 &&
                              p.Stage is PlatformIoDownload.Stage.Download or PlatformIoDownload.Stage.Verify;
            _partText.IsVisible = partVisible;
            _partBar.IsVisible = partVisible;

            if (partVisible)
            {
                var verify = p.Stage == PlatformIoDownload.Stage.Verify;
                var partTotal = Math.Max(1, p.PartTotal);
                _partBar.Value = verify ? 1 : Math.Clamp((double)p.PartDone / partTotal, 0, 1);
                var partPercent = (int)Math.Round(100.0 * _partBar.Value);
                _partText.Text = (verify ? "Проверяю часть " : "Часть ") + p.PartIndex + " из " + p.PartCount +
                                 " · " + p.PartName + " · " + partPercent + "%";
            }

            _progressText.Text = p.Stage switch
            {
                PlatformIoDownload.Stage.Download =>
                    "Всего: " + doneMb.ToString("0") + " из " + totalMb.ToString("0") + " МБ · " + percent + "%" + tail,
                PlatformIoDownload.Stage.Verify => "Проверяю скачанное · " + percent + "%",
                PlatformIoDownload.Stage.Extract => "Распаковываю комплект…",
                PlatformIoDownload.Stage.Done => "Готово",
                _ => "Готовлю скачивание…"
            };
        });
    }

    private static string Human(TimeSpan span)
    {
        if (span.TotalHours >= 1)
        {
            return (int)span.TotalHours + " ч " + span.Minutes + " мин";
        }

        if (span.TotalMinutes >= 1)
        {
            return (int)span.TotalMinutes + " мин";
        }

        return Math.Max(1, span.Seconds) + " с";
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        if (_pause is not null)
        {
            _pause.IsVisible = busy;
            _pause.Content = "Пауза";
        }

        RefreshInstallState();
    }

    private void TogglePause()
    {
        if (_cts is null)
        {
            return;
        }

        if (!_paused)
        {
            _paused = true;
            _cts.Cancel();
            if (_pause is not null)
            {
                _pause.Content = "Продолжить";
            }

            return;
        }

        _paused = false;
        _cts.Dispose();
        _cts = new CancellationTokenSource();
        _ = InstallAsync();
    }

    private async Task ChooseAsync()
    {
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null)
        {
            _notes.Text = "Проводник недоступен: окно не может открыть выбор папки.";
            return;
        }

        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Папка для PlatformIO",
            AllowMultiple = false,
            // Старт — корень диска C: (просьба Капитана): диск виден сразу.
            SuggestedStartLocation = await storage.TryGetFolderFromPathAsync(@"C:\")
        });

        if (folders.Count == 0)
        {
            return;
        }

        var path = folders[0].TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            _notes.Text = "Папка недоступна как обычный путь на диске — выберите локальную папку.";
            return;
        }

        _target.Text = path.TrimEnd('\\');
        UpdateTargetHint();
    }

    private async Task VerifyAsync()
    {
        var root = PlatformIoSetup.SavedRoot();
        if (string.IsNullOrWhiteSpace(root))
        {
            _notes.Text = "Сначала выберите папку PlatformIO.";
            return;
        }

        _notes.Text = "Проверяю комплект по manifest.json…";

        if (File.Exists(Path.Combine(root, "manifest.files.json")))
        {
            var (okFiles, problemsFiles, checkedFiles) = await Task.Run(() => PlatformIoSetup.VerifyInstalled(root));
            _notes.Text = okFiles
                ? "Файлы комплекта сверены: " + checkedFiles + " шт., SHA-256 совпали. Изменяемый кэш и настройки пропущены."
                : "Файлы комплекта НЕ совпали:\n" + string.Join("\n", problemsFiles.Take(6));
            return;
        }

        var (ok, problems) = await Task.Run(() => PlatformIoSetup.VerifyManifest(root));
        _notes.Text = ok
            ? "Комплект сверен с manifest.json: SHA-256 всех компонентов совпали."
            : "Комплект НЕ совпал с manifest.json:\n" + string.Join("\n", problems.Take(6));
    }

    private Button MakeButton(string caption, string automationId, string styleClass)
    {
        var button = new Button
        {
            Content = caption,
            Classes = { styleClass },
            MinWidth = 112,
            Padding = new Thickness(14, 8),
            FontSize = _ui.FontSize,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };

        AutomationProperties.SetAutomationId(button, automationId);
        AutomationProperties.SetName(button, caption);
        return button;
    }

    /// <summary>Открыть окно и вернуть «папка сохранена».</summary>
    public static Task<bool> AskAsync(Window owner, string firmwareDir) =>
        new PlatformIoDialog(firmwareDir).ShowDialog<bool>(owner);

    /// <summary>Закрытие окна отменяет идущую установку: временные данные удаляются.</summary>
    protected override void OnClosed(EventArgs e)
    {
        _cts?.Cancel();
        base.OnClosed(e);
    }
}
