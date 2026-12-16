namespace SynapseFree.Core.Config;

/// <summary>Human-readable names for Windows virtual-key codes.</summary>
public static class KeyNames
{
    private static readonly Dictionary<int, string> Names = Build();

    private static Dictionary<int, string> Build()
    {
        var n = new Dictionary<int, string>
        {
            [0x08] = "Backspace",
            [0x09] = "Tab",
            [0x0D] = "Enter",
            [0x13] = "Pause",
            [0x14] = "CapsLock",
            [0x1B] = "Esc",
            [0x20] = "Space",
            [0x21] = "PageUp",
            [0x22] = "PageDown",
            [0x23] = "End",
            [0x24] = "Home",
            [0x25] = "Left",
            [0x26] = "Up",
            [0x27] = "Right",
            [0x28] = "Down",
            [0x2C] = "PrintScreen",
            [0x2D] = "Insert",
            [0x2E] = "Delete",
            [0x5B] = "LWin",
            [0x5C] = "RWin",
            [0x5D] = "Menu",
            [0x6A] = "Num*",
            [0x6B] = "Num+",
            [0x6D] = "Num-",
            [0x6E] = "Num.",
            [0x6F] = "Num/",
            [0x90] = "NumLock",
            [0x91] = "ScrollLock",
            [0xA0] = "LShift",
            [0xA1] = "RShift",
            [0xA2] = "LCtrl",
            [0xA3] = "RCtrl",
            [0xA4] = "LAlt",
            [0xA5] = "RAlt",
            [0x10] = "Shift",
            [0x11] = "Ctrl",
            [0x12] = "Alt",
            [0xA6] = "Browser Back",
            [0xA7] = "Browser Forward",
            [0xA8] = "Browser Refresh",
            [0xAC] = "Browser Home",
            [0xAD] = "Volume Mute",
            [0xAE] = "Volume Down",
            [0xAF] = "Volume Up",
            [0xB0] = "Next Track",
            [0xB1] = "Previous Track",
            [0xB2] = "Stop Media",
            [0xB3] = "Play/Pause",
            [0xB4] = "Mail",
            [0xB6] = "Launch App 1",
            [0xB7] = "Launch App 2",
            [0xBA] = ";",
            [0xBB] = "=",
            [0xBC] = ",",
            [0xBD] = "-",
            [0xBE] = ".",
            [0xBF] = "/",
            [0xC0] = "`",
            [0xDB] = "[",
            [0xDC] = "\\",
            [0xDD] = "]",
            [0xDE] = "'",
            [0xE2] = "\\ (ISO key)",
        };
        for (int i = 0; i < 26; i++) n['A' + i] = ((char)('A' + i)).ToString();
        for (int i = 0; i < 10; i++) n['0' + i] = ((char)('0' + i)).ToString();
        for (int i = 0; i < 10; i++) n[0x60 + i] = $"Num{i}";
        for (int i = 0; i < 24; i++) n[0x70 + i] = $"F{i + 1}";
        return n;
    }

    public static string Name(int vk) => Names.TryGetValue(vk, out var name) ? name : $"VK 0x{vk:X2}";

    public static string Chord(int vk, ModifierKeys modifiers)
    {
        var parts = new List<string>(5);
        if (modifiers.HasFlag(ModifierKeys.Ctrl)) parts.Add("Ctrl");
        if (modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(ModifierKeys.Win)) parts.Add("Win");
        if (vk != 0) parts.Add(Name(vk));
        return parts.Count == 0 ? "(none)" : string.Join("+", parts);
    }

    /// <summary>Keys offered in pickers: everything named, sorted by code.</summary>
    public static IEnumerable<KeyValuePair<int, string>> All => Names.OrderBy(p => p.Key);

    public static bool IsModifier(int vk) => vk is 0x10 or 0x11 or 0x12 or >= 0xA0 and <= 0xA5 or 0x5B or 0x5C;

    public static ModifierKeys ModifierFlag(int vk) => vk switch
    {
        0x10 or 0xA0 or 0xA1 => ModifierKeys.Shift,
        0x11 or 0xA2 or 0xA3 => ModifierKeys.Ctrl,
        0x12 or 0xA4 or 0xA5 => ModifierKeys.Alt,
        0x5B or 0x5C => ModifierKeys.Win,
        _ => ModifierKeys.None,
    };

    /// <summary>The left-hand virtual key for each modifier flag (used when injecting).</summary>
    public static IEnumerable<int> ModifierVks(ModifierKeys modifiers)
    {
        if (modifiers.HasFlag(ModifierKeys.Ctrl)) yield return 0xA2;
        if (modifiers.HasFlag(ModifierKeys.Shift)) yield return 0xA0;
        if (modifiers.HasFlag(ModifierKeys.Alt)) yield return 0xA4;
        if (modifiers.HasFlag(ModifierKeys.Win)) yield return 0x5B;
    }
}
