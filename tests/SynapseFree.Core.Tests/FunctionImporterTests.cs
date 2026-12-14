using SynapseFree.Core.Config;
using SynapseFree.Core.Devices;
using SynapseFree.Core.Protocol;

namespace SynapseFree.Core.Tests;

public class FunctionImporterTests
{
    [Fact]
    public void MouseButtons()
    {
        Assert.Equal(MouseButton.Back, Assert.IsType<MouseClickAction>(FunctionImporter.ToAction(ButtonFunction.FromHex("01010400000000"))).Button);
        Assert.Equal(MouseButton.Forward, Assert.IsType<MouseClickAction>(FunctionImporter.ToAction(ButtonFunction.FromHex("01010500000000"))).Button);
    }

    [Fact]
    public void KeyboardKeyWithModifiers()
    {
        var action = Assert.IsType<KeyComboAction>(FunctionImporter.ToAction(ButtonFunction.Keyboard(0x06, HidModifiers.LeftCtrl)));
        Assert.Equal('C', action.Vk);
        Assert.Equal(ModifierKeys.Ctrl, action.Modifiers);
    }

    [Fact]
    public void ConsumerPlayPause_BecomesMediaKey() =>
        Assert.Equal(0xB3, Assert.IsType<KeyComboAction>(FunctionImporter.ToAction(ButtonFunction.FromHex("0A0200CD000000"))).Vk);

    [Fact]
    public void DpiSwitch()
    {
        Assert.Equal(DpiOperation.NextStage, Assert.IsType<DpiAction>(FunctionImporter.ToAction(ButtonFunction.FromHex("06010100000000"))).Operation);
        Assert.Equal(DpiOperation.PreviousStage, Assert.IsType<DpiAction>(FunctionImporter.ToAction(ButtonFunction.FromHex("06010200000000"))).Operation);
    }

    [Fact]
    public void OnMouseMacroAndDisabled_CannotBeImported()
    {
        var macro = ButtonFunction.FromHex("03036EE4010000");
        Assert.Null(FunctionImporter.ToAction(macro));
        Assert.True(FunctionImporter.IsOnMouseMacro(macro));
        Assert.Null(FunctionImporter.ToAction(ButtonFunction.Disabled()));
    }

    [Fact]
    public void SlotKeys_AreNotImported() =>
        Assert.Null(FunctionImporter.ToAction(ButtonFunction.Keyboard(HidUsages.F13)));
}
