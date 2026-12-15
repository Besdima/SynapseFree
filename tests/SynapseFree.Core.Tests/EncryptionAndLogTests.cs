using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using SynapseFree.Core.Config;
using SynapseFree.Core.Diagnostics;
using SynapseFree.Core.Platform;

namespace SynapseFree.Core.Tests;

public sealed class EncryptionAndLogTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "SynapseFreeEnc_" + Guid.NewGuid().ToString("N"));

    public EncryptionAndLogTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        foreach (var d in Directory.GetDirectories(_dir, "*", SearchOption.AllDirectories)
                     .Where(d => new DirectoryInfo(d).Attributes.HasFlag(FileAttributes.ReparsePoint)))
            Directory.Delete(d);
        Directory.Delete(_dir, recursive: true);
    }

    private static AppConfig SampleConfig()
    {
        var config = new AppConfig();
        config.Profiles[0].Name = "SecretProfileName";
        config.Profiles[0].Bindings.Add(new Binding { Action = new TextAction { Text = "my password" } });
        return config;
    }

    [Fact]
    public void SavedSettings_AreEncryptedOnDisk_AndLoadBack()
    {
        var store = new ConfigStore(Path.Combine(_dir, "config.dat"));
        store.Save(SampleConfig());

        byte[] raw = File.ReadAllBytes(store.FilePath);
        Assert.True(ConfigProtector.IsEncrypted(raw));
        string asText = Encoding.UTF8.GetString(raw);
        Assert.DoesNotContain("SecretProfileName", asText);
        Assert.DoesNotContain("my password", asText);

        var loaded = new ConfigStore(store.FilePath).Load(out var warning);
        Assert.Null(warning);
        Assert.Equal("SecretProfileName", loaded.Profiles[0].Name);
    }

    [Fact]
    public void PlainSettingsFromOlderVersions_AreEncrypted_AndTheOwnPlainCopiesDeleted()
    {
        string folder = Path.Combine(_dir, "SynapseFree");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "config.json"), ConfigStore.Serialize(SampleConfig()));
        File.WriteAllText(Path.Combine(folder, "config.json.bak"), "{}");

        var config = ConfigStore.ForAppData(_dir).Load(out var warning);

        Assert.Null(warning);
        Assert.Equal("SecretProfileName", config.Profiles[0].Name);
        Assert.True(ConfigProtector.IsEncrypted(File.ReadAllBytes(Path.Combine(folder, "config.dat"))));
        Assert.False(File.Exists(Path.Combine(folder, "config.json")));
        Assert.False(File.Exists(Path.Combine(folder, "config.json.bak")));
    }

    [Fact]
    public void OldAppNameSettings_AreReadButLeftInPlace()
    {
        string legacy = Path.Combine(_dir, "RazerArm", "config.json");
        Directory.CreateDirectory(Path.GetDirectoryName(legacy)!);
        File.WriteAllText(legacy, ConfigStore.Serialize(SampleConfig()));

        var config = ConfigStore.ForAppData(_dir).Load();

        Assert.Equal("SecretProfileName", config.Profiles[0].Name);
        Assert.True(File.Exists(legacy));
        Assert.True(File.Exists(Path.Combine(_dir, "SynapseFree", "config.dat")));
    }

    [Fact]
    public void SettingsEncryptedElsewhere_AreSetAside_WithAClearWarning()
    {
        string path = Path.Combine(_dir, "config.dat");
        // The marker followed by data this account can't decrypt (as if copied from another PC).
        File.WriteAllBytes(path, [.. "SynapseFree.Encrypted.v1\n"u8.ToArray(), .. Enumerable.Range(0, 64).Select(i => (byte)i)]);

        var config = new ConfigStore(path).Load(out var warning);

        Assert.Contains("another Windows account or PC", warning);
        Assert.Single(config.Profiles);
        Assert.False(File.Exists(path));
        Assert.Single(Directory.GetFiles(_dir, "config.dat.unreadable-*"));
    }

    [Fact]
    public void Export_WritesPlainReadableJson()
    {
        string export = Path.Combine(_dir, "export.json");
        ConfigStore.ExportUnencrypted(SampleConfig(), export);

        string json = File.ReadAllText(export);
        Assert.Contains("SecretProfileName", json);
        Assert.Equal("SecretProfileName", ConfigStore.Deserialize(json).Profiles[0].Name);
        Assert.False(ConfigProtector.IsEncrypted(File.ReadAllBytes(export)));
    }

    [Fact]
    public void ExportedFile_CanBeLoadedAsSettings_AndGetsEncrypted()
    {
        string path = Path.Combine(_dir, "config.dat");
        ConfigStore.ExportUnencrypted(SampleConfig(), path);

        var config = new ConfigStore(path).Load();

        Assert.Equal("SecretProfileName", config.Profiles[0].Name);
        Assert.True(ConfigProtector.IsEncrypted(File.ReadAllBytes(path)));
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLink(string newFile, string existingFile, IntPtr securityAttributes);

    [Fact]
    public void Appender_WritesInANormalFolder()
    {
        string file = Path.Combine(_dir, "logs", "a.log");
        using (var stream = SafeFileAppender.OpenAppend(file, _dir))
            stream.Write("hello\n"u8);
        using (var stream = SafeFileAppender.OpenAppend(file, _dir))
            stream.Write("again\n"u8);
        Assert.Equal("hello\nagain\n", File.ReadAllText(file));
    }

    [Fact]
    public void Appender_RefusesAHardLink()
    {
        string target = Path.Combine(_dir, "elsewhere.txt");
        File.WriteAllText(target, "precious");
        string link = Path.Combine(_dir, "a.log");
        Assert.True(CreateHardLink(link, target, IntPtr.Zero));

        Assert.Throws<IOException>(() => SafeFileAppender.OpenAppend(link, _dir).Dispose());
        Assert.Equal("precious", File.ReadAllText(target));
    }

    [Fact]
    public void Appender_RefusesAJunctionedFolder()
    {
        string real = Path.Combine(_dir, "real");
        Directory.CreateDirectory(real);
        string junction = Path.Combine(_dir, "logs");
        MakeJunction(junction, real);

        Assert.Throws<IOException>(() => SafeFileAppender.OpenAppend(Path.Combine(junction, "a.log"), _dir).Dispose());
        Assert.Empty(Directory.GetFiles(real));
    }

    [Fact]
    public void Log_WritesLines_AndSwitchesItselfOffRatherThanFollowALink()
    {
        string logs = Path.Combine(_dir, "logs");
        Log.Initialize(logs, _dir);
        Log.Info("hello from a test");
        Log.Error("boom", new InvalidOperationException("details"));
        string file = Log.CurrentFile!;
        Log.Close();

        string text = File.ReadAllText(file);
        Assert.Contains("INFO  hello from a test", text);
        Assert.Contains("ERROR boom", text);
        Assert.Contains("InvalidOperationException: details", text);

        string real = Path.Combine(_dir, "real2");
        Directory.CreateDirectory(real);
        string junction = Path.Combine(_dir, "logs2");
        MakeJunction(junction, real);
        Log.Initialize(junction, _dir);
        Log.Info("must not be written through the junction");
        Log.Close();
        Assert.Empty(Directory.GetFiles(real));
    }

    private static void MakeJunction(string junction, string target)
    {
        using var mklink = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junction}\" \"{target}\"")
        { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
        mklink.WaitForExit();
        Assert.Equal(0, mklink.ExitCode);
    }
}
