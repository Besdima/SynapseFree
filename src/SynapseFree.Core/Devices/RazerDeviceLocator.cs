using SynapseFree.Core.Hid;
using SynapseFree.Core.Protocol;

namespace SynapseFree.Core.Devices;

/// <summary>A collection and transaction ID that answered a Razer control request.</summary>
public sealed record RazerControlEndpoint(RazerModel Model, HidCollectionInfo Collection, byte TransactionId, string FirmwareVersion);

/// <summary>
/// Finds which HID collection of a Razer device accepts control reports. Windows splits each USB interface into
/// several top-level collections; the control one declares a 91-byte feature report (report ID 0 + 90 bytes).
/// Candidates are verified with a read-only "get firmware version" request.
/// </summary>
public static class RazerDeviceLocator
{
    public static IEnumerable<HidCollectionInfo> ControlCandidates(IEnumerable<HidCollectionInfo> collections, RazerModel model) =>
        collections
            .Where(c => c.ProductId == model.ProductId && c.FeatureReportLength == RazerTransport.FeatureBufferLength)
            .OrderBy(c => c.InterfaceNumber == model.PreferredInterface ? 0 : 1)
            .ThenBy(c => c.InterfaceNumber ?? 99)
            .ThenBy(c => c.CollectionNumber ?? 0);

    public static RazerControlEndpoint? Locate(ushort productId, IReadOnlyList<HidCollectionInfo>? collections = null)
    {
        var model = DeviceRegistry.Get(productId);
        collections ??= HidDeviceEnumerator.Enumerate();
        foreach (var candidate in ControlCandidates(collections, model))
        {
            var result = TryEndpoint(model, candidate);
            if (result is not null)
                return result;
        }
        return null;
    }

    public static IReadOnlyList<RazerControlEndpoint> LocateAll(IReadOnlyList<HidCollectionInfo>? collections = null)
    {
        collections ??= HidDeviceEnumerator.Enumerate();
        var found = new List<RazerControlEndpoint>();
        foreach (ushort pid in collections.Select(c => c.ProductId).Distinct())
        {
            var endpoint = Locate(pid, collections);
            if (endpoint is not null)
                found.Add(endpoint);
        }
        return found;
    }

    /// <summary>Tries every known transaction ID on one collection. Returns null if none answers.</summary>
    public static RazerControlEndpoint? TryEndpoint(RazerModel model, HidCollectionInfo collection)
    {
        HidDevice? device = HidDevice.TryOpen(collection.Path);
        if (device is null)
            return null;

        using var transport = new RazerTransport(device, 0xFF) { BusyTimeout = TimeSpan.FromMilliseconds(150) };
        foreach (byte transactionId in model.TransactionIds)
        {
            transport.TransactionId = transactionId;
            var response = transport.TrySend(RazerCommands.GetFirmwareVersion(), out _);
            if (response is not null)
                return new RazerControlEndpoint(model, collection, transactionId, FormatFirmware(response));
        }
        return null;
    }

    public static string FormatFirmware(RazerReport response) => $"v{response.Arguments[0]}.{response.Arguments[1]:D2}";
}
