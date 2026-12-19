/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using SiaPLC.FbdMini.Services;
using Avalonia.Styling;
using SiaPLC.FbdMini.Controls;

namespace SiaPLC.FbdMini.Views;

/// <summary>
/// Подтверждение несохранённых изменений схемы. Это ChromeWindow, а не обычное окно:
/// у него китавая рамка, как у главного окна, а заголовок задаётся своим слотом
/// (HeaderLeft) — глобальный ChromeOptions.Title не трогаем.
/// Содержимое живёт в Body; кнопки используют стили внешний кит настроек (primary/soft/danger),
/// поэтому цвет берётся из «Оформления» программы, а не из локальных констант.
/// </summary>
public sealed class UnsavedChangesDialog : ChromeWindow
{
    /// <summary>Выбор человека. Значение по умолчанию (0) — «Отмена»:
    /// закрытие крестиком или Esc не должны означать «сохранить».</summary>
    public enum Choice
    {
        Cancel = 0,
        Save = 1,
        Discard = 2
    }

    private Choice _choice = Choice.Cancel;
    private readonly double _kitFont;

    public UnsavedChangesDialog(string projectName, string question)
    {
        Title = "Несохранённые изменения";
        AutomationProperties.SetAutomationId(this, "UnsavedChangesDialog");
        AutomationProperties.SetName(this, "Несохранённые изменения");

        Width = 470;
        Height = 232;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = ThemeManager.Br("ThBgBrush");
        var kit = UiSettingsStore.Current;
        UiSettingsStore.ApplyToWindow(this, kit);
        _kitFont = Math.Max(14, kit.FontSize);

        // Компактное подтверждение: у ChromeWindow по умолчанию 720×460 — слишком много.
        MinWidth = 420;
        MinHeight = 200;

        // Заголовок диалога — свой слот шапки.
        HeaderLeft = new TextBlock
        {
            Text = "Несохранённые изменения",
            FontSize = _kitFont * (15 / 20.0),
            FontWeight = FontWeight.Bold,
            Foreground = ThemeManager.Br("ThHeaderTextBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(14, 0, 12, 0)
        };

        var stack = new StackPanel { Spacing = 10 };

        stack.Children.Add(new TextBlock
        {
            Text = "Схема «" + projectName + "» изменена.",
            FontSize = _kitFont * (14 / 20.0),
            FontWeight = FontWeight.SemiBold,
            Foreground = ThemeManager.Br("ThTextBrush"),
            TextWrapping = TextWrapping.Wrap
        });

        stack.Children.Add(new TextBlock
        {
            Text = question,
            FontSize = _kitFont * (12 / 20.0),
            Foreground = ThemeManager.Br("ThMutedBrush"),
            TextWrapping = TextWrapping.Wrap
        });

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 10, 0, 0)
        };

        buttons.Children.Add(MakeButton("Не сохранять", "UnsavedDiscard", "danger", Choice.Discard));
        buttons.Children.Add(MakeButton("Отмена", "UnsavedCancel", "soft", Choice.Cancel));
        buttons.Children.Add(MakeButton("Сохранить", "UnsavedSave", "primary", Choice.Save));

        stack.Children.Add(buttons);

        Body = new Border
        {
            Background = ThemeManager.Br("ThPanelBrush"),
            Padding = new Thickness(18, 14, 18, 16),
            Child = stack
        };

        // Панель кита строится после того, как заданы слоты: иначе шапки не будет вовсе,
        // и тёмное тело займёт всё окно.
        BuildChrome();
        UiLocalizer.Attach(this);
    }

    private Button MakeButton(string caption, string automationId, string styleClass, Choice result)
    {
        // Класс кнопки — из общего стиля оболочки.
        var button = new Button
        {
            Content = caption,
            Classes = { styleClass },
            MinWidth = 112,
            Padding = new Thickness(12, 7),
            HorizontalContentAlignment = HorizontalAlignment.Center
        };

        AutomationProperties.SetAutomationId(button, automationId);
        AutomationProperties.SetName(button, caption);

        if (result == Choice.Save)
        {
            button.IsDefault = true;
        }

        button.Click += (_, _) =>
        {
            _choice = result;
            Close(_choice);
        };

        return button;
    }

    /// <summary>Esc — тот же отказ, что и «Отмена».</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            _choice = Choice.Cancel;
            Close(_choice);
            return;
        }

        base.OnKeyDown(e);
    }

    /// <summary>Закрытие крестиком шапки результата не задаёт — отдаём «Отмену».</summary>
    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
    }

    /// <summary>Спросить у человека; диалог модальный, результат — его выбор.</summary>
    public static Task<Choice> AskAsync(Window owner, string projectName, string question)
    {
        var dialog = new UnsavedChangesDialog(projectName, question);
        return dialog.ShowDialog<Choice>(owner);
    }
}
