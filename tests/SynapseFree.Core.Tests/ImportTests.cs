using SynapseFree.Core.Config;
using SynapseFree.Core.Devices;
using SynapseFree.Core.Protocol;

namespace SynapseFree.Core.Tests;

public class ImportTests
{
    private static HardwareButton Button(byte id) => NagaButtonTable.All.Single(b => b.Id == id);

    [Fact]
    public void TwoButtonPlate_KeepsBackForward_EvenWithAnyPlateBindings()
    {
        var config = new AppConfig();
        var profile = config.Profiles[0];
        profile.Bindings.Add(new Binding { Trigger = new Trigger { Source = TriggerSource.NagaButton, Key = 1 }, Action = new KeyComboAction { Vk = '1' } });

        var notImported = Engine.ImportOriginalFunctions(config,
        [
            (Button(0x05), ButtonFunction.MouseButton(0x05)),
            (Button(0x04), ButtonFunction.MouseButton(0x04)),
        ]);

        Assert.Empty(notImported);
        var forward = profile.Bindings.Single(b => b.Trigger.Plate == SidePlateKind.Two && b.Trigger.Key == 1);
        var back = profile.Bindings.Single(b => b.Trigger.Plate == SidePlateKind.Two && b.Trigger.Key == 2);
        Assert.Equal(MouseButton.Forward, Assert.IsType<MouseClickAction>(forward.Action).Button);
        Assert.Equal(MouseButton.Back, Assert.IsType<MouseClickAction>(back.Action).Button);
        Assert.Equal(3, profile.Bindings.Count); // the any-plate binding is kept
    }

    [Fact]
    public void TopButtons_ImportedOnce_MacrosReported()
    {
        var config = new AppConfig();
        config.Profiles.Add(new Profile { Name = "Game" });
        var changed = new List<(HardwareButton, ButtonFunction)>
        {
            (Button(0x0B), ButtonFunction.FromHex("0A0200CD000000")),   // play/pause
            (Button(0x0C), ButtonFunction.FromHex("03036EE4010000")),   // macro stored on the mouse
            (Button(0x03), ButtonFunction.Disabled()),
        };

        var notImported = Engine.ImportOriginalFunctions(config, changed);

        Assert.Equal([NagaButton.Name(NagaButton.DpiDown)], notImported);
        foreach (var profile in config.Profiles)
        {
            var binding = Assert.Single(profile.Bindings);
            Assert.Equal(NagaButton.DpiUp, binding.Trigger.Key);
            Assert.Null(binding.Trigger.Plate);
            Assert.Equal(0xB3, Assert.IsType<KeyComboAction>(binding.Action).Vk);
        }

        // Running it again (e.g. after a partial failure) doesn't duplicate.
        Engine.ImportOriginalFunctions(config, changed);
        Assert.All(config.Profiles, p => Assert.Single(p.Bindings));
    }

    [Fact]
    public void PendingImports_LegacyConfig_SkipsOldPlates_ButKeepsInterruptedOnes()
    {
        // The state left by an older version plus an interrupted claim: plates 12 and 7 claimed long ago (bound by
        // hand since), 2-button plate written by the interrupted attempt before anything was carried over.
        var naga = new NagaHardwareState
        {
            Claimed = true,
            OriginalFunctions =
            {
                ["40"] = "0202001E000000",
                ["52"] = "02020028000000",
                ["05"] = "01010500000000",
                ["04"] = "01010400000000",
            },
        };

        var pending = Engine.PendingImports(naga);

        Assert.Equal(["05", "04"], pending.Select(p => p.Button.Id.ToString("X2")));
        Assert.Equal(["40", "52"], naga.ImportedIds!.OrderBy(i => i));
    }

    [Fact]
    public void PendingImports_FreshClaim_ImportsEverythingBackedUp()
    {
        var naga = new NagaHardwareState();
        Engine.InitImportedIds(naga); // what ClaimNagaButtons does before writing anything
        naga.OriginalFunctions["40"] = "0202001E000000";
        naga.OriginalFunctions["0B"] = "06010100000000";

        var pending = Engine.PendingImports(naga);

        Assert.Equal(2, pending.Count);
    }
}
