using SynapseFree.Core.Config;
using SynapseFree.Core.Input;

namespace SynapseFree.Core.Tests;

internal sealed class RecordingSink : IBindingSink
{
    public List<string> Calls { get; } = [];

    public void Press(Binding binding, ModifierKeys heldModifiers) => Calls.Add($"press {binding.Trigger}");
    public void Repeat(Binding binding) => Calls.Add($"repeat {binding.Trigger}");
    public void Release(Binding binding) => Calls.Add($"release {binding.Trigger}");
}

internal sealed class FakeInjector : IInputInjector
{
    private readonly object _gate = new();
    public List<string> Events { get; } = [];

    public void KeyDown(int vk) { lock (_gate) Events.Add($"down {KeyNames.Name(vk)}"); }
    public void KeyUp(int vk) { lock (_gate) Events.Add($"up {KeyNames.Name(vk)}"); }
    public void TypeText(string text) { lock (_gate) Events.Add($"text {text}"); }
    public void MouseDown(MouseButton button) { lock (_gate) Events.Add($"mdown {button}"); }
    public void MouseUp(MouseButton button) { lock (_gate) Events.Add($"mup {button}"); }

    public List<string> Snapshot() { lock (_gate) return [.. Events]; }
}

internal sealed class FakeHost : IActionHost
{
    public List<Macro> Macros { get; } = [];
    public List<string> Log { get; } = [];

    public Macro? FindMacro(Guid id) => Macros.FirstOrDefault(m => m.Id == id);
    public void RunDpiAction(DpiAction action, bool pressed) => Log.Add($"dpi {action.Operation} {pressed}");
    public void RunProfileAction(ProfileAction action) => Log.Add($"profile {action.Operation}");
    public void ReportError(string message) => Log.Add($"error {message}");
}

internal static class Keys
{
    public const int A = 0x41, C = 0x43, V = 0x56, One = 0x31, F1 = 0x70, F13 = 0x7C, F14 = 0x7D, F24 = 0x87;
    public const int LCtrl = 0xA2, LShift = 0xA0, LAlt = 0xA4, LWin = 0x5B, CapsLock = 0x14;

    public static Binding Key(int vk, ActionBase action, ModifierKeys mods = ModifierKeys.None, BindingLayer layer = BindingLayer.Normal) =>
        new() { Trigger = new Trigger { Source = TriggerSource.Keyboard, Key = vk, Modifiers = mods }, Action = action, Layer = layer };

    public static Binding Naga(int button, ActionBase action, BindingLayer layer = BindingLayer.Normal, SidePlateKind? plate = null) =>
        new() { Trigger = new Trigger { Source = TriggerSource.NagaButton, Key = button, Plate = plate }, Action = action, Layer = layer };

    public static KeyboardEvent Down(int vk) => new(vk, IsUp: false);
    public static KeyboardEvent Up(int vk) => new(vk, IsUp: true);
}
