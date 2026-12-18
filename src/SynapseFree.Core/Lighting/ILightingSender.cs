using SynapseFree.Core.Devices;
using SynapseFree.Core.Protocol;

namespace SynapseFree.Core.Lighting;

/// <summary>Sends lighting reports to a device. Throws (e.g. <see cref="RazerException"/>) if the device doesn't answer.</summary>
public interface ILightingSender
{
    void Send(LightingDevice device, IReadOnlyList<RazerReport> reports);

    RazerReport Query(LightingDevice device, RazerReport request);
}

/// <summary>
/// Talks to the real devices. The Naga goes through <see cref="MouseService"/>, so lighting never interleaves with
/// button programming or DPI changes. The others are reached through their control collection, found once with
/// <see cref="RazerDeviceLocator"/> and looked up again if it stops answering (e.g. after a replug).
/// </summary>
public sealed class HidLightingSender(MouseService mouse) : ILightingSender
{
    private readonly object _gate = new();
    private readonly Dictionary<ushort, RazerControlEndpoint> _endpoints = [];

    public void Send(LightingDevice device, IReadOnlyList<RazerReport> reports)
    {
        if (device.IsNaga)
        {
            mouse.Run(m =>
            {
                foreach (var report in reports)
                    m.Send(report);
            });
            return;
        }
        WithTransport(device, transport =>
        {
            foreach (var report in reports)
                transport.Send(report);
            return 0;
        });
    }

    public RazerReport Query(LightingDevice device, RazerReport request) =>
        device.IsNaga ? mouse.Run(m => m.Send(request)) : WithTransport(device, transport => transport.Send(request));

    /// <summary>Forgets where the devices are (call after USB devices change).</summary>
    public void Forget()
    {
        lock (_gate)
            _endpoints.Clear();
    }

    private T WithTransport<T>(LightingDevice device, Func<RazerTransport, T> action)
    {
        lock (_gate)
        {
            for (int attempt = 0; ; attempt++)
            {
                var endpoint = Endpoint(device);
                try
                {
                    using var transport = RazerTransport.Open(endpoint.Collection.Path, endpoint.TransactionId);
                    return action(transport);
                }
                catch (Exception ex) when (attempt == 0 && LightingService.IsDeviceError(ex))
                {
                    _endpoints.Remove(device.ProductId); // look it up again once
                }
            }
        }
    }

    private RazerControlEndpoint Endpoint(LightingDevice device)
    {
        if (!_endpoints.TryGetValue(device.ProductId, out var endpoint))
        {
            endpoint = RazerDeviceLocator.Locate(device.ProductId)
                ?? throw new RazerException($"{device.Name} isn't connected.");
            _endpoints[device.ProductId] = endpoint;
        }
        return endpoint;
    }
}
