namespace SynapseFree.App.Ui;

internal static class UiKit
{
    public static Label Label(string text, bool bold = false, bool wrap = false) => new()
    {
        Text = text,
        AutoSize = true,
        MaximumSize = wrap ? new Size(560, 0) : Size.Empty,
        Font = bold ? new Font(SystemFonts.MessageBoxFont ?? Control.DefaultFont, FontStyle.Bold) : SystemFonts.MessageBoxFont,
        Margin = new Padding(3, 6, 3, 3),
    };

    public static Button Button(string text, EventHandler onClick)
    {
        var button = new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(6, 2, 6, 2) };
        button.Click += onClick;
        return button;
    }

    public static FlowLayoutPanel Row(params Control[] controls)
    {
        var row = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
        };
        row.Controls.AddRange(controls);
        return row;
    }

    public static FlowLayoutPanel Column(params Control[] controls)
    {
        var column = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Margin = new Padding(0),
        };
        column.Controls.AddRange(controls);
        return column;
    }

    public static GroupBox Group(string title, Control content)
    {
        var group = new GroupBox
        {
            Text = title,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(10, 6, 10, 10),
            Margin = new Padding(6),
            Dock = DockStyle.Top,
        };
        content.Dock = DockStyle.Fill;
        group.Controls.Add(content);
        return group;
    }

    /// <summary>A vertically scrolling page that stacks groups top to bottom.</summary>
    public static FlowLayoutPanel Page(params Control[] sections)
    {
        var page = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(6),
        };
        page.Controls.AddRange(sections);
        return page;
    }

    public static string? Prompt(IWin32Window owner, string title, string label, string initial = "", bool multiline = false)
    {
        using var form = new Form
        {
            Text = title,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(10),
            ShowInTaskbar = false,
        };
        var box = new TextBox
        {
            Text = initial,
            Width = 360,
            Multiline = multiline,
            Height = multiline ? 120 : 0,
            ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None,
            AcceptsReturn = multiline,
        };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        form.Controls.Add(Column(Label(label), box, Row(ok, cancel)));
        form.AcceptButton = multiline ? null : ok;
        form.CancelButton = cancel;
        return form.ShowDialog(owner) == DialogResult.OK ? box.Text : null;
    }

    public static int? PromptNumber(IWin32Window owner, string title, string label, int initial, int min, int max)
    {
        string? text = Prompt(owner, title, label, initial.ToString());
        if (text is null)
            return null;
        return int.TryParse(text.Trim(), out int value) ? Math.Clamp(value, min, max) : null;
    }

    public static void Error(IWin32Window? owner, string message) =>
        MessageBox.Show(owner, message, "SynapseFree", MessageBoxButtons.OK, MessageBoxIcon.Warning);
}
