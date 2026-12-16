using SynapseFree.Core.Config;
using SynapseFree.Core.Devices;
using SynapseFree.Core.Input;
using Binding = SynapseFree.Core.Config.Binding;
using static SynapseFree.App.Ui.UiKit;

namespace SynapseFree.App.Ui;

/// <summary>
/// The edited profile's bindings for one device at a time: a clickable picture of the Naga (following the attached
/// side plate) or of the Huntsman V2 keyboard, the device's bindings below it, and the global Hypershift key.
/// </summary>
internal sealed class BindingsTab : TabPage
{
    private static readonly SidePlateKind?[] PlateChoices = [null, SidePlateKind.Twelve, SidePlateKind.Seven, SidePlateKind.Two];
    private const int MouseDevice = 0, KeyboardDevice = 1;

    private readonly SettingsContext _context;
    private readonly ListView _list = new()
    {
        View = View.Details,
        FullRowSelect = true,
        CheckBoxes = true,
        MultiSelect = false,
        HideSelection = false,
        Dock = DockStyle.Fill,
    };
    private readonly NagaDiagram _nagaDiagram = new() { Dock = DockStyle.Fill, MinimumSize = new Size(400, 240) };
    private readonly KeyboardDiagram _keyboardDiagram = new() { Dock = DockStyle.Fill, MinimumSize = new Size(400, 200), Visible = false };
    private readonly ComboBox _deviceChoice = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 330 };
    private readonly ComboBox _plateChoice = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
    private readonly ComboBox _layoutChoice = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    private readonly ComboBox _layerChoice = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
    private readonly FlowLayoutPanel _plateRow;
    private readonly FlowLayoutPanel _layoutRow;
    private readonly Label _hint = Label("", wrap: true);
    private readonly Label _hypershiftLabel = Label("", bold: true);
    private readonly Label _title = Label("", bold: true);
    private readonly Label _warning = Label("", wrap: true);
    private readonly ContextMenuStrip _keyMenu = new();
    private readonly Action<int, bool> _onNagaButton;
    private readonly Action<KeyboardEvent> _onKey;
    private bool _loading;
    private bool _keySubscribed;

    public BindingsTab(SettingsContext context)
    {
        _context = context;
        Text = "Bindings";

        _list.Columns.Add("Trigger", 260);
        _list.Columns.Add("Layer", 90);
        _list.Columns.Add("Action", 380);
        _list.ItemChecked += (_, e) =>
        {
            if (_loading || e.Item.Tag is not Binding binding)
                return;
            binding.Enabled = e.Item.Checked;
            _context.Commit();
            InvalidateDiagrams();
        };
        _list.DoubleClick += (_, _) => Edit();

        var hypershiftCapture = new KeyCaptureButton(context.Engine.Router, "Set…");
        hypershiftCapture.Captured += trigger =>
        {
            if (trigger.Source == TriggerSource.NagaButton)
            {
                Error(this, "The Hypershift key must be a keyboard key.");
                return;
            }
            _context.Config.HypershiftKey = trigger.Key;
            _context.Commit();
            Reload();
        };
        var clearHypershift = Button("None", (_, _) =>
        {
            _context.Config.HypershiftKey = 0;
            _context.Commit();
            Reload();
        });

        _deviceChoice.Items.AddRange(["", ""]);
        _deviceChoice.SelectedIndex = MouseDevice;
        _deviceChoice.SelectedIndexChanged += (_, _) => OnDeviceSelected();
        _plateChoice.SelectedIndexChanged += (_, _) => UpdateDiagramPlate();
        _layoutChoice.Items.AddRange(["US (ANSI)", "UK / EU (ISO)"]);
        _layoutChoice.SelectedIndex = context.Config.KeyboardLayout == PhysicalKeyboardLayout.Iso ? 1 : 0;
        _layoutChoice.SelectedIndexChanged += (_, _) => OnLayoutSelected();
        _layerChoice.Items.AddRange(["Normal", "Hypershift"]);
        _layerChoice.SelectedIndex = 0;
        _layerChoice.SelectedIndexChanged += (_, _) => InvalidateDiagrams();

        _nagaDiagram.DescribeBinding = DescribeNagaButton;
        _nagaDiagram.ButtonClicked += OnNagaButtonClicked;
        _keyboardDiagram.DescribeBindings = DescribeKey;
        _keyboardDiagram.KeyClicked += OnKeyClicked;
        _keyboardDiagram.PhysicalLayout = context.Config.KeyboardLayout;
        // Each label stays with its list in its own row, so hiding one pair can't reorder the other.
        _plateRow = Row(Label("Side plate:"), _plateChoice);
        _layoutRow = Row(Label("Layout:"), _layoutChoice);

        var header = Column(
            _title,
            Row(Label("Hypershift key (hold for the second layer, all profiles):"), _hypershiftLabel, hypershiftCapture, clearHypershift),
            _warning,
            Row(Label("Device:"), _deviceChoice, _plateRow, _layoutRow, Label("Layer:"), _layerChoice),
            _hint);
        header.Padding = new Padding(6);
        _hint.MaximumSize = new Size(940, 0);
        _hint.ForeColor = SystemColors.GrayText;

        var listButtons = Row(
            Button("Add…", (_, _) => Add()),
            Button("Edit…", (_, _) => Edit()),
            Button("Delete", (_, _) => Delete()));

        var diagrams = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
        diagrams.Controls.Add(_nagaDiagram);
        diagrams.Controls.Add(_keyboardDiagram);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 360));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(diagrams, 0, 1);
        layout.Controls.Add(listButtons, 0, 2);
        layout.Controls.Add(_list, 0, 3);
        Controls.Add(layout);

        // Light up pressed buttons and keys (events arrive on the hook thread).
        _onNagaButton = (button, down) =>
        {
            if (IsHandleCreated && !IsDisposed)
                BeginInvoke(() => _nagaDiagram.SetPressed(button, down));
        };
        context.Engine.Router.NagaButtonEvent += _onNagaButton;
        _onKey = e =>
        {
            if (IsHandleCreated && !IsDisposed)
                BeginInvoke(() => _keyboardDiagram.OnKey(e));
        };

        context.EditedProfileChanged += Reload;
        context.MacrosChanged += Reload;
        OnDevicesChanged();
        OnPlateChanged();
        OnDeviceSelected();
    }

    private bool ShowsKeyboard => _deviceChoice.SelectedIndex == KeyboardDevice;

    private TriggerSource ShownSource => ShowsKeyboard ? TriggerSource.Keyboard : TriggerSource.NagaButton;

    private BindingLayer ShownLayer => _layerChoice.SelectedIndex == 1 ? BindingLayer.Hypershift : BindingLayer.Normal;

    /// <summary>The plate the picture shows: the attached one unless the user picked another.</summary>
    private SidePlateKind ShownPlate =>
        PlateChoices[Math.Max(0, _plateChoice.SelectedIndex)] ?? _context.Engine.CurrentPlate ?? SidePlateKind.Twelve;

    /// <summary>Call when USB devices change: updates which devices show as connected.</summary>
    public void OnDevicesChanged()
    {
        var engine = _context.Engine;
        static string State(bool present) => present ? "connected" : "not connected";
        _loading = true;
        _deviceChoice.Items[MouseDevice] = $"Mouse: Razer Naga Trinity ({State(engine.IsDevicePresent(DeviceRegistry.NagaTrinity))})";
        _deviceChoice.Items[KeyboardDevice] = $"Keyboard: Razer Huntsman V2 ({State(engine.IsDevicePresent(DeviceRegistry.HuntsmanV2))})";
        _loading = false;
        UpdateKeyboardCaption();
        Reload();
    }

    /// <summary>Call when the attached side plate changes.</summary>
    public void OnPlateChanged()
    {
        int selected = Math.Max(0, _plateChoice.SelectedIndex);
        var attached = _context.Engine.CurrentPlate;
        _plateChoice.Items.Clear();
        _plateChoice.Items.Add(attached is null ? "Attached plate (unknown)" : $"Attached ({NagaButton.PlateName(attached)})");
        _plateChoice.Items.Add("12-button plate");
        _plateChoice.Items.Add("7-button plate");
        _plateChoice.Items.Add("2-button plate");
        _plateChoice.SelectedIndex = selected;
        UpdateDiagramPlate();
    }

    private void OnDeviceSelected()
    {
        if (_loading)
            return;
        bool keyboard = ShowsKeyboard;
        _plateRow.Visible = !keyboard;
        _layoutRow.Visible = keyboard;
        _nagaDiagram.Visible = !keyboard;
        _keyboardDiagram.Visible = keyboard;
        _hint.Text = keyboard
            ? "Click a key to bind it; keys light up as you press them. Keyboard bindings work on any keyboard, " +
              "including the laptop's own (Windows doesn't say which keyboard a key came from), and keys you don't bind " +
              "work as usual."
            : "Click a button to bind it. Press a button on the mouse and it lights up here.";

        // Only follow keystrokes while the keyboard is shown.
        if (keyboard != _keySubscribed)
        {
            if (keyboard)
                _context.Engine.Router.KeyEvent += _onKey;
            else
                _context.Engine.Router.KeyEvent -= _onKey;
            _keySubscribed = keyboard;
        }
        Reload();
    }

    private void OnLayoutSelected()
    {
        var layout = _layoutChoice.SelectedIndex == 1 ? PhysicalKeyboardLayout.Iso : PhysicalKeyboardLayout.Ansi;
        _keyboardDiagram.PhysicalLayout = layout;
        UpdateKeyboardCaption();
        if (_context.Config.KeyboardLayout != layout)
        {
            _context.Config.KeyboardLayout = layout;
            _context.Commit();
        }
    }

    private void UpdateKeyboardCaption()
    {
        string layout = _layoutChoice.SelectedIndex == 1 ? "UK / EU (ISO)" : "US (ANSI)";
        bool connected = _context.Engine.IsDevicePresent(DeviceRegistry.HuntsmanV2);
        _keyboardDiagram.Caption = $"Razer Huntsman V2, {layout} layout" + (connected ? "" : " (not connected)");
    }

    private void UpdateDiagramPlate()
    {
        var plate = ShownPlate;
        bool attached = _context.Engine.CurrentPlate == plate;
        _nagaDiagram.Plate = plate;
        _nagaDiagram.PlateCaption = NagaButton.PlateName(plate) + (attached ? " (attached)" : "");
    }

    private void InvalidateDiagrams()
    {
        _nagaDiagram.Invalidate();
        _keyboardDiagram.Invalidate();
    }

    public void Reload()
    {
        _loading = true;
        var profile = _context.EditedProfile;
        _title.Text = $"Bindings for profile \"{profile.Name}\"";
        _hypershiftLabel.Text = _context.Config.HypershiftKey == 0 ? "(none)" : KeyNames.Name(_context.Config.HypershiftKey);
        _keyboardDiagram.HypershiftVk = _context.Config.HypershiftKey;

        bool hasNaga = profile.Bindings.Any(b => b.Trigger.Source == TriggerSource.NagaButton);
        _warning.Text = !ShowsKeyboard && hasNaga && !_context.Engine.NagaClaimed
            ? "⚠ Some Naga buttons aren't taken over yet, so their bindings won't work. Click \"Enable button remapping\" on the Mouse tab."
            : "";
        _warning.ForeColor = Color.DarkOrange;
        _warning.Visible = _warning.Text.Length > 0;

        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var binding in profile.Bindings
                     .Where(b => b.Trigger.Source == ShownSource)
                     .OrderBy(b => b.Trigger.Plate is null ? 0 : (int)b.Trigger.Plate)
                     .ThenBy(b => b.Trigger.Key)
                     .ThenBy(b => b.Trigger.Modifiers)
                     .ThenBy(b => b.Layer))
        {
            var item = new ListViewItem([binding.Trigger.ToString(), binding.Layer.ToString(), ActionText(binding)])
            {
                Tag = binding,
                Checked = binding.Enabled,
            };
            _list.Items.Add(item);
        }
        _list.EndUpdate();
        _loading = false;
        InvalidateDiagrams();
    }

    private string ActionText(Binding binding)
    {
        if (binding.Action is MacroAction macro)
            macro.MacroName = _context.Config.FindMacro(macro.MacroId)?.Name ?? "(deleted macro)";
        return binding.Action.Describe();
    }

    // ---- Naga ----

    /// <summary>The binding that would run for a Naga button on the shown plate and layer (same rules as the router).</summary>
    private Binding? FindNagaBinding(int key, BindingLayer layer)
    {
        var candidates = _context.EditedProfile.Bindings
            .Where(b => b.Enabled && b.Layer == layer && b.Trigger.Source == TriggerSource.NagaButton && b.Trigger.Key == key)
            .ToList();
        if (!NagaButton.IsSide(key))
            return candidates.FirstOrDefault();
        return candidates.FirstOrDefault(b => b.Trigger.Plate == ShownPlate) ?? candidates.FirstOrDefault(b => b.Trigger.Plate is null);
    }

    private string? DescribeNagaButton(int key)
    {
        var binding = FindNagaBinding(key, ShownLayer);
        string fallback = "";
        if (binding is null && ShownLayer == BindingLayer.Hypershift)
        {
            // Like the router: without a Hypershift binding the Normal one runs.
            binding = FindNagaBinding(key, BindingLayer.Normal);
            fallback = " (from the Normal layer)";
        }
        if (binding is null)
            return null;
        string scope = NagaButton.IsSide(key) && binding.Trigger.Plate is null ? " (any plate)" : "";
        return ActionText(binding) + scope + fallback;
    }

    private void OnNagaButtonClicked(int key)
    {
        var existing = FindNagaBinding(key, ShownLayer);
        if (existing is not null)
        {
            EditBinding(existing);
            return;
        }
        AddBinding(new Trigger
        {
            Source = TriggerSource.NagaButton,
            Key = key,
            Plate = NagaButton.IsSide(key) ? ShownPlate : null,
        });
    }

    // ---- keyboard ----

    /// <summary>Enabled keyboard bindings for a key on one layer (any modifiers), plain key first.</summary>
    private List<Binding> KeyBindings(int vk, BindingLayer layer) => _context.EditedProfile.Bindings
        .Where(b => b.Enabled && b.Layer == layer && b.Trigger.Source == TriggerSource.Keyboard &&
                    InputRouter.VkMatches(b.Trigger.Key, vk))
        .OrderBy(b => b.Trigger.Modifiers)
        .ToList();

    private IReadOnlyList<string> DescribeKey(int vk)
    {
        var shown = KeyBindings(vk, ShownLayer);
        var lines = shown.Select(b => $"{b.Trigger} → {ActionText(b)}").ToList();
        if (ShownLayer == BindingLayer.Hypershift)
        {
            // Like the router: a chord without a Hypershift binding runs its Normal one.
            foreach (var normal in KeyBindings(vk, BindingLayer.Normal))
            {
                if (!shown.Any(b => b.Trigger.Modifiers == normal.Trigger.Modifiers))
                    lines.Add($"{normal.Trigger} → {ActionText(normal)} (from the Normal layer)");
            }
        }
        return lines;
    }

    private void OnKeyClicked(int vk)
    {
        if (InputRouter.VkMatches(_context.Config.HypershiftKey, vk))
        {
            MessageBox.Show(this, $"{KeyNames.Name(vk)} is the Hypershift key, so it can't have bindings of its own. " +
                "To bind it, choose a different Hypershift key (or None) above.", "SynapseFree",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var existing = KeyBindings(vk, ShownLayer);
        var preset = new Trigger { Source = TriggerSource.Keyboard, Key = vk };
        if (existing.Count == 0)
        {
            AddBinding(preset);
            return;
        }

        // The key already has bindings (perhaps several chords): pick one to edit, or add another.
        foreach (ToolStripItem old in _keyMenu.Items.Cast<ToolStripItem>().ToList())
            old.Dispose();
        _keyMenu.Items.Clear();
        foreach (var binding in existing)
            _keyMenu.Items.Add($"Edit {binding.Trigger} → {ActionText(binding)}…", null, (_, _) => BeginInvoke(() => EditBinding(binding)));
        _keyMenu.Items.Add(new ToolStripSeparator());
        _keyMenu.Items.Add($"Add another binding for {KeyNames.Name(vk)} (e.g. with Ctrl or Shift)…", null,
            (_, _) => BeginInvoke(() => AddBinding(preset)));
        _keyMenu.Show(Cursor.Position);
    }

    // ---- list ----

    private Binding? Selected => _list.SelectedItems.Count > 0 ? _list.SelectedItems[0].Tag as Binding : null;

    private void Add() =>
        AddBinding(ShowsKeyboard ? new Trigger { Source = TriggerSource.Keyboard } : null);

    private void AddBinding(Trigger? preset)
    {
        using var dialog = new BindingDialog(_context, null, preset, ShownLayer);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.Result is { } binding)
            Upsert(binding, replacing: null);
    }

    private void Edit()
    {
        if (Selected is { } existing)
            EditBinding(existing);
    }

    private void EditBinding(Binding existing)
    {
        using var dialog = new BindingDialog(_context, existing);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.Result is { } binding)
        {
            binding.Enabled = existing.Enabled;
            Upsert(binding, replacing: existing);
        }
    }

    /// <summary>Adds a binding, replacing an existing one for the same trigger and layer (after asking).</summary>
    private void Upsert(Binding binding, Binding? replacing)
    {
        var bindings = _context.EditedProfile.Bindings;
        var conflict = bindings.FirstOrDefault(b => b != replacing && SameTrigger(b, binding));
        if (conflict is not null)
        {
            var answer = MessageBox.Show(this, $"{binding.Trigger} ({binding.Layer}) is already bound to {conflict.Action}. Replace it?",
                "SynapseFree", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes)
                return;
            bindings.Remove(conflict);
        }
        int index = replacing is null ? -1 : bindings.IndexOf(replacing);
        if (index >= 0)
            bindings[index] = binding;
        else
            bindings.Add(binding);
        _context.Commit();

        // Show the device the binding is for, so it doesn't seem to vanish.
        int device = binding.Trigger.Source == TriggerSource.Keyboard ? KeyboardDevice : MouseDevice;
        if (_deviceChoice.SelectedIndex != device)
            _deviceChoice.SelectedIndex = device; // reloads
        else
            Reload();
    }

    private static bool SameTrigger(Binding a, Binding b) =>
        a.Layer == b.Layer && a.Trigger.Source == b.Trigger.Source && a.Trigger.Key == b.Trigger.Key &&
        (a.Trigger.Source == TriggerSource.NagaButton
            ? a.Trigger.Plate == b.Trigger.Plate || !NagaButton.IsSide(a.Trigger.Key)
            : a.Trigger.Modifiers == b.Trigger.Modifiers);

    private void Delete()
    {
        if (Selected is not { } binding)
            return;
        _context.EditedProfile.Bindings.Remove(binding);
        _context.Commit();
        Reload();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _context.Engine.Router.NagaButtonEvent -= _onNagaButton;
            _context.Engine.Router.KeyEvent -= _onKey;
            _keyMenu.Dispose();
        }
        base.Dispose(disposing);
    }
}
