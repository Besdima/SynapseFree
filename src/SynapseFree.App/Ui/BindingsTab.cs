using SynapseFree.Core.Config;
using Binding = SynapseFree.Core.Config.Binding;
using static SynapseFree.App.Ui.UiKit;

namespace SynapseFree.App.Ui;

/// <summary>
/// The edited profile's bindings: a clickable picture of the Naga (following the attached side plate) above the full
/// list, plus the global Hypershift key.
/// </summary>
internal sealed class BindingsTab : TabPage
{
    private static readonly SidePlateKind?[] PlateChoices = [null, SidePlateKind.Twelve, SidePlateKind.Seven, SidePlateKind.Two];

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
    private readonly NagaDiagram _diagram = new() { Dock = DockStyle.Fill, MinimumSize = new Size(400, 240) };
    private readonly ComboBox _plateChoice = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
    private readonly ComboBox _layerChoice = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
    private readonly Label _hypershiftLabel = Label("", bold: true);
    private readonly Label _title = Label("", bold: true);
    private readonly Label _warning = Label("", wrap: true);
    private readonly Action<int, bool> _onNagaButton;
    private bool _loading;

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
            _diagram.Invalidate();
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

        _plateChoice.SelectedIndexChanged += (_, _) => UpdateDiagramPlate();
        _layerChoice.Items.AddRange(["Normal", "Hypershift"]);
        _layerChoice.SelectedIndex = 0;
        _layerChoice.SelectedIndexChanged += (_, _) => _diagram.Invalidate();

        _diagram.DescribeBinding = DescribeDiagramButton;
        _diagram.ButtonClicked += OnDiagramClicked;

        var header = Column(
            _title,
            Row(Label("Hypershift key (hold for the second layer, all profiles):"), _hypershiftLabel, hypershiftCapture, clearHypershift),
            _warning,
            Row(Label("Side plate:"), _plateChoice, Label("Layer:"), _layerChoice,
                Label("Click a button to bind it. Press a button on the mouse and it lights up here.")));
        header.Padding = new Padding(6);

        var listButtons = Row(
            Button("Add…", (_, _) => Add()),
            Button("Edit…", (_, _) => Edit()),
            Button("Delete", (_, _) => Delete()));

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 360));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(_diagram, 0, 1);
        layout.Controls.Add(listButtons, 0, 2);
        layout.Controls.Add(_list, 0, 3);
        Controls.Add(layout);

        // Light up the pressed Naga button (events arrive on the hook thread).
        _onNagaButton = (button, down) =>
        {
            if (IsHandleCreated && !IsDisposed)
                BeginInvoke(() => _diagram.SetPressed(button, down));
        };
        context.Engine.Router.NagaButtonEvent += _onNagaButton;

        context.EditedProfileChanged += Reload;
        context.MacrosChanged += Reload;
        OnPlateChanged();
        Reload();
    }

    private BindingLayer ShownLayer => _layerChoice.SelectedIndex == 1 ? BindingLayer.Hypershift : BindingLayer.Normal;

    /// <summary>The plate the picture shows: the attached one unless the user picked another.</summary>
    private SidePlateKind ShownPlate =>
        PlateChoices[Math.Max(0, _plateChoice.SelectedIndex)] ?? _context.Engine.CurrentPlate ?? SidePlateKind.Twelve;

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

    private void UpdateDiagramPlate()
    {
        var plate = ShownPlate;
        bool attached = _context.Engine.CurrentPlate == plate;
        _diagram.Plate = plate;
        _diagram.PlateCaption = NagaButton.PlateName(plate) + (attached ? " (attached)" : "");
    }

    public void Reload()
    {
        _loading = true;
        var profile = _context.EditedProfile;
        _title.Text = $"Bindings for profile \"{profile.Name}\"";
        _hypershiftLabel.Text = _context.Config.HypershiftKey == 0 ? "(none)" : KeyNames.Name(_context.Config.HypershiftKey);

        bool hasNaga = profile.Bindings.Any(b => b.Trigger.Source == TriggerSource.NagaButton);
        _warning.Text = hasNaga && !_context.Engine.NagaClaimed
            ? "⚠ Some Naga buttons aren't taken over yet, so their bindings won't work. Click \"Enable button remapping\" on the Mouse tab."
            : "";
        _warning.ForeColor = Color.DarkOrange;
        _warning.Visible = _warning.Text.Length > 0;

        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var binding in profile.Bindings
                     .OrderBy(b => b.Trigger.Source == TriggerSource.NagaButton ? 0 : 1)
                     .ThenBy(b => b.Trigger.Plate is null ? 0 : (int)b.Trigger.Plate)
                     .ThenBy(b => b.Trigger.Key)
                     .ThenBy(b => b.Layer))
        {
            if (binding.Action is MacroAction macro)
                macro.MacroName = _context.Config.FindMacro(macro.MacroId)?.Name ?? "(deleted macro)";
            var item = new ListViewItem([binding.Trigger.ToString(), binding.Layer.ToString(), binding.Action.Describe()])
            {
                Tag = binding,
                Checked = binding.Enabled,
            };
            _list.Items.Add(item);
        }
        _list.EndUpdate();
        _loading = false;
        _diagram.Invalidate();
    }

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

    private string? DescribeDiagramButton(int key)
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
        if (binding.Action is MacroAction macro)
            macro.MacroName = _context.Config.FindMacro(macro.MacroId)?.Name ?? "(deleted macro)";
        string scope = NagaButton.IsSide(key) && binding.Trigger.Plate is null ? " (any plate)" : "";
        return binding.Action.Describe() + scope + fallback;
    }

    private void OnDiagramClicked(int key)
    {
        var existing = FindNagaBinding(key, ShownLayer);
        if (existing is not null)
        {
            EditBinding(existing);
            return;
        }
        var preset = new Trigger
        {
            Source = TriggerSource.NagaButton,
            Key = key,
            Plate = NagaButton.IsSide(key) ? ShownPlate : null,
        };
        using var dialog = new BindingDialog(_context, null, preset, ShownLayer);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.Result is { } binding)
            Upsert(binding, replacing: null);
    }

    private Binding? Selected => _list.SelectedItems.Count > 0 ? _list.SelectedItems[0].Tag as Binding : null;

    private void Add()
    {
        using var dialog = new BindingDialog(_context, null);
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
            _context.Engine.Router.NagaButtonEvent -= _onNagaButton;
        base.Dispose(disposing);
    }
}
