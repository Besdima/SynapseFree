using System.Runtime.InteropServices;

namespace SynapseFree.Core.Hid;

/// <summary>
/// Per-device arrival notifications for HID devices (WM_DEVICECHANGE / DBT_DEVICEARRIVAL). The generic
/// DBT_DEVNODES_CHANGED broadcast doesn't say what changed, so a device unplugged and plugged back in quickly looks
/// like nothing happened; registering for the HID interface class tells us each device that arrives.
/// </summary>
public static class DeviceBroadcast
{
    public const int DBT_DEVICEARRIVAL = 0x8000;
    private const int DBT_DEVTYP_DEVICEINTERFACE = 5;
    private const int DEVICE_NOTIFY_WINDOW_HANDLE = 0;
    private const int NameOffset = 28; // size, type, reserved (4 bytes each), class GUID (16)

    /// <summary>GUID_DEVINTERFACE_HID.</summary>
    public static readonly Guid HidInterfaceClass = new("4D1E55B2-F16F-11CF-88CB-001111000030");

    [StructLayout(LayoutKind.Sequential)]
    private struct DEV_BROADCAST_DEVICEINTERFACE
    {
        public int dbcc_size;
        public int dbcc_devicetype;
        public int dbcc_reserved;
        public Guid dbcc_classguid;
        public short dbcc_name;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr RegisterDeviceNotificationW(IntPtr recipient, ref DEV_BROADCAST_DEVICEINTERFACE filter, int flags);

    [DllImport("user32.dll")]
    private static extern bool UnregisterDeviceNotification(IntPtr handle);

    /// <summary>Asks Windows to send this window DBT_DEVICEARRIVAL for HID devices. Returns the registration (0 on failure).</summary>
    public static IntPtr RegisterForHid(IntPtr window)
    {
        var filter = new DEV_BROADCAST_DEVICEINTERFACE
        {
            dbcc_size = Marshal.SizeOf<DEV_BROADCAST_DEVICEINTERFACE>(),
            dbcc_devicetype = DBT_DEVTYP_DEVICEINTERFACE,
            dbcc_classguid = HidInterfaceClass,
        };
        return RegisterDeviceNotificationW(window, ref filter, DEVICE_NOTIFY_WINDOW_HANDLE);
    }

    public static void Unregister(IntPtr registration)
    {
        if (registration != IntPtr.Zero)
            UnregisterDeviceNotification(registration);
    }

    /// <summary>The device path in a DBT_DEVICEARRIVAL message's lParam, if it is a device-interface broadcast.</summary>
    public static string? InterfacePath(IntPtr lParam)
    {
        if (lParam == IntPtr.Zero || Marshal.ReadInt32(lParam, 4) != DBT_DEVTYP_DEVICEINTERFACE)
            return null;
        return Marshal.PtrToStringUni(lParam + NameOffset);
    }
}
