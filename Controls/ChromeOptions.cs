/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.Windows.Input;
using Avalonia;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;

namespace SiaPLC.FbdMini.Controls;

/// Вид кнопки на панели окна.
public enum ChromeButtonStyle
{
    /// Мягкая подложка цвета панели — обычные кнопки программы.
    Soft = 0,

    /// Залитая, заметная — главное действие.
    Primary = 1,

    /// Красная — выход, закрытие.
    Danger = 2,

    /// Белая с рамкой — под текст.
    White = 3
}

/// Кнопка программы в панели окна: знак или текст, подсказка, действие.
public sealed class ChromeButton
{
    public string Glyph { get; init; } = "";

    /// Своя иконка путём (SVG-подобная геометрия) — когда в шрифте значка нет.
    public string IconData { get; init; } = "";

    public string Text { get; init; } = "";
    public string Tip { get; init; } = "";
    public ChromeButtonStyle Style { get; init; } = ChromeButtonStyle.Soft;
    public Action? Click { get; init; }

    public ICommand? Command => Click is null ? null : new Relay(Click);

    /// Знак показываем, если он задан; иначе — текст.
    public string Caption => !string.IsNullOrEmpty(Glyph) ? Glyph : Text;

    private sealed class Relay : ICommand
    {
        private readonly Action _action;
        public Relay(Action action) => _action = action;
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => _action();
        public event EventHandler? CanExecuteChanged { add { } remove { } }
    }
}

/// Тумблер в панели окна: включено/выключено, состояние приходит из программы.
public sealed class ChromeToggle
{
    public string Text { get; init; } = "";
    public string Tip { get; init; } = "";
    public bool IsOn { get; init; }
    public Action<bool>? Changed { get; init; }

    public ICommand? Command => Changed is null ? null : new Relay(Changed, !IsOn);

    private sealed class Relay : ICommand
    {
        private readonly Action<bool> _action;
        private readonly bool _next;
        public Relay(Action<bool> action, bool next) { _action = action; _next = next; }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => _action(_next);
        public event EventHandler? CanExecuteChanged { add { } remove { } }
    }
}

/// Регулятор в панели: две кнопки и число между ними (шрифт, масштаб и подобное).
public sealed class ChromeSpinner
{
    public string Minus { get; init; } = "−";
    public string Plus { get; init; } = "+";
    public string Label { get; init; } = "";
    public string Value { get; init; } = "";
    public string Tip { get; init; } = "";

    /// Вызывается по «минус»/«плюс»; возвращает новое значение для показа.
    public Func<bool, string>? Step { get; init; }
}

/// Настройки панели окна: название, подпись, высота, кнопки и тумблеры программы.
/// Всё это данные: программа заполняет их при старте, кит рисует панель.
public static class ChromeOptions
{
    /// Название программы в панели окна.
    public static string Title { get; set; } = "SiaProgram";

    /// Показывать ли круглый значок «S» слева. Для окон, где название не нужно
    /// (например, подключение: слева IP и имя ПК), значок скрывается.
    public static bool ShowIcon { get; set; } = true;

    /// Подпись под названием. Пусто — подписи нет.
    public static string Subtitle { get; set; } = "своя панель окна";

    /// Высота панели окна (46 — стандарт экосистемы).
    public static double PanelHeight { get; set; } = 46;

    /// Любое своё содержимое в панели (выбор города, поиск, счётчик) — универсальный слот.
    public static Avalonia.Controls.Control? PanelContent { get; set; }

    /// Ширина слота с своим содержимым.
    public static double PanelContentWidth { get; set; } = 220;

    /// Отступ своего содержимого от левого края панели.
    /// 16 — как у названия; 0 — прижать содержимое к самому краю.
    public static double PanelContentLeftMargin { get; set; } = 16;

    /// Регуляторы с числом: «A− 20 A+», «− 100% +».
    public static List<ChromeSpinner> Spinners { get; } = new();

    /// Кнопки программы в панели.
    public static List<ChromeButton> Buttons { get; } = new();

    /// Тумблеры программы в панели.
    public static List<ChromeToggle> Toggles { get; } = new();

    /// Плашка с именем программы у правого края — вплотную к кнопкам окна.
    /// Пусто — плашки нет. Вид как у поля: полупрозрачный фон, тонкая рамка, скругление.
    public static string BrandText { get; set; } = "";

    public static void SetButtons(params ChromeButton[] buttons)
    {
        Buttons.Clear();
        Buttons.AddRange(buttons);
    }

    public static void SetSpinners(params ChromeSpinner[] spinners)
    {
        Spinners.Clear();
        Spinners.AddRange(spinners);
    }

    public static void SetToggles(params ChromeToggle[] toggles)
    {
        Toggles.Clear();
        Toggles.AddRange(toggles);
    }

    /// Подключить тему панели. Вызывать один раз при старте, до создания окон.
    public static void Use(Application app)
    {
        // Тему WindowDrawnDecorations больше не подключаем: панель строит сам ChromeWindow.
        // Иначе системный слой рисует вторую такую же панель поверх нашей.
        app.Styles.Add(new StyleInclude(new Uri("avares://SiaPLC-FBD-Mini/Controls/ChromeStyles.axaml"))
        {
            Source = new Uri("avares://SiaPLC-FBD-Mini/Controls/ChromeStyles.axaml")
        });
    }
}
