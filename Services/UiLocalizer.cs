/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Переводит уже собранное окно по словарю фраз: подписи кнопок, тексты,
/// подсказки. Оригинал запоминается, поэтому переключение языка туда-обратно
/// возвращает русские строки, а не перевод перевода.
///
/// Окно подключается один раз — <see cref="Attach"/>: перевод применится при
/// открытии и при каждой смене языка (<see cref="ReapplyAll"/>). Так новое окно
/// не остаётся «забытым» — механизм один на всю программу.
/// </summary>
public static class UiLocalizer
{
    private static readonly ConditionalWeakTable<Control, string> TextOriginals = new();
    private static readonly ConditionalWeakTable<Control, string> TipOriginals = new();
    private static readonly ConditionalWeakTable<Window, string> TitleOriginals = new();
    private static readonly List<Window> Tracked = new();
    private static readonly object Gate = new();

    /// <summary>
    /// Взять окно под перевод: при открытии и при смене языка.
    /// watchContent — для окон, которые меняют содержимое на лету (кит «Настройки»
    /// переключает вкладки): тогда перевод догоняет новую вкладку сам.
    /// </summary>
    public static void Attach(Window window, bool watchContent = true)
    {
        lock (Gate)
        {
            if (!Tracked.Contains(window)) Tracked.Add(window);
        }

        window.Opened += (_, _) => Apply(window);
        window.Closed += (_, _) =>
        {
            lock (Gate)
            {
                Tracked.Remove(window);
            }
        };

        if (watchContent)
        {
            window.LayoutUpdated += (_, _) => Schedule(window);
        }
    }

    /// <summary>Догнать перевод после смены содержимого, но не чаще четырёх раз в секунду.</summary>
    private static void Schedule(Window window)
    {
        var now = DateTime.UtcNow;
        if (!window.IsVisible) return;
        lock (Gate)
        {
            if (Pending.TryGetValue(window, out var last) && (now - last).TotalMilliseconds < 250) return;
            Pending[window] = now;
        }

        Avalonia.Threading.Dispatcher.UIThread.Post(() => Apply(window),
            Avalonia.Threading.DispatcherPriority.Background);
    }

    private static readonly Dictionary<Window, DateTime> Pending = new();

    /// <summary>Перевести все открытые окна — вызывается при смене языка.</summary>
    public static void ReapplyAll()
    {
        Window[] snapshot;
        lock (Gate)
        {
            snapshot = Tracked.ToArray();
        }

        foreach (var window in snapshot)
        {
            if (window.IsVisible)
            {
                Apply(window);
            }
        }
    }

    public static void Apply(Window? window)
    {
        if (window is null) return;

        if (!string.IsNullOrWhiteSpace(window.Title))
        {
            // Запоминаем исходный заголовок, иначе обратный перевод (EN→RU) не находит
            // русский ключ по уже переведённому тексту.
            if (TitleOriginals.TryGetValue(window, out string? titleOriginal))
            {
                string translatedTitle = Loc.T(titleOriginal);
                if (!string.Equals(translatedTitle, window.Title, StringComparison.Ordinal))
                    window.Title = translatedTitle;
            }
            else
            {
                string translatedTitle = Loc.T(window.Title);
                if (!string.Equals(translatedTitle, window.Title, StringComparison.Ordinal))
                {
                    TitleOriginals.Add(window, window.Title);
                    window.Title = translatedTitle;
                }
            }
        }

        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is not Control control) continue;
            switch (control)
            {
                case TextBlock text when !string.IsNullOrWhiteSpace(text.Text):
                    text.Text = Translate(control, text.Text);
                    break;
                case Button button when button.Content is string caption:
                    button.Content = Translate(control, caption);
                    break;
                case CheckBox check when check.Content is string caption:
                    check.Content = Translate(control, caption);
                    break;
                case RadioButton radio when radio.Content is string caption:
                    radio.Content = Translate(control, caption);
                    break;
                case MenuItem item when item.Header is string caption:
                    item.Header = Translate(control, caption);
                    break;
                case ComboBox combo when !string.IsNullOrWhiteSpace(combo.PlaceholderText):
                    combo.PlaceholderText = Translate(control, combo.PlaceholderText);
                    break;
                case TextBox box when !string.IsNullOrWhiteSpace(box.PlaceholderText):
                    box.PlaceholderText = Translate(control, box.PlaceholderText);
                    break;
                case TabItem tab when tab.Header is string caption:
                    tab.Header = Translate(control, caption);
                    break;
            }

            if (ToolTip.GetTip(control) is string tip && !string.IsNullOrWhiteSpace(tip))
            {
                var translated = TipOriginals.TryGetValue(control, out var original)
                    ? Loc.T(original)
                    : Loc.T(tip);
                if (!TipOriginals.TryGetValue(control, out _) && translated != tip)
                {
                    TipOriginals.Add(control, tip);
                }
                ToolTip.SetTip(control, translated);
            }
        }
    }

    /// <summary>
    /// Поставить подпись из русского источника и запомнить оригинал. Нужно там,
    /// где текст меняется после сборки окна: иначе перевод «застынет» на языке,
    /// который был активен в момент смены (так «Сборка» осталась «编译»).
    /// </summary>
    public static void SetText(Control control, string russian)
    {
        TextOriginals.Remove(control);
        TextOriginals.Add(control, russian);
        var text = Loc.T(russian);
        // CheckBox наследуется от Button: порядок важен, иначе ветка недостижима.
        switch (control)
        {
            case CheckBox check:
                check.Content = text;
                break;
            case Button button:
                button.Content = text;
                break;
            case TextBlock block:
                block.Text = text;
                break;
        }
    }

    /// <summary>То же для подсказки: оригинал запоминается, подсказка переводится.</summary>
    public static void SetTip(Control control, string russian)
    {
        TipOriginals.Remove(control);
        TipOriginals.Add(control, russian);
        ToolTip.SetTip(control, Loc.T(russian));
    }
    private static string Translate(Control control, string current)
    {
        if (TextOriginals.TryGetValue(control, out var original))
        {
            return Loc.T(original);
        }

        var translated = Loc.T(current);
        if (translated != current)
        {
            TextOriginals.Add(control, current);
        }
        return translated;
    }
}
