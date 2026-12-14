namespace SynapseFree.Core.Protocol;

/// <summary>HID Keyboard/Keypad page (0x07) usages and their Windows virtual-key equivalents.</summary>
public static class HidUsages
{
    public const byte F13 = 0x68;
    public const byte F24 = 0x73;

    private static readonly Dictionary<byte, (string Name, int Vk)> Table = Build();

    private static Dictionary<byte, (string, int)> Build()
    {
        var t = new Dictionary<byte, (string, int)>();
        for (int i = 0; i < 26; i++)
            t[(byte)(0x04 + i)] = (((char)('A' + i)).ToString(), 'A' + i);
        for (int i = 0; i < 9; i++)
            t[(byte)(0x1E + i)] = ((i + 1).ToString(), '1' + i);
        t[0x27] = ("0", '0');
        t[0x28] = ("Enter", 0x0D);
        t[0x29] = ("Esc", 0x1B);
        t[0x2A] = ("Backspace", 0x08);
        t[0x2B] = ("Tab", 0x09);
        t[0x2C] = ("Space", 0x20);
        t[0x2D] = ("-", 0xBD);
        t[0x2E] = ("=", 0xBB);
        t[0x2F] = ("[", 0xDB);
        t[0x30] = ("]", 0xDD);
        t[0x31] = ("\\", 0xDC);
        t[0x33] = (";", 0xBA);
        t[0x34] = ("'", 0xDE);
        t[0x35] = ("`", 0xC0);
        t[0x36] = (",", 0xBC);
        t[0x37] = (".", 0xBE);
        t[0x38] = ("/", 0xBF);
        t[0x39] = ("CapsLock", 0x14);
        for (int i = 0; i < 12; i++)
            t[(byte)(0x3A + i)] = ($"F{i + 1}", 0x70 + i);
        t[0x46] = ("PrintScreen", 0x2C);
        t[0x47] = ("ScrollLock", 0x91);
        t[0x48] = ("Pause", 0x13);
        t[0x49] = ("Insert", 0x2D);
        t[0x4A] = ("Home", 0x24);
        t[0x4B] = ("PageUp", 0x21);
        t[0x4C] = ("Delete", 0x2E);
        t[0x4D] = ("End", 0x23);
        t[0x4E] = ("PageDown", 0x22);
        t[0x4F] = ("Right", 0x27);
        t[0x50] = ("Left", 0x25);
        t[0x51] = ("Down", 0x28);
        t[0x52] = ("Up", 0x26);
        for (int i = 0; i < 12; i++)
            t[(byte)(F13 + i)] = ($"F{13 + i}", 0x7C + i);
        t[0xE0] = ("LCtrl", 0xA2);
        t[0xE1] = ("LShift", 0xA0);
        t[0xE2] = ("LAlt", 0xA4);
        t[0xE3] = ("LWin", 0x5B);
        t[0xE4] = ("RCtrl", 0xA3);
        t[0xE5] = ("RShift", 0xA1);
        t[0xE6] = ("RAlt", 0xA5);
        t[0xE7] = ("RWin", 0x5C);
        return t;
    }

    public static string Name(byte usage) => Table.TryGetValue(usage, out var entry) ? entry.Name : $"HID 0x{usage:X2}";

    public static int? ToVirtualKey(byte usage) => Table.TryGetValue(usage, out var entry) ? entry.Vk : null;

    public static byte? FromVirtualKey(int vk)
    {
        foreach (var (usage, entry) in Table)
            if (entry.Vk == vk)
                return usage;
        return null;
    }

    /// <summary>F13..F24 are the keys reserved for "slots" the Naga side buttons are bound to in hardware.</summary>
    public static bool IsSlotKey(byte usage) => usage is >= F13 and <= F24;

    /// <summary>The number row (1..9, 0, -, =), which is what the Naga's 12-button side plate sends by default.</summary>
    public static bool IsNumberRow(byte usage) => usage is >= 0x1E and <= 0x27 or 0x2D or 0x2E;

    /// <summary>Index 0..11 of a number-row key in 1,2,...,9,0,-,= order, or -1.</summary>
    public static int NumberRowIndex(byte usage) => usage switch
    {
        >= 0x1E and <= 0x27 => usage - 0x1E,
        0x2D => 10,
        0x2E => 11,
        _ => -1,
    };
}
