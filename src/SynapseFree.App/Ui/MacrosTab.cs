using SynapseFree.Core.Config;
using Mods = SynapseFree.Core.Config.ModifierKeys;
using SynapseFree.Core.Input;
using static SynapseFree.App.Ui.UiKit;

namespace SynapseFree.App.Ui;

/// <summary>Macro library: record, edit steps, test.</summary>
internal sealed class MacrosTab : TabPage
{
    private readonly SettingsContext _context;
    private readonly ListBox _macros = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly ListBox _steps = new() { Dock = DockStyle.Fill, IntegralHeight = false, SelectionMode = SelectionMode.MultiExtended };
    private readonly TextBox _name = new() { Width = 260 };
    private readonly CheckBox _recordDelays = new() { Text = "Record delays", Checked = true, AutoSize = true, Margin = new Padding(3, 7, 3, 3) };
    private readonly Button _recordButton;
    private readonly Label _status = Label("");
    private readonly Panel _editor;
    private readonly System.Windows.Forms.Timer _renameTimer = new() { Interval = 700 };
    private MacroRecorder? _recorder;
    private bool _loading;
    private bool _refreshingList;
    private bool _renamePending;

    public MacrosTab(SettingsContext context)
    {
        _context = context;
        Text = "Macros";

        _macros.SelectedIndexChanged += (_, _) =>
        {
            if (_refreshingList)
                return;
            FinishRename();
            ShowMacro();
        };
        _steps.DoubleClick += (_, _) => EditStep();
        // Renaming only updates the name while typing. Saving and refreshing the list wait until typing pauses,
        // Enter is pressed or the box loses focus, and never change the list selection (which would take focus
        // away from the text box).
        _name.TextChanged += (_, _) =>
        {
            if (_loading || Current is not { } macro || string.IsNullOrWhiteSpace(_name.Text))
                return;
            macro.Name = _name.Text.Trim();
            _renamePending = true;
            _renameTimer.Stop();
            _renameTimer.Start();
        };
        _renameTimer.Tick += (_, _) => FinishRename();
        _name.Leave += (_, _) => FinishRename();
        _name.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                FinishRename();
            }
        };

        _recordButton = Button("● Record", (_, _) => ToggleRecording());

        var left = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.Controls.Add(_macros, 0, 0);
        left.Controls.Add(Row(Button("New", (_, _) => NewMacro()), Button("Duplicate", (_, _) => Duplicate()), Button("Delete", (_, _) => DeleteMacro())), 0, 1);

        var stepButtons = Column(
            Button("Add delay…", (_, _) => AddStep(PromptDelay())),
            Button("Add text…", (_, _) => AddStep(PromptText())),
            Button("Add key press…", (_, _) => AddKeyPress()),
            Button("Edit…", (_, _) => EditStep()),
            Button("Delete steps", (_, _) => DeleteSteps()),
            Button("Move up", (_, _) => MoveStep(-1)),
            Button("Move down", (_, _) => MoveStep(+1)),
            Button("Set all delays…", (_, _) => SetAllDelays()),
            Button("Clear", (_, _) => ClearSteps()));

        var stepsArea = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        stepsArea.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        stepsArea.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        stepsArea.Controls.Add(_steps, 0, 0);
        stepsArea.Controls.Add(stepButtons, 1, 0);

        var right = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1 };
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.Controls.Add(Row(Label("Name:"), _name), 0, 0);
        right.Controls.Add(Row(_recordButton, _recordDelays, Button("▶ Test (plays in 3 s)", (_, _) => TestPlay()), _status), 0, 1);
        right.Controls.Add(stepsArea, 0, 2);
        right.Controls.Add(Label("While recording, keystrokes are captured here and don't reach other apps. " +
                                 "Bind a macro to a button on the Bindings tab (\"Run macro\").", wrap: true), 0, 3);
        _editor = right;

        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 250));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        split.Controls.Add(left, 0, 0);
        split.Controls.Add(right, 1, 0);
        Controls.Add(split);

        Reload();
    }

    private Macro? Current => _macros.SelectedItem as Macro;

    public void Reload()
    {
        var selected = Current;
        _macros.Items.Clear();
        foreach (var macro in _context.Config.Macros)
            _macros.Items.Add(macro);
        if (selected is not null && _macros.Items.Contains(selected))
            _macros.SelectedItem = selected;
        else if (_macros.Items.Count > 0)
            _macros.SelectedIndex = 0;
        ShowMacro();
    }

    private void FinishRename()
    {
        _renameTimer.Stop();
        if (!_renamePending)
            return;
        _renamePending = false;
        _context.Commit();
        RefreshMacroNames();
        _context.RaiseMacrosChanged();
    }

    private void RefreshMacroNames()
    {
        // ListBox caches ToString(); re-setting an item refreshes it. Doing so briefly deselects it, so ignore the
        // selection events and put the selection back.
        _refreshingList = true;
        try
        {
            int selected = _macros.SelectedIndex;
            for (int i = 0; i < _macros.Items.Count; i++)
                _macros.Items[i] = _macros.Items[i];
            _macros.SelectedIndex = selected;
        }
        finally
        {
            _refreshingList = false;
        }
    }

    private void ShowMacro()
    {
        _loading = true;
        var macro = Current;
        _editor.Enabled = macro is not null;
        _name.Text = macro?.Name ?? "";
        _steps.BeginUpdate();
        _steps.Items.Clear();
        if (macro is not null)
            foreach (var step in macro.Steps)
                _steps.Items.Add(step);
        _steps.EndUpdate();
        _loading = false;
    }

    private void Changed()
    {
        _context.Commit();
        int top = _steps.TopIndex;
        var selected = _steps.SelectedIndices.Cast<int>().ToList();
        ShowMacro();
        _steps.TopIndex = Math.Min(top, Math.Max(0, _steps.Items.Count - 1));
        foreach (int i in selected.Where(i => i < _steps.Items.Count))
            _steps.SetSelected(i, true);
    }

    private void NewMacro()
    {
        var macro = new Macro { Name = $"Macro {_context.Config.Macros.Count + 1}" };
        _context.Config.Macros.Add(macro);
        _context.Commit();
        _context.RaiseMacrosChanged();
        Reload();
        _macros.SelectedItem = macro;
        _name.Focus();
        _name.SelectAll();
    }

    private void Duplicate()
    {
        if (Current is not { } source)
            return;
        var json = System.Text.Json.JsonSerializer.Serialize(source, ConfigStore.JsonOptions);
        var copy = System.Text.Json.JsonSerializer.Deserialize<Macro>(json, ConfigStore.JsonOptions)!;
        copy.Id = Guid.NewGuid();
        copy.Name = source.Name + " (copy)";
        _context.Config.Macros.Add(copy);
        _context.Commit();
        _context.RaiseMacrosChanged();
        Reload();
        _macros.SelectedItem = copy;
    }

    private void DeleteMacro()
    {
        if (Current is not { } macro)
            return;
        int uses = _context.Config.Profiles.Sum(p => p.Bindings.Count(b => b.Action is MacroAction m && m.MacroId == macro.Id));
        string question = uses > 0
            ? $"\"{macro.Name}\" is used by {uses} binding(s), which will be removed. Delete it?"
            : $"Delete \"{macro.Name}\"?";
        if (MessageBox.Show(this, question, "SynapseFree", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        foreach (var profile in _context.Config.Profiles)
            profile.Bindings.RemoveAll(b => b.Action is MacroAction m && m.MacroId == macro.Id);
        _context.Config.Macros.Remove(macro);
        _context.Commit();
        _context.RaiseMacrosChanged();
        Reload();
    }

    private void ToggleRecording()
    {
        if (Current is not { } macro)
            return;

        if (_recorder is null)
        {
            if (macro.Steps.Count > 0 &&
                MessageBox.Show(this, "Replace the existing steps with a new recording?", "SynapseFree",
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                return;

            _recorder = new MacroRecorder(_context.Engine.Router, _recordDelays.Checked);
            _recorder.StepRecorded += step => BeginInvoke(() => _steps.Items.Add(step));
            _steps.Items.Clear();
            _recordButton.Text = "■ Stop recording";
            _status.Text = "Recording… type the keys now.";
            _macros.Enabled = false;
            _recorder.Start();
            return;
        }

        var steps = _recorder.Stop();
        _recorder = null;
        _recordButton.Text = "● Record";
        _status.Text = $"Recorded {steps.Count(s => s.Kind == MacroStepKind.KeyDown)} key presses.";
        _macros.Enabled = true;
        macro.Steps = steps;
        Changed();
    }

    private MacroStep? PromptDelay(int initial = 50)
    {
        int? ms = PromptNumber(this, "Delay", "Delay in milliseconds:", initial, 0, 600_000);
        return ms is null ? null : MacroStep.Wait(ms.Value);
    }

    private MacroStep? PromptText(string initial = "")
    {
        string? text = Prompt(this, "Type text", "Text to type:", initial, multiline: true);
        return string.IsNullOrEmpty(text) ? null : MacroStep.Type(text.Replace("\r\n", "\n"));
    }

    private void AddKeyPress()
    {
        using var form = new Form
        {
            Text = "Add key press",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(10),
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
        };
        var editor = new KeyChordEditor(_context.Engine.Router);
        var ok = new Button { Text = "Add", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        form.Controls.Add(Column(Label("Key (with modifiers) to press and release:"), editor, Row(ok, cancel)));
        form.CancelButton = cancel;
        if (form.ShowDialog(this) != DialogResult.OK || (editor.Vk == 0 && editor.Modifiers == Mods.None))
            return;

        var mods = KeyNames.ModifierVks(editor.Modifiers).ToList();
        var steps = new List<MacroStep>();
        steps.AddRange(mods.Select(MacroStep.Down));
        if (editor.Vk != 0)
        {
            steps.Add(MacroStep.Down(editor.Vk));
            steps.Add(MacroStep.Up(editor.Vk));
        }
        steps.AddRange(Enumerable.Reverse(mods).Select(MacroStep.Up));
        InsertSteps(steps);
    }

    private void AddStep(MacroStep? step)
    {
        if (step is not null)
            InsertSteps([step]);
    }

    private void InsertSteps(List<MacroStep> steps)
    {
        if (Current is not { } macro)
            return;
        int index = _steps.SelectedIndices.Count > 0 ? _steps.SelectedIndices.Cast<int>().Max() + 1 : macro.Steps.Count;
        macro.Steps.InsertRange(index, steps);
        _steps.ClearSelected();
        Changed();
        _steps.SetSelected(Math.Min(index + steps.Count - 1, _steps.Items.Count - 1), true);
    }

    private void EditStep()
    {
        if (Current is not { } macro || _steps.SelectedIndices.Count != 1)
            return;
        int index = _steps.SelectedIndex;
        var step = macro.Steps[index];
        MacroStep? replacement = step.Kind switch
        {
            MacroStepKind.Delay => PromptDelay(step.DelayMs),
            MacroStepKind.Text => PromptText(step.Text ?? ""),
            _ => null,
        };
        if (replacement is null)
            return;
        macro.Steps[index] = replacement;
        Changed();
    }

    private void DeleteSteps()
    {
        if (Current is not { } macro || _steps.SelectedIndices.Count == 0)
            return;
        foreach (int i in _steps.SelectedIndices.Cast<int>().OrderByDescending(i => i))
            macro.Steps.RemoveAt(i);
        _steps.ClearSelected();
        Changed();
    }

    private void MoveStep(int direction)
    {
        if (Current is not { } macro || _steps.SelectedIndices.Count != 1)
            return;
        int index = _steps.SelectedIndex;
        int target = index + direction;
        if (target < 0 || target >= macro.Steps.Count)
            return;
        (macro.Steps[index], macro.Steps[target]) = (macro.Steps[target], macro.Steps[index]);
        _steps.ClearSelected();
        Changed();
        _steps.ClearSelected();
        _steps.SetSelected(target, true);
    }

    private void SetAllDelays()
    {
        if (Current is not { } macro)
            return;
        int? ms = PromptNumber(this, "Set all delays", "Set every delay to (ms). Use 0 to remove delays:", 30, 0, 600_000);
        if (ms is null)
            return;
        macro.Steps.RemoveAll(s => s.Kind == MacroStepKind.Delay);
        if (ms > 0)
        {
            for (int i = macro.Steps.Count - 1; i > 0; i--)
                macro.Steps.Insert(i, MacroStep.Wait(ms.Value));
        }
        Changed();
    }

    private void ClearSteps()
    {
        if (Current is not { } macro)
            return;
        macro.Steps.Clear();
        Changed();
    }

    private void TestPlay()
    {
        if (Current is not { } macro || macro.Steps.Count == 0)
            return;
        _status.Text = "Switch to the target window… playing in 3 s";
        var injector = _context.Engine.Injector;
        Task.Run(async () =>
        {
            await Task.Delay(3000);
            MacroPlayer.Play(macro, injector, 1, CancellationToken.None);
        }).ContinueWith(_ => BeginInvoke(() => _status.Text = "Played."));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _recorder?.Stop();
            FinishRename();
            _renameTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}
