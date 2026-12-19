/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace SiaPLC.FbdMini.Controls;

/// Тумблер панели: дорожка с кружком, кружок едет влево/вправо.
/// Сделан своим контролом — внутри нарисованной панели штатные тумблеры капризничают.
public sealed class PanelSwitch : Border
{
    private readonly Border _thumb;
    private bool _on;
    private readonly Color _onColor;
    private readonly Color _offColor;

    public event Action<bool>? Toggled;

    public PanelSwitch(bool on, Color onColor, Color offColor)
    {
        _on = on;
        _onColor = onColor;
        _offColor = offColor;

        Width = 46;
        Height = 24;
        CornerRadius = new CornerRadius(12);
        VerticalAlignment = VerticalAlignment.Center;
        Cursor = new Cursor(StandardCursorType.Hand);
        Background = TrackColor();

        _thumb = new Border
        {
            Width = 18,
            Height = 18,
            CornerRadius = new CornerRadius(9),
            Background = Brushes.White,
            HorizontalAlignment = _on ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(3, 0, 3, 0)
        };

        Child = _thumb;

        PointerPressed += (_, e) =>
        {
            e.Handled = true;
            Set(!_on, notify: true);
        };
    }

    public bool IsOn => _on;

    public void Set(bool on, bool notify)
    {
        _on = on;
        Background = TrackColor();
        _thumb.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        if (notify) Toggled?.Invoke(on);
    }

    private IBrush TrackColor() => new SolidColorBrush(_on ? _onColor : _offColor);
}
