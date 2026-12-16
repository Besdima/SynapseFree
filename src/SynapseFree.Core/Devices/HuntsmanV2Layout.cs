using SynapseFree.Core.Config;

namespace SynapseFree.Core.Devices;

/// <summary>
/// The full-size Razer Huntsman V2 as drawn on the Bindings tab: the standard 104-key (ANSI) or 105-key (ISO) block
/// with Fn in place of the right Windows key, plus the three media keys and the volume dial in the top-right corner
/// above the number pad.
/// <para>
/// Scan codes and extended flags are what the low-level keyboard hook reports (so NumLock is extended and Pause is
/// not, the opposite of the raw scan codes). Media keys arrive as the standard Windows media keys.
/// </para>
/// </summary>
public static class HuntsmanV2Layout
{
    /// <summary>Width of the key area in key units.</summary>
    public const float Width = 22.5f;

    /// <summary>Height of the key area in key units (function row, a gap, five rows).</summary>
    public const float Height = 6.25f;

    private const float Row1 = 1.25f, Row2 = 2.25f, Row3 = 3.25f, Row4 = 4.25f, Row5 = 5.25f;
    private const float Nav = 15.25f, Pad = 18.5f;

    private static readonly IReadOnlyList<KeyCap> AnsiKeys = Build(PhysicalKeyboardLayout.Ansi);
    private static readonly IReadOnlyList<KeyCap> IsoKeys = Build(PhysicalKeyboardLayout.Iso);

    public static IReadOnlyList<KeyCap> Keys(PhysicalKeyboardLayout layout) =>
        layout == PhysicalKeyboardLayout.Iso ? IsoKeys : AnsiKeys;

    /// <summary>Centre and radius of the volume dial, in key units.</summary>
    public static (float X, float Y, float Radius) Dial => (21.82f, 0.5f, 0.68f);

    /// <summary>Where the five status lights sit (under Delete/End/Page Down), in key units.</summary>
    public static IEnumerable<(float X, float Y)> StatusLights()
    {
        for (int i = 0; i < 5; i++)
            yield return (Nav + 0.5f + i * 0.5f, Row3 + 0.45f);
    }

    private static List<KeyCap> Build(PhysicalKeyboardLayout layout)
    {
        bool iso = layout == PhysicalKeyboardLayout.Iso;
        var keys = new List<KeyCap>(110);

        void Key(string id, int scan, bool extended, int vk, float x, float y, float w = 1, float h = 1, string? label = null,
            KeyCapKind kind = KeyCapKind.Key) =>
            keys.Add(new KeyCap(id, scan, extended, vk, x, y, w, h, label, kind));

        // A key whose virtual key depends on the Windows layout (letters, digits, punctuation).
        void Char(string id, int scan, int vk, float x, float y, string? label = null) =>
            keys.Add(new KeyCap(id, scan, false, vk, x, y, Label: label, LayoutDependent: true));

        void Letters(string letters, int firstScan, float x, float y)
        {
            for (int i = 0; i < letters.Length; i++)
                Char(letters[i].ToString(), firstScan + i, letters[i], x + i, y);
        }

        // Function row.
        Key("Esc", 0x01, false, 0x1B, 0, 0, label: "Esc");
        for (int i = 0; i < 12; i++)
        {
            float x = 2 + i + (i / 4) * 0.5f;
            int scan = i < 10 ? 0x3B + i : 0x57 + (i - 10);
            Key($"F{i + 1}", scan, false, 0x70 + i, x, 0, label: $"F{i + 1}");
        }
        Key("PrintScreen", 0x37, true, 0x2C, Nav, 0, label: "PrtSc");
        Key("ScrollLock", 0x46, false, 0x91, Nav + 1, 0, label: "ScrLk");
        Key("Pause", 0x45, false, 0x13, Nav + 2, 0, label: "Pause");

        // Media keys and the volume dial above the number pad.
        Key("MediaPrevious", 0x10, true, 0xB1, Pad - 0.05f, 0.12f, 0.76f, 0.76f, kind: KeyCapKind.MediaPrevious);
        Key("MediaPlayPause", 0x22, true, 0xB3, Pad + 0.8f, 0.12f, 0.76f, 0.76f, kind: KeyCapKind.MediaPlayPause);
        Key("MediaNext", 0x19, true, 0xB0, Pad + 1.65f, 0.12f, 0.76f, 0.76f, kind: KeyCapKind.MediaNext);
        var (dx, dy, r) = Dial;
        Key("DialLeft", 0x2E, true, 0xAE, dx - r, dy - r, 2 * r, 2 * r, kind: KeyCapKind.DialLeft);
        Key("DialRight", 0x30, true, 0xAF, dx - r, dy - r, 2 * r, 2 * r, kind: KeyCapKind.DialRight);
        Key("DialPress", 0x20, true, 0xAD, dx - r * 0.55f, dy - r * 0.55f, r * 1.1f, r * 1.1f, kind: KeyCapKind.DialPress);

        // Number row.
        Char("Backtick", 0x29, 0xC0, 0, Row1);
        for (int i = 0; i < 10; i++)
            Char($"D{(i + 1) % 10}", 0x02 + i, '0' + (i + 1) % 10, 1 + i, Row1);
        Char("Minus", 0x0C, 0xBD, 11, Row1);
        Char("Equals", 0x0D, 0xBB, 12, Row1);
        Key("Backspace", 0x0E, false, 0x08, 13, Row1, 2, label: "Backspace");
        Key("Insert", 0x52, true, 0x2D, Nav, Row1, label: "Ins");
        Key("Home", 0x47, true, 0x24, Nav + 1, Row1, label: "Home");
        Key("PageUp", 0x49, true, 0x21, Nav + 2, Row1, label: "PgUp");
        Key("NumLock", 0x45, true, 0x90, Pad, Row1, label: "Num\nLock");
        Key("NumDivide", 0x35, true, 0x6F, Pad + 1, Row1, label: "/");
        Key("NumMultiply", 0x37, false, 0x6A, Pad + 2, Row1, label: "*");
        Key("NumSubtract", 0x4A, false, 0x6D, Pad + 3, Row1, label: "-");

        // Top letter row.
        Key("Tab", 0x0F, false, 0x09, 0, Row2, 1.5f, label: "Tab");
        Letters("QWERTYUIOP", 0x10, 1.5f, Row2);
        Char("LeftBracket", 0x1A, 0xDB, 11.5f, Row2);
        Char("RightBracket", 0x1B, 0xDD, 12.5f, Row2);
        if (iso)
            Key("Enter", 0x1C, false, 0x0D, 13.5f, Row2, 1.5f, 2, label: "Enter", kind: KeyCapKind.IsoEnter);
        else
            keys.Add(new KeyCap("Backslash", 0x2B, false, 0xDC, 13.5f, Row2, 1.5f, LayoutDependent: true));
        Key("Delete", 0x53, true, 0x2E, Nav, Row2, label: "Del");
        Key("End", 0x4F, true, 0x23, Nav + 1, Row2, label: "End");
        Key("PageDown", 0x51, true, 0x22, Nav + 2, Row2, label: "PgDn");
        Key("Num7", 0x47, false, 0x67, Pad, Row2, label: "7");
        Key("Num8", 0x48, false, 0x68, Pad + 1, Row2, label: "8");
        Key("Num9", 0x49, false, 0x69, Pad + 2, Row2, label: "9");
        Key("NumAdd", 0x4E, false, 0x6B, Pad + 3, Row2, 1, 2, label: "+");

        // Home row.
        Key("CapsLock", 0x3A, false, 0x14, 0, Row3, 1.75f, label: "Caps Lock");
        Letters("ASDFGHJKL", 0x1E, 1.75f, Row3);
        Char("Semicolon", 0x27, 0xBA, 10.75f, Row3);
        Char("Quote", 0x28, 0xDE, 11.75f, Row3);
        if (iso)
            Char("Hash", 0x2B, 0xDC, 12.75f, Row3); // beside the tall Enter; same scan code as the ANSI backslash
        else
            Key("Enter", 0x1C, false, 0x0D, 12.75f, Row3, 2.25f, label: "Enter");
        Key("Num4", 0x4B, false, 0x64, Pad, Row3, label: "4");
        Key("Num5", 0x4C, false, 0x65, Pad + 1, Row3, label: "5");
        Key("Num6", 0x4D, false, 0x66, Pad + 2, Row3, label: "6");

        // Bottom letter row.
        if (iso)
        {
            Key("LeftShift", 0x2A, false, 0xA0, 0, Row4, 1.25f, label: "Shift");
            Char("IsoBackslash", 0x56, 0xE2, 1.25f, Row4, label: "\\");
        }
        else
        {
            Key("LeftShift", 0x2A, false, 0xA0, 0, Row4, 2.25f, label: "Shift");
        }
        Letters("ZXCVBNM", 0x2C, 2.25f, Row4);
        Char("Comma", 0x33, 0xBC, 9.25f, Row4);
        Char("Period", 0x34, 0xBE, 10.25f, Row4);
        Char("Slash", 0x35, 0xBF, 11.25f, Row4);
        Key("RightShift", 0x36, false, 0xA1, 12.25f, Row4, 2.75f, label: "Shift");
        Key("Up", 0x48, true, 0x26, Nav + 1, Row4, label: "↑");
        Key("Num1", 0x4F, false, 0x61, Pad, Row4, label: "1");
        Key("Num2", 0x50, false, 0x62, Pad + 1, Row4, label: "2");
        Key("Num3", 0x51, false, 0x63, Pad + 2, Row4, label: "3");
        Key("NumEnter", 0x1C, true, 0x0D, Pad + 3, Row4, 1, 2, label: "Enter");

        // Space row.
        Key("LeftCtrl", 0x1D, false, 0xA2, 0, Row5, 1.25f, label: "Ctrl");
        Key("LeftWin", 0x5B, true, 0x5B, 1.25f, Row5, 1.25f, label: "Win");
        Key("LeftAlt", 0x38, false, 0xA4, 2.5f, Row5, 1.25f, label: "Alt");
        Key("Space", 0x39, false, 0x20, 3.75f, Row5, 6.25f, label: "");
        Key("RightAlt", 0x38, true, 0xA5, 10, Row5, 1.25f, label: "Alt");
        Key("Fn", 0, false, 0, 11.25f, Row5, 1.25f, label: "Fn", kind: KeyCapKind.Internal);
        Key("Menu", 0x5D, true, 0x5D, 12.5f, Row5, 1.25f, label: "Menu");
        Key("RightCtrl", 0x1D, true, 0xA3, 13.75f, Row5, 1.25f, label: "Ctrl");
        Key("Left", 0x4B, true, 0x25, Nav, Row5, label: "←");
        Key("Down", 0x50, true, 0x28, Nav + 1, Row5, label: "↓");
        Key("Right", 0x4D, true, 0x27, Nav + 2, Row5, label: "→");
        Key("Num0", 0x52, false, 0x60, Pad, Row5, 2, label: "0");
        Key("NumDecimal", 0x53, false, 0x6E, Pad + 2, Row5, label: ".");

        return keys;
    }

    /// <summary>
    /// The key a hook event came from: the one with the same scan code and extended flag, otherwise the first one
    /// with the same virtual key. <paramref name="vkOf"/> gives each key's virtual key on the current Windows layout.
    /// </summary>
    public static KeyCap? Find(IReadOnlyList<KeyCap> keys, int vk, int scanCode, bool extended, Func<KeyCap, int> vkOf)
    {
        if (scanCode != 0)
        {
            foreach (var key in keys)
            {
                if (key.ScanCode == scanCode && key.Extended == extended && key.Bindable)
                    return key;
            }
        }
        foreach (var key in keys)
        {
            if (key.Bindable && vkOf(key) == vk)
                return key;
        }
        return null;
    }
}
