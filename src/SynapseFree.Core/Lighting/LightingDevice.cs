using System.Globalization;
using SynapseFree.Core.Devices;

namespace SynapseFree.Core.Lighting;

/// <summary>
/// How to light one Razer device: the storage and LED selectors and transaction IDs its lighting commands use, and
/// which built-in effects it has. Values from OpenRazer's drivers (see the lighting design doc).
/// </summary>
/// <param name="Kind">"Keyboard", "Mouse", "Mousepad", "Headset stand".</param>
/// <param name="KeepsLighting">The device stores its lighting itself; false = it must be sent again after a replug.</param>
/// <param name="Direction1">What wave direction 1 looks like on this device (2 is the opposite).</param>
/// <param name="BrightnessZones">LEDs that each take their own brightness, if not just <paramref name="Led"/>; the first is read back.</param>
public sealed record LightingDevice(
    ushort ProductId,
    string Name,
    string Kind,
    byte Storage,
    byte Led,
    byte TransactionId,
    byte BrightnessTransactionId,
    IReadOnlyList<LightingEffect> Effects,
    bool CanReadBrightness,
    bool KeepsLighting,
    string Direction1 = "",
    string Direction2 = "",
    IReadOnlyList<byte>? BrightnessZones = null)
{
    /// <summary>The LEDs brightness is set on (the first is the one read back).</summary>
    public IReadOnlyList<byte> BrightnessLeds => BrightnessZones ?? [Led];

    public bool IsNaga => ProductId == DeviceRegistry.NagaTrinity;

    public bool Supports(LightingEffect effect) => Effects.Contains(effect);

    /// <summary>Highest speed setting of an effect (reactive 4, starlight 3), or 0 if it has none.</summary>
    public int MaxSpeed(LightingEffect effect) => effect switch
    {
        LightingEffect.Reactive => 4,
        LightingEffect.Starlight => 3,
        _ => 0,
    };

    /// <summary>The effect can use one colour, two colours or random ones.</summary>
    public bool HasColorModes(LightingEffect effect) => effect is LightingEffect.Breathing or LightingEffect.Starlight;
}

/// <summary>The lit devices SynapseFree knows how to drive.</summary>
public static class LightingDevices
{
    public static IReadOnlyList<LightingDevice> All { get; } =
    [
        new(DeviceRegistry.HuntsmanV2, "Razer Huntsman V2", "Keyboard", Storage: 0x01, Led: 0x05,
            TransactionId: 0x1F, BrightnessTransactionId: 0x1F,
            [LightingEffect.Off, LightingEffect.Static, LightingEffect.Breathing, LightingEffect.Spectrum,
             LightingEffect.Wave, LightingEffect.Reactive, LightingEffect.Starlight],
            CanReadBrightness: true, KeepsLighting: true, "Left to right", "Right to left"),
        new(DeviceRegistry.NagaTrinity, "Razer Naga Trinity", "Mouse", Storage: 0x00, Led: 0x00,
            TransactionId: 0x1F, BrightnessTransactionId: 0x3F,
            [LightingEffect.Off, LightingEffect.Static, LightingEffect.Breathing, LightingEffect.Spectrum],
            CanReadBrightness: true, KeepsLighting: false,
            // Verified on the hardware: LED 00 (OpenRazer's choice) blanks the mouse; each zone takes its own.
            BrightnessZones: [0x04, 0x01, 0x11]), // logo, scroll wheel, side
        new(DeviceRegistry.FireflyV2, "Razer Firefly V2", "Mousepad", Storage: 0x01, Led: 0x00,
            TransactionId: 0x3F, BrightnessTransactionId: 0x3F,
            [LightingEffect.Off, LightingEffect.Static, LightingEffect.Breathing, LightingEffect.Spectrum,
             LightingEffect.Wave, LightingEffect.Reactive],
            CanReadBrightness: false, KeepsLighting: true, "Anticlockwise", "Clockwise"),
        new(DeviceRegistry.BaseStationV2, "Razer Base Station V2 Chroma", "Headset stand", Storage: 0x01, Led: 0x00,
            TransactionId: 0x1F, BrightnessTransactionId: 0x1F,
            [LightingEffect.Off, LightingEffect.Static, LightingEffect.Breathing, LightingEffect.Spectrum, LightingEffect.Wave],
            CanReadBrightness: false, KeepsLighting: true, "Anticlockwise", "Clockwise"),
    ];

    public static LightingDevice? Find(ushort productId) => All.FirstOrDefault(d => d.ProductId == productId);

    /// <summary>The settings key of a device: its product ID in hex ("026C").</summary>
    public static string Key(ushort productId) => productId.ToString("X4", CultureInfo.InvariantCulture);

    public static LightingDevice? FindByKey(string key) =>
        ushort.TryParse(key, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort productId) ? Find(productId) : null;
}
