/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
namespace SiaPLC.FbdMini.Services;

/// <summary>
/// Одна копия программы (директива 6, пункт 4). Мьютекс <c>Local\&lt;Program&gt;_SingleInstance</c>
/// живёт всё время работы; вместе с процессом он освобождается сам. Вторая копия
/// окно не открывает: просит первую показать себя и уходит — второго окна не бывает.
/// </summary>
public static class SingleInstance
{
    /// <summary>Префикс локального мьютекса: у каждой программы в сеансе свой.</summary>
    public const string MutexPrefix = "Local\\";

    /// <summary>
    /// Взять мьютекс. Вернулся <c>null</c> — в этой сессии программа уже работает,
    /// и текущий процесс является второй копией.
    /// </summary>
    public static Mutex? Acquire(string programId)
    {
        var mutex = new Mutex(true, MutexPrefix + programId + "_SingleInstance", out var created);
        if (created)
        {
            return mutex;
        }

        mutex.Dispose();
        return null;
    }

    /// <summary>
    /// Попросить первую копию показать окно: <c>POST /api/window</c> до 10 попыток
    /// по 300 мс. Первая копия могла ещё поднимать API — потому и повторяем.
    /// </summary>
    public static bool AskFirstInstance(int port) => AskFirstInstance(port, "window");

    /// <summary>Попросить первую копию выполнить действие: window, projects или show-scheme.</summary>
    public static bool AskFirstInstance(int port, string action)
    {
        var url = "http://127.0.0.1:" + port + "/api/" + action;
        using var client = new HttpClient { Timeout = TimeSpan.FromMilliseconds(900) };
        for (var attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                using var body = new StringContent(string.Empty);
                using var response = client.PostAsync(url, body).GetAwaiter().GetResult();
                if (response.IsSuccessStatusCode)
                {
                    return true;
                }
            }
            catch
            {
                // первая копия ещё не подняла API — ждём и пробуем снова
            }

            Thread.Sleep(300);
        }

        return false;
    }
}
