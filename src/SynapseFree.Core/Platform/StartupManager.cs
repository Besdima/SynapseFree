using System.Diagnostics;
using Microsoft.Win32;

namespace SynapseFree.Core.Platform;

/// <summary>
/// Start-with-Windows options:
/// <list type="bullet">
/// <item>Normal: HKCU Run key. No admin needed, but remaps won't reach elevated (admin) windows.</item>
/// <item>Elevated: a logon scheduled task with "highest privileges", so hooks and SendInput also work in admin windows.
/// Creating it needs one UAC prompt, and is only allowed when SynapseFree runs from an admin-protected folder (Program
/// Files): a task that starts an exe any program could overwrite would let that program run as administrator.</item>
/// </list>
/// </summary>
public static class StartupManager
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "SynapseFree";
    private const string TaskName = "SynapseFree";

    public static string ExecutablePath => Environment.ProcessPath ?? throw new InvalidOperationException("Unknown process path.");

    public static bool IsRunKeyEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) is string;
    }

    public static void SetRunKey(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled)
            key.SetValue(ValueName, $"\"{ExecutablePath}\" --tray");
        else
            key.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    public static bool IsElevatedTaskEnabled()
    {
        try
        {
            var psi = new ProcessStartInfo("schtasks.exe", $"/Query /TN \"{TaskName}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using var process = Process.Start(psi)!;
            process.WaitForExit(5000);
            return process.HasExited && process.ExitCode == 0;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// True if the executable lives under Program Files, which only administrators can modify. Required for the
    /// elevated task, which otherwise would run whatever a non-admin program put in SynapseFree's folder.
    /// </summary>
    public static bool IsInProtectedLocation(string? path = null)
    {
        string full = Path.GetFullPath(path ?? ExecutablePath);
        foreach (var folder in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
        {
            string root = Environment.GetFolderPath(folder);
            if (root.Length > 0 && full.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    /// <summary>Creates or deletes the elevated logon task (shows a UAC prompt). Returns false if cancelled or failed.</summary>
    /// <exception cref="InvalidOperationException">Creating the task while not in a protected location.</exception>
    public static bool SetElevatedTask(bool enabled)
    {
        if (enabled && !IsInProtectedLocation())
            throw new InvalidOperationException("SynapseFree must be installed under Program Files to start with admin rights.");
        string args = enabled
            ? $"/Create /TN \"{TaskName}\" /TR \"\\\"{ExecutablePath}\\\" --tray\" /SC ONLOGON /RL HIGHEST /F"
            : $"/Delete /TN \"{TaskName}\" /F";
        try
        {
            var psi = new ProcessStartInfo("schtasks.exe", args)
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            using var process = Process.Start(psi)!;
            process.WaitForExit(15000);
            return process.HasExited && process.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false; // UAC prompt cancelled
        }
    }

    private static readonly Lazy<bool> Elevated = new(() =>
    {
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        return new System.Security.Principal.WindowsPrincipal(identity)
            .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
    });

    public static bool IsProcessElevated() => Elevated.Value;
}
