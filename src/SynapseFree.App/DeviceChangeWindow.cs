namespace SynapseFree.App;

/// <summary>
/// Hidden top-level window that receives the WM_DEVICECHANGE broadcast (DBT_DEVNODES_CHANGED), which Windows sends
/// whenever a device is added or removed. Message-only windows don't get broadcasts, so this is a normal hidden window.
/// </summary>
internal sealed class DeviceChangeWindow : NativeWindow
{
    private const int WM_DEVICECHANGE = 0x0219;
    private const int DBT_DEVNODES_CHANGED = 0x0007;

    public DeviceChangeWindow() => CreateHandle(new CreateParams { Caption = "SynapseFree.DeviceChange" });

    public event Action? DevicesChanged;

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_DEVICECHANGE && (int)m.WParam == DBT_DEVNODES_CHANGED)
            DevicesChanged?.Invoke();
        base.WndProc(ref m);
    }
}
