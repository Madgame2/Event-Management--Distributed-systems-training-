using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Server.Application.Cluster;

/// <summary>
/// Журнал работы узлов: формат "[HH:mm:ss.fff] сообщение".
/// Пишет в память, консоль и файл; событие LineWritten можно использовать
/// для отправки строк журнала клиентам по WebSocket.
/// </summary>
public sealed class ClusterLogger
{
    private const int MaxLines = 2000;

    private readonly ConcurrentQueue<string> _lines = new();
    private readonly object _fileLock = new();
    private readonly string? _filePath;
    private readonly bool _writeToConsole;

    public event Action<string>? LineWritten;

    public ClusterLogger(string? filePath = null, bool writeToConsole = false)
    {
        _filePath = filePath;
        _writeToConsole = writeToConsole;
    }

    public void Log(string message)
    {
        var line = $"[{DateTime.Now:HH:mm:ss.fff}] {message}";

        _lines.Enqueue(line);
        while (_lines.Count > MaxLines && _lines.TryDequeue(out _)) { }

        if (_writeToConsole)
            Console.WriteLine(line);

        if (_filePath is not null)
        {
            try
            {
                lock (_fileLock)
                    File.AppendAllText(_filePath, line + Environment.NewLine);
            }
            catch (IOException) { /* журнал не должен ронять систему */ }
        }

        try { LineWritten?.Invoke(line); }
        catch { /* ошибка подписчика не должна ломать узлы */ }
    }

    public IReadOnlyList<string> Snapshot() => _lines.ToArray();

    public IReadOnlyList<string> Last(int count) =>
        _lines.ToArray().TakeLast(Math.Max(1, count)).ToList();
}
