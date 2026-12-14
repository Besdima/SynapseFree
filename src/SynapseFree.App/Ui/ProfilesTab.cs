using System.Diagnostics;
using SynapseFree.Core.Config;
using static SynapseFree.App.Ui.UiKit;

namespace SynapseFree.App.Ui;

/// <summary>Profiles: create, rename, delete, activate, and link to applications for automatic switching.</summary>
internal sealed class ProfilesTab : TabPage
{
    private readonly SettingsContext _context;
    private readonly ListBox _profiles = new() { Width = 220, Height = 260, IntegralHeight = false };
    private readonly ListBox _apps = new() { Width = 260, Height = 160, IntegralHeight = false };
    private readonly CheckBox _autoSwitch = new() { Text = "Switch profiles automatically based on the app in the foreground", AutoSize = true };
    private readonly ComboBox _defaultProfile = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    private readonly Label _appsTitle = Label("", bold: true);
    private bool _loading;

    public ProfilesTab(SettingsContext context)
    {
        _context = context;
        Text = "Profiles";

        _profiles.SelectedIndexChanged += (_, _) =>
        {
            if (!_loading && Selected is { } p)
                _context.SelectProfile(p);
            ShowApps();
        };
        _profiles.DoubleClick += (_, _) => Activate();
        _autoSwitch.CheckedChanged += (_, _) =>
        {
            if (_loading)
                return;
            _context.Config.AutoSwitchProfiles = _autoSwitch.Checked;
            _context.Commit();
        };
        _defaultProfile.SelectedIndexChanged += (_, _) =>
        {
            if (_loading || _defaultProfile.SelectedItem is not string name)
                return;
            _context.Config.DefaultProfile = name;
            _context.Commit();
        };

        var profileButtons = Column(
            Button("Activate", (_, _) => Activate()),
            Button("New", (_, _) => NewProfile()),
            Button("Duplicate", (_, _) => Duplicate()),
            Button("Rename…", (_, _) => Rename()),
            Button("Delete", (_, _) => Delete()));

        var appButtons = Column(
            Button("Add running app…", (_, _) => AddRunningApp()),
            Button("Add program (.exe)…", (_, _) => BrowseApp()),
            Button("Remove", (_, _) => RemoveApp()));

        var profilesGroup = Group("Profiles", Column(
            Label("The selected profile is the one the Mouse and Bindings tabs edit. Double-click to activate it.", wrap: true),
            Row(_profiles, profileButtons)));
        var appsGroup = Group("Linked apps", Column(
            _appsTitle,
            Row(_apps, appButtons),
            _autoSwitch,
            Row(Label("When no linked app is in front, use:"), _defaultProfile)));

        Controls.Add(Page(profilesGroup, appsGroup));
        context.ProfilesChanged += Reload;
        context.EditedProfileChanged += SyncSelection;
        Reload();
    }

    private Profile? Selected => _profiles.SelectedItem is string name ? _context.Config.FindProfile(name) : null;

    public void Reload()
    {
        _loading = true;
        var config = _context.Config;
        _profiles.Items.Clear();
        _defaultProfile.Items.Clear();
        foreach (var profile in config.Profiles)
        {
            _profiles.Items.Add(profile.Name);
            _defaultProfile.Items.Add(profile.Name);
        }
        _defaultProfile.SelectedItem = config.FindProfile(config.DefaultProfile)?.Name;
        _autoSwitch.Checked = config.AutoSwitchProfiles;
        _loading = false;
        SyncSelection();
    }

    private void SyncSelection()
    {
        _loading = true;
        _profiles.SelectedItem = _context.EditedProfile.Name;
        _loading = false;
        ShowApps();
    }

    private void ShowApps()
    {
        _apps.Items.Clear();
        if (Selected is not { } profile)
            return;
        bool active = profile == _context.Config.Active;
        _appsTitle.Text = $"\"{profile.Name}\"{(active ? " (active)" : "")} activates when one of these is in front:";
        foreach (string app in profile.LinkedApps)
            _apps.Items.Add(app);
    }

    private void Activate()
    {
        if (Selected is not { } profile)
            return;
        _context.Engine.SwitchProfile(profile.Name);
    }

    private string? AskName(string title, string initial)
    {
        string? name = Prompt(this, title, "Profile name:", initial)?.Trim();
        if (string.IsNullOrEmpty(name))
            return null;
        if (_context.Config.FindProfile(name) is not null && !string.Equals(name, initial, StringComparison.OrdinalIgnoreCase))
        {
            Error(this, $"A profile named \"{name}\" already exists.");
            return null;
        }
        return name;
    }

    private void NewProfile()
    {
        if (AskName("New profile", $"Profile {_context.Config.Profiles.Count + 1}") is not { } name)
            return;
        var profile = new Profile { Name = name };
        _context.Config.Profiles.Add(profile);
        _context.Commit();
        _context.SelectProfile(profile);
        _context.RaiseProfilesChanged();
    }

    private void Duplicate()
    {
        if (Selected is not { } source || AskName("Duplicate profile", source.Name + " copy") is not { } name)
            return;
        var copy = source.Clone(name);
        _context.Config.Profiles.Add(copy);
        _context.Commit();
        _context.SelectProfile(copy);
        _context.RaiseProfilesChanged();
    }

    private void Rename()
    {
        if (Selected is not { } profile || AskName("Rename profile", profile.Name) is not { } name)
            return;
        var config = _context.Config;
        bool wasActive = string.Equals(config.ActiveProfile, profile.Name, StringComparison.OrdinalIgnoreCase);
        bool wasDefault = string.Equals(config.DefaultProfile, profile.Name, StringComparison.OrdinalIgnoreCase);
        foreach (var binding in config.Profiles.SelectMany(p => p.Bindings))
        {
            if (binding.Action is ProfileAction action && string.Equals(action.ProfileName, profile.Name, StringComparison.OrdinalIgnoreCase))
                action.ProfileName = name;
        }
        profile.Name = name;
        if (wasActive)
            config.ActiveProfile = name;
        if (wasDefault)
            config.DefaultProfile = name;
        _context.Commit();
        _context.RaiseProfilesChanged();
    }

    private void Delete()
    {
        if (Selected is not { } profile)
            return;
        var config = _context.Config;
        if (config.Profiles.Count == 1)
        {
            Error(this, "You need at least one profile.");
            return;
        }
        if (MessageBox.Show(this, $"Delete profile \"{profile.Name}\" and its bindings?", "SynapseFree",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        bool wasActive = profile == config.Active;
        config.Profiles.Remove(profile);
        config.Normalize();
        if (wasActive)
        {
            string fallback = config.Profiles[0].Name;
            config.ActiveProfile = fallback;
            _context.Engine.ApplyBindings();
            _context.Engine.ApplyDeviceSettings(config.Active);
        }
        _context.Commit();
        _context.RaiseProfilesChanged();
    }

    private void AddApp(string processName)
    {
        if (Selected is not { } profile || string.IsNullOrWhiteSpace(processName))
            return;
        processName = Path.GetFileNameWithoutExtension(processName.Trim());
        var owner = _context.Config.Profiles.FirstOrDefault(p => p != profile &&
            p.LinkedApps.Any(a => string.Equals(a, processName, StringComparison.OrdinalIgnoreCase)));
        if (owner is not null)
        {
            Error(this, $"{processName} is already linked to \"{owner.Name}\".");
            return;
        }
        if (!profile.LinkedApps.Contains(processName, StringComparer.OrdinalIgnoreCase))
            profile.LinkedApps.Add(processName);
        _context.Commit();
        ShowApps();
    }

    private void AddRunningApp()
    {
        var names = Process.GetProcesses()
            .Where(p => { try { return p.MainWindowHandle != IntPtr.Zero && p.Id != Environment.ProcessId; } catch (InvalidOperationException) { return false; } })
            .Select(p => p.ProcessName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();

        using var form = new Form
        {
            Text = "Choose a running app",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(10),
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
        };
        var list = new ListBox { Width = 300, Height = 300 };
        list.Items.AddRange([.. names]);
        var ok = new Button { Text = "Add", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        list.DoubleClick += (_, _) => form.DialogResult = DialogResult.OK;
        form.Controls.Add(Column(list, Row(ok, cancel)));
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        if (form.ShowDialog(this) == DialogResult.OK && list.SelectedItem is string name)
            AddApp(name);
    }

    private void BrowseApp()
    {
        using var dialog = new OpenFileDialog { Filter = "Programs|*.exe" };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            AddApp(dialog.FileName);
    }

    private void RemoveApp()
    {
        if (Selected is not { } profile || _apps.SelectedItem is not string app)
            return;
        profile.LinkedApps.Remove(app);
        _context.Commit();
        ShowApps();
    }
}
