using System.Reflection;
using System.Runtime.InteropServices;
using SynapseFree.Core.Diagnostics;
using SynapseFree.Core.Platform;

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

        Log.Initialize();
        string version = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "dev";
        Log.Info($"SynapseFree {version} starting. Windows {Environment.OSVersion.Version}, {RuntimeInformation.OSArchitecture} " +
                 $"(process {RuntimeInformation.ProcessArchitecture}), .NET {Environment.Version}, " +
                 $"admin rights: {(StartupManager.IsProcessElevated() ? "yes" : "no")}, from {Environment.ProcessPath}.");

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            Log.Error("Unexpected error.", e.Exception);
            MessageBox.Show($"Something went wrong: {e.Exception.Message}\n\nDetails were written to the log in {Log.Folder}.",
                "SynapseFree", MessageBoxButtons.OK, MessageBoxIcon.Error);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Log.Error("Unexpected error; SynapseFree has to close.", e.ExceptionObject as Exception);

        try
        {
            ApplicationConfiguration.Initialize();
            bool startInTray = args.Any(a => string.Equals(a, "--tray", StringComparison.OrdinalIgnoreCase));
            Application.Run(new TrayContext(showSettings: !startInTray));
        }
        finally
        {
            Log.Info("SynapseFree exited.");
            Log.Close();
        }
    }
}
