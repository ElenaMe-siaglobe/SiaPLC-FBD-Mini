/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using SiaPLC.FbdMini.Services;

namespace SiaPLC.FbdMini.Controls;

/// <summary>
/// Плоская кнопка-плашка панели: рамка, скругление, наведение и «включённое» состояние.
/// Сделана Border-ом, а не Button, по той же причине, что и тумблер кита: внутри
/// нарисованной тёмной панели штатная кнопка тянет за собой светлую тему и «толстеет»
/// рамкой при наведении. Здесь у плашки одна геометрия в любом состоянии.
/// </summary>
public sealed class Chip : Border
{
    private readonly TextBlock _label;
    private readonly bool _accentWhenOn;
    private bool _on;
    private bool _hover;
    private bool _pressed;

    /// <summary>Нажатие: одна и та же точка входа и у кнопок панели, и у переключателей.</summary>
    public event Action? Click;

    /// <param name="caption">Подпись плашки.</param>
    /// <param name="accentWhenOn">Включённая плашка становится акцентной (переключатель режима).</param>
    /// <param name="fontSize">Размер шрифта подписи; по умолчанию как у панели инструментов.</param>
    public Chip(string caption, bool accentWhenOn = false, double fontSize = 13)
    {
        _accentWhenOn = accentWhenOn;

        Height = 30;
        Padding = new Thickness(12, 0, 12, 0);
        CornerRadius = new CornerRadius(8);
        BorderThickness = new Thickness(1);
        VerticalAlignment = VerticalAlignment.Center;
        Cursor = new Cursor(StandardCursorType.Hand);
        AutomationProperties.SetName(this, caption);

        Child = _label = new TextBlock
        {
            Text = caption,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        SetFontSize(fontSize);

        PointerEntered += (_, _) => { _hover = true; Paint(); };
        PointerExited += (_, _) => { _hover = false; _pressed = false; Paint(); };
        PointerPressed += (_, e) =>
        {
            e.Handled = true;
            _pressed = true;
            Paint();
        };
        PointerReleased += (_, _) =>
        {
            var wasPressed = _pressed;
            _pressed = false;
            Paint();
            if (wasPressed)
            {
                Click?.Invoke();
            }
        };

        Paint();
    }

    /// <summary>
    /// Размер шрифта плашки задаёт окно-владелец из пользовательских настроек.
    /// Высота и боковые поля растут вместе с ним, чтобы крупный шрифт не обрезался.
    /// </summary>
    public void SetFontSize(double fontSize)
    {
        var size = fontSize > 4 ? fontSize : 13;
        _label.FontSize = size;
        Height = Math.Max(30, Math.Ceiling(size + 17));
        var pad = Math.Max(12, Math.Round(size * 0.82));
        Padding = new Thickness(pad, 0, pad, 0);
    }

    /// <summary>Включённое состояние — для переключателей (плата / ПК-стенд).</summary>
    public bool IsOn => _on;

    public void SetOn(bool on)
    {
        _on = on;
        Paint();
    }

    public void SetCaption(string caption)
    {
        _label.Text = caption;
        AutomationProperties.SetName(this, caption);
    }

    private void Paint()
    {
        var accent = _on && _accentWhenOn;
        // Цвета — из активной темы (ThemeManager); меняются вместе со всем окном.
        Background = accent
            ? ThemeManager.Br(_pressed || _hover ? "ThAccentHoverBrush" : "ThAccentBrush")
            : ThemeManager.Br(_pressed ? "ThPanelAltBrush" : _hover ? "ThAccentSoftBrush" : "ThPanelAltBrush");
        BorderBrush = ThemeManager.Br(accent ? "ThAccentBrush" : "ThLineStrongBrush");
        _label.Foreground = ThemeManager.Br(accent ? "ThAccentTextBrush" : "ThTextBrush");
    }
}
