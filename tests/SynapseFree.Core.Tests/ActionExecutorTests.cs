using SynapseFree.Core.Config;
using SynapseFree.Core.Input;
using static SynapseFree.Core.Tests.Keys;

namespace SynapseFree.Core.Tests;

public class ActionExecutorTests : IDisposable
{
    private readonly FakeInjector _injector = new();
    private readonly FakeHost _host = new();
    private readonly HashSet<int> _physical = [];
    private readonly ActionExecutor _executor;

    public ActionExecutorTests() =>
        _executor = new ActionExecutor(_injector, _host, vk => { lock (_physical) return _physical.Contains(vk); });

    public void Dispose() => _executor.Dispose();

    private void Flush() => _executor.Flush(TimeSpan.FromSeconds(2));

    [Fact]
    public void KeyCombo_HoldsWhilePressed_AndRepeats()
    {
        var binding = Naga(1, new KeyComboAction { Vk = C, Modifiers = ModifierKeys.Ctrl });
        _executor.Press(binding, ModifierKeys.None);
        _executor.Repeat(binding);
        _executor.Release(binding);
        Flush();

        Assert.Equal(["down LCtrl", "down C", "down C", "up C", "up LCtrl"], _injector.Snapshot());
    }

    [Fact]
    public void KeyCombo_LiftsUnwantedPhysicalModifiers_AndRestoresThem()
    {
        _physical.Add(LShift);
        var binding = Key(One, new KeyComboAction { Vk = F1 }, ModifierKeys.Shift);
        _executor.Press(binding, ModifierKeys.Shift);
        _executor.Release(binding);
        Flush();

        Assert.Equal(["up LShift", "down F1", "up F1", "down LShift"], _injector.Snapshot());
    }

    [Fact]
    public void WinOrAltHeld_TapsMenuMaskFirst()
    {
        _physical.Add(LAlt);
        var binding = Key(A, new DisabledAction(), ModifierKeys.Alt);
        _executor.Press(binding, ModifierKeys.Alt);
        Flush();

        Assert.Equal(["down VK 0xE8", "up VK 0xE8"], _injector.Snapshot());
    }

    [Fact]
    public void Text_IsTyped()
    {
        _executor.Press(Naga(3, new TextAction { Text = "hello" }), ModifierKeys.None);
        Flush();
        Assert.Equal(["text hello"], _injector.Snapshot());
    }

    [Fact]
    public void MouseClick_PressAndRelease()
    {
        var binding = Naga(4, new MouseClickAction { Button = MouseButton.Middle });
        _executor.Press(binding, ModifierKeys.None);
        _executor.Release(binding);
        Flush();
        Assert.Equal(["mdown Middle", "mup Middle"], _injector.Snapshot());
    }

    [Fact]
    public void Macro_PlaysOnce()
    {
        var macro = new Macro { Steps = [MacroStep.Down(A), MacroStep.Up(A), MacroStep.Type("!")] };
        _host.Macros.Add(macro);
        _executor.Press(Naga(1, new MacroAction { MacroId = macro.Id }), ModifierKeys.None);

        Assert.True(SpinWait.SpinUntil(() => _injector.Snapshot().Count == 3, TimeSpan.FromSeconds(2)));
        Assert.Equal(["down A", "up A", "text !"], _injector.Snapshot());
    }

    [Fact]
    public void Macro_WhileHeld_StopsOnRelease_AndReleasesHeldKeys()
    {
        var macro = new Macro { Steps = [MacroStep.Down(A), MacroStep.Wait(10_000), MacroStep.Up(A)] };
        _host.Macros.Add(macro);
        var binding = Naga(1, new MacroAction { MacroId = macro.Id, Playback = MacroPlayback.WhileHeld });

        _executor.Press(binding, ModifierKeys.None);
        Assert.True(SpinWait.SpinUntil(() => _injector.Snapshot().Contains("down A"), TimeSpan.FromSeconds(2)));
        _executor.Release(binding);

        Assert.True(SpinWait.SpinUntil(() => _injector.Snapshot().Contains("up A"), TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public void Macro_Toggle_SecondPressStops()
    {
        var macro = new Macro { Steps = [MacroStep.Down(A), MacroStep.Up(A), MacroStep.Wait(5)] };
        _host.Macros.Add(macro);
        var binding = Naga(1, new MacroAction { MacroId = macro.Id, Playback = MacroPlayback.Toggle });

        _executor.Press(binding, ModifierKeys.None);
        _executor.Release(binding);
        Assert.True(SpinWait.SpinUntil(() => _injector.Snapshot().Count >= 6, TimeSpan.FromSeconds(2)));
        _executor.Press(binding, ModifierKeys.None);
        Flush();
        Thread.Sleep(100);
        int count = _injector.Snapshot().Count;
        Thread.Sleep(100);
        Assert.Equal(count, _injector.Snapshot().Count);
    }

    [Fact]
    public void MissingMacro_ReportsError()
    {
        _executor.Press(Naga(1, new MacroAction { MacroId = Guid.NewGuid() }), ModifierKeys.None);
        Flush();
        Assert.Contains(_host.Log, l => l.StartsWith("error"));
    }

    [Fact]
    public void DpiAndProfileActions_GoToHost()
    {
        var sniper = Naga(1, new DpiAction { Operation = DpiOperation.Sniper, Value = 400 });
        _executor.Press(sniper, ModifierKeys.None);
        _executor.Release(sniper);
        _executor.Press(Naga(2, new ProfileAction()), ModifierKeys.None);
        Flush();
        Assert.Equal(["dpi Sniper True", "dpi Sniper False", "profile Next"], _host.Log);
    }

    [Fact]
    public void ReleaseAll_ReleasesHeldKeys()
    {
        _executor.Press(Naga(1, new KeyComboAction { Vk = A }), ModifierKeys.None);
        _executor.ReleaseAll();
        Flush();
        Assert.Equal(["down A", "up A"], _injector.Snapshot());
    }
}
