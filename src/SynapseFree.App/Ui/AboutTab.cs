using System.Reflection;
using SynapseFree.Core.Platform;
using static SynapseFree.App.Ui.UiKit;

namespace SynapseFree.App.Ui;

/// <summary>Version, author links, credits and disclaimer.</summary>
internal sealed class AboutTab : TabPage
{
    public const string WebsiteUrl = "https://besdima.dev/";
    public const string LinkedInUrl = "https://www.linkedin.com/in/besdima/";
    public const string CoffeeUrl = "https://www.buymeacoffee.com/besdima";
    public const string RepositoryUrl = "https://github.com/Besdima/SynapseFree";

    public AboutTab()
    {
        Text = "About";

        string version = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "dev";

        var title = new Label
        {
            Text = "SynapseFree",
            AutoSize = true,
            Font = new Font(SystemFonts.MessageBoxFont?.FontFamily ?? FontFamily.GenericSansSerif, 20f, FontStyle.Bold),
            Margin = new Padding(3, 6, 3, 0),
        };
        var subtitle = Label($"Version {version} · Razer settings for Windows on ARM");
        var project = Row(Link("Source code, releases and issues on GitHub", RepositoryUrl));

        var what = Group("What it is", Column(Label(
            "SynapseFree is a native ARM64 replacement for the Razer Synapse features that don't work on Windows on ARM: " +
            "Naga Trinity button remapping (all side plates, wheel click, tilt and the buttons behind the wheel), " +
            "keyboard hotkeys and macros, a Hypershift layer, per-app profiles, and mouse DPI and polling rate. " +
            "It installs no driver: Windows' built-in HID driver already runs Razer devices, and SynapseFree sends the " +
            "same control commands Synapse does. Nothing is sent over the network.", wrap: true)));

        var coffee = new Button
        {
            Text = "Buy me a coffee",
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(10, 4, 10, 4),
            BackColor = Color.FromArgb(255, 221, 0),
            ForeColor = Color.Black,
            FlatStyle = FlatStyle.Flat,
            Font = new Font(SystemFonts.MessageBoxFont ?? DefaultFont, FontStyle.Bold),
            Cursor = Cursors.Hand,
        };
        coffee.FlatAppearance.BorderSize = 0;
        coffee.Click += (_, _) => Open(CoffeeUrl);

        var author = Group("Author", Column(
            Label("Made by besdima. If SynapseFree saves you from Synapse withdrawal, a coffee is always appreciated.", wrap: true),
            Row(Link("Website — besdima.dev", WebsiteUrl), Link("LinkedIn", LinkedInUrl)),
            coffee));

        var credits = Group("Credits", Column(Label(
            "The Razer protocol details come from public research by the OpenRazer project, antirazer and razerqdhid. " +
            "SynapseFree is an independent implementation released under the MIT license.", wrap: true)));

        var disclaimer = Group("Disclaimer", Column(Label(
            "SynapseFree is not affiliated with, endorsed by or supported by Razer Inc. Razer, Synapse, Naga, Huntsman and " +
            "Chroma are trademarks of Razer Inc. Use at your own risk; \"Restore original buttons\" on the Mouse tab puts " +
            "the mouse back the way it was.", wrap: true)));

        Controls.Add(Page(Column(title, subtitle, project), what, author, credits, disclaimer));
    }

    private static LinkLabel Link(string text, string url)
    {
        var link = new LinkLabel { Text = text, AutoSize = true, Margin = new Padding(3, 6, 12, 3) };
        link.LinkClicked += (_, _) => Open(url);
        return link;
    }

    private static void Open(string url)
    {
        try
        {
            ShellLauncher.Open(url);
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            MessageBox.Show($"Couldn't open {url}:\n{ex.Message}", "SynapseFree", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
