using SynapseFree.Core.Hid;

namespace SynapseFree.Core.Devices;

/// <summary>
/// Reads the Naga Trinity's event reports (interface 1, collection 5). When the side plate is swapped the mouse
/// sends <c>05 0E &lt;plate code&gt;</c> there. Runs on a background thread until the device goes away or Dispose.
/// </summary>
public sealed class NagaEventListener : IDisposable
{
    private readonly HidDevice _device;
    private readonly Thread _thread;
    private volatile bool _stopped;

    private NagaEventListener(HidDevice device)
    {
        _device = device;
        _thread = new Thread(Run) { IsBackground = true, Name = "NagaEventListener" };
    }

    /// <summary>Raised on the listener thread with the raw plate code.</summary>
    public event Action<byte>? PlateCodeReported;

    /// <summary>Raised once when reading stops because the device was disconnected.</summary>
    public event Action? Stopped;

    public static NagaEventListener? TryStart(IReadOnlyList<HidCollectionInfo>? collections = null)
    {
        collections ??= HidDeviceEnumerator.Enumerate();
        var target = collections.FirstOrDefault(c =>
            c.ProductId == NagaButtonTable.NagaTrinityProductId && c.InterfaceNumber == 1 && c.CollectionNumber == 5 &&
            c.InputReportLength > 0);
        if (target is null)
            return null;
        var device = HidDevice.TryOpen(target.Path);
        if (device is null || !device.IsReadWrite)
        {
            device?.Dispose();
            return null;
        }
        var listener = new NagaEventListener(device);
        listener._thread.Start();
        return listener;
    }

    private void Run()
    {
        var buffer = new byte[64];
        while (!_stopped && _device.TryReadInput(buffer, out int read))
        {
            if (_stopped)
                return;
            if (read >= 3 && buffer[0] == 0x05 && buffer[1] == 0x0E)
                PlateCodeReported?.Invoke(buffer[2]);
        }
        if (!_stopped)
            Stopped?.Invoke();
    }

    public bool IsRunning => _thread.IsAlive && !_stopped;

    /// <summary>
    /// Stops raising events. A read already in progress stays blocked until the next report or until the device is
    /// unplugged (synchronous HID reads can't be cancelled from another thread); the thread is a background thread.
    /// </summary>
    public void Dispose()
    {
        _stopped = true;
        _device.Dispose();
    }
}
