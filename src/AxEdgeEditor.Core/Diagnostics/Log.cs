using System.Collections.Concurrent;
using System.Globalization;

namespace AxEdgeEditor.Core.Diagnostics;

/// <summary>
/// Minimal thread-safe file log: %LOCALAPPDATA%\AxEdgeEditor\logs\editor-yyyyMMdd.log.
/// Writes happen on a background thread so MIDI code never waits for the disk.
/// </summary>
public static class Log
{
    private static readonly BlockingCollection<string> Queue = new();
    private static readonly Thread Writer;

    public static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AxEdgeEditor", "logs");

    public static string CurrentFile => Path.Combine(Folder, $"editor-{DateTime.Now:yyyyMMdd}.log");

    /// <summary>Set false to silence (tests).</summary>
    public static bool Enabled { get; set; } = true;

    static Log()
    {
        Writer = new Thread(WriteLoop) { IsBackground = true, Name = "Log" };
        Writer.Start();
    }

    public static void Info(string area, string message) => Add("INFO", area, message);
    public static void Warn(string area, string message) => Add("WARN", area, message);
    public static void Error(string area, string message, Exception? ex = null) =>
        Add("ERROR", area, ex is null ? message : $"{message}: {ex.GetType().Name}: {ex.Message}");

    private static void Add(string level, string area, string message)
    {
        if (!Enabled) return;
        Queue.Add($"{DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture)} {level,-5} [{area}] {message} (t{Environment.CurrentManagedThreadId})");
    }

    private static void WriteLoop()
    {
        foreach (var line in Queue.GetConsumingEnumerable())
        {
            try
            {
                Directory.CreateDirectory(Folder);
                File.AppendAllText(CurrentFile, line + Environment.NewLine);
            }
            catch (Exception)
            {
                // logging must never break the app
            }
        }
    }

    /// <summary>Short hex for SysEx (first and last bytes) to keep lines readable.</summary>
    public static string Hex(ReadOnlySpan<byte> data, int max = 24) =>
        data.Length <= max
            ? Convert.ToHexString(data)
            : $"{Convert.ToHexString(data[..(max - 4)])}…{Convert.ToHexString(data[^4..])} ({data.Length} B)";
}
