using SynapseFree.App.Ui;
using SynapseFree.Core;
using SynapseFree.Core.Platform;

namespace SynapseFree.App;

/// <summary>The tray icon, its menu, and the app's background wiring (device changes, foreground app, single instance).</summary>
internal sealed class TrayContext : ApplicationContext
{
    private readonly Control _invoker;
    private readonly Engine _engine;
    private readonly NotifyIcon _tray;
    private readonly ForegroundWatcher _foreground;
    private readonly DeviceChangeWindow _deviceWindow;
    private readonly System.Windows.Forms.Timer _deviceDebounce;
    private readonly EventWaitHandle _showSignal;
    private readonly RegisteredWaitHandle _showWait;
    private readonly Icon _activeIcon = IconFactory.Create(paused: false);
    private readonly Icon _pausedIcon = IconFactory.Create(paused: true);
    private SettingsForm? _settings;
    private readonly HashSet<ushort> _arrivedDevices = [];

    public TrayContext(bool showSettings)
    {
        _invoker = new Control();
        _invoker.CreateControl();

        _engine = new Engine();
        _engine.Notification += message => Ui(() => Balloon(message, ToolTipIcon.Warning));
        _engine.ProfileChanged += profile => Ui(() =>
        {
            UpdateTray();
            _settings?.OnActiveProfileChanged();
            Balloon($"Profile: {profile.Name}", ToolTipIcon.Info);
        });
        _engine.PlateChanged += plate => Ui(() =>
        {
            _settings?.OnPlateChanged();
            if (plate is not null)
                Balloon($"Side plate: {SynapseFree.Core.Config.NagaButton.PlateName(plate)}", ToolTipIcon.Info);
        });
        _engine.DpiChanged += dpi => Ui(() =>
        {
            UpdateTray();
            _settings?.OnDpiChanged(dpi);
        });

        _tray = new NotifyIcon { Icon = _activeIcon, Visible = true, ContextMenuStrip = new ContextMenuStrip() };
        _tray.ContextMenuStrip.Opening += (_, e) =>
        {
            BuildMenu(_tray.ContextMenuStrip);
            // WinForms pre-cancels opening a menu that has no items, which it doesn't until BuildMenu fills it.
            // Without this the first right-click shows nothing and only the second one works.
            e.Cancel = false;
        };
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                ShowSettings();
        };

        try
        {
            _engine.Start();
        }
        catch (Exception ex) // cwm:ignore AP005 -- startup boundary: tell the user instead of crashing silently
        {
            MessageBox.Show($"SynapseFree could not start its keyboard hook:\n\n{ex.Message}", "SynapseFree",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        _foreground = new ForegroundWatcher();
        // Raised on the UI thread; switching there keeps config access on one thread while settings are edited.
        _foreground.ForegroundAppChanged += name => _engine.OnForegroundApp(name);
        Microsoft.Win32.SystemEvents.PowerModeChanged += OnPowerModeChanged;

        _deviceDebounce = new System.Windows.Forms.Timer { Interval = 1500 };
        _deviceDebounce.Tick += (_, _) =>
        {
            _deviceDebounce.Stop();
            var arrived = _arrivedDevices.ToArray();
            _arrivedDevices.Clear();
            Task.Run(() =>
            {
                _engine.OnDevicesChanged(arrived);
                Ui(() =>
                {
                    UpdateTray();
                    _settings?.OnDevicesChanged();
                });
            });
        };
        _deviceWindow = new DeviceChangeWindow();
        _deviceWindow.ExitRequested += ExitThread;
        _deviceWindow.RazerDeviceArrived += productId => _arrivedDevices.Add(productId); // UI thread, like the debounce
        _deviceWindow.DevicesChanged += () =>
        {
            _deviceDebounce.Stop();
            _deviceDebounce.Start();
        };

        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowSettingsEventName);
        _showWait = ThreadPool.RegisterWaitForSingleObject(_showSignal, (_, _) => Ui(ShowSettings), null, Timeout.Infinite, executeOnlyOnce: false);

        UpdateTray();
        if (showSettings)
            ShowSettings();
        if (_engine.LoadWarning is { } warning)
            MessageBox.Show(warning, "SynapseFree", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        if (_engine.NeedsProtectedImport && ImportSettingsDialog.Offer(null, _engine, firstStart: true))
            _settings?.OnActiveProfileChanged();
    }

    private void Ui(Action action)
    {
        if (_invoker.IsDisposed)
            return;
        try
        {
            _invoker.BeginInvoke(action);
        }
        catch (InvalidOperationException)
        {
            // Shutting down.
        }
    }

    private void UpdateTray()
    {
        var profile = _engine.Config.Active;
        int dpi = profile.DpiStages[profile.ActiveDpiStage];
        string state = _engine.Paused ? " (paused)" : "";
        string text = $"SynapseFree{state}\nProfile: {profile.Name}\nDPI: {dpi}";
        _tray.Text = text.Length > 127 ? text[..127] : text;
        _tray.Icon = _engine.Paused ? _pausedIcon : _activeIcon;
    }

    private void Balloon(string message, ToolTipIcon icon)
    {
        _tray.ShowBalloonTip(2500, "SynapseFree", message, icon);
    }

    private void BuildMenu(ContextMenuStrip menu)
    {
        menu.Items.Clear();
        menu.Items.Add(new ToolStripMenuItem(_engine.Mouse.Description) { Enabled = false });
        menu.Items.Add(new ToolStripSeparator());

        var profiles = new ToolStripMenuItem("Profile");
        foreach (var profile in _engine.Config.Profiles)
        {
            string name = profile.Name;
            profiles.DropDownItems.Add(new ToolStripMenuItem(name, null, (_, _) => _engine.SwitchProfile(name))
            {
                Checked = profile == _engine.Config.Active,
            });
        }
        menu.Items.Add(profiles);

        menu.Items.Add(new ToolStripMenuItem("Pause remapping", null, (_, _) =>
        {
            _engine.Paused = !_engine.Paused;
            UpdateTray();
        })
        { Checked = _engine.Paused });

        menu.Items.Add(new ToolStripMenuItem("Settings…", null, (_, _) => ShowSettings()));
        menu.Items.Add(new ToolStripMenuItem("Open logs folder", null, (_, _) => OpenLogsFolder()));
        menu.Items.Add(new ToolStripMenuItem("About SynapseFree", null, (_, _) =>
        {
            ShowSettings();
            _settings?.ShowAbout();
        }));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Exit", null, (_, _) => ExitThread()));
    }

    internal static void OpenLogsFolder()
    {
        try
        {
            Directory.CreateDirectory(Core.Diagnostics.Log.Folder);
            Core.Platform.ShellLauncher.Open(Core.Diagnostics.Log.Folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            MessageBox.Show($"Couldn't open {Core.Diagnostics.Log.Folder}: {ex.Message}", "SynapseFree", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ShowSettings()
    {
        if (_settings is null || _settings.IsDisposed)
        {
            _settings = new SettingsForm(_engine);
            _settings.FormClosed += (_, _) =>
            {
                _settings = null;
                UpdateTray();
            };
        }
        _settings.Show();
        if (_settings.WindowState == FormWindowState.Minimized)
            _settings.WindowState = FormWindowState.Normal;
        _settings.Activate();
    }

    /// <summary>After sleep, set lighting again on devices that can't keep it (the mouse).</summary>
    private void OnPowerModeChanged(object? sender, Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        if (e.Mode == Microsoft.Win32.PowerModes.Resume)
            _ = _engine.OnResumeAsync();
    }

    protected override void ExitThreadCore()
    {
        Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _settings?.Close();
        _showWait.Unregister(null);
        _showSignal.Dispose();
        _deviceDebounce.Dispose();
        _deviceWindow.DestroyHandle();
        _foreground.Dispose();
        _engine.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        _invoker.Dispose();
        base.ExitThreadCore();
    }
}
