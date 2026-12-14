using SynapseFree.Core.Config;

namespace SynapseFree.Core.Input;

/// <summary>
/// Maps the keys the Naga's buttons are programmed to send ("slots") to Naga button numbers.
/// <list type="bullet">
/// <item>Side buttons 1..12 send F13..F24 (VK 0x7C..0x87).</item>
/// <item>Top buttons send international keys that have no virtual-key code on US/Russian layouts (VK 0xFF), so they
/// are recognised by scan code and given unassigned virtual-key codes 0x97..0x9B for internal use.</item>
/// </list>
/// </summary>
public static class NagaSlots
{
    public const int SideBaseVk = 0x7C; // VK_F13
    public const int TopBaseVk = 0x97;  // 0x97..0x9F are unassigned virtual-key codes

    /// <summary>Scan codes of the top buttons' keys, in <see cref="NagaButton.TopButtons"/> order
    /// (HID 0x88 → 0x70, 0x89 → 0x7D, 0x8A → 0x79, 0x92 → 0x78, 0x93 → 0x77).</summary>
    private static readonly int[] TopScanCodes = [0x70, 0x7D, 0x79, 0x78, 0x77];

    /// <summary>Gives a top button's key its internal virtual-key code; other keys are returned unchanged.</summary>
    public static int Normalize(int vk, int scanCode, bool isExtended)
    {
        if (!isExtended)
        {
            int index = Array.IndexOf(TopScanCodes, scanCode);
            if (index >= 0)
                return TopBaseVk + index;
        }
        return vk;
    }

    /// <summary>Naga button number for a (normalized) virtual key, or 0 if it isn't a slot key.</summary>
    public static int ButtonForVk(int vk) => vk switch
    {
        >= SideBaseVk and < SideBaseVk + 12 => vk - SideBaseVk + 1,
        >= TopBaseVk and < TopBaseVk + 5 => NagaButton.TopButtons[vk - TopBaseVk],
        _ => 0,
    };

    public static int VkForButton(int button) => NagaButton.IsSide(button)
        ? SideBaseVk + button - 1
        : TopBaseVk + Array.IndexOf(NagaButton.TopButtons, button);
}
