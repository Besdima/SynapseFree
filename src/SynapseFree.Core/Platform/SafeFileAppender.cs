using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace SynapseFree.Core.Platform;

/// <summary>
/// Opens a file for appending in a folder a less-privileged user controls (e.g. %LOCALAPPDATA%) without following
/// links: folders below <c>trustedRoot</c> must not be junctions or symbolic links, and the file itself must not be
/// a link, a hard link, or reached through a redirection. Writing through a planted link from an elevated process
/// could otherwise overwrite a protected file.
/// </summary>
public static class SafeFileAppender
{
    private const uint FILE_APPEND_DATA = 0x0004;
    private const uint FILE_READ_ATTRIBUTES = 0x0080;
    private const uint SYNCHRONIZE = 0x00100000;
    private const uint FILE_SHARE_READ = 0x1;
    private const uint FILE_SHARE_DELETE = 0x4;
    private const uint OPEN_ALWAYS = 4;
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

    /// <exception cref="IOException">A folder or the file is a link, or the path is redirected.</exception>
    public static FileStream OpenAppend(string path, string trustedRoot)
    {
        string full = Path.GetFullPath(path);
        EnsureFolderWithoutLinks(Path.GetDirectoryName(full)!, Path.GetFullPath(trustedRoot));

        var handle = CreateFile(full, FILE_APPEND_DATA | FILE_READ_ATTRIBUTES | SYNCHRONIZE, FILE_SHARE_READ | FILE_SHARE_DELETE,
            IntPtr.Zero, OPEN_ALWAYS, FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
        if (handle.IsInvalid)
            throw new IOException($"Couldn't open {full}.", new Win32Exception(Marshal.GetLastWin32Error()));
        try
        {
            if (!GetFileInformationByHandle(handle, out var info))
                throw new IOException($"Couldn't inspect {full}.", new Win32Exception(Marshal.GetLastWin32Error()));
            if ((info.FileAttributes & (FILE_ATTRIBUTE_REPARSE_POINT | FILE_ATTRIBUTE_DIRECTORY)) != 0)
                throw new IOException($"{full} is a link or folder.");
            if (info.NumberOfLinks != 1)
                throw new IOException($"{full} has hard links to other files.");
            string resolved = FinalPath(handle);
            if (!string.Equals(resolved, full, StringComparison.OrdinalIgnoreCase))
                throw new IOException($"{full} is redirected to {resolved}.");
            return new FileStream(handle, FileAccess.Write);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    /// <summary>Creates missing folders below <paramref name="trustedRoot"/>, refusing any existing junction or link.</summary>
    private static void EnsureFolderWithoutLinks(string folder, string trustedRoot)
    {
        string root = Path.TrimEndingDirectorySeparator(trustedRoot);
        if (!folder.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(folder, root, StringComparison.OrdinalIgnoreCase))
            throw new IOException($"{folder} isn't inside {root}.");

        string current = root;
        foreach (string part in folder[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            var info = new DirectoryInfo(current);
            if (info.Exists)
            {
                if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    throw new IOException($"{current} is a link; not writing logs through it.");
            }
            else
            {
                info.Create();
            }
        }
    }

    private static string FinalPath(SafeFileHandle handle)
    {
        var final = new StringBuilder(1024);
        uint length = GetFinalPathNameByHandle(handle, final, (uint)final.Capacity, 0);
        if (length == 0 || length >= final.Capacity)
            throw new IOException("Couldn't resolve the log file path.", new Win32Exception(Marshal.GetLastWin32Error()));
        string resolved = final.ToString();
        if (resolved.StartsWith(@"\\?\UNC\", StringComparison.Ordinal))
            return @"\\" + resolved[8..];
        return resolved.StartsWith(@"\\?\", StringComparison.Ordinal) ? resolved[4..] : resolved;
    }
}
