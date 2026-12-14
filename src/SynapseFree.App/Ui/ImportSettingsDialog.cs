using SynapseFree.Core;
using SynapseFree.Core.Config;
using static SynapseFree.App.Ui.UiKit;

namespace SynapseFree.App.Ui;

/// <summary>
/// Admin mode keeps its own settings where only administrators can change them. This dialog shows what the normal
/// (per-user) settings contain and imports them only if the user confirms, so nothing a program without admin rights
/// may have planted there is trusted silently.
/// </summary>
internal sealed class ImportSettingsDialog : Form
{
    private ImportSettingsDialog(string intro, string summary)
    {
        Text = "Import settings into admin mode";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MinimizeBox = false;
        MaximizeBox = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

        var details = new TextBox
        {
            Text = summary.Replace("\n", "\r\n"),
            ReadOnly = true,
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            Width = 560,
            Height = 200,
            Font = new Font(FontFamily.GenericMonospace, 9f),
        };
        var import = new Button { Text = "Import these settings", DialogResult = DialogResult.OK, AutoSize = true };
        var fresh = new Button { Text = "Start with empty settings", DialogResult = DialogResult.Cancel, AutoSize = true };
        CancelButton = fresh;
        Controls.Add(Column(Label(intro, wrap: true), details, Row(import, fresh)));
    }

    /// <summary>Shows the dialog if there are normal settings to import; imports them on confirmation.</summary>
    /// <returns>True if settings were imported.</returns>
    public static bool Offer(IWin32Window? owner, Engine engine, bool firstStart)
    {
        // Read-only and link-safe: this runs with admin rights on a file in the user's profile.
        var userStore = ConfigStore.ForUserReadOnly();
        if (!userStore.Exists)
        {
            if (!firstStart)
                MessageBox.Show(owner, "There are no normal (non-admin) settings to import.", "SynapseFree",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }

        AppConfig config;
        string? warning;
        try
        {
            config = userStore.Load(out warning);
        }
        catch (IOException ex)
        {
            MessageBox.Show(owner, $"Your normal settings weren't imported because the file couldn't be opened safely:\n{ex.Message}",
                "SynapseFree", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        if (warning is not null)
        {
            MessageBox.Show(owner, warning, "SynapseFree", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        string intro = (firstStart
                           ? "SynapseFree is running with admin rights, so it keeps separate settings that only " +
                             "administrators can change. Your normal settings weren't copied automatically. "
                           : "") +
                       "Importing copies your normal settings into admin mode. Only import them if you recognise " +
                       "everything below, especially programs that bindings start: in admin mode, bindings can type " +
                       "into windows running as administrator.";
        using var dialog = new ImportSettingsDialog(intro, ConfigStore.DescribeForImport(config));
        if (dialog.ShowDialog(owner) != DialogResult.OK)
            return false;
        engine.ReplaceConfig(config);
        return true;
    }
}
