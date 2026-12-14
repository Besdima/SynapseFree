using System.Diagnostics;
using System.Runtime.InteropServices;
using SynapseFree.Core.Platform;

namespace SynapseFree.Core.Tests;

public sealed class SafeFileReaderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "SynapseFreeSafeRead_" + Guid.NewGuid().ToString("N"));

    public SafeFileReaderTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        // Remove junctions first (non-recursively) so the cleanup never follows them.
        foreach (var d in Directory.GetDirectories(_dir).Where(d => new DirectoryInfo(d).Attributes.HasFlag(FileAttributes.ReparsePoint)))
            Directory.Delete(d);
        Directory.Delete(_dir, recursive: true);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLink(string newFile, string existingFile, IntPtr securityAttributes);

    [Fact]
    public void ReadsAPlainFile()
    {
        string file = Path.Combine(_dir, "config.json");
        File.WriteAllText(file, "{ \"ok\": true }");
        Assert.Equal("{ \"ok\": true }", SafeFileReader.ReadAllText(file));
    }

    [Fact]
    public void RejectsAHardLink()
    {
        string target = Path.Combine(_dir, "elsewhere.json");
        File.WriteAllText(target, "{}");
        string link = Path.Combine(_dir, "config.json");
        Assert.True(CreateHardLink(link, target, IntPtr.Zero));

        var ex = Assert.Throws<IOException>(() => SafeFileReader.ReadAllText(link));
        Assert.Contains("hard links", ex.Message);
    }

    [Fact]
    public void RejectsAFileReachedThroughAJunction()
    {
        string real = Path.Combine(_dir, "real");
        Directory.CreateDirectory(real);
        File.WriteAllText(Path.Combine(real, "config.json"), "{}");
        string junction = Path.Combine(_dir, "SynapseFree");
        using (var mklink = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junction}\" \"{real}\"")
               { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!)
        {
            mklink.WaitForExit();
            Assert.Equal(0, mklink.ExitCode);
        }

        var ex = Assert.Throws<IOException>(() => SafeFileReader.ReadAllText(Path.Combine(junction, "config.json")));
        Assert.Contains("redirected", ex.Message);
    }

    [Fact]
    public void RejectsAMissingFile() =>
        Assert.Throws<IOException>(() => SafeFileReader.ReadAllText(Path.Combine(_dir, "nope.json")));
}
