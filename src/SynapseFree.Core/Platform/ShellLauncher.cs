using System.Diagnostics;

namespace SynapseFree.Core.Platform;

/// <summary>Opens files, folders and web links the way double-clicking them would.</summary>
public static class ShellLauncher
{
    /// <summary>
    /// Opens <paramref name="target"/>. If SynapseFree runs as administrator, the desktop shell (which isn't elevated)
    /// opens it, so the browser or program doesn't inherit admin rights.
    /// </summary>
    public static void Open(string target)
    {
        var psi = StartupManager.IsProcessElevated()
            ? new ProcessStartInfo("explorer.exe", $"\"{target}\"") { UseShellExecute = false }
            : new ProcessStartInfo(target) { UseShellExecute = true };
        Process.Start(psi)?.Dispose();
    }
}
