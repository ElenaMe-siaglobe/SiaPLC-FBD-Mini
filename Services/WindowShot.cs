/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Снимок ВСЕГО окна программы — с шапкой, панелями и полосами, без обрезки.
/// Рисует сама Windows (PrintWindow с полным содержимым), поэтому окно может быть
/// закрыто другими и всё равно попадёт в кадр целиком.
/// </summary>
public static class WindowShot
{
    private const uint PwRenderFullContent = 0x00000002;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public uint ClrUsed;
        public uint ClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        public BitmapInfoHeader Header;
        public uint Colors;
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hWnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr hWnd, ref Point point);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hWnd, int attribute, out Rect value, int size);

    [DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int width, int height);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr obj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern int GetDIBits(
        IntPtr hdc, IntPtr bitmap, uint start, uint lines, byte[] bits, ref BitmapInfo info, uint usage);

    /// <summary>Сохранить окно в PNG. Возвращает путь к файлу или null.</summary>
    public static string? Capture(IntPtr hwnd, string file)
    {
        if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var rect))
        {
            return null;
        }

        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0)
        {
            return null;
        }

        // GetWindowRect включает невидимые края DWM (снаружи реального контура окна).
        // Клиентская область — ровно та форма, которую рисует программа: её экранный
        // прямоугольник и есть внешний контур. DWM extended bounds — только запасной
        // ориентир: у обычного окна он бывает на 1 px шире клиентской области.
        var offsetX = 0;
        var offsetY = 0;
        var outWidth = width;
        var outHeight = height;
        try
        {
            var client = new Rect();
            var origin = new Point();
            var clientOk = GetClientRect(hwnd, out client) && ClientToScreen(hwnd, ref origin)
                && client.Right > client.Left && client.Bottom > client.Top;
            if (clientOk)
            {
                var left = origin.X - rect.Left;
                var top = origin.Y - rect.Top;
                var right = left + client.Right - client.Left;
                var bottom = top + client.Bottom - client.Top;
                if (left >= 0 && top >= 0 && right <= width && bottom <= height)
                {
                    offsetX = left;
                    offsetY = top;
                    outWidth = right - left;
                    outHeight = bottom - top;
                    clientOk = true;
                }
                else clientOk = false;
            }
            if (!clientOk && DwmGetWindowAttribute(hwnd, 9, out var visible, Marshal.SizeOf<Rect>()) == 0)
            {
                var left = visible.Left - rect.Left;
                var top = visible.Top - rect.Top;
                var right = visible.Right - rect.Left;
                var bottom = visible.Bottom - rect.Top;
                if (left >= 0 && top >= 0 && right <= width && bottom <= height
                    && right > left && bottom > top)
                {
                    offsetX = left;
                    offsetY = top;
                    outWidth = right - left;
                    outHeight = bottom - top;
                }
            }
        }
        catch
        {
            // Старая Windows без DWM — остаётся прямоугольник окна целиком.
        }

        var screenDc = GetDC(IntPtr.Zero);
        var memoryDc = CreateCompatibleDC(screenDc);
        var bitmap = CreateCompatibleBitmap(screenDc, width, height);
        var previous = SelectObject(memoryDc, bitmap);
        try
        {
            if (!PrintWindow(hwnd, memoryDc, PwRenderFullContent))
            {
                return null;
            }

            var info = new BitmapInfo
            {
                Header = new BitmapInfoHeader
                {
                    Size = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
                    Width = width,
                    Height = -height, // сверху вниз: так строки идут как в памяти кадра
                    Planes = 1,
                    BitCount = 32,
                    Compression = 0
                }
            };

            var stride = width * 4;
            var pixels = new byte[stride * height];
            if (GetDIBits(memoryDc, bitmap, 0, (uint)height, pixels, ref info, 0) == 0)
            {
                return null;
            }

            var dir = Path.GetDirectoryName(file);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            using var frame = new WriteableBitmap(
                new PixelSize(outWidth, outHeight), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
            using (var buffer = frame.Lock())
            {
                for (var row = 0; row < outHeight; row++)
                {
                    Marshal.Copy(pixels, (row + offsetY) * stride + offsetX * 4,
                        buffer.Address + row * buffer.RowBytes, outWidth * 4);
                }
            }

            using var stream = File.Create(file);
            frame.Save(stream);
            return file;
        }
        catch
        {
            return null;
        }
        finally
        {
            SelectObject(memoryDc, previous);
            DeleteObject(bitmap);
            DeleteDC(memoryDc);
            ReleaseDC(IntPtr.Zero, screenDc);
        }
    }
}
