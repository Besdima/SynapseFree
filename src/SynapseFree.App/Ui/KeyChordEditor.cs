using SynapseFree.Core.Config;
using Mods = SynapseFree.Core.Config.ModifierKeys;
using SynapseFree.Core.Input;

namespace SynapseFree.App.Ui;

/// <summary>Picks an output key plus modifiers: from a list (includes media keys) or by pressing it.</summary>
internal sealed class KeyChordEditor : FlowLayoutPanel
{
    private readonly ComboBox _key = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
    private readonly CheckBox _ctrl = new() { Text = "Ctrl", AutoSize = true };
    private readonly CheckBox _shift = new() { Text = "Shift", AutoSize = true };
    private readonly CheckBox _alt = new() { Text = "Alt", AutoSize = true };
    private readonly CheckBox _win = new() { Text = "Win", AutoSize = true };

    private sealed record KeyItem(int Vk, string Name)
    {
        public override string ToString() => Name;
    }

    public KeyChordEditor(InputRouter router)
    {
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        WrapContents = false;
        Margin = new Padding(0);

        _key.Items.Add(new KeyItem(0, "(modifiers only)"));
        foreach (var (vk, name) in KeyNames.All)
            _key.Items.Add(new KeyItem(vk, name));
        _key.SelectedIndex = 0;

        var capture = new KeyCaptureButton(router, "Capture…");
        capture.Captured += trigger =>
        {
            if (trigger.Source == TriggerSource.Keyboard)
                SetValue(trigger.Key, trigger.Modifiers);
        };

        foreach (var box in new[] { _ctrl, _shift, _alt, _win })
            box.Margin = new Padding(3, 6, 3, 3);
        Controls.AddRange([_ctrl, _shift, _alt, _win, _key, capture]);
    }

    public int Vk => (_key.SelectedItem as KeyItem)?.Vk ?? 0;

    public Mods Modifiers =>
        (_ctrl.Checked ? Mods.Ctrl : 0) | (_shift.Checked ? Mods.Shift : 0) |
        (_alt.Checked ? Mods.Alt : 0) | (_win.Checked ? Mods.Win : 0);

    public void SetValue(int vk, Mods modifiers)
    {
        // A captured lone modifier key becomes the key itself.
        var item = _key.Items.Cast<KeyItem>().FirstOrDefault(i => i.Vk == vk);
        if (item is null && vk != 0)
        {
            item = new KeyItem(vk, KeyNames.Name(vk));
            _key.Items.Add(item);
        }
        _key.SelectedItem = item ?? _key.Items[0];
        _ctrl.Checked = modifiers.HasFlag(Mods.Ctrl);
        _shift.Checked = modifiers.HasFlag(Mods.Shift);
        _alt.Checked = modifiers.HasFlag(Mods.Alt);
        _win.Checked = modifiers.HasFlag(Mods.Win);
    }
}
