using System.ComponentModel;
using Microsoft.Win32.SafeHandles;

namespace SynapseFree.Core.Hid;

/// <summary>
/// An open handle to a HID collection. Windows opens keyboard and mouse collections exclusively, so those can
/// only be opened with zero access rights. That is still enough for feature reports, because
/// IOCTL_HID_SET_FEATURE / IOCTL_HID_GET_FEATURE are FILE_ANY_ACCESS.
/// </summary>
public sealed class HidDevice : IDisposable
{
    private readonly SafeFileHandle _handle;

    private HidDevice(SafeFileHandle handle, string path, bool readWrite)
    {
        _handle = handle;
        Path = path;
        IsReadWrite = readWrite;
    }

    public string Path { get; }
    public bool IsReadWrite { get; }

    public static HidDevice Open(string path)
    {
        var device = TryOpen(path);
        if (device is null)
            throw new Win32Exception($"Could not open HID device {path}");
        return device;
    }

    public static HidDevice? TryOpen(string path)
    {
        var handle = HidNative.CreateFile(path, HidNative.GENERIC_READ | HidNative.GENERIC_WRITE,
            HidNative.FILE_SHARE_READ | HidNative.FILE_SHARE_WRITE, IntPtr.Zero, HidNative.OPEN_EXISTING, 0, IntPtr.Zero);
        if (!handle.IsInvalid)
            return new HidDevice(handle, path, readWrite: true);
        handle.Dispose();

        handle = HidNative.CreateFile(path, 0,
            HidNative.FILE_SHARE_READ | HidNative.FILE_SHARE_WRITE, IntPtr.Zero, HidNative.OPEN_EXISTING, 0, IntPtr.Zero);
        if (!handle.IsInvalid)
            return new HidDevice(handle, path, readWrite: false);
        handle.Dispose();
        return null;
    }

    internal SafeFileHandle Handle => _handle;

    /// <summary>Sends a feature report. <paramref name="buffer"/>[0] must be the report ID.</summary>
    public bool TrySetFeature(byte[] buffer, out int win32Error)
    {
        bool ok = HidNative.HidD_SetFeature(_handle, buffer, buffer.Length);
        win32Error = ok ? 0 : System.Runtime.InteropServices.Marshal.GetLastWin32Error();
        return ok;
    }

    /// <summary>Reads a feature report. <paramref name="buffer"/>[0] must be the report ID to read.</summary>
    public bool TryGetFeature(byte[] buffer, out int win32Error)
    {
        bool ok = HidNative.HidD_GetFeature(_handle, buffer, buffer.Length);
        win32Error = ok ? 0 : System.Runtime.InteropServices.Marshal.GetLastWin32Error();
        return ok;
    }

    /// <summary>Blocking read of the next input report (only works on collections opened read/write).</summary>
    public bool TryReadInput(byte[] buffer, out int bytesRead) =>
        HidNative.ReadFile(_handle, buffer, buffer.Length, out bytesRead, IntPtr.Zero);

    public void Dispose() => _handle.Dispose();
}
