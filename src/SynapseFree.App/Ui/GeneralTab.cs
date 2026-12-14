using System.Diagnostics;
using SynapseFree.Core.Platform;
using static SynapseFree.App.Ui.UiKit;

namespace SynapseFree.App.Ui;

/// <summary>Startup, elevation, pause and diagnostics.</summary>
internal sealed class GeneralTab : TabPage
{
    private readonly SettingsContext _context;
    private readonly CheckBox _runAtLogon = new() { Text = "Start SynapseFree when I sign in", AutoSize = true };
    private readonly CheckBox _elevatedTask = new() { Text = "Start with admin rights (needed for remaps inside admin windows, asks for UAC once)", AutoSize = true };
    private readonly CheckBox _paused = new() { Text = "Pause all remapping", AutoSize = true };
    private readonly Label _elevation = Label("", wrap: true);
    private bool _loading;

    public GeneralTab(SettingsContext context)
    {
        _context = context;
        Text = "General";

        _runAtLogon.CheckedChanged += (_, _) =>
        {
            if (_loading)
                return;
            try
            {
                StartupManager.SetRunKey(_runAtLogon.Checked);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
            {
                Error(this, ex.Message);
            }
            Reload();
        };
        _elevatedTask.CheckedChanged += (_, _) =>
        {
            if (_loading)
                return;
            bool want = _elevatedTask.Checked;
            if (want && !StartupManager.IsInProtectedLocation())
            {
                Error(this,
                    "To start with admin rights, SynapseFree must run from a folder only administrators can change, so no " +
                    "other program can swap the file Windows starts with admin rights.\n\n" +
                    "Copy the SynapseFree folder to C:\\Program Files\\SynapseFree, start SynapseFree.exe from there, and turn " +
                    "this on again.\n\nRunning from: " + StartupManager.ExecutablePath);
                Reload();
                return;
            }
            if (!StartupManager.SetElevatedTask(want))
                Error(this, "The scheduled task wasn't changed (UAC was cancelled or schtasks failed).");
            else if (want && StartupManager.IsRunKeyEnabled())
                StartupManager.SetRunKey(false); // the task replaces the normal startup entry
            Reload();
        };
        _paused.CheckedChanged += (_, _) =>
        {
            if (!_loading)
                _context.Engine.Paused = _paused.Checked;
        };

        var startup = Group("Startup", Column(_runAtLogon, _elevatedTask, _elevation));
        var control = Group("Remapping", Column(
            _paused,
            Label("You can also pause from the tray icon's menu.", wrap: true)));
        var files = Group("Settings file", Column(
            Label(context.Engine.ConfigPath, wrap: true),
            Row(Button("Open folder", (_, _) => OpenFolder()))));
        var notes = Group("Good to know", Column(Label(
            "Some games with anti-cheat ignore input that software generates (keys, text and macros sent by SynapseFree). " +
            "With admin rights, remaps also reach admin windows. Then the settings live in %ProgramData%\\SynapseFree, " +
            "which only administrators can change, \"Launch program\" actions start without admin rights, and the admin " +
            "startup option is only offered from Program Files, where other programs can't replace SynapseFree.", wrap: true)));

        Controls.Add(Page(startup, control, files, notes));
        Reload();
    }

    public void Reload()
    {
        _loading = true;
        _runAtLogon.Checked = StartupManager.IsRunKeyEnabled();
        _elevatedTask.Checked = StartupManager.IsElevatedTaskEnabled();
        _paused.Checked = _context.Engine.Paused;
        bool elevated = StartupManager.IsProcessElevated();
        _elevation.Text = elevated
            ? "SynapseFree is running with admin rights, so remaps also work in admin windows."
            : "SynapseFree is running without admin rights. Remaps won't reach windows running as administrator.";
        _loading = false;
    }

    private void OpenFolder()
    {
        string folder = Path.GetDirectoryName(_context.Engine.ConfigPath)!;
        Directory.CreateDirectory(folder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true })?.Dispose();
    }
}
