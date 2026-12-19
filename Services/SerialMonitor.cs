/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.IO.Ports;
using System.Text;
using SiaPLC.FbdMini.Services;

namespace SiaPLC.FbdMini;

/// <summary>
/// Живой Serial-монитор: 8-N-1, построчное чтение в фоновом потоке.
/// Порт открывается только явным Open(...) из команды человека; сам класс
/// никогда не открывает порт в конструкторе и не восстанавливает его после Close().
/// </summary>
public sealed class SerialMonitor : IDisposable
{
    private readonly object _gate = new();
    private SerialPort? _port;
    private Thread? _reader;
    private volatile bool _running;

    public event Action<string>? Data;

    public event Action<bool, string>? StateChanged;

    public bool IsOpen
    {
        get
        {
            lock (_gate)
            {
                return _port?.IsOpen == true;
            }
        }
    }

    public string? PortName
    {
        get
        {
            lock (_gate)
            {
                return _port?.PortName;
            }
        }
    }

    /// <summary>Скорость последнего успешного открытия; для закрытого монитора
    /// актуальную выбранную скорость держит MainWindow.</summary>
    public int Baud { get; private set; }

    public bool Open(string portName, int baud, bool dtr, bool rts)
    {
        if (string.IsNullOrWhiteSpace(portName))
        {
            StateChanged?.Invoke(false, Loc.T("порт не выбран"));
            return false;
        }

        CloseCore(notify: false);
        SerialPort? port = null;
        try
        {
            port = new SerialPort(portName, baud, Parity.None, 8, StopBits.One)
            {
                DtrEnable = dtr,
                RtsEnable = rts,
                Handshake = Handshake.None,
                NewLine = "\n",
                ReadTimeout = 200,
                WriteTimeout = 500,
                Encoding = new UTF8Encoding(false),
            };
            port.Open();
            lock (_gate)
            {
                _port = port;
                _running = true;
            }

            Baud = baud;
            _reader = new Thread(ReadLoop) { IsBackground = true, Name = "FBD-Serial" };
            _reader.Start(port);
            StateChanged?.Invoke(true, Loc.T("монитор открыт"));
            return true;
        }
        catch (Exception ex)
        {
            try { port?.Close(); } catch { }
            try { port?.Dispose(); } catch { }
            lock (_gate)
            {
                if (ReferenceEquals(_port, port))
                {
                    _port = null;
                    _reader = null;
                    _running = false;
                }
            }

            StateChanged?.Invoke(false,
                Loc.T("Не удалось открыть COM-порт") + " " + portName + ": " + ex.Message);
            return false;
        }
    }

    public void Close() => CloseCore(notify: true);

    /// <summary>
    /// Короткий импульс сброса по RTS, пока порт открыт: после него плата
    /// печатает журнал загрузки и строку FBD:IP=. Как в SiaPLC-Flasher.
    /// </summary>
    public void PulseReset()
    {
        SerialPort? port;
        lock (_gate)
        {
            port = _port;
        }

        if (port is null || !port.IsOpen)
        {
            return;
        }

        try
        {
            // CH343/CH340 на ESP32: RTS дёргает EN (активный низкий), DTR отпускаем.
            port.DtrEnable = false;
            port.RtsEnable = true;
            Thread.Sleep(140);
            port.RtsEnable = false;
            Thread.Sleep(60);
        }
        catch
        {
            // плата могла уже перезагрузиться сама
        }
    }

    private void CloseCore(bool notify)
    {
        SerialPort? port;
        Thread? reader;
        lock (_gate)
        {
            _running = false;
            port = _port;
            _port = null;
            reader = _reader;
            _reader = null;
        }

        if (reader is not null && reader != Thread.CurrentThread)
        {
            try
            {
                reader.Join(600);
            }
            catch
            {
                // поток чтения мог уже завершиться
            }
        }

        try
        {
            port?.Close();
            port?.Dispose();
        }
        catch
        {
            // порт мог быть уже закрыт после обрыва
        }

        if (notify)
        {
            StateChanged?.Invoke(false, Loc.T("монитор закрыт"));
        }
    }

    /// <summary>Ошибка чтения: освобождаем именно этот экземпляр порта и уведомляем UI.
    /// Если читатель уже устарел (порт успели заменить новым Open), его ошибку игнорируем.</summary>
    private void FailPort(SerialPort port, Exception ex)
    {
        bool current;
        lock (_gate)
        {
            current = ReferenceEquals(_port, port);
            if (current)
            {
                _running = false;
                _port = null;
                _reader = null;
            }
        }

        if (!current)
        {
            return;
        }

        try { port.Close(); } catch { }
        try { port.Dispose(); } catch { }

        StateChanged?.Invoke(false,
            Loc.T("COM-порт закрыт из-за ошибки") + ": " + ex.Message);
    }

    private void ReadLoop(object? state)
    {
        var port = (SerialPort)state!;
        var line = new List<byte>(256);
        var buffer = new byte[512];

        while (_running)
        {
            try
            {
                var count = port.Read(buffer, 0, buffer.Length);
                for (var i = 0; i < count; i++)
                {
                    var value = buffer[i];
                    if (value == (byte)'\n')
                    {
                        if (line.Count > 0 && line[^1] == (byte)'\r')
                        {
                            line.RemoveAt(line.Count - 1);
                        }

                        var text = Encoding.UTF8.GetString(line.ToArray());
                        line.Clear();
                        if (text.Length > 0)
                        {
                            Data?.Invoke(text + "\n");
                        }
                    }
                    else
                    {
                        line.Add(value);
                        if (line.Count > 4096)
                        {
                            var text = Encoding.UTF8.GetString(line.ToArray());
                            line.Clear();
                            Data?.Invoke(text);
                        }
                    }
                }
            }
            catch (TimeoutException)
            {
                // штатный таймаут чтения: даём шанс закрыться
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
            {
                FailPort(port, ex);
                break;
            }
            catch (Exception ex)
            {
                FailPort(port, ex);
                break;
            }
        }

        if (line.Count > 0)
        {
            Data?.Invoke(Encoding.UTF8.GetString(line.ToArray()));
        }
    }

    public void Dispose() => Close();
}
