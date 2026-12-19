/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using SiaPLC.FbdMini.Services;

namespace SiaPLC.FbdMini;

/// <summary>
/// Ответ локального API: JSON или файл статики. Страницы и картинки схема берёт
/// из своего web\, виджеты панели — из Standards\widgets.
/// </summary>
public sealed class MiniResponse
{
    public MiniResponse(int status, string contentType, byte[] body)
    {
        Status = status;
        ContentType = contentType;
        Body = body;
    }

    public int Status { get; }

    public string ContentType { get; }

    public byte[] Body { get; }

    public static MiniResponse Json(string json) =>
        new(200, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json));

    public static MiniResponse Json(int status, string json) =>
        new(status, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json));

    public static MiniResponse File(string contentType, byte[] bytes) =>
        new(200, contentType, bytes);
}

/// <summary>
/// Локальный HTTP API без токена: управление мини-редактором снаружи.
/// Простой TCP-сервер, чтобы не требовать URL ACL для HttpListener.
/// Отдаёт JSON API и статику программы (web\ страницы, Standards\widgets для панели).
/// </summary>
public sealed class MiniApi : IDisposable
{
    private readonly int _port;
    private readonly Func<string, string, string, string, MiniResponse> _handler;
    private readonly CancellationTokenSource _cts = new();
    private TcpListener? _listener;

    public MiniApi(int port, Func<string, string, string, string, MiniResponse> handler)
    {
        _port = port;
        _handler = handler;
    }

    public void Start()
    {
        _listener = new TcpListener(IPAddress.Loopback, _port);
        _listener.Start();
        _ = Task.Run(AcceptLoop);
        SessionLog.System($"API: http://127.0.0.1:{_port}/");
    }

    private async Task AcceptLoop()
    {
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                var client = await _listener!.AcceptTcpClientAsync(_cts.Token);
                _ = Task.Run(() => Serve(client));
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                if (!_cts.IsCancellationRequested)
                {
                    SessionLog.System("API accept: " + ex.Message);
                }
            }
        }
    }

    private async Task Serve(TcpClient client)
    {
        using var _ = client;
        try
        {
            await using var stream = client.GetStream();
            var buffer = new byte[8192];
            var received = new MemoryStream();
            var headerEnd = -1;
            while (headerEnd < 0)
            {
                var read = await stream.ReadAsync(buffer, _cts.Token);
                if (read <= 0) return;
                received.Write(buffer, 0, read);
                headerEnd = IndexOfHeaderEnd(received.GetBuffer(), (int)received.Length);
                if (received.Length > 8_000_000) return;
            }

            var raw = received.ToArray();
            var head = Encoding.UTF8.GetString(raw, 0, headerEnd);
            var lines = head.Split("\r\n");
            var requestLine = lines[0].Split(' ');
            if (requestLine.Length < 2) return;
            var method = requestLine[0].ToUpperInvariant();
            var target = requestLine[1];
            var queryIndex = target.IndexOf('?');
            var path = queryIndex >= 0 ? target[..queryIndex] : target;
            var query = queryIndex >= 0 ? target[(queryIndex + 1)..] : string.Empty;
            try
            {
                path = Uri.UnescapeDataString(path);
            }
            catch (UriFormatException)
            {
                // путь с «%» не по правилам — оставляем как пришёл
            }

            var contentLength = 0;
            foreach (var line in lines.Skip(1))
            {
                if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(line["Content-Length:".Length..].Trim(), out var length))
                {
                    contentLength = length;
                }
            }

            // Тело читаем в байтах: кириллица в panel.json не должна рваться на границе буфера.
            var bodyStream = new MemoryStream();
            var initial = raw.Length - (headerEnd + 4);
            if (initial > 0)
            {
                bodyStream.Write(raw, headerEnd + 4, initial);
            }

            while (bodyStream.Length < contentLength)
            {
                var read = await stream.ReadAsync(buffer, _cts.Token);
                if (read <= 0) break;
                bodyStream.Write(buffer, 0, read);
            }

            var bodyLength = contentLength > 0 ? (int)Math.Min(bodyStream.Length, contentLength) : 0;
            var body = bodyLength > 0
                ? Encoding.UTF8.GetString(bodyStream.GetBuffer(), 0, bodyLength)
                : string.Empty;

            MiniResponse response;
            try
            {
                response = _handler(method, path, query, body);
            }
            catch (Exception ex)
            {
                SessionLog.System("API handler: " + ex);
                response = MiniResponse.Json(500, "{\"ok\":false,\"error\":" + JsonSerializer.Serialize(ex.Message) + "}");
            }

            var headBytes = Encoding.UTF8.GetBytes(
                "HTTP/1.1 " + response.Status + " " + Reason(response.Status) + "\r\n" +
                "Content-Type: " + response.ContentType + "\r\n" +
                "Access-Control-Allow-Origin: *\r\n" +
                "Cache-Control: no-store\r\n" +
                "Content-Length: " + response.Body.Length + "\r\n" +
                "Connection: close\r\n\r\n");
            await stream.WriteAsync(headBytes, _cts.Token);
            if (method != "HEAD")
            {
                await stream.WriteAsync(response.Body, _cts.Token);
            }
        }
        catch (Exception ex)
        {
            if (!_cts.IsCancellationRequested)
            {
                SessionLog.System("API serve: " + ex.Message);
            }
        }
    }

    /// <summary>Позиция конца заголовков («\r\n\r\n») или −1, если ещё не пришёл.</summary>
    private static int IndexOfHeaderEnd(byte[] bytes, int length)
    {
        for (var i = 0; i + 3 < length; i++)
        {
            if (bytes[i] == 13 && bytes[i + 1] == 10 && bytes[i + 2] == 13 && bytes[i + 3] == 10)
            {
                return i;
            }
        }

        return -1;
    }

    private static string Reason(int status) => status switch
    {
        200 => "OK",
        204 => "No Content",
        400 => "Bad Request",
        403 => "Forbidden",
        404 => "Not Found",
        405 => "Method Not Allowed",
        500 => "Internal Server Error",
        _ => "OK"
    };

    public void Dispose()
    {
        _cts.Cancel();
        _listener?.Stop();
    }
}
