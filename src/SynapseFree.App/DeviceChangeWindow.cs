using SynapseFree.Core.Hid;

namespace SynapseFree.App;

/// <summary>
/// Hidden top-level window that receives the WM_DEVICECHANGE broadcast (DBT_DEVNODES_CHANGED), which Windows sends
/// whenever a device is added or removed. Message-only windows don't get broadcasts, so this is a normal hidden window.
/// <para>
/// It is also the app's "main window" for shutdown requests: the installer (closing SynapseFree before an upgrade or
/// uninstall), Restart Manager and Windows sign-out send WM_CLOSE / WM_ENDSESSION to top-level windows, and a tray
/// app without a visible form would otherwise ignore them.
/// </para>
/// </summary>
internal sealed class DeviceChangeWindow : NativeWindow
{
    private const int WM_CLOSE = 0x0010;
    private const int WM_QUERYENDSESSION = 0x0011;
    private const int WM_ENDSESSION = 0x0016;
    private const int WM_DEVICECHANGE = 0x0219;
    private const int DBT_DEVNODES_CHANGED = 0x0007;

    private readonly IntPtr _hidNotification;

    public DeviceChangeWindow()
    {
        CreateHandle(new CreateParams { Caption = "SynapseFree.DeviceChange" });
        _hidNotification = DeviceBroadcast.RegisterForHid(Handle);
    }

    public event Action? DevicesChanged;

    /// <summary>A Razer HID device arrived (argument: product ID). Also raised for a quick unplug and replug.</summary>
    public event Action<ushort>? RazerDeviceArrived;

    /// <summary>Something asked SynapseFree to close (installer, Restart Manager, sign-out).</summary>
    public event Action? ExitRequested;

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case WM_DEVICECHANGE when (int)m.WParam == DBT_DEVNODES_CHANGED:
                DevicesChanged?.Invoke();
                break;
            case WM_DEVICECHANGE when (int)m.WParam == DeviceBroadcast.DBT_DEVICEARRIVAL:
                if (DeviceBroadcast.InterfacePath(m.LParam) is { } path &&
                    HidDeviceEnumerator.ProductIdFromPath(path, HidDeviceEnumerator.RazerVendorId) is { } productId)
                {
                    RazerDeviceArrived?.Invoke(productId);
                }
                DevicesChanged?.Invoke();
                break;
            case WM_QUERYENDSESSION:
                m.Result = 1; // nothing to save interactively; always agree
                return;
            case WM_ENDSESSION when m.WParam != IntPtr.Zero:
            case WM_CLOSE:
                ExitRequested?.Invoke();
                return; // don't destroy the window here; exiting the app cleans everything up
        }
        base.WndProc(ref m);
    }

    public override void DestroyHandle()
    {
        DeviceBroadcast.Unregister(_hidNotification);
        base.DestroyHandle();
    }
}
