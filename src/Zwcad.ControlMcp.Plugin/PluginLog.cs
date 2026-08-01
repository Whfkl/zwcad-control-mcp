using System;
using System.IO;
using System.Text;

namespace Zwcad.ControlMcp.Plugin;

internal static class PluginLog
{
    private static readonly object SyncRoot = new object();
    private static string? _logDirectory;

    public static string? LogPath { get; private set; }

    public static void Initialize(string dataDirectory)
    {
        lock (SyncRoot)
        {
            _logDirectory = Path.Combine(dataDirectory, "logs");
            LogPath = Path.Combine(_logDirectory, "plugin.log");
        }
    }

    public static void Write(string message)
    {
        try
        {
            lock (SyncRoot)
            {
                if (string.IsNullOrWhiteSpace(_logDirectory) ||
                    string.IsNullOrWhiteSpace(LogPath))
                {
                    return;
                }

                Directory.CreateDirectory(_logDirectory);
                File.AppendAllText(
                    LogPath!,
                    $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}",
                    new UTF8Encoding(false));
            }
        }
        catch
        {
            // Diagnostics must never interfere with CAD execution.
        }
    }
}
