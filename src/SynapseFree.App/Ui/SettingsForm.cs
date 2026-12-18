using SynapseFree.Core;
using static SynapseFree.App.Ui.UiKit;

namespace SynapseFree.App.Ui;

internal sealed class SettingsForm : Form
{
    private readonly SettingsContext _context;
    private readonly ComboBox _profile = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
    private readonly Label _active = Label("");
    private readonly MouseTab _mouseTab;
    private readonly BindingsTab _bindingsTab;
    private readonly LightingTab _lightingTab;
    private readonly MacrosTab _macrosTab;
    private readonly ProfilesTab _profilesTab;
    private readonly GeneralTab _generalTab;
    private readonly AboutTab _aboutTab = new();
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private bool _loading;

    public SettingsForm(Engine engine)
    {
        _context = new SettingsContext(engine);
        Text = "SynapseFree — Razer settings for Windows on ARM";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? IconFactory.Create(paused: false);
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(1000, 860);
        MinimumSize = new Size(800, 640);
        Font = SystemFonts.MessageBoxFont ?? DefaultFont;

        _mouseTab = new MouseTab(_context);
        _bindingsTab = new BindingsTab(_context);
        _lightingTab = new LightingTab(_context);
        _macrosTab = new MacrosTab(_context);
        _profilesTab = new ProfilesTab(_context);
        _generalTab = new GeneralTab(_context);

        _tabs.TabPages.AddRange([_mouseTab, _bindingsTab, _lightingTab, _macrosTab, _profilesTab, _generalTab, _aboutTab]);
        _tabs.SelectedIndex = 0;

        _profile.SelectedIndexChanged += (_, _) =>
        {
            if (_loading || _profile.SelectedItem is not string name || _context.Config.FindProfile(name) is not { } profile)
                return;
            _context.SelectProfile(profile);
        };

        var top = Row(Label("Editing profile:"), _profile, _active);
        top.Padding = new Padding(6, 6, 6, 0);
        top.Dock = DockStyle.Top;

        Controls.Add(_tabs);
        Controls.Add(top);

        _context.ProfilesChanged += ReloadProfiles;
        _context.EditedProfileChanged += ReloadProfiles;
        ReloadProfiles();
    }

    private void ReloadProfiles()
    {
        _loading = true;
        _profile.Items.Clear();
        foreach (var profile in _context.Config.Profiles)
            _profile.Items.Add(profile.Name);
        _profile.SelectedItem = _context.EditedProfile.Name;
        _active.Text = $"Active profile: {_context.Config.Active.Name}";
        _loading = false;
    }

    public void OnActiveProfileChanged()
    {
        ReloadProfiles();
        _profilesTab.Reload();
    }

    public void OnDpiChanged(int dpi) => _mouseTab.OnDpiChanged(dpi);

    public void OnDevicesChanged()
    {
        _mouseTab.Reload();
        _bindingsTab.OnDevicesChanged();
        _lightingTab.OnDevicesChanged();
    }

    public void ShowAbout() => _tabs.SelectedTab = _aboutTab;

    public void OnPlateChanged()
    {
        _bindingsTab.OnPlateChanged();
        _mouseTab.Reload();
    }
}
