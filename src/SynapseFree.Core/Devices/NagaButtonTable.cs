using SynapseFree.Core.Config;
using SynapseFree.Core.Protocol;

namespace SynapseFree.Core.Devices;

/// <summary>One entry of the Naga Trinity's on-board button table that SynapseFree takes over.</summary>
/// <param name="Id">Button ID in the mouse's table.</param>
/// <param name="Key">Naga button number (<see cref="NagaButton"/>): 1..12 for side buttons, 101..105 for top buttons.</param>
/// <param name="Plate">Side plate the entry belongs to, or null for top buttons.</param>
/// <param name="SlotUsage">HID keyboard usage the button is programmed to send.</param>
public sealed record HardwareButton(byte Id, int Key, SidePlateKind? Plate, byte SlotUsage);

public enum NagaClaimState
{
    /// <summary>No button sends a slot key.</summary>
    None,
    /// <summary>Some buttons do (e.g. claimed by an older version that only knew some plates).</summary>
    Partial,
    /// <summary>Every button in <see cref="NagaButtonTable.All"/> sends its slot key.</summary>
    Full,
}

/// <summary>
/// Programs the Naga Trinity's buttons (button profile 1) to send keys no other device sends ("slots"), which
/// SynapseFree turns into actions:
/// <list type="bullet">
/// <item>Side buttons send F13..F24. Each plate has its own entries (12-button 0x40..0x4B, 7-button 0x50..0x56,
/// 2-button 0x05/0x04), so button N sends F12+N on whichever plate is attached.</item>
/// <item>Top buttons send international keys (HID 0x88, 0x89, 0x8A, 0x92, 0x93). With a US or Russian layout these
/// have no virtual-key code and do nothing in any app; the hook recognises them by scan code.</item>
/// </list>
/// Original functions (factory keys, macros saved on the mouse) are backed up so they can be restored exactly.
/// </summary>
public static class NagaButtonTable
{
    public const ushort NagaTrinityProductId = 0x0067;

    public static readonly IReadOnlyList<HardwareButton> All = Build();

    private static List<HardwareButton> Build()
    {
        var list = new List<HardwareButton>();
        for (int n = 1; n <= 12; n++)
            list.Add(new HardwareButton((byte)(0x40 + n - 1), n, SidePlateKind.Twelve, (byte)(HidUsages.F13 + n - 1)));
        for (int n = 1; n <= 7; n++)
            list.Add(new HardwareButton((byte)(0x50 + n - 1), n, SidePlateKind.Seven, (byte)(HidUsages.F13 + n - 1)));
        list.Add(new HardwareButton(0x05, 1, SidePlateKind.Two, HidUsages.F13));
        list.Add(new HardwareButton(0x04, 2, SidePlateKind.Two, HidUsages.F13 + 1));
        list.Add(new HardwareButton(0x03, NagaButton.WheelClick, null, 0x88));
        list.Add(new HardwareButton(0x34, NagaButton.TiltLeft, null, 0x89));
        list.Add(new HardwareButton(0x35, NagaButton.TiltRight, null, 0x8A));
        list.Add(new HardwareButton(0x0B, NagaButton.DpiUp, null, 0x92));
        list.Add(new HardwareButton(0x0C, NagaButton.DpiDown, null, 0x93));
        return list;
    }

    public static ButtonFunction SlotFunction(HardwareButton button) => ButtonFunction.Keyboard(button.SlotUsage);

    /// <summary>The 12-button plate's factory default: buttons 1..12 send 1..9, 0, -, =.</summary>
    public static ButtonFunction FactoryFunction(int number)
    {
        byte usage = number switch
        {
            >= 1 and <= 9 => (byte)(0x1E + number - 1),
            10 => 0x27,
            11 => 0x2D,
            12 => 0x2E,
            _ => throw new ArgumentOutOfRangeException(nameof(number)),
        };
        return ButtonFunction.Keyboard(usage);
    }

    public static bool Supports(RazerMouse mouse) => mouse.Model.ProductId == NagaTrinityProductId;

    /// <summary>Plate code from command 00/B9 or the 05 0E event: 3 = 12-button, 2 = 7-button, 0/1 = 2-button or none.</summary>
    public static SidePlateKind PlateFromCode(byte code) => code switch
    {
        0x03 => SidePlateKind.Twelve,
        0x02 => SidePlateKind.Seven,
        _ => SidePlateKind.Two,
    };

    public static NagaClaimState ReadClaimState(RazerMouse mouse)
    {
        int claimed = All.Count(b => mouse.GetButtonFunction(b.Id).Equals(SlotFunction(b)));
        return claimed == 0 ? NagaClaimState.None : claimed == All.Count ? NagaClaimState.Full : NagaClaimState.Partial;
    }

    /// <summary>
    /// Writes the slot keys to every button, recording each original function in <paramref name="state"/> first
    /// (an existing backup is never overwritten), then tells the firmware to use the new table. Returns the buttons
    /// that were changed in this call with their original functions. The caller must save the config afterwards
    /// even if this throws, so the backups aren't lost.
    /// </summary>
    public static List<(HardwareButton Button, ButtonFunction Original)> Claim(RazerMouse mouse, NagaHardwareState state)
    {
        state.Serial ??= TryGetSerial(mouse);
        var changed = new List<(HardwareButton, ButtonFunction)>();
        foreach (var button in All)
        {
            var current = mouse.GetButtonFunction(button.Id);
            var slot = SlotFunction(button);
            if (current.Equals(slot))
                continue;

            string key = button.Id.ToString("X2");
            if (!state.OriginalFunctions.ContainsKey(key))
                state.OriginalFunctions[key] = current.ToHex();
            mouse.SetButtonFunction(button.Id, slot);
            changed.Add((button, current));
        }
        mouse.CommitButtonFunctions();
        state.Claimed = true;
        return changed;
    }

    /// <summary>
    /// Restores every backed-up function. 12-button entries with no backup get the factory number row; other
    /// entries with no backup were never changed and are left alone.
    /// </summary>
    public static void Restore(RazerMouse mouse, NagaHardwareState state)
    {
        foreach (var button in All)
        {
            ButtonFunction? function = state.OriginalFunctions.TryGetValue(button.Id.ToString("X2"), out var hex)
                ? ButtonFunction.FromHex(hex)
                : button.Plate == SidePlateKind.Twelve ? FactoryFunction(button.Key) : null;
            if (function is not null)
                mouse.SetButtonFunction(button.Id, function);
        }
        mouse.CommitButtonFunctions();
        state.Claimed = false;
        state.OriginalFunctions.Clear();
    }

    private static string? TryGetSerial(RazerMouse mouse)
    {
        try
        {
            return mouse.GetSerial();
        }
        catch (RazerException)
        {
            return null;
        }
    }
}
