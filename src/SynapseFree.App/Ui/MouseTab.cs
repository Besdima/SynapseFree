using SynapseFree.Core.Config;
using SynapseFree.Core.Devices;
using static SynapseFree.App.Ui.UiKit;

namespace SynapseFree.App.Ui;

/// <summary>Device status, Naga side-button programming, DPI stages and polling rate.</summary>
internal sealed class MouseTab : TabPage
{
    private const int MaxStages = 5;

    private readonly SettingsContext _context;
    private readonly Label _deviceStatus = Label("", bold: true);
    private readonly Label _nagaStatus = Label("", wrap: true);
    private readonly Label _plateStatus = Label("", bold: true);
    private readonly Button _claimButton;
    private readonly Button _restoreButton;
    private readonly NumericUpDown _stageCount = new() { Minimum = 1, Maximum = MaxStages, Width = 50 };
    private readonly NumericUpDown[] _stageDpi = new NumericUpDown[MaxStages];
    private readonly RadioButton[] _stageActive = new RadioButton[MaxStages];
    private readonly ComboBox _pollingRate = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
    private readonly Label _currentDpi = Label("");
    private readonly GroupBox _dpiGroup;
    private bool _loading;

    public MouseTab(SettingsContext context)
    {
        _context = context;
        Text = "Mouse";

        _claimButton = Button("Enable button remapping", (_, _) => Claim());
        _restoreButton = Button("Restore original buttons", (_, _) => Restore());

        var device = Group("Device", Column(
            _deviceStatus,
            Row(Button("Reconnect", (_, _) => Reconnect()))));

        var naga = Group("Naga Trinity buttons", Column(
            Label("The Naga's buttons run whatever is stored in the mouse (factory keys, or macros saved by Synapse), " +
                  "which Windows can't remap. Enabling remapping programs the side buttons of all three plates and the " +
                  "top buttons (wheel click, wheel tilt, the two buttons behind the wheel) to send keys that only SynapseFree " +
                  "uses. What each button did before is added to your bindings, so nothing changes until you rebind it. " +
                  "The originals are backed up in the mouse settings and can be restored at any time.", wrap: true),
            _plateStatus,
            _nagaStatus,
            Row(_claimButton, _restoreButton)));

        var stagesTable = new TableLayoutPanel { AutoSize = true, ColumnCount = MaxStages + 1, RowCount = 3 };
        stagesTable.Controls.Add(Label("Stage"), 0, 0);
        stagesTable.Controls.Add(Label("DPI"), 0, 1);
        stagesTable.Controls.Add(Label("Active"), 0, 2);
        for (int i = 0; i < MaxStages; i++)
        {
            int index = i;
            _stageDpi[i] = new NumericUpDown { Minimum = 100, Maximum = 16000, Increment = 50, Width = 80 };
            _stageDpi[i].ValueChanged += (_, _) => OnStagesEdited();
            _stageActive[i] = new RadioButton { AutoSize = true, Margin = new Padding(30, 3, 3, 3) };
            _stageActive[i].CheckedChanged += (_, _) =>
            {
                if (_stageActive[index].Checked)
                    OnStagesEdited();
            };
            stagesTable.Controls.Add(Label((i + 1).ToString()), i + 1, 0);
            stagesTable.Controls.Add(_stageDpi[i], i + 1, 1);
            stagesTable.Controls.Add(_stageActive[i], i + 1, 2);
        }
        _stageCount.ValueChanged += (_, _) => OnStagesEdited();

        _pollingRate.Items.AddRange(["Don't change", "125 Hz", "500 Hz", "1000 Hz"]);
        _pollingRate.SelectedIndexChanged += (_, _) => OnStagesEdited();

        _dpiGroup = Group("DPI and polling rate", Column(
            Row(Label("Number of stages:"), _stageCount),
            stagesTable,
            Row(Label("Polling rate:"), _pollingRate),
            Row(Button("Apply to mouse now", (_, _) => ApplyNow()), Button("Read from mouse", (_, _) => ReadFromMouse()), _currentDpi),
            Label("Bind \"DPI\" actions (cycle, next/previous, sniper) to buttons on the Bindings tab. " +
                  "SynapseFree switches the stages itself, so each profile can have its own.", wrap: true)));

        Controls.Add(Page(device, naga, _dpiGroup));

        context.EditedProfileChanged += Reload;
        Reload();
    }

    public void Reload()
    {
        _loading = true;
        var engine = _context.Engine;
        var profile = _context.EditedProfile;

        _deviceStatus.Text = engine.Mouse.Description;
        bool connected = engine.Mouse.IsConnected;
        bool isNaga = engine.Mouse.Model?.ProductId == NagaButtonTable.NagaTrinityProductId;
        _nagaStatus.Text = !connected || !isNaga
            ? "Naga Trinity not connected."
            : engine.NagaClaimed
                ? "✔ Remapping enabled: every button follows your bindings."
                : engine.NagaState == NagaClaimState.Partial
                    ? "Remapping is only partly enabled (some buttons are new to SynapseFree). Click \"Enable button remapping\" to finish."
                    : "Remapping not enabled: the buttons run what is stored in the mouse.";
        _plateStatus.Text = connected && isNaga
            ? $"Attached side plate: {(engine.CurrentPlate is null ? "unknown" : NagaButton.PlateName(engine.CurrentPlate))} (detected automatically)"
            : "";
        _nagaStatus.ForeColor = engine.NagaClaimed ? Color.ForestGreen : SystemColors.ControlText;
        _claimButton.Enabled = connected && isNaga && !engine.NagaClaimed;
        _restoreButton.Enabled = connected && isNaga && (engine.NagaClaimed || engine.Config.Naga.OriginalFunctions.Count > 0);

        _dpiGroup.Text = $"DPI and polling rate — profile \"{profile.Name}\"";
        int maxDpi = engine.Mouse.Model?.MaxDpi is > 0 and int m ? m : 16000;
        _stageCount.Value = Math.Clamp(profile.DpiStages.Count, 1, MaxStages);
        for (int i = 0; i < MaxStages; i++)
        {
            _stageDpi[i].Maximum = maxDpi;
            _stageDpi[i].Value = Math.Clamp(i < profile.DpiStages.Count ? profile.DpiStages[i] : 800, 100, maxDpi);
            _stageActive[i].Checked = i == profile.ActiveDpiStage;
        }
        _pollingRate.SelectedIndex = profile.PollingRate switch
        {
            125 => 1,
            500 => 2,
            1000 => 3,
            _ => 0,
        };
        UpdateStageEnabled();
        _loading = false;
    }

    public void OnDpiChanged(int dpi)
    {
        _currentDpi.Text = $"Mouse DPI: {dpi}";
        if (_context.EditedProfile == _context.Config.Active)
        {
            _loading = true;
            int stage = _context.EditedProfile.ActiveDpiStage;
            for (int i = 0; i < MaxStages; i++)
                _stageActive[i].Checked = i == stage;
            _loading = false;
        }
    }

    private void UpdateStageEnabled()
    {
        int count = (int)_stageCount.Value;
        for (int i = 0; i < MaxStages; i++)
        {
            _stageDpi[i].Enabled = i < count;
            _stageActive[i].Enabled = i < count;
        }
        if (_stageActive.Take(count).All(r => !r.Checked))
            _stageActive[0].Checked = true;
    }

    private void OnStagesEdited()
    {
        if (_loading)
            return;
        UpdateStageEnabled();
        var profile = _context.EditedProfile;
        int count = (int)_stageCount.Value;
        profile.DpiStages = _stageDpi.Take(count).Select(n => (int)n.Value).ToList();
        int active = Array.FindIndex(_stageActive, r => r.Checked);
        profile.ActiveDpiStage = Math.Clamp(active, 0, count - 1);
        profile.PollingRate = _pollingRate.SelectedIndex switch
        {
            1 => 125,
            2 => 500,
            3 => 1000,
            _ => null,
        };
        _context.Commit();
    }

    private void ApplyNow()
    {
        if (_context.EditedProfile != _context.Config.Active)
        {
            Error(this, $"\"{_context.EditedProfile.Name}\" isn't the active profile. Its settings apply when it becomes active.");
            return;
        }
        _context.Engine.ApplyDeviceSettings(_context.EditedProfile, persist: true);
        ReadFromMouse();
    }

    private void ReadFromMouse()
    {
        if (_context.Engine.Mouse.TryRun(m =>
            {
                var (x, _) = m.GetDpi();
                int hz = m.GetPollingRate();
                _currentDpi.Text = $"Mouse reports: {x} DPI, {hz} Hz";
            }, out var error))
            return;
        _currentDpi.Text = "Read failed: " + error;
    }

    private async void Reconnect() // cwm:ignore AP001 -- WinForms UI handler; unhandled errors surface on the UI thread
    {
        UseWaitCursor = true;
        try
        {
            await Task.Run(() => _context.Engine.OnDevicesChanged());
        }
        finally
        {
            UseWaitCursor = false;
            Reload();
        }
    }

    private void Claim()
    {
        var answer = MessageBox.Show(this,
            "This programs the Naga's side buttons (all three plates) and top buttons (wheel click, wheel tilt and the " +
            "two buttons behind the wheel) to send keys only SynapseFree uses. The change is saved in the mouse.\n\n" +
            "What each button does now is copied into your bindings where possible. Macros saved on the mouse can't " +
            "be copied; those buttons do nothing until you bind them.\n\n" +
            "Everything is backed up and \"Restore original buttons\" puts it back. Without SynapseFree running, the " +
            "buttons do nothing until restored. Continue?",
            "Enable button remapping", MessageBoxButtons.OKCancel, MessageBoxIcon.Information);
        if (answer != DialogResult.OK)
            return;
        RunDeviceAction(() =>
        {
            var notCopied = _context.Engine.ClaimNagaButtons();
            string message = "Remapping is enabled. Click a button in the picture on the Bindings tab to change what it does.";
            if (notCopied.Count > 0)
                message += "\n\nThese buttons ran macros saved on the mouse, which can't be copied. Recreate them on the " +
                           "Macros tab and bind them:\n• " + string.Join("\n• ", notCopied);
            return message;
        });
    }

    private void Restore()
    {
        RunDeviceAction(() =>
        {
            _context.Engine.RestoreNagaButtons();
            return "The buttons are back to their original functions.";
        });
    }

    /// <summary>Runs a device operation off the UI thread (it takes about a second), then reports the outcome.</summary>
    private async void RunDeviceAction(Func<string> action) // cwm:ignore AP001 -- WinForms UI handler; expected device errors are caught below
    {
        UseWaitCursor = true;
        Enabled = false;
        string? message = null;
        string? error = null;
        try
        {
            message = await Task.Run(action);
        }
        catch (Exception ex) when (ex is SynapseFree.Core.Protocol.RazerException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            error = ex.Message;
        }
        finally
        {
            UseWaitCursor = false;
            Enabled = true;
        }
        Reload();
        _context.RaiseProfilesChanged(); // bindings may have been added
        if (error is not null)
            Error(this, "The mouse didn't accept the change:\n" + error);
        else
            MessageBox.Show(this, message, "SynapseFree", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }
}
