using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace SynapseFree.Core.Platform;

/// <summary>
/// Reads a file in a location a less-privileged user controls (e.g. their %APPDATA%) from an elevated process,
/// refusing anything that could redirect the read elsewhere: a symbolic link or junction (at the file or in any parent
/// folder) or a hard link to another file. Checks and read use the same handle, so the file can't be swapped between
/// them.
/// </summary>
public static class SafeFileReader
{
    private const uint GENERIC_READ = 0x80000000;
    private const uint FILE_SHARE_READ = 0x1;
    private const uint OPEN_EXISTING = 3;
    private const uint FILE_FLAG_OPEN_REPARSE_POINT = 0x00200000;
    private const uint FILE_ATTRIBUTE_REPARSE_POINT = 0x400;
    private const uint FILE_ATTRIBUTE_DIRECTORY = 0x10;

    [StructLayout(LayoutKind.Sequential)]
    private struct BY_HANDLE_FILE_INFORMATION
    {
        public uint FileAttributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastAccessTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWriteTime;
        public uint VolumeSerialNumber;
        public uint FileSizeHigh;
        public uint FileSizeLow;
        public uint NumberOfLinks;
        public uint FileIndexHigh;
        public uint FileIndexLow;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFile(string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes,
        uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out BY_HANDLE_FILE_INFORMATION info);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern uint GetFinalPathNameByHandle(SafeFileHandle file, StringBuilder path, uint length, uint flags);

    /// <exception cref="IOException">The file is missing, a link, or reached through a redirection.</exception>
    public static string ReadAllText(string path)
    {
        using var reader = new StreamReader(new MemoryStream(ReadAllBytes(path)), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    /// <exception cref="IOException">The file is missing, a link, or reached through a redirection.</exception>
    public static byte[] ReadAllBytes(string path)
    {
        string expected = Path.GetFullPath(path);
        using var handle = CreateFile(expected, GENERIC_READ, FILE_SHARE_READ, IntPtr.Zero, OPEN_EXISTING,
            FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
        if (handle.IsInvalid)
            throw new IOException($"Couldn't open {expected}.", new Win32Exception(Marshal.GetLastWin32Error()));

        if (!GetFileInformationByHandle(handle, out var info))
            throw new IOException($"Couldn't inspect {expected}.", new Win32Exception(Marshal.GetLastWin32Error()));
        if ((info.FileAttributes & (FILE_ATTRIBUTE_REPARSE_POINT | FILE_ATTRIBUTE_DIRECTORY)) != 0)
            throw new IOException($"{expected} is a link or folder, not a settings file.");
        if (info.NumberOfLinks != 1)
            throw new IOException($"{expected} has hard links to other files.");

        // A junction or symbolic link in any parent folder shows up as a different final path.
        var final = new StringBuilder(1024);
        uint length = GetFinalPathNameByHandle(handle, final, (uint)final.Capacity, 0);
        if (length == 0 || length >= final.Capacity)
            throw new IOException($"Couldn't resolve {expected}.", new Win32Exception(Marshal.GetLastWin32Error()));
        string resolved = final.ToString();
        if (resolved.StartsWith(@"\\?\UNC\", StringComparison.Ordinal))
            resolved = @"\\" + resolved[8..];
        else if (resolved.StartsWith(@"\\?\", StringComparison.Ordinal))
            resolved = resolved[4..];
        if (!string.Equals(resolved, expected, StringComparison.OrdinalIgnoreCase))
            throw new IOException($"{expected} is redirected to {resolved}.");

        using var stream = new FileStream(handle, FileAccess.Read);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
