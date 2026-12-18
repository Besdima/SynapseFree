using SynapseFree.Core.Devices;
using SynapseFree.Core.Lighting;
using SynapseFree.Core.Protocol;

namespace SynapseFree.Core.Tests;

public class LightingServiceTests
{
    private static LightingDevice Huntsman => LightingDevices.Find(DeviceRegistry.HuntsmanV2)!;
    private static LightingDevice Naga => LightingDevices.Find(DeviceRegistry.NagaTrinity)!;
    private static LightingDevice Firefly => LightingDevices.Find(DeviceRegistry.FireflyV2)!;

    /// <summary>Records what would go to the devices; can be told to fail like an unplugged device.</summary>
    private sealed class FakeSender : ILightingSender
    {
        public List<(LightingDevice Device, RazerReport Report)> Sent { get; } = [];
        public bool Fail { get; set; }
        public byte BrightnessReply { get; set; } = 0xFF;

        public void Send(LightingDevice device, IReadOnlyList<RazerReport> reports)
        {
            if (Fail)
                throw new RazerException("SET_REPORT failed (Win32 error 1167).");
            Sent.AddRange(reports.Select(r => (device, r)));
        }

        public RazerReport Query(LightingDevice device, RazerReport request)
        {
            if (Fail)
                throw new RazerException("GET_REPORT failed.");
            var response = RazerReport.Create(request.CommandClass, request.CommandId, request.DataSize);
            response.Arguments[2] = BrightnessReply;
            return response;
        }
    }

    [Fact]
    public void TryApply_SendsBuiltReports_AndClearsNeedsApply()
    {
        var sender = new FakeSender();
        var setting = new LightingSetting { Effect = LightingEffect.Spectrum, NeedsApply = true };

        bool ok = new LightingService(sender).TryApply(Huntsman, setting, out string? error);

        Assert.True(ok);
        Assert.Null(error);
        Assert.False(setting.NeedsApply);
        Assert.Equal(LightingCommands.Build(Huntsman, setting).Select(r => r.ToBytes()), sender.Sent.Select(s => s.Report.ToBytes()));
    }

    [Fact]
    public void TryApply_SenderFails_KeepsNeedsApply()
    {
        var setting = new LightingSetting { NeedsApply = true };

        bool ok = new LightingService(new FakeSender { Fail = true }).TryApply(Huntsman, setting, out string? error);

        Assert.False(ok);
        Assert.Contains("1167", error);
        Assert.True(setting.NeedsApply);
    }

    [Fact]
    public void ShouldReapply_Rules()
    {
        Assert.False(LightingService.ShouldReapply(Naga, null));                                         // never set: leave it alone
        Assert.True(LightingService.ShouldReapply(Naga, new LightingSetting()));                         // can't keep its lighting
        Assert.False(LightingService.ShouldReapply(Huntsman, new LightingSetting()));                    // keeps its own
        Assert.True(LightingService.ShouldReapply(Huntsman, new LightingSetting { NeedsApply = true })); // changed while away
    }

    [Fact]
    public void CopyToAll_SkipsDevicesWithoutTheEffect()
    {
        var mine = new LightingSetting { Effect = LightingEffect.Starlight, Color1 = "#123456" };
        var settings = new Dictionary<string, LightingSetting>
        {
            ["0C04"] = new() { Effect = LightingEffect.Wave },
        };

        var result = LightingService.CopyToAll(Huntsman, mine, settings);

        Assert.Equal(3, result.Count);
        Assert.All(result, r => Assert.False(r.Copied));
        Assert.Equal(LightingEffect.Wave, settings["0C04"].Effect);
        Assert.False(settings.ContainsKey("0067"));
    }

    [Fact]
    public void CopyToAll_CopiesAnEffectEveryDeviceHas()
    {
        var mine = new LightingSetting { Effect = LightingEffect.Static, Color1 = "#123456", Brightness = 60 };
        var settings = new Dictionary<string, LightingSetting>();

        var result = LightingService.CopyToAll(Huntsman, mine, settings);

        Assert.All(result, r => Assert.True(r.Copied));
        Assert.Equal(["0067", "0C04", "0F20"], settings.Keys.Order());
        Assert.All(settings.Values, s =>
        {
            Assert.Equal((LightingEffect.Static, "#123456", 60), (s.Effect, s.Color1, s.Brightness));
            Assert.True(s.NeedsApply);
            Assert.NotSame(mine, s);
        });
    }

    [Fact]
    public void TryReadBrightness_ParsesPercent_AndNullForDevicesThatCantRead()
    {
        var service = new LightingService(new FakeSender { BrightnessReply = 0x80 });

        Assert.Equal(50, service.TryReadBrightness(Huntsman));
        Assert.Null(service.TryReadBrightness(Firefly));
        Assert.Null(new LightingService(new FakeSender { Fail = true }).TryReadBrightness(Huntsman));
    }
}
