using System.Runtime.InteropServices;
using SynapseFree.Core.Config;
using SynapseFree.Core.Interop;

namespace SynapseFree.Core.Input;

public interface IInputInjector
{
    void KeyDown(int vk);
    void KeyUp(int vk);
    void TypeText(string text);
    void MouseDown(MouseButton button);
    void MouseUp(MouseButton button);
}

/// <summary>
/// SendInput wrapper. Every event carries <see cref="Signature"/> in dwExtraInfo so the keyboard hook can recognise
/// (and ignore) input this app generated itself.
/// </summary>
public sealed class InputInjector : IInputInjector
{
    public static readonly UIntPtr Signature = new(0x52415A52); // "RAZR"

    private static readonly int InputSize = Marshal.SizeOf<User32.INPUT>();

    public void KeyDown(int vk) => Send(KeyInput(vk, up: false));

    public void KeyUp(int vk) => Send(KeyInput(vk, up: true));

    public void TypeText(string text)
    {
        var inputs = new List<User32.INPUT>(text.Length * 2);
        // \r\n and a lone \r both mean Enter (a raw \r character would act as Enter in many apps anyway, so make it
        // explicit and consistent with what the import summary shows).
        foreach (char c in text.Replace("\r\n", "\n").Replace('\r', '\n'))
        {
            if (c == '\n')
            {
                inputs.Add(KeyInput(0x0D, up: false));
                inputs.Add(KeyInput(0x0D, up: true));
                continue;
            }
            if (char.IsControl(c) && c != '\t')
                continue; // e.g. \x03 would act as Ctrl+C in a terminal; never type hidden control characters
            inputs.Add(UnicodeInput(c, up: false));
            inputs.Add(UnicodeInput(c, up: true));
        }
        Send([.. inputs]);
    }

    public void MouseDown(MouseButton button) => Send(MouseInput(button, up: false));

    public void MouseUp(MouseButton button) => Send(MouseInput(button, up: true));

    private static void Send(params User32.INPUT[] inputs)
    {
        if (inputs.Length > 0)
            User32.SendInput((uint)inputs.Length, inputs, InputSize);
    }

    private static User32.INPUT KeyInput(int vk, bool up)
    {
        uint flags = up ? User32.KEYEVENTF_KEYUP : 0;
        if (IsExtended(vk))
            flags |= User32.KEYEVENTF_EXTENDEDKEY;
        return new User32.INPUT
        {
            type = User32.INPUT_KEYBOARD,
            U = new User32.InputUnion
            {
                ki = new User32.KEYBDINPUT
                {
                    wVk = (ushort)vk,
                    wScan = (ushort)User32.MapVirtualKey((uint)vk, User32.MAPVK_VK_TO_VSC),
                    dwFlags = flags,
                    dwExtraInfo = Signature,
                },
            },
        };
    }

    private static User32.INPUT UnicodeInput(char c, bool up) => new()
    {
        type = User32.INPUT_KEYBOARD,
        U = new User32.InputUnion
        {
            ki = new User32.KEYBDINPUT
            {
                wVk = 0,
                wScan = c,
                dwFlags = User32.KEYEVENTF_UNICODE | (up ? User32.KEYEVENTF_KEYUP : 0),
                dwExtraInfo = Signature,
            },
        },
    };

    private static User32.INPUT MouseInput(MouseButton button, bool up)
    {
        (uint flags, uint data) = button switch
        {
            MouseButton.Left => (up ? User32.MOUSEEVENTF_LEFTUP : User32.MOUSEEVENTF_LEFTDOWN, 0u),
            MouseButton.Right => (up ? User32.MOUSEEVENTF_RIGHTUP : User32.MOUSEEVENTF_RIGHTDOWN, 0u),
            MouseButton.Middle => (up ? User32.MOUSEEVENTF_MIDDLEUP : User32.MOUSEEVENTF_MIDDLEDOWN, 0u),
            MouseButton.Back => (up ? User32.MOUSEEVENTF_XUP : User32.MOUSEEVENTF_XDOWN, 1u),
            MouseButton.Forward => (up ? User32.MOUSEEVENTF_XUP : User32.MOUSEEVENTF_XDOWN, 2u),
            _ => (0u, 0u),
        };
        return new User32.INPUT
        {
            type = User32.INPUT_MOUSE,
            U = new User32.InputUnion
            {
                mi = new User32.MOUSEINPUT { dwFlags = flags, mouseData = data, dwExtraInfo = Signature },
            },
        };
    }

    /// <summary>Keys whose scan code carries the E0 prefix.</summary>
    internal static bool IsExtended(int vk) => vk is
        >= 0x21 and <= 0x28 // PageUp, PageDown, End, Home, arrows
        or 0x2C or 0x2D or 0x2E // PrintScreen, Insert, Delete
        or 0x5B or 0x5C or 0x5D // Win, Win, Apps
        or 0x6F or 0x90 // Num/, NumLock
        or 0xA3 or 0xA5 // RCtrl, RAlt
        or >= 0xA6 and <= 0xB7; // browser, volume, media and launch keys
}
