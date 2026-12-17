using SynapseFree.Core.Config;
using SynapseFree.Core.Input;
using static SynapseFree.Core.Tests.Keys;

namespace SynapseFree.Core.Tests;

public class InputRouterTests
{
    private readonly RecordingSink _sink = new();
    private readonly InputRouter _router;

    public InputRouterTests() => _router = new InputRouter(_sink);

    [Fact]
    public void UnboundKeysPassThrough()
    {
        _router.Configure([], 0, nagaSlotsActive: true);
        Assert.False(_router.Handle(Down(A)));
        Assert.False(_router.Handle(Up(A)));
        Assert.Empty(_sink.Calls);
    }

    [Fact]
    public void NagaSlotKey_TriggersNagaBinding_AndSwallowsDownRepeatAndUp()
    {
        _router.Configure([Naga(1, new DisabledAction())], 0, nagaSlotsActive: true);

        Assert.True(_router.Handle(Down(F13)));
        Assert.True(_router.Handle(Down(F13)));   // auto-repeat
        Assert.True(_router.Handle(Up(F13)));
        Assert.Equal(["press Naga side 1", "repeat Naga side 1", "release Naga side 1"], _sink.Calls);
    }

    [Fact]
    public void NagaBinding_IgnoresHeldModifiers()
    {
        _router.Configure([Naga(2, new DisabledAction())], 0, nagaSlotsActive: true);
        _router.Handle(Down(LCtrl));
        Assert.True(_router.Handle(Down(F14)));
    }

    [Fact]
    public void SlotKeys_AreOrdinaryKeys_WhenNagaNotClaimed()
    {
        _router.Configure([Naga(1, new DisabledAction())], 0, nagaSlotsActive: false);
        Assert.False(_router.Handle(Down(F13)));
    }

    [Fact]
    public void UnboundNagaButton_IsSwallowed_AndReported()
    {
        _router.Configure([], 0, nagaSlotsActive: true);
        var events = new List<(int, bool)>();
        _router.NagaButtonEvent += (button, down) => events.Add((button, down));

        Assert.True(_router.Handle(Down(F14)));
        Assert.True(_router.Handle(Down(F14)));   // repeat: swallowed, not reported again
        Assert.True(_router.Handle(Up(F14)));
        Assert.Empty(_sink.Calls);
        Assert.Equal([(2, true), (2, false)], events);
    }

    [Theory]
    [InlineData(0x70, NagaButton.WheelClick)]
    [InlineData(0x7D, NagaButton.TiltLeft)]
    [InlineData(0x79, NagaButton.TiltRight)]
    [InlineData(0x78, NagaButton.DpiUp)]
    [InlineData(0x77, NagaButton.DpiDown)]
    public void TopButtons_AreRecognisedByScanCode(int scanCode, int button)
    {
        _router.Configure([Naga(button, new DisabledAction())], 0, nagaSlotsActive: true);
        Assert.True(_router.Handle(new KeyboardEvent(0xFF, IsUp: false, ScanCode: scanCode)));
        Assert.True(_router.Handle(new KeyboardEvent(0xFF, IsUp: true, ScanCode: scanCode)));
        Assert.Equal([$"press {new Trigger { Source = TriggerSource.NagaButton, Key = button }}", $"release {new Trigger { Source = TriggerSource.NagaButton, Key = button }}"], _sink.Calls);
    }

    [Fact]
    public void TopButtonScanCodes_PassThrough_WhenNagaNotClaimed()
    {
        _router.Configure([Naga(NagaButton.WheelClick, new DisabledAction())], 0, nagaSlotsActive: false);
        Assert.False(_router.Handle(new KeyboardEvent(0xFF, IsUp: false, ScanCode: 0x70)));
    }

    [Fact]
    public void PlateSpecificBinding_WinsForItsPlate_AnyPlateOtherwise()
    {
        _router.Configure(
        [
            Naga(1, new TextAction { Text = "any" }),
            Naga(1, new TextAction { Text = "seven" }, plate: SidePlateKind.Seven),
            Naga(2, new TextAction { Text = "twelve only" }, plate: SidePlateKind.Twelve),
        ], 0, true);

        _router.CurrentPlate = SidePlateKind.Seven;
        _router.Handle(Down(F13)); _router.Handle(Up(F13));
        _router.Handle(Down(F14)); _router.Handle(Up(F14));   // bound for the 12-button plate only: nothing
        _router.CurrentPlate = SidePlateKind.Twelve;
        _router.Handle(Down(F13)); _router.Handle(Up(F13));
        _router.Handle(Down(F14)); _router.Handle(Up(F14));

        Assert.Equal(
        [
            "press Naga side 1 (7-button plate)", "release Naga side 1 (7-button plate)",
            "press Naga side 1", "release Naga side 1",
            "press Naga side 2 (12-button plate)", "release Naga side 2 (12-button plate)",
        ], _sink.Calls);
    }

    [Fact]
    public void KeyCapture_RecordsAttachedPlate_ForSideButtons_ButNotTopButtons()
    {
        _router.Configure([], 0, true);
        _router.CurrentPlate = SidePlateKind.Seven;
        var captured = new List<Trigger>();
        var capture = new KeyCapture(_router);
        capture.Captured += captured.Add;
        capture.Start();
        _router.Handle(Down(F13)); _router.Handle(Up(F13));
        capture = new KeyCapture(_router);
        capture.Captured += captured.Add;
        capture.Start();
        _router.Handle(new KeyboardEvent(0xFF, false, ScanCode: 0x78)); _router.Handle(new KeyboardEvent(0xFF, true, ScanCode: 0x78));

        Assert.Equal(SidePlateKind.Seven, captured[0].Plate);
        Assert.Equal(NagaButton.DpiUp, captured[1].Key);
        Assert.Null(captured[1].Plate);
    }

    [Fact]
    public void KeyboardBinding_RequiresExactModifiers()
    {
        _router.Configure([Key(C, new DisabledAction(), ModifierKeys.Ctrl | ModifierKeys.Shift)], 0, true);

        Assert.False(_router.Handle(Down(C)));             // no modifiers
        _router.Handle(Up(C));
        _router.Handle(Down(LCtrl));
        Assert.False(_router.Handle(Down(C)));             // Ctrl only
        _router.Handle(Up(C));
        _router.Handle(Down(LShift));
        Assert.True(_router.Handle(Down(C)));              // Ctrl+Shift
        Assert.True(_router.Handle(Up(C)));
    }

    [Fact]
    public void ReleaseIsSwallowed_EvenIfModifierReleasedFirst()
    {
        _router.Configure([Key(C, new DisabledAction(), ModifierKeys.Ctrl)], 0, true);
        _router.Handle(Down(LCtrl));
        Assert.True(_router.Handle(Down(C)));
        Assert.False(_router.Handle(Up(LCtrl)));
        Assert.True(_router.Handle(Up(C)));
        Assert.Equal(["press Ctrl+C", "release Ctrl+C"], _sink.Calls);
    }

    [Fact]
    public void Hypershift_SwallowsItsKey_AndSelectsLayer_WithNormalFallback()
    {
        _router.Configure(
        [
            Naga(1, new DisabledAction()),
            Naga(1, new TextAction { Text = "shifted" }, BindingLayer.Hypershift),
            Naga(2, new DisabledAction()),
        ], CapsLock, true);

        Assert.True(_router.Handle(Down(CapsLock)));
        Assert.True(_router.Handle(Down(CapsLock)));       // repeat swallowed
        Assert.True(_router.HypershiftHeld);

        _router.Handle(Down(F13));
        _router.Handle(Up(F13));
        _router.Handle(Down(F14));                          // no hypershift binding → normal layer
        _router.Handle(Up(F14));
        Assert.True(_router.Handle(Up(CapsLock)));
        Assert.False(_router.HypershiftHeld);

        Assert.Equal(
        [
            "press Naga side 1", "release Naga side 1",
            "press Naga side 2", "release Naga side 2",
        ], _sink.Calls);
    }

    [Fact]
    public void HypershiftKey_IsNotCountedAsModifier()
    {
        _router.Configure([Key(A, new DisabledAction(), layer: BindingLayer.Hypershift)], 0xA3 /* RCtrl */, true);
        _router.Handle(Down(0xA3));
        Assert.True(_router.Handle(Down(A)));
    }

    [Fact]
    public void OwnInjectedEvents_AlwaysPassThrough()
    {
        _router.Configure([Key(A, new DisabledAction())], 0, true);
        Assert.False(_router.Handle(new KeyboardEvent(A, IsUp: false, IsOwnInjection: true)));
        Assert.Empty(_sink.Calls);
    }

    [Fact]
    public void Paused_PassesNewPresses_ButFinishesHeldOnes()
    {
        _router.Configure([Key(A, new DisabledAction())], 0, true);
        Assert.True(_router.Handle(Down(A)));
        _router.Paused = true;
        Assert.True(_router.Handle(Up(A)));
        Assert.False(_router.Handle(Down(A)));
    }

    [Fact]
    public void GenericModifierTrigger_MatchesEitherSide()
    {
        _router.Configure([Key(0x11 /* Ctrl */, new DisabledAction())], 0, true);
        Assert.True(_router.Handle(Down(0xA3)));
    }

    [Fact]
    public void Interceptor_SeesEventsFirst()
    {
        _router.Configure([Key(A, new DisabledAction())], 0, true);
        var seen = new List<KeyboardEvent>();
        _router.Interceptor = (e, _) => { seen.Add(e); return true; };

        Assert.True(_router.Handle(Down(A)));
        Assert.Empty(_sink.Calls);
        Assert.Single(seen);
    }

    [Fact]
    public void KeyCapture_TurnsSlotKeyIntoNagaTrigger_AndSwallowsRelease()
    {
        _router.Configure([], 0, true);
        Trigger? captured = null;
        using var capture = new KeyCapture(_router);
        capture.Captured += t => captured = t;
        capture.Start();

        Assert.True(_router.Handle(Down(F24)));
        Assert.True(_router.Handle(Up(F24)));
        Assert.Null(_router.Interceptor);
        Assert.Equal(TriggerSource.NagaButton, captured!.Source);
        Assert.Equal(12, captured.Key);
    }

    [Fact]
    public void KeyCapture_RecordsChordWithModifiers()
    {
        _router.Configure([], 0, true);
        Trigger? captured = null;
        using var capture = new KeyCapture(_router);
        capture.Captured += t => captured = t;
        capture.Start();

        Assert.False(_router.Handle(Down(LCtrl)));   // modifiers pass through
        Assert.True(_router.Handle(Down(F1)));
        Assert.Equal(ModifierKeys.Ctrl, captured!.Modifiers);
        Assert.Equal(F1, captured.Key);
    }

    [Fact]
    public void KeyCapture_LoneModifier()
    {
        _router.Configure([], 0, true);
        Trigger? captured = null;
        using var capture = new KeyCapture(_router);
        capture.Captured += t => captured = t;
        capture.Start();

        _router.Handle(Down(0xA5));
        _router.Handle(Up(0xA5));
        Assert.Equal(0xA5, captured!.Key);
        Assert.Equal(ModifierKeys.None, captured.Modifiers);
    }

    [Fact]
    public void MacroRecorder_RecordsDownsUpsAndSkipsRepeats()
    {
        _router.Configure([], 0, true);
        var recorder = new MacroRecorder(_router, recordDelays: false);
        recorder.Start();
        _router.Handle(Down(A));
        _router.Handle(Down(A));
        _router.Handle(Up(A));
        _router.Handle(Down(C));
        var steps = recorder.Stop();

        Assert.Equal(["↓ A", "↑ A", "↓ C", "↑ C"], steps.Select(s => s.ToString()));
        Assert.Null(_router.Interceptor);
    }

    [Fact]
    public void KeyEvent_ReportsKeyDownsAndUps_ButNotRepeats()
    {
        _router.Configure([Key(F1, new DisabledAction())], 0, nagaSlotsActive: true);
        var events = new List<(int Vk, bool IsUp)>();
        _router.KeyEvent += e => events.Add((e.Vk, e.IsUp));

        _router.Handle(Down(A));
        _router.Handle(Down(A));   // auto-repeat
        _router.Handle(Up(A));
        _router.Handle(Down(F1));  // bound keys are reported too
        _router.Handle(Up(F1));

        Assert.Equal([(A, false), (A, true), (F1, false), (F1, true)], events);
    }

    [Fact]
    public void KeyEvent_SkipsNagaButtonsAndOwnInjections()
    {
        _router.Configure([], 0, nagaSlotsActive: true);
        var events = new List<KeyboardEvent>();
        _router.KeyEvent += events.Add;

        _router.Handle(Down(F13));
        _router.Handle(Up(F13));
        _router.Handle(new KeyboardEvent(A, IsUp: false, IsOwnInjection: true));

        Assert.Empty(events);
    }

    [Theory]
    [InlineData("msrdc", true)]   // Windows App / Azure Virtual Desktop client
    [InlineData("MSTSC", true)]   // classic Remote Desktop Connection
    [InlineData("notepad", false)]
    [InlineData(null, false)]
    public void RemoteDesktopClients_AreKnownKeyboardGrabbers(string? processName, bool expected)
    {
        Assert.Equal(expected, Engine.IsKeyboardGrabbingApp(processName));
    }
}
