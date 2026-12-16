using SynapseFree.Core.Config;
using Mods = SynapseFree.Core.Config.ModifierKeys;
using Binding = SynapseFree.Core.Config.Binding;
using static SynapseFree.App.Ui.UiKit;

namespace SynapseFree.App.Ui;

/// <summary>Creates or edits one binding: trigger (Naga button or key chord), layer, and action.</summary>
internal sealed class BindingDialog : Form
{
    private static readonly (string Name, Type Type)[] ActionTypes =
    [
        ("Key / shortcut / media key", typeof(KeyComboAction)),
        ("Type text", typeof(TextAction)),
        ("Run macro", typeof(MacroAction)),
        ("Launch program", typeof(LaunchAction)),
        ("Mouse button", typeof(MouseClickAction)),
        ("DPI", typeof(DpiAction)),
        ("Switch profile", typeof(ProfileAction)),
        ("Disabled (block)", typeof(DisabledAction)),
    ];

    private readonly SettingsContext _context;
    private readonly RadioButton _nagaSource = new() { Text = "Naga button", AutoSize = true, Checked = true };
    private readonly RadioButton _keySource = new() { Text = "Keyboard key", AutoSize = true };
    private readonly ComboBox _nagaButton = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
    private readonly ComboBox _plate = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };

    private static readonly SidePlateKind?[] PlateChoices = [null, SidePlateKind.Twelve, SidePlateKind.Seven, SidePlateKind.Two];

    private sealed record NagaItem(int Key)
    {
        public override string ToString() => NagaButton.Name(Key);
    }
    private readonly Label _keyLabel = Label("(none)", bold: true);
    private readonly CheckBox _ctrl = new() { Text = "Ctrl", AutoSize = true };
    private readonly CheckBox _shift = new() { Text = "Shift", AutoSize = true };
    private readonly CheckBox _alt = new() { Text = "Alt", AutoSize = true };
    private readonly CheckBox _win = new() { Text = "Win", AutoSize = true };
    private readonly ComboBox _layer = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
    private readonly ComboBox _actionType = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 240 };
    private readonly Panel _actionPanel = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(560, 90) };

    // Per-action editors.
    private readonly KeyChordEditor _keyEditor;
    private readonly TextBox _text = new() { Multiline = true, Width = 520, Height = 80, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical };
    private readonly ComboBox _macro = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly ComboBox _playback = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    private readonly NumericUpDown _repeat = new() { Minimum = 1, Maximum = 1000, Value = 1, Width = 70 };
    private readonly TextBox _launchPath = new() { Width = 400 };
    private readonly TextBox _launchArgs = new() { Width = 400 };
    private readonly ComboBox _mouseButton = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    private readonly ComboBox _dpiOperation = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    private readonly NumericUpDown _dpiValue = new() { Minimum = 1, Maximum = 30000, Value = 400, Width = 90, Increment = 50 };
    private readonly ComboBox _profileOperation = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    private readonly ComboBox _profileName = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };

    private int _capturedVk;

    /// <param name="preset">For a new binding: the trigger to start with (e.g. the button clicked in the picture).</param>
    public BindingDialog(SettingsContext context, Binding? existing, Trigger? preset = null, BindingLayer presetLayer = BindingLayer.Normal)
    {
        _context = context;
        _keyEditor = new KeyChordEditor(context.Engine.Router);
        Text = existing is null ? "Add binding" : "Edit binding";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(10);

        for (int i = 1; i <= 12; i++)
            _nagaButton.Items.Add(new NagaItem(i));
        foreach (int key in NagaButton.TopButtons)
            _nagaButton.Items.Add(new NagaItem(key));
        _nagaButton.SelectedIndex = 0;
        foreach (var plate in PlateChoices)
            _plate.Items.Add(NagaButton.PlateName(plate));
        _plate.SelectedIndex = 0;

        _layer.Items.AddRange(["Normal", "Hypershift"]);
        _layer.SelectedIndex = 0;

        foreach (var (name, _) in ActionTypes)
            _actionType.Items.Add(name);
        _actionType.SelectedIndexChanged += (_, _) => ShowActionEditor();

        foreach (var macro in context.Config.Macros)
            _macro.Items.Add(macro);
        _playback.Items.AddRange(["Once", "Repeat N times", "Repeat while held", "Toggle on/off"]);
        _playback.SelectedIndex = 0;
        _playback.SelectedIndexChanged += (_, _) => _repeat.Enabled = _playback.SelectedIndex == 1;
        _repeat.Enabled = false;

        _mouseButton.Items.AddRange(Enum.GetNames<MouseButton>());
        _mouseButton.SelectedIndex = 0;

        _dpiOperation.Items.AddRange(["Cycle stages", "Next stage", "Previous stage", "Go to stage N", "Sniper (DPI while held)"]);
        _dpiOperation.SelectedIndex = 0;
        _dpiOperation.SelectedIndexChanged += (_, _) => UpdateDpiValue();
        UpdateDpiValue();

        _profileOperation.Items.AddRange(["Next profile", "Previous profile", "Switch to…"]);
        _profileOperation.SelectedIndex = 0;
        _profileOperation.SelectedIndexChanged += (_, _) => _profileName.Enabled = _profileOperation.SelectedIndex == 2;
        foreach (var profile in context.Config.Profiles)
            _profileName.Items.Add(profile.Name);
        if (_profileName.Items.Count > 0)
            _profileName.SelectedIndex = 0;
        _profileName.Enabled = false;

        // The two radio buttons live in different rows (containers), so WinForms won't group them: do it here.
        _nagaSource.CheckedChanged += (_, _) =>
        {
            if (_nagaSource.Checked)
                _keySource.Checked = false;
        };
        _keySource.CheckedChanged += (_, _) =>
        {
            if (_keySource.Checked)
                _nagaSource.Checked = false;
        };
        _nagaButton.SelectedIndexChanged += (_, _) =>
        {
            _nagaSource.Checked = true;
            _plate.Enabled = NagaButton.IsSide(SelectedNagaKey);
        };

        var capture = new KeyCaptureButton(context.Engine.Router, "Press to capture…");
        capture.Captured += trigger =>
        {
            if (trigger.Source == TriggerSource.NagaButton)
            {
                SelectNaga(trigger.Key, trigger.Plate);
            }
            else
            {
                SelectKey(trigger.Key, trigger.Modifiers);
            }
        };
        foreach (var box in new[] { _ctrl, _shift, _alt, _win })
        {
            box.Margin = new Padding(3, 6, 3, 3);
            box.CheckedChanged += (_, _) =>
            {
                if (box.Checked)
                    _keySource.Checked = true;
            };
        }

        bool nagaReady = context.Engine.NagaClaimed;
        var nagaNote = nagaReady
            ? Label("Tip: click \"Press to capture…\" and press the Naga button or keyboard chord. Side-button bindings can " +
                    "be for one plate or for any plate; one for the attached plate wins.", wrap: true)
            : Label("Not all Naga buttons are taken over yet. Click \"Enable button remapping\" on the Mouse tab first " +
                    "(until then those buttons run whatever is stored in the mouse).", wrap: true);
        nagaNote.ForeColor = nagaReady ? SystemColors.GrayText : Color.DarkOrange;
        if (!nagaReady)
        {
            // The warning is only about Naga buttons.
            _nagaSource.CheckedChanged += (_, _) => nagaNote.Visible = _nagaSource.Checked;
        }

        var triggerBox = Group("When", Column(
            Row(_nagaSource, _nagaButton, Label("for"), _plate),
            Row(_keySource, _keyLabel, Label("   with:"), _ctrl, _shift, _alt, _win),
            Row(capture),
            nagaNote,
            Row(Label("Layer:"), _layer)));

        var actionBox = Group("Do", Column(Row(Label("Action:"), _actionType), _actionPanel));

        var ok = new Button { Text = "OK", AutoSize = true };
        ok.Click += (_, _) => OnOk();
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        CancelButton = cancel;

        var root = Column(triggerBox, actionBox, Row(ok, cancel));
        triggerBox.Dock = DockStyle.None;
        actionBox.Dock = DockStyle.None;
        Controls.Add(root);

        LoadBinding(existing ?? (preset is null ? null : new Binding { Trigger = preset, Layer = presetLayer, Action = new KeyComboAction() }));
        if (existing is null)
            _actionType.SelectedIndex = 0;
    }

    private int SelectedNagaKey => (_nagaButton.SelectedItem as NagaItem)?.Key ?? 1;

    private void SelectNaga(int key, SidePlateKind? plate)
    {
        _nagaSource.Checked = true;
        _nagaButton.SelectedItem = _nagaButton.Items.Cast<NagaItem>().FirstOrDefault(i => i.Key == key) ?? _nagaButton.Items[0];
        _plate.SelectedIndex = Math.Max(0, Array.IndexOf(PlateChoices, plate));
        _plate.Enabled = NagaButton.IsSide(key);
    }

    /// <summary>Shows a keyboard trigger: the key (0 = not chosen yet) and the modifiers that must be held with it.</summary>
    private void SelectKey(int vk, Mods modifiers)
    {
        _keySource.Checked = true;
        _capturedVk = vk;
        _keyLabel.Text = vk == 0 ? "(press \"capture\" below)" : KeyNames.Name(vk);
        _ctrl.Checked = modifiers.HasFlag(Mods.Ctrl);
        _shift.Checked = modifiers.HasFlag(Mods.Shift);
        _alt.Checked = modifiers.HasFlag(Mods.Alt);
        _win.Checked = modifiers.HasFlag(Mods.Win);
    }

    private Mods SelectedModifiers =>
        (_ctrl.Checked ? Mods.Ctrl : 0) | (_shift.Checked ? Mods.Shift : 0) |
        (_alt.Checked ? Mods.Alt : 0) | (_win.Checked ? Mods.Win : 0);

    public Binding? Result { get; private set; }

    private void LoadBinding(Binding? binding)
    {
        if (binding is null)
        {
            _actionType.SelectedIndex = 0;
            return;
        }

        if (binding.Trigger.Source == TriggerSource.NagaButton)
        {
            SelectNaga(binding.Trigger.Key, binding.Trigger.Plate);
        }
        else
        {
            SelectKey(binding.Trigger.Key, binding.Trigger.Modifiers);
        }
        _layer.SelectedIndex = binding.Layer == BindingLayer.Hypershift ? 1 : 0;

        int typeIndex = Array.FindIndex(ActionTypes, t => t.Type == binding.Action.GetType());
        _actionType.SelectedIndex = Math.Max(0, typeIndex);

        switch (binding.Action)
        {
            case KeyComboAction key:
                _keyEditor.SetValue(key.Vk, key.Modifiers);
                break;
            case TextAction text:
                _text.Text = text.Text.Replace("\n", "\r\n");
                break;
            case MacroAction macro:
                _macro.SelectedItem = _context.Config.FindMacro(macro.MacroId);
                _playback.SelectedIndex = (int)macro.Playback;
                _repeat.Value = Math.Clamp(macro.RepeatCount, 1, 1000);
                break;
            case LaunchAction launch:
                _launchPath.Text = launch.Path;
                _launchArgs.Text = launch.Arguments ?? "";
                break;
            case MouseClickAction mouse:
                _mouseButton.SelectedIndex = (int)mouse.Button;
                break;
            case DpiAction dpi:
                _dpiOperation.SelectedIndex = dpi.Operation switch
                {
                    DpiOperation.NextStage => 1,
                    DpiOperation.PreviousStage => 2,
                    DpiOperation.SetStage => 3,
                    DpiOperation.Sniper => 4,
                    _ => 0,
                };
                _dpiValue.Value = Math.Clamp(dpi.Value, (int)_dpiValue.Minimum, (int)_dpiValue.Maximum);
                break;
            case ProfileAction profile:
                _profileOperation.SelectedIndex = profile.Operation switch
                {
                    ProfileOperation.Previous => 1,
                    ProfileOperation.Switch => 2,
                    _ => 0,
                };
                if (profile.ProfileName is not null)
                    _profileName.SelectedItem = profile.ProfileName;
                break;
        }
    }

    private void UpdateDpiValue()
    {
        int op = _dpiOperation.SelectedIndex;
        _dpiValue.Enabled = op is 3 or 4;
        if (op == 3)
        {
            _dpiValue.Minimum = 1;
            _dpiValue.Maximum = 5;
            _dpiValue.Increment = 1;
        }
        else
        {
            _dpiValue.Maximum = 30000;
            _dpiValue.Minimum = 100;
            _dpiValue.Increment = 50;
        }
    }

    private void ShowActionEditor()
    {
        _actionPanel.Controls.Clear();
        Control editor = ActionTypes[Math.Max(0, _actionType.SelectedIndex)].Type.Name switch
        {
            nameof(KeyComboAction) => Column(Label("Key to send (held for as long as the trigger is held):"), _keyEditor),
            nameof(TextAction) => Column(Label("Text to type:"), _text),
            nameof(MacroAction) => _context.Config.Macros.Count == 0
                ? Label("No macros yet. Create one on the Macros tab.")
                : Column(Row(Label("Macro:"), _macro), Row(Label("Playback:"), _playback, Label("Times:"), _repeat)),
            nameof(LaunchAction) => Column(
                Row(Label("Program:"), _launchPath, Button("Browse…", (_, _) => BrowseProgram())),
                Row(Label("Arguments:"), _launchArgs)),
            nameof(MouseClickAction) => Row(Label("Button:"), _mouseButton),
            nameof(DpiAction) => Column(Row(Label("Operation:"), _dpiOperation, Label("Value:"), _dpiValue),
                Label("Stages are set per profile on the Mouse tab. Sniper uses the value as DPI while held.", wrap: true)),
            nameof(ProfileAction) => Row(Label("Operation:"), _profileOperation, _profileName),
            _ => Label("The trigger is swallowed and does nothing."),
        };
        _actionPanel.Controls.Add(editor);
    }

    private void BrowseProgram()
    {
        using var dialog = new OpenFileDialog { Filter = "Programs|*.exe;*.bat;*.cmd;*.lnk|All files|*.*" };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            _launchPath.Text = dialog.FileName;
    }

    private void OnOk()
    {
        Trigger trigger;
        if (_nagaSource.Checked)
        {
            int key = SelectedNagaKey;
            trigger = new Trigger
            {
                Source = TriggerSource.NagaButton,
                Key = key,
                Plate = NagaButton.IsSide(key) ? PlateChoices[_plate.SelectedIndex] : null,
            };
        }
        else
        {
            if (_capturedVk == 0)
            {
                Error(this, "Capture a keyboard key first.");
                return;
            }
            var modifiers = SelectedModifiers & ~KeyNames.ModifierFlag(_capturedVk); // a modifier key can't require itself
            trigger = new Trigger { Source = TriggerSource.Keyboard, Key = _capturedVk, Modifiers = modifiers };
        }

        ActionBase? action = ActionTypes[_actionType.SelectedIndex].Type.Name switch
        {
            nameof(KeyComboAction) => _keyEditor.Vk == 0 && _keyEditor.Modifiers == Mods.None
                ? null
                : new KeyComboAction { Vk = _keyEditor.Vk, Modifiers = _keyEditor.Modifiers },
            nameof(TextAction) => string.IsNullOrEmpty(_text.Text) ? null : new TextAction { Text = _text.Text.Replace("\r\n", "\n") },
            nameof(MacroAction) => _macro.SelectedItem is Macro m
                ? new MacroAction { MacroId = m.Id, Playback = (MacroPlayback)_playback.SelectedIndex, RepeatCount = (int)_repeat.Value }
                : null,
            nameof(LaunchAction) => string.IsNullOrWhiteSpace(_launchPath.Text)
                ? null
                : new LaunchAction { Path = _launchPath.Text.Trim(), Arguments = string.IsNullOrWhiteSpace(_launchArgs.Text) ? null : _launchArgs.Text },
            nameof(MouseClickAction) => new MouseClickAction { Button = (MouseButton)_mouseButton.SelectedIndex },
            nameof(DpiAction) => new DpiAction
            {
                Operation = _dpiOperation.SelectedIndex switch
                {
                    1 => DpiOperation.NextStage,
                    2 => DpiOperation.PreviousStage,
                    3 => DpiOperation.SetStage,
                    4 => DpiOperation.Sniper,
                    _ => DpiOperation.CycleStage,
                },
                Value = (int)_dpiValue.Value,
            },
            nameof(ProfileAction) => new ProfileAction
            {
                Operation = _profileOperation.SelectedIndex switch
                {
                    1 => ProfileOperation.Previous,
                    2 => ProfileOperation.Switch,
                    _ => ProfileOperation.Next,
                },
                ProfileName = _profileOperation.SelectedIndex == 2 ? _profileName.SelectedItem as string : null,
            },
            _ => new DisabledAction(),
        };

        if (action is null)
        {
            Error(this, "Finish setting up the action first.");
            return;
        }

        Result = new Binding
        {
            Trigger = trigger,
            Layer = _layer.SelectedIndex == 1 ? BindingLayer.Hypershift : BindingLayer.Normal,
            Action = action,
        };
        DialogResult = DialogResult.OK;
        Close();
    }
}
