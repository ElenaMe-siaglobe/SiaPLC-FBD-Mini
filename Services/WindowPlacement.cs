/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Runtime.InteropServices;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Точная подгонка окна по физическому прямоугольнику экрана. Avalonia считает
/// размеры в DIP и не знает про невидимые рамки изменения размера (WS_THICKFRAME):
/// из-за них внешний прямоугольник окна и клиентская область расходятся на
/// несколько пикселей — при развороте «на весь экран» слева оставалась полоса.
/// </summary>
internal static class WindowPlacement
{
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoSize = 0x0001;
    private const int SwShow = 5;
    private const int SwRestore = 9;

    private static readonly IntPtr Topmost = new(-1);
    private static readonly IntPtr NotTopmost = new(-2);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr handle, out Rect rect);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr handle, out Rect rect);

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr handle, ref Point point);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr handle, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr handle, int command);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern bool BringWindowToTop(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);

    /// <summary>Прямоугольник в физических пикселях экрана.</summary>
    public readonly record struct Bounds(int X, int Y, int Width, int Height);

    /// <summary>Внешний прямоугольник окна (с рамками) — его и запоминаем для возврата.</summary>
    public static Bounds? Outer(IntPtr handle)
    {
        if (!GetWindowRect(handle, out var rect))
        {
            return null;
        }

        return new Bounds(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
    }

    /// <summary>
    /// Положить клиентскую область ровно в <paramref name="area"/>: невидимые рамки
    /// уходят за край экрана, поэтому ни слева, ни справа полос не остаётся.
    /// </summary>
    public static bool CoverClient(IntPtr handle, Bounds area)
    {
        if (!GetWindowRect(handle, out var window) || !GetClientRect(handle, out var client))
        {
            return false;
        }

        var origin = new Point();
        if (!ClientToScreen(handle, ref origin))
        {
            return false;
        }

        var left = origin.X - window.Left;
        var top = origin.Y - window.Top;
        var right = window.Right - (origin.X + client.Right);
        var bottom = window.Bottom - (origin.Y + client.Bottom);

        return SetWindowPos(handle, Topmost,
            area.X - left,
            area.Y - top,
            area.Width + left + right,
            area.Height + top + bottom,
            SwpNoActivate);
    }

    /// <summary>Вернуть окно на сохранённый внешний прямоугольник и снять Topmost.</summary>
    public static bool RestoreOuter(IntPtr handle, Bounds outer) =>
        SetWindowPos(handle, NotTopmost, outer.X, outer.Y, outer.Width, outer.Height, SwpNoActivate);

    /// <summary>
    /// Поднять окно выше всех. Нужно окнам формы и журнала: после того как окно
    /// убирали в трей и показывали заново, Windows может опустить принадлежащее
    /// окно под владельца — полоса тогда «есть», а на экране её не видно.
    /// </summary>
    public static bool RaiseAboveAll(IntPtr handle) =>
        SetWindowPos(handle, IntPtr.Zero, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);

    /// <summary>
    /// Показать и поднять уже работающее окно на передний план по внешнему запросу
    /// (например, SiaPLC-FBD-Mini нажал «Панель HMI»). Окно из свёрнутого
    /// восстанавливаем, обычное не разворачиваем. Windows не даёт фоновому
    /// процессу произвольно менять foreground, поэтому на время вызова
    /// присоединяем входную очередь к потоку текущего активного окна.
    /// </summary>
    public static bool BringToForeground(IntPtr handle)
    {
        if (handle == IntPtr.Zero)
        {
            return false;
        }

        ShowWindow(handle, IsIconic(handle) ? SwRestore : SwShow);
        if (GetForegroundWindow() == handle)
        {
            return true;
        }

        var foregroundThread = GetWindowThreadProcessId(GetForegroundWindow(), out _);
        var currentThread = GetCurrentThreadId();
        var attached = foregroundThread != 0 && foregroundThread != currentThread
            && AttachThreadInput(currentThread, foregroundThread, true);
        try
        {
            BringWindowToTop(handle);
            SetForegroundWindow(handle);
        }
        finally
        {
            if (attached)
            {
                AttachThreadInput(currentThread, foregroundThread, false);
            }
        }

        return GetForegroundWindow() == handle;
    }
}
