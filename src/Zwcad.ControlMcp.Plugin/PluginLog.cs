using System;
using System.IO;
using System.Text;

namespace Zwcad.ControlMcp.Plugin;

internal static class PluginLog
{
    private static readonly object SyncRoot = new object();
    private static readonly string LogDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ZwcadControlMcp");

    public static string LogPath { get; } = Path.Combine(LogDirectory, "plugin.log");

    public static void Write(string message)
    {
        try
        {
            lock (SyncRoot)
            {
                Directory.CreateDirectory(LogDirectory);
                File.AppendAllText(
                    LogPath,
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
