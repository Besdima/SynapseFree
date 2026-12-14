namespace SynapseFree.Core.Protocol;

/// <summary>Function categories for a physical mouse button (first byte of the 7-byte function block).</summary>
public enum ButtonCategory : byte
{
    Disabled = 0x00,
    Mouse = 0x01,
    Keyboard = 0x02,
    MacroFixed = 0x03,
    MacroWhileHeld = 0x04,
    MacroToggle = 0x05,
    DpiSwitch = 0x06,
    ProfileSwitch = 0x07,
    SystemPower = 0x09,
    Consumer = 0x0A,
    MouseDoubleClick = 0x0B,
    Hypershift = 0x0C,
    KeyboardTurbo = 0x0D,
    MouseTurbo = 0x0E,
    MacroSequence = 0x0F,
    WheelMode = 0x12,
}

[Flags]
public enum HidModifiers : byte
{
    None = 0,
    LeftCtrl = 0x01,
    LeftShift = 0x02,
    LeftAlt = 0x04,
    LeftGui = 0x08,
    RightCtrl = 0x10,
    RightShift = 0x20,
    RightAlt = 0x40,
    RightGui = 0x80,
}

/// <summary>
/// The 7-byte function block stored on the mouse for one button:
/// <c>[category][data length][up to 5 data bytes]</c>.
/// </summary>
public sealed record ButtonFunction(ButtonCategory Category, byte[] Data)
{
    public const int EncodedLength = 7;
    public const int MaxDataLength = 5;

    public static ButtonFunction Disabled() => new(ButtonCategory.Disabled, []);

    public static ButtonFunction MouseButton(byte button) => new(ButtonCategory.Mouse, [button]);

    public static ButtonFunction Keyboard(byte hidUsage, HidModifiers modifiers = HidModifiers.None) =>
        new(ButtonCategory.Keyboard, [(byte)modifiers, hidUsage]);

    public bool IsKeyboard => Category == ButtonCategory.Keyboard && Data.Length >= 2;
    public byte KeyUsage => IsKeyboard ? Data[1] : (byte)0;
    public HidModifiers KeyModifiers => IsKeyboard ? (HidModifiers)Data[0] : HidModifiers.None;

    public void WriteTo(Span<byte> destination)
    {
        if (Data.Length > MaxDataLength)
            throw new InvalidOperationException($"Button function data is at most {MaxDataLength} bytes.");
        destination[..EncodedLength].Clear();
        destination[0] = (byte)Category;
        destination[1] = (byte)Data.Length;
        Data.CopyTo(destination[2..]);
    }

    public byte[] ToBytes()
    {
        var bytes = new byte[EncodedLength];
        WriteTo(bytes);
        return bytes;
    }

    public static ButtonFunction Read(ReadOnlySpan<byte> source)
    {
        int length = Math.Min((int)source[1], MaxDataLength);
        return new ButtonFunction((ButtonCategory)source[0], source.Slice(2, length).ToArray());
    }

    public static ButtonFunction FromHex(string hex) => Read(Convert.FromHexString(hex).AsSpan());

    public string ToHex() => Convert.ToHexString(ToBytes());

    public bool Equals(ButtonFunction? other) =>
        other is not null && Category == other.Category && Data.AsSpan().SequenceEqual(other.Data);

    public override int GetHashCode() => HashCode.Combine(Category, Convert.ToHexString(Data));

    public override string ToString() => Category switch
    {
        ButtonCategory.Disabled => "Disabled",
        ButtonCategory.Mouse when Data.Length >= 1 => $"Mouse button 0x{Data[0]:X2}",
        ButtonCategory.Keyboard when Data.Length >= 2 =>
            (KeyModifiers == HidModifiers.None ? "" : $"{KeyModifiers}+") + HidUsages.Name(KeyUsage),
        _ => $"{Category} [{Convert.ToHexString(Data)}]",
    };
}
