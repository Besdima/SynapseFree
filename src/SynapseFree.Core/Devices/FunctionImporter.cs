using SynapseFree.Core.Config;
using SynapseFree.Core.Protocol;

namespace SynapseFree.Core.Devices;

/// <summary>
/// Converts a function stored on the mouse into the equivalent SynapseFree action, so taking over a button doesn't
/// change what it does until the user rebinds it. Macros stored on the mouse can't be read, so they return null.
/// </summary>
public static class FunctionImporter
{
    private static readonly Dictionary<int, int> ConsumerToVk = new()
    {
        [0x00CD] = 0xB3, // play/pause
        [0x00B5] = 0xB0, // next track
        [0x00B6] = 0xB1, // previous track
        [0x00B7] = 0xB2, // stop
        [0x00E2] = 0xAD, // mute
        [0x00E9] = 0xAF, // volume up
        [0x00EA] = 0xAE, // volume down
        [0x0223] = 0xAC, // browser home
        [0x0224] = 0xA6, // browser back
        [0x0225] = 0xA7, // browser forward
        [0x0227] = 0xA8, // browser refresh
        [0x018A] = 0xB4, // mail
        [0x0192] = 0xB7, // calculator (launch app 2)
    };

    /// <summary>Returns the equivalent action, or null if there is none (disabled, on-mouse macro, unknown).</summary>
    public static ActionBase? ToAction(ButtonFunction function)
    {
        var d = function.Data;
        switch (function.Category)
        {
            case ButtonCategory.Mouse when d.Length >= 1:
                return d[0] switch
                {
                    0x01 => new MouseClickAction { Button = MouseButton.Left },
                    0x02 => new MouseClickAction { Button = MouseButton.Right },
                    0x03 => new MouseClickAction { Button = MouseButton.Middle },
                    0x04 => new MouseClickAction { Button = MouseButton.Back },
                    0x05 => new MouseClickAction { Button = MouseButton.Forward },
                    _ => null,
                };

            case ButtonCategory.Keyboard when d.Length >= 2 && d[1] != 0:
                if (HidUsages.IsSlotKey(d[1]) || HidUsages.ToVirtualKey(d[1]) is not int vk)
                    return null;
                return new KeyComboAction { Vk = vk, Modifiers = ToModifiers((HidModifiers)d[0]) };

            case ButtonCategory.Consumer when d.Length >= 2:
                return ConsumerToVk.TryGetValue((d[0] << 8) | d[1], out int mediaVk) ? new KeyComboAction { Vk = mediaVk } : null;

            case ButtonCategory.DpiSwitch when d.Length == 1:
                return d[0] switch
                {
                    0x01 => new DpiAction { Operation = DpiOperation.NextStage },
                    0x02 => new DpiAction { Operation = DpiOperation.PreviousStage },
                    0x06 => new DpiAction { Operation = DpiOperation.CycleStage },
                    0x07 => new DpiAction { Operation = DpiOperation.PreviousStage },
                    _ => null,
                };

            case ButtonCategory.DpiSwitch when d.Length == 2 && d[0] == 0x03:
                return new DpiAction { Operation = DpiOperation.SetStage, Value = d[1] };

            case ButtonCategory.DpiSwitch when d.Length == 5 && d[0] == 0x03:
                return new DpiAction { Operation = DpiOperation.Sniper, Value = (d[1] << 8) | d[2] };

            default:
                return null;
        }
    }

    public static bool IsOnMouseMacro(ButtonFunction function) => function.Category is
        ButtonCategory.MacroFixed or ButtonCategory.MacroWhileHeld or ButtonCategory.MacroToggle or ButtonCategory.MacroSequence;

    private static ModifierKeys ToModifiers(HidModifiers m)
    {
        var result = ModifierKeys.None;
        if ((m & (HidModifiers.LeftCtrl | HidModifiers.RightCtrl)) != 0) result |= ModifierKeys.Ctrl;
        if ((m & (HidModifiers.LeftShift | HidModifiers.RightShift)) != 0) result |= ModifierKeys.Shift;
        if ((m & (HidModifiers.LeftAlt | HidModifiers.RightAlt)) != 0) result |= ModifierKeys.Alt;
        if ((m & (HidModifiers.LeftGui | HidModifiers.RightGui)) != 0) result |= ModifierKeys.Win;
        return result;
    }
}
