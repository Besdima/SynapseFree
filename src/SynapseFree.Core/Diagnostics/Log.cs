using System.Text;
using SynapseFree.Core.Platform;

namespace SynapseFree.Core.Diagnostics;

/// <summary>
/// A small troubleshooting log: one file per day in %LOCALAPPDATA%\SynapseFree\logs, kept for
/// <see cref="KeepDays"/> days and capped at <see cref="MaxFileBytes"/> per file.
/// <para>
/// Privacy: never log the keys someone presses, text that gets typed, or macro contents. Log what SynapseFree does
/// (devices, settings, button programming, errors), not what the user types.
/// </para>
/// Logging never throws: if the log can't be written, it switches itself off.
/// </summary>
public static class Log
{
    public const int KeepDays = 14;
    public const long MaxFileBytes = 10 * 1024 * 1024;

    private static readonly object Gate = new();
    private static string? _folder;
    private static string _trustedRoot = "";
    private static FileStream? _stream;
    private static DateOnly _day;
    private static bool _disabled;
    private static bool _capped;

    public static string DefaultFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SynapseFree", "logs");

    /// <summary>The logs folder (also before <see cref="Initialize"/>, for display).</summary>
    public static string Folder => _folder ?? DefaultFolder;

    /// <summary>The current log file, or null if logging isn't running.</summary>
    public static string? CurrentFile { get; private set; }

    /// <summary>Starts logging. Until this is called, log calls do nothing (e.g. in tests).</summary>
    /// <param name="folder">Logs folder; defaults to <see cref="DefaultFolder"/>.</param>
    /// <param name="trustedRoot">Folder above which links are not checked; defaults to %LOCALAPPDATA%.</param>
    public static void Initialize(string? folder = null, string? trustedRoot = null)
    {
        lock (Gate)
        {
            Close();
            _folder = folder ?? DefaultFolder;
            _trustedRoot = trustedRoot ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            _disabled = false;
        }
        DeleteOldLogs();
    }

    public static void Info(string message) => Write("INFO", message);

    public static void Warn(string message) => Write("WARN", message);

    public static void Error(string message, Exception? exception = null) =>
        Write("ERROR", exception is null ? message : $"{message}{Environment.NewLine}{exception}");

    /// <summary>Flushes and closes the current file (on exit).</summary>
    public static void Close()
    {
        lock (Gate)
        {
            _stream?.Dispose();
            _stream = null;
            CurrentFile = null;
        }
    }

    private static void Write(string level, string message)
    {
        lock (Gate)
        {
            if (_folder is null || _disabled)
                return;
            try
            {
                var now = DateTime.Now; // cwm:ignore AP004 -- log timestamps are local time for the reader
                var today = DateOnly.FromDateTime(now);
                if (_stream is null || today != _day)
                {
                    _stream?.Dispose();
                    CurrentFile = Path.Combine(_folder, $"synapsefree-{today:yyyy-MM-dd}.log");
                    string file = CurrentFile, root = _trustedRoot;
                    // Without admin rights even in admin mode: a planted link can't point the log at a protected file.
                    _stream = ReducedRights.Run(() => SafeFileAppender.OpenAppend(file, root));
                    _day = today;
                    _capped = false;
                }

                if (_capped)
                    return;
                string line = $"{now:yyyy-MM-dd HH:mm:ss.fff} {level,-5} {message}";
                if (_stream.Length > MaxFileBytes)
                {
                    _capped = true;
                    line = $"{now:yyyy-MM-dd HH:mm:ss.fff} WARN  Log size limit reached; nothing more is logged today.";
                }
                byte[] bytes = Encoding.UTF8.GetBytes(line + Environment.NewLine);
                _stream.Write(bytes);
                _stream.Flush();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
            {
                _disabled = true; // logging must never break the app
                _stream?.Dispose();
                _stream = null;
            }
        }
    }

    /// <summary>Deletes logs older than <see cref="KeepDays"/>, without admin rights (the folder belongs to the user).</summary>
    private static void DeleteOldLogs()
    {
        try
        {
            ReducedRights.Run(DeleteOldLogsCore);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            // Old logs stay; nothing else depends on this.
        }
    }

    private static void DeleteOldLogsCore()
    {
        try
        {
            var folder = new DirectoryInfo(Folder);
            if (!folder.Exists || folder.Attributes.HasFlag(FileAttributes.ReparsePoint))
                return;
            var cutoff = DateTime.Now.AddDays(-KeepDays); // cwm:ignore AP004 -- compared with local file times
            foreach (var file in folder.EnumerateFiles("synapsefree-*.log"))
            {
                if (file.LastWriteTime < cutoff && !file.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    file.Delete();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Old logs stay; nothing else depends on this.
        }
    }
}
