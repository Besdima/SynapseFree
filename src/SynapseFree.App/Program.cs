namespace SynapseFree.App;

internal static class Program
{
    internal const string ShowSettingsEventName = @"Local\SynapseFree.ShowSettings";
    private const string MutexName = @"Local\SynapseFree.SingleInstance";

    [STAThread]
    private static void Main(string[] args)
    {
        using var mutex = new Mutex(initiallyOwned: true, MutexName, out bool firstInstance);
        if (!firstInstance)
        {
            // Already running: ask that instance to show its settings window.
            try
            {
                using var signal = EventWaitHandle.OpenExisting(ShowSettingsEventName);
                signal.Set();
            }
            catch (WaitHandleCannotBeOpenedException)
            {
            }
            return;
        }

        ApplicationConfiguration.Initialize();
        bool startInTray = args.Any(a => string.Equals(a, "--tray", StringComparison.OrdinalIgnoreCase));
        Application.Run(new TrayContext(showSettings: !startInTray));
    }
}
