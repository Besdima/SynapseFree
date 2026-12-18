namespace SynapseFree.Core.Lighting;

/// <summary>A lighting effect built into Razer devices (the device animates it by itself).</summary>
public enum LightingEffect
{
    Off,
    Static,
    Breathing,
    Spectrum,
    Wave,
    /// <summary>Keys light up when pressed and fade out.</summary>
    Reactive,
    /// <summary>Random keys twinkle.</summary>
    Starlight,
}

/// <summary>Which colours an effect with colour choices uses (breathing, starlight).</summary>
public enum LightingColorMode
{
    One,
    Two,
    Random,
}
