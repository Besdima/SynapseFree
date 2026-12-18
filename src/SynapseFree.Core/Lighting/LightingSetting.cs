namespace SynapseFree.Core.Lighting;

/// <summary>The lighting chosen for one device (saved in the settings, one per device).</summary>
public sealed class LightingSetting
{
    public LightingEffect Effect { get; set; } = LightingEffect.Static;

    /// <summary>One colour, two colours or random (breathing and starlight only).</summary>
    public LightingColorMode Colors { get; set; } = LightingColorMode.One;

    public string Color1 { get; set; } = Rgb.RazerGreen.ToHex();
    public string Color2 { get; set; } = "#00A0FF";

    /// <summary>Reactive: 1 (short) to 4 (long) afterglow; starlight: 1 (fast) to 3 (slow).</summary>
    public int Speed { get; set; } = 2;

    /// <summary>Wave direction: 1 or 2 (what each means depends on the device).</summary>
    public int Direction { get; set; } = 1;

    /// <summary>Brightness in percent (0–100).</summary>
    public int Brightness { get; set; } = 100;

    /// <summary>Changed but not yet sent to the device (e.g. it wasn't connected); sent when it appears.</summary>
    public bool NeedsApply { get; set; }

    public LightingSetting Clone() => (LightingSetting)MemberwiseClone();
}
