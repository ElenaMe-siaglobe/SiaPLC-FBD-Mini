/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Avalonia.Media;
using SiaPLC.FbdMini;

namespace SiaPLC.FbdMini.Services;

/// <summary>Куда идёт строка журнала: системные события или сборка с библиотеками.</summary>
public enum LogChannel
{
    System,
    Build
}

/// <summary>Тон строки: обычная, предупреждение, ошибка.</summary>
public enum LogKind
{
    Info,
    Warn,
    Error
}

/// <summary>Строка журнала для панели: метка времени с миллисекундами, текст и кисть по тону.</summary>
public sealed class LogRow
{
    /// <summary>Текст без метки времени — по нему же склеиваются подряд идущие повторы.</summary>
    public string Raw { get; init; } = string.Empty;

    /// <summary>Текст для показа и копирования: «21:05:36.123  сборка: …».</summary>
    public string Text { get; init; } = string.Empty;

    public LogKind Kind { get; init; }

    public IBrush Brush => Kind switch
    {
        LogKind.Error => ThemeManager.Br("ThAlarmBrush"),
        LogKind.Warn => ThemeManager.Br("ThWarnBrush"),
        _ => ThemeManager.Br("ThMutedBrush")
    };
}

/// <summary>
/// Журнал сессии для панели под полосой сообщений: два канала и кольцевые буферы.
/// Файл SiaPLC-FBD-Mini.log остаётся единственным местом полной истории — сюда попадает
/// только то, что человеку имеет смысл видеть: события программы и ход сборки.
/// </summary>
public static class SessionLog
{
    private const int Capacity = 2000;
    private static readonly object Gate = new();
    private static readonly List<LogRow>[] Rows = { new(), new() };
    private static readonly int[] Revisions = new int[2];

    /// <summary>Общий секундомер сборки: итог показывается с тремя знаками после точки.</summary>
    private static readonly Stopwatch BuildClock = new();

    /// <summary>Номер изменения канала: по нему панель понимает, что пора перечитать строки.</summary>
    public static int Revision(LogChannel channel)
    {
        lock (Gate)
        {
            return Revisions[(int)channel];
        }
    }

    /// <summary>Снимок строк канала (копия: наружу отдаём без блокировки).</summary>
    public static IReadOnlyList<LogRow> Lines(LogChannel channel)
    {
        lock (Gate)
        {
            return Rows[(int)channel].ToArray();
        }
    }

    /// <summary>Событие программы: схема, проект, порт, API, редактор.</summary>
    public static void System(string text) => Add(LogChannel.System, text);

    /// <summary>
    /// Ход сборки и работа с библиотеками. Каждая строка получает метку времени
    /// с миллисекундами — общую с системной колонкой: «21:05:36.123  Compiling …».
    /// </summary>
    public static void Build(string text) => Add(LogChannel.Build, text);

    /// <summary>Начало сборки: маркер в журнал и запуск общего секундомера для строк.</summary>
    public static void BeginBuild(string marker)
    {
        lock (Gate)
        {
            BuildClock.Restart();
        }

        Build(marker);
    }

    /// <summary>
    /// Конец сборки: остановка секундомера и итоговая строка с точным временем.
    /// Три знака после точки — чтобы на контрасте с компиляцией было видно,
    /// насколько мгновенно отрабатывает сама студия.
    /// </summary>
    public static void EndBuild(bool ok, string message)
    {
        string total;
        lock (Gate)
        {
            total = BuildClock.Elapsed.TotalSeconds.ToString("0.000", CultureInfo.InvariantCulture);
            BuildClock.Stop();
        }

        Add(LogChannel.Build, "сборка: итог — " + (ok ? "успех" : "ошибка") + ": " + message + " · за " + total + " с",
            ok ? null : LogKind.Error);
    }

    public static void Add(LogChannel channel, string text, LogKind? kind = null)
    {
        var raw = (text ?? string.Empty).Trim();
        if (raw.Length == 0)
        {
            return;
        }

        // Полная история — в файл, как и раньше: там своя метка времени, она не дублируется.
        Log.Write(raw);

        // В панели у каждой строки время с миллисекундами — видно, где именно ушло время.
        var stamp = DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
        var tone = kind ?? GuessKind(raw);
        lock (Gate)
        {
            var rows = Rows[(int)channel];

            // Подряд идущие повторы (опрос портов, повторные события) не размножаем.
            if (rows.Count > 0 && rows[^1].Raw == raw)
            {
                return;
            }

            rows.Add(new LogRow { Raw = raw, Text = stamp + "  " + raw, Kind = tone });
            if (rows.Count > Capacity)
            {
                rows.RemoveRange(0, rows.Count - Capacity);
            }

            Revisions[(int)channel]++;
        }
    }

    public static void Clear(LogChannel channel)
    {
        lock (Gate)
        {
            Rows[(int)channel].Clear();
            Revisions[(int)channel]++;
        }
    }

    /// <summary>Все строки канала или только предупреждения с ошибками — для копирования.</summary>
    public static string Text(LogChannel channel, bool errorsOnly = false)
    {
        var builder = new StringBuilder();
        lock (Gate)
        {
            foreach (var row in Rows[(int)channel])
            {
                if (errorsOnly && row.Kind == LogKind.Info)
                {
                    continue;
                }

                builder.AppendLine(row.Text);
            }
        }

        return builder.ToString();
    }

    /// <summary>Тон по тексту: отдельный уровень у строк не запрашиваем — выводим из содержания.</summary>
    private static LogKind GuessKind(string text)
    {
        if (text.Contains("ошибк", StringComparison.OrdinalIgnoreCase)
            || text.Contains("error", StringComparison.OrdinalIgnoreCase)
            || text.Contains("failed", StringComparison.OrdinalIgnoreCase)
            || text.Contains("не удал", StringComparison.OrdinalIgnoreCase)
            || text.Contains("не найден", StringComparison.OrdinalIgnoreCase)
            || text.Contains("не прочитан", StringComparison.OrdinalIgnoreCase))
        {
            return LogKind.Error;
        }

        if (text.Contains("warning", StringComparison.OrdinalIgnoreCase)
            || text.Contains("предупрежд", StringComparison.OrdinalIgnoreCase))
        {
            return LogKind.Warn;
        }

        return LogKind.Info;
    }
}
