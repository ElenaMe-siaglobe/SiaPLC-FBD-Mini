/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using SkiaSharp;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Экспорт кадров витрины из самой программы: Win32-снимок уже отрисованного окна
/// (ровно по внешнему контуру, без подложек) переводится в WebP тем же Skia, что
/// рисует интерфейс. PNG и WebP — один и тот же кадр, без внешнего фотоаппарата.
/// </summary>
public static class ShowcaseExport
{
    /// <summary>
    /// Закрасить в уже снятом PNG области видимых подписей/полей, содержащих личные
    /// пути или IPv4. Цвет берётся из соседних пикселей кадра; UI и настройки не меняются.
    /// Возвращает число обработанных областей.
    /// </summary>
    public static int RedactPrivateText(Window window, string path, int width, int height)
    {
        static bool Private(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            return Regex.IsMatch(text, @"(?i)(?:^|[^a-z0-9])[a-z]:[\\/]")
                || Regex.IsMatch(text, @"\\\\[A-Za-z0-9_.-]+\\")
                || Regex.IsMatch(text, @"(?<![\d.])(?:25[0-5]|2[0-4]\d|1?\d?\d)(?:\.(?:25[0-5]|2[0-4]\d|1?\d?\d)){3}(?![\d.])");
        }

        // WindowShot отдаёт физические пиксели (при 125% — в 1,25 раза больше DIP),
        // а координаты визуального дерева — в DIP. Пересчитываем их в пиксели кадра.
        var baseW = window.Bounds.Width > 1 ? window.Bounds.Width : width;
        var baseH = window.Bounds.Height > 1 ? window.Bounds.Height : height;
        var boxes = new List<(Rect Rect, bool Field)>();
        foreach (var control in window.GetVisualDescendants())
        {
            if (!control.IsEffectivelyVisible) continue;
            string? text = control switch
            {
                TextBox box => box.Text,
                TextBlock block => block.Text,
                _ => null
            };
            if (!Private(text)) continue;
            var origin = control.TranslatePoint(new Point(0, 0), window);
            if (origin is null || control.Bounds.Width <= 0 || control.Bounds.Height <= 0) continue;
            var r = new Rect(origin.Value, control.Bounds.Size).Intersect(new Rect(0, 0, baseW, baseH));
            if (r.Width < 1 || r.Height < 1) continue;
            boxes.Add((r, control is TextBox));
        }
        if (boxes.Count == 0) return 0;

        using var src = SKBitmap.Decode(path);
        if (src is null) return 0;
        using var surface = SKSurface.Create(new SKImageInfo(src.Width, src.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        if (surface is null) return 0;
        var canvas = surface.Canvas;
        canvas.DrawBitmap(src, 0, 0);
        var sx = src.Width / baseW;
        var sy = src.Height / baseH;
        using var paint = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = false };
        foreach (var item in boxes)
        {
            var r = item.Field ? item.Rect.Deflate(1.5) : item.Rect.Inflate(1.0);
            var px = Math.Clamp((int)Math.Floor(r.Left * sx), 0, src.Width - 1);
            var py = Math.Clamp((int)Math.Floor(r.Top * sy), 0, src.Height - 1);
            var pw = Math.Clamp((int)Math.Ceiling(r.Width * sx), 1, src.Width - px);
            var ph = Math.Clamp((int)Math.Ceiling(r.Height * sy), 1, src.Height - py);
            var bx = item.Field
                ? Math.Clamp(px + 3, 0, src.Width - 1)
                : Math.Clamp(px - 2, 0, src.Width - 1);
            var by = Math.Clamp(py + ph / 2, 0, src.Height - 1);
            var bg = src.GetPixel(bx, by);
            paint.Color = new SKColor(bg.Red, bg.Green, bg.Blue, 255);
            canvas.DrawRect(new SKRect(px, py, px + pw, py + ph), paint);
        }
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        if (data is null) return 0;
        using var output = File.Create(path);
        data.SaveTo(output);
        return boxes.Count;
    }

    public static (int Width, int Height) RasterSize(string path)
    {
        try
        {
            using var bitmap = SKBitmap.Decode(path);
            return bitmap is null ? (0, 0) : (bitmap.Width, bitmap.Height);
        }
        catch
        {
            return (0, 0);
        }
    }

    public static bool TryWebp(string pngPath, string webpPath, int quality, out string error)
    {
        error = "";
        try
        {
            using var bitmap = SKBitmap.Decode(pngPath);
            if (bitmap is null)
            {
                error = "PNG не прочитан";
                return false;
            }

            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Webp, Math.Clamp(quality, 1, 100));
            if (data is null)
            {
                error = "WebP не закодирован";
                return false;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(webpPath) ?? ".");
            using var output = File.Create(webpPath);
            data.SaveTo(output);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }
}
