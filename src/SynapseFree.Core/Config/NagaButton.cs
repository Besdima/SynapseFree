namespace SynapseFree.Core.Config;

/// <summary>The Naga Trinity's swappable side plates. The value is the number of side buttons.</summary>
public enum SidePlateKind
{
    Two = 2,
    Seven = 7,
    Twelve = 12,
}

/// <summary>
/// Naga button numbers used in <see cref="Trigger.Key"/> for <see cref="TriggerSource.NagaButton"/>:
/// 1..12 are side-plate buttons, 101..105 the buttons on top of the mouse.
/// </summary>
public static class NagaButton
{
    public const int WheelClick = 101;
    public const int TiltLeft = 102;
    public const int TiltRight = 103;
    public const int DpiUp = 104;
    public const int DpiDown = 105;

    public static readonly int[] TopButtons = [WheelClick, TiltLeft, TiltRight, DpiUp, DpiDown];

    public static bool IsSide(int key) => key is >= 1 and <= 12;

    public static bool IsTop(int key) => key is >= WheelClick and <= DpiDown;

    public static string Name(int key) => key switch
    {
        WheelClick => "Wheel click",
        TiltLeft => "Wheel tilt left",
        TiltRight => "Wheel tilt right",
        DpiUp => "Upper top button (DPI up)",
        DpiDown => "Lower top button (DPI down)",
        _ => $"Side button {key}",
    };

    public static string PlateName(SidePlateKind? plate) => plate switch
    {
        SidePlateKind.Twelve => "12-button plate",
        SidePlateKind.Seven => "7-button plate",
        SidePlateKind.Two => "2-button plate",
        _ => "any plate",
    };
}
