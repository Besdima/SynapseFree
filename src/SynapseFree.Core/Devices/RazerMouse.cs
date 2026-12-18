using System.Text;
using SynapseFree.Core.Protocol;

namespace SynapseFree.Core.Devices;

/// <summary>Control API for a Razer mouse: identity, DPI, polling rate and on-board button functions.</summary>
public sealed class RazerMouse : IDisposable
{
    /// <summary>Button profile 1 is what the mouse runs and keeps across power cycles.</summary>
    public const byte PersistentProfile = 0x01;

    private readonly RazerTransport _transport;

    private RazerMouse(RazerControlEndpoint endpoint, RazerTransport transport)
    {
        Endpoint = endpoint;
        _transport = transport;
    }

    public RazerControlEndpoint Endpoint { get; }
    public RazerModel Model => Endpoint.Model;
    public string FirmwareVersion => Endpoint.FirmwareVersion;

    public static RazerMouse Open(RazerControlEndpoint endpoint) =>
        new(endpoint, RazerTransport.Open(endpoint.Collection.Path, endpoint.TransactionId));

    public static RazerMouse? TryOpenFirst()
    {
        var collections = Hid.HidDeviceEnumerator.Enumerate();
        foreach (var model in DeviceRegistry.Models.Values.Where(m => m.Kind == RazerDeviceKind.Mouse))
        {
            if (!collections.Any(c => c.ProductId == model.ProductId))
                continue;
            var endpoint = RazerDeviceLocator.Locate(model.ProductId, collections);
            if (endpoint is not null)
                return Open(endpoint);
        }
        return null;
    }

    public string GetSerial()
    {
        var response = _transport.Send(RazerCommands.GetSerial());
        var bytes = response.Arguments.Take(22).TakeWhile(b => b != 0).ToArray();
        return Encoding.ASCII.GetString(bytes).Trim();
    }

    public (int X, int Y) GetDpi() => RazerCommands.ParseDpi(_transport.Send(RazerCommands.GetDpi(RazerReport.NoStore)));

    public void SetDpi(int dpi, bool persist = false) => SetDpi(dpi, dpi, persist);

    /// <summary>
    /// Sets the live DPI (storage 0, what the sensor uses right now). With <paramref name="persist"/> the value is also
    /// written to storage 1, the DPI the mouse starts with after a power cycle. Verified on the Naga Trinity: a
    /// storage-1 write alone does not change the live DPI.
    /// </summary>
    public void SetDpi(int dpiX, int dpiY, bool persist = false)
    {
        int max = Model.MaxDpi > 0 ? Model.MaxDpi : 50000;
        dpiX = Math.Clamp(dpiX, 100, max);
        dpiY = Math.Clamp(dpiY, 100, max);
        _transport.Send(RazerCommands.SetDpi(dpiX, dpiY, RazerReport.NoStore));
        if (persist)
            _transport.Send(RazerCommands.SetDpi(dpiX, dpiY, RazerReport.VarStore));
    }

    public int GetPollingRate() =>
        RazerCommands.PollingRateFromByte(_transport.Send(RazerCommands.GetPollingRate()).Arguments[0]);

    public void SetPollingRate(int hz) => _transport.Send(RazerCommands.SetPollingRate(hz));

    public ButtonFunction GetButtonFunction(byte buttonId, byte layer = 0, byte profile = PersistentProfile) =>
        RazerCommands.ParseButtonFunction(_transport.Send(RazerCommands.GetButtonFunction(profile, buttonId, layer)));

    public ButtonFunction? TryGetButtonFunction(byte buttonId, byte layer = 0, byte profile = PersistentProfile)
    {
        var response = _transport.TrySend(RazerCommands.GetButtonFunction(profile, buttonId, layer), out _);
        return response is null ? null : RazerCommands.ParseButtonFunction(response);
    }

    /// <summary>Raw side-plate code (see <see cref="NagaButtonTable.PlateFromCode"/>).</summary>
    public byte GetSidePlateCode() => _transport.Send(RazerCommands.GetSidePlate()).Arguments[0];

    /// <summary>Activates button functions written with <see cref="SetButtonFunction"/> (otherwise they apply after a replug).</summary>
    public void CommitButtonFunctions() => _transport.Send(RazerCommands.CommitButtonFunctions());

    /// <summary>Writes a button function, then reads it back to confirm. Call <see cref="CommitButtonFunctions"/> after the last write.</summary>
    public void SetButtonFunction(byte buttonId, ButtonFunction function, byte layer = 0, byte profile = PersistentProfile)
    {
        _transport.Send(RazerCommands.SetButtonFunction(profile, buttonId, layer, function));
        var readBack = GetButtonFunction(buttonId, layer, profile);
        if (!readBack.Equals(function))
            throw new RazerException($"Button 0x{buttonId:X2} reads back as {readBack} after writing {function}.");
    }

    /// <summary>Sends any request (e.g. lighting) on the mouse's control channel and returns the response.</summary>
    public RazerReport Send(RazerReport request) => _transport.Send(request);

    public void Dispose() => _transport.Dispose();
}
