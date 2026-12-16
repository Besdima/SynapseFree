namespace SynapseFree.Core.Devices;

/// <summary>What a key in a keyboard drawing is (and how to draw it).</summary>
public enum KeyCapKind
{
    /// <summary>An ordinary rectangular key.</summary>
    Key,
    /// <summary>The ISO Enter key: an inverted L two rows tall. The bounds cover both rows.</summary>
    IsoEnter,
    /// <summary>A key the keyboard handles itself; Windows never sees it (Fn).</summary>
    Internal,
    MediaPrevious,
    MediaPlayPause,
    MediaNext,
    /// <summary>Turning the volume dial left. The bounds are the whole dial.</summary>
    DialLeft,
    /// <summary>Turning the volume dial right. The bounds are the whole dial.</summary>
    DialRight,
    /// <summary>Pressing the volume dial. The bounds are its centre.</summary>
    DialPress,
}

/// <summary>
/// One key of a keyboard drawing. Positions and sizes are in key units (1 = a letter key) from the top-left corner
/// of Esc.
/// </summary>
/// <param name="ScanCode">Scan code as the low-level keyboard hook reports it (0 for keys Windows never sees).</param>
/// <param name="Extended">The hook's "extended key" flag for this key.</param>
/// <param name="Vk">Virtual-key code (on a US layout for <paramref name="LayoutDependent"/> keys; 0 if none).</param>
/// <param name="Label">Text on the keycap, or null to show the key's name.</param>
/// <param name="LayoutDependent">
/// Letters, digits and punctuation: which virtual key they send depends on the Windows keyboard layout, so it is
/// worked out from the scan code.
/// </param>
public sealed record KeyCap(
    string Id,
    int ScanCode,
    bool Extended,
    int Vk,
    float X,
    float Y,
    float Width = 1,
    float Height = 1,
    string? Label = null,
    KeyCapKind Kind = KeyCapKind.Key,
    bool LayoutDependent = false)
{
    /// <summary>Windows sees this key, so it can trigger bindings.</summary>
    public bool Bindable => Kind != KeyCapKind.Internal && Vk != 0;

    public bool IsDial => Kind is KeyCapKind.DialLeft or KeyCapKind.DialRight or KeyCapKind.DialPress;

    public bool IsNumpad => Id.StartsWith("Num", StringComparison.Ordinal);
}
