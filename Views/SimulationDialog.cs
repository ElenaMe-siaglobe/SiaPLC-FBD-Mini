/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SiaPLC.FbdMini.Services;

namespace SiaPLC.FbdMini.Views;

/// <summary>
/// Двухступенчатый барьер запуска симуляции: сначала подтверждение обесточенной
/// силовой линии, затем — второй переспрос (и ПИН-код, если плата его потребует).
/// </summary>
public sealed class SimulationDialog : Window
{
    // Размеры берём из кита настроек, как во всех окнах программы.
    private readonly double _kitFont;

    private SimulationDialog(string title, string message, bool askPin, string confirmText)
    {
        Title = title;
        Width = 500;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = ThemeManager.Br("ThBgBrush");
        var kit = UiSettingsStore.Current;
        UiSettingsStore.ApplyToWindow(this, kit);
        _kitFont = Math.Max(14, kit.FontSize);

        var panel = new StackPanel { Margin = new Thickness(18), Spacing = 12 };
        panel.Children.Add(new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            FontSize = _kitFont * (15 / 20.0),
            Foreground = ThemeManager.Br("ThTextBrush")
        });

        TextBox? pinBox = null;
        if (askPin)
        {
            pinBox = new TextBox
            {
                Watermark = "ПИН-код симуляции",
                PasswordChar = '•',
                FontSize = _kitFont * (16 / 20.0)
            };
            panel.Children.Add(pinBox);
        }

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8
        };
        var cancel = new Button { Content = "Отмена", MinWidth = 110 };
        var confirm = new Button { Content = confirmText, MinWidth = 150, Classes = { "accent" } };
        cancel.Click += (_, _) => Close((false, string.Empty));
        confirm.Click += (_, _) => Close((true, pinBox?.Text?.Trim() ?? string.Empty));
        buttons.Children.Add(cancel);
        buttons.Children.Add(confirm);
        panel.Children.Add(buttons);

        Content = panel;
        UiLocalizer.Attach(this);

        Opened += (_, _) =>
        {
            if (pinBox is not null)
            {
                pinBox.Focus();
            }
            else
            {
                confirm.Focus();
            }
        };
    }

    public static Task<(bool Ok, string Pin)> AskAsync(
        Window owner,
        string title,
        string message,
        bool askPin = false,
        string confirmText = "Подтвердить")
    {
        var dialog = new SimulationDialog(title, message, askPin, confirmText);
        return dialog.ShowDialog<(bool, string)>(owner);
    }
}
