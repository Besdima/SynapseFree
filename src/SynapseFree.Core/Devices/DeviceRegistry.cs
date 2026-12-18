namespace SynapseFree.Core.Devices;

public enum RazerDeviceKind
{
    Mouse,
    Keyboard,
    Accessory,
}

/// <summary>Static knowledge about a Razer product.</summary>
/// <param name="PreferredInterface">USB interface that normally accepts control reports (OpenRazer's report index).</param>
/// <param name="TransactionIds">Transaction IDs to try, in order; the first one the device answers is used.</param>
public sealed record RazerModel(
    ushort ProductId,
    string Name,
    RazerDeviceKind Kind,
    int PreferredInterface,
    byte[] TransactionIds,
    int MaxDpi = 0,
    int[]? PollingRates = null,
    bool SupportsButtonRemap = false);

public static class DeviceRegistry
{
    public const ushort NagaTrinity = 0x0067;
    public const ushort HuntsmanV2 = 0x026C;
    public const ushort FireflyV2 = 0x0C04;
    public const ushort BaseStationV2 = 0x0F20;

    private static readonly byte[] CommonTransactionIds = [0xFF, 0x1F, 0x3F, 0x9F];

    public static readonly IReadOnlyDictionary<ushort, RazerModel> Models = new Dictionary<ushort, RazerModel>
    {
        [NagaTrinity] = new(NagaTrinity, "Razer Naga Trinity", RazerDeviceKind.Mouse, 0, [0xFF, 0x1F, 0x3F],
            MaxDpi: 16000, PollingRates: [125, 500, 1000], SupportsButtonRemap: true),
        [HuntsmanV2] = new(HuntsmanV2, "Razer Huntsman V2", RazerDeviceKind.Keyboard, 3, [0x1F, 0xFF, 0x3F]),
        [FireflyV2] = new(FireflyV2, "Razer Firefly V2", RazerDeviceKind.Accessory, 0, [0x1F, 0xFF, 0x3F]),
        [BaseStationV2] = new(BaseStationV2, "Razer Base Station V2 Chroma", RazerDeviceKind.Accessory, 0, [0x1F, 0xFF, 0x3F]),
    };

    public static RazerModel Get(ushort productId) =>
        Models.TryGetValue(productId, out var model)
            ? model
            : new RazerModel(productId, $"Razer device 1532:{productId:X4}", RazerDeviceKind.Accessory, 0, CommonTransactionIds);
}
