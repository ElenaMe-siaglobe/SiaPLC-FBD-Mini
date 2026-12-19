/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using SiaPLC.FbdMini.Services;

namespace SiaPLC.FbdMini.Views;

/// <summary>
/// Окно «Как вас зовут?». Пока имя не указано, программа не начинает работу:
/// проекты, панели и снимки живут под именем пользователя, и без него их некуда
/// положить. Окно нельзя закрыть крестиком — только ввести имя и продолжить.
/// </summary>
public sealed class UserNameDialog : Window
{
    private readonly TextBox _box;
    private readonly TextBlock _hint;
    private bool _saved;
    private readonly double _kitFont;

    public string PersonName { get; private set; } = string.Empty;

    public UserNameDialog(string initial)
    {
        Title = "Имя пользователя";
        Width = 470;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = ThemeManager.Br("ThBgBrush");
        var kit = UiSettingsStore.Current;
        UiSettingsStore.ApplyToWindow(this, kit);
        _kitFont = Math.Max(14, kit.FontSize);

        _box = new TextBox
        {
            Text = initial ?? string.Empty,
            PlaceholderText = "Например, ElenaMe",
            FontSize = _kitFont * (18 / 20.0),
            MinHeight = 40,
            Margin = new Thickness(0, 14, 0, 6)
        };
        AutomationProperties.SetAutomationId(_box, "UserName");

        _hint = new TextBlock
        {
            Text = "Под этим именем программа хранит проекты, а сайт показывает их как есть.",
            FontSize = _kitFont * (13 / 20.0),
            Foreground = ThemeManager.Br("ThMutedBrush"),
            TextWrapping = TextWrapping.Wrap
        };

        var save = new Button
        {
            Content = "Продолжить",
            MinHeight = 38,
            MinWidth = 150,
            Padding = new Thickness(16, 6),
            HorizontalAlignment = HorizontalAlignment.Right,
            Background = ThemeManager.Br("ThAccentBrush"),
            Foreground = ThemeManager.Br("ThAccentTextBrush"),
            CornerRadius = new CornerRadius(8),
            FontWeight = FontWeight.SemiBold
        };
        save.Click += (_, _) => Accept();

        var body = new StackPanel
        {
            Margin = new Thickness(24, 22, 24, 22),
            Spacing = 4,
            Children =
            {
                new TextBlock
                {
                    Text = "Как вас зовут?",
                    FontSize = _kitFont * (22 / 20.0),
                    FontWeight = FontWeight.Bold,
                    Foreground = ThemeManager.Br("ThTextBrush")
                },
                new TextBlock
                {
                    Text = "Без имени программа не даст собирать проект: сначала укажите пользователя.",
                    FontSize = _kitFont * (13 / 20.0),
                    Foreground = ThemeManager.Br("ThMutedBrush"),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 6, 0, 0)
                },
                _box,
                _hint,
                save
            }
        };
        Content = body;
        UiLocalizer.Attach(this);

        _box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Accept();
            }
        };

        Closing += (_, e) =>
        {
            if (!_saved)
            {
                e.Cancel = true;
            }
        };

        Opened += (_, _) =>
        {
            _box.Focus();
            _box.CaretIndex = _box.Text?.Length ?? 0;
            _box.SelectAll();
        };
    }

    private void Accept()
    {
        var name = (_box.Text ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            _hint.Text = "Имя не может быть пустым — впишите его и нажмите «Продолжить».";
        _hint.Foreground = ThemeManager.Br("ThAlarmBrush");
            _box.Focus();
            return;
        }

        PersonName = name;
        _saved = true;
        Close(true);
    }

    /// <summary>Показать окно и вернуть имя; null — человек ничего не ввёл (окно не закрылось).</summary>
    public static async Task<string?> AskAsync(Window owner, string initial)
    {
        var dialog = new UserNameDialog(initial);
        var saved = await dialog.ShowDialog<bool>(owner);
        return saved ? dialog.PersonName : null;
    }
}
