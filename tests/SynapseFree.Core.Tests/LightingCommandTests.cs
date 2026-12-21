using SynapseFree.Core.Devices;
using SynapseFree.Core.Lighting;
using SynapseFree.Core.Protocol;

namespace SynapseFree.Core.Tests;

/// <summary>Byte-exact checks against the layouts in OpenRazer's razerchromacommon.c (see the lighting design doc).</summary>
public class LightingCommandTests
{
    private static LightingDevice Huntsman => LightingDevices.Find(DeviceRegistry.HuntsmanV2)!;
    private static LightingDevice Naga => LightingDevices.Find(DeviceRegistry.NagaTrinity)!;
    private static LightingDevice Firefly => LightingDevices.Find(DeviceRegistry.FireflyV2)!;
    private static LightingDevice BaseStation => LightingDevices.Find(DeviceRegistry.BaseStationV2)!;

    /// <summary>The effect report(s) of a setting: everything <see cref="LightingCommands.Build"/> sends except brightness.</summary>
    private static List<RazerReport> EffectReports(LightingDevice device, LightingSetting setting) =>
        LightingCommands.Build(device, setting).Where(r => r.CommandId != 0x04).ToList();

    private static LightingSetting Setting(LightingEffect effect, LightingColorMode colors = LightingColorMode.One,
        int speed = 2, int direction = 1) =>
        new() { Effect = effect, Colors = colors, Color1 = "#112233", Color2 = "#445566", Speed = speed, Direction = direction };

    private static void AssertReport(RazerReport r, int cls, int id, int size, int txn, params byte[] args)
    {
        Assert.Equal((cls, id, size, txn), (r.CommandClass, r.CommandId, r.DataSize, r.TransactionId));
        Assert.True(r.OwnTransactionId);
        Assert.Equal(args, r.Arguments[..args.Length]);
        Assert.All(r.Arguments[args.Length..], b => Assert.Equal(0, b));
    }

    [Fact]
    public void Huntsman_Off() =>
        AssertReport(Assert.Single(EffectReports(Huntsman, Setting(LightingEffect.Off))), 0x0F, 0x02, 0x06, 0x1F, 0x01, 0x05, 0x00);

    [Fact]
    public void Huntsman_Static() =>
        AssertReport(Assert.Single(EffectReports(Huntsman, Setting(LightingEffect.Static))), 0x0F, 0x02, 0x09, 0x1F,
            0x01, 0x05, 0x01, 0x00, 0x00, 0x01, 0x11, 0x22, 0x33);

    [Fact]
    public void Huntsman_BreathingRandom() =>
        AssertReport(Assert.Single(EffectReports(Huntsman, Setting(LightingEffect.Breathing, LightingColorMode.Random))),
            0x0F, 0x02, 0x06, 0x1F, 0x01, 0x05, 0x02);

    [Fact]
    public void Huntsman_BreathingOneColour() =>
        AssertReport(Assert.Single(EffectReports(Huntsman, Setting(LightingEffect.Breathing))), 0x0F, 0x02, 0x09, 0x1F,
            0x01, 0x05, 0x02, 0x01, 0x00, 0x01, 0x11, 0x22, 0x33);

    [Fact]
    public void Huntsman_BreathingTwoColours() =>
        AssertReport(Assert.Single(EffectReports(Huntsman, Setting(LightingEffect.Breathing, LightingColorMode.Two))),
            0x0F, 0x02, 0x0C, 0x1F, 0x01, 0x05, 0x02, 0x02, 0x00, 0x02, 0x11, 0x22, 0x33, 0x44, 0x55, 0x66);

    [Fact]
    public void Huntsman_Spectrum() =>
        AssertReport(Assert.Single(EffectReports(Huntsman, Setting(LightingEffect.Spectrum))), 0x0F, 0x02, 0x06, 0x1F,
            0x01, 0x05, 0x03);

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Huntsman_Wave(int direction) =>
        AssertReport(Assert.Single(EffectReports(Huntsman, Setting(LightingEffect.Wave, direction: direction))),
            0x0F, 0x02, 0x06, 0x1F, 0x01, 0x05, 0x04, (byte)direction, 0x28);

    [Fact]
    public void Huntsman_Reactive_ClampsSpeedTo4() =>
        AssertReport(Assert.Single(EffectReports(Huntsman, Setting(LightingEffect.Reactive, speed: 9))), 0x0F, 0x02, 0x09, 0x1F,
            0x01, 0x05, 0x05, 0x00, 0x04, 0x01, 0x11, 0x22, 0x33);

    [Fact]
    public void Huntsman_StarlightRandom_ClampsSpeedTo3() =>
        AssertReport(Assert.Single(EffectReports(Huntsman, Setting(LightingEffect.Starlight, LightingColorMode.Random, speed: 9))),
            0x0F, 0x02, 0x06, 0x1F, 0x01, 0x05, 0x07, 0x00, 0x03);

    [Fact]
    public void Huntsman_StarlightOneColour() =>
        AssertReport(Assert.Single(EffectReports(Huntsman, Setting(LightingEffect.Starlight, speed: 2))), 0x0F, 0x02, 0x09, 0x1F,
            0x01, 0x05, 0x07, 0x00, 0x02, 0x01, 0x11, 0x22, 0x33);

    [Fact]
    public void Huntsman_StarlightTwoColours() =>
        AssertReport(Assert.Single(EffectReports(Huntsman, Setting(LightingEffect.Starlight, LightingColorMode.Two, speed: 1))),
            0x0F, 0x02, 0x0C, 0x1F, 0x01, 0x05, 0x07, 0x00, 0x01, 0x02, 0x11, 0x22, 0x33, 0x44, 0x55, 0x66);

    [Fact]
    public void Firefly_Static_UsesLed0AndTransaction3F() =>
        AssertReport(Assert.Single(EffectReports(Firefly, Setting(LightingEffect.Static))), 0x0F, 0x02, 0x09, 0x3F,
            0x01, 0x00, 0x01, 0x00, 0x00, 0x01, 0x11, 0x22, 0x33);

    [Fact]
    public void BaseStation_Wave_UsesLed0AndTransaction1F() =>
        AssertReport(Assert.Single(EffectReports(BaseStation, Setting(LightingEffect.Wave, direction: 2))), 0x0F, 0x02, 0x06, 0x1F,
            0x01, 0x00, 0x04, 0x02, 0x28);

    [Fact]
    public void Naga_Static_SwitchesToCustomModeThenSendsThreeZones()
    {
        var reports = EffectReports(Naga, Setting(LightingEffect.Static));

        Assert.Equal(2, reports.Count);
        AssertReport(reports[0], 0x0F, 0x02, 0x06, 0x1F, 0x00, 0x00, 0x08, 0x00, 0x00, 0x00);
        AssertReport(reports[1], 0x0F, 0x03, 0x0E, 0x1F,
            0x00, 0x00, 0x00, 0x00, 0x02, 0x11, 0x22, 0x33, 0x11, 0x22, 0x33, 0x11, 0x22, 0x33);
    }

    [Fact]
    public void Naga_Off_IsABlackStaticFrame()
    {
        var reports = EffectReports(Naga, Setting(LightingEffect.Off));

        Assert.Equal(2, reports.Count);
        AssertReport(reports[1], 0x0F, 0x03, 0x0E, 0x1F, 0x00, 0x00, 0x00, 0x00, 0x02);
    }

    [Fact]
    public void Naga_Spectrum() =>
        AssertReport(Assert.Single(EffectReports(Naga, Setting(LightingEffect.Spectrum))), 0x0F, 0x02, 0x06, 0x1F, 0x00, 0x00, 0x03);

    [Fact]
    public void Naga_BreathingOneColour() =>
        AssertReport(Assert.Single(EffectReports(Naga, Setting(LightingEffect.Breathing))), 0x0F, 0x02, 0x09, 0x1F,
            0x00, 0x00, 0x02, 0x01, 0x00, 0x01, 0x11, 0x22, 0x33);

    [Fact]
    public void Build_EndsWithBrightness_Keyboard()
    {
        var setting = Setting(LightingEffect.Static);
        setting.Brightness = 100;

        AssertReport(LightingCommands.Build(Huntsman, setting)[^1], 0x0F, 0x04, 0x03, 0x1F, 0x01, 0x05, 0xFF);
    }

    /// <summary>
    /// Hardware-verified 2026-12-21: the Trinity rejects brightness on LED 00 (OpenRazer's choice; it blanks the mouse)
    /// but takes it per zone: logo 04, scroll wheel 01, side 11.
    /// </summary>
    [Fact]
    public void SetBrightness_Naga_SetsEachZone()
    {
        var reports = LightingCommands.SetBrightness(Naga, 50);

        Assert.Equal(3, reports.Count);
        AssertReport(reports[0], 0x0F, 0x04, 0x03, 0x3F, 0x01, 0x04, 0x80);
        AssertReport(reports[1], 0x0F, 0x04, 0x03, 0x3F, 0x01, 0x01, 0x80);
        AssertReport(reports[2], 0x0F, 0x04, 0x03, 0x3F, 0x01, 0x11, 0x80);
    }

    [Fact]
    public void Build_Naga_EndsWithBrightnessForEachZone()
    {
        var reports = LightingCommands.Build(Naga, Setting(LightingEffect.Static));

        Assert.Equal([0x04, 0x01, 0x11], reports.Where(r => r.CommandId == 0x04).Select(r => (int)r.Arguments[1]));
    }

    [Fact]
    public void SetBrightness_ClampsPercent() =>
        AssertReport(Assert.Single(LightingCommands.SetBrightness(Huntsman, 250)), 0x0F, 0x04, 0x03, 0x1F, 0x01, 0x05, 0xFF);

    [Fact]
    public void GetBrightness_Keyboard() =>
        AssertReport(LightingCommands.GetBrightness(Huntsman), 0x0F, 0x84, 0x03, 0x1F, 0x01, 0x05);

    [Fact]
    public void GetBrightness_Naga_ReadsTheLogoZone() =>
        AssertReport(LightingCommands.GetBrightness(Naga), 0x0F, 0x84, 0x03, 0x3F, 0x01, 0x04);

    [Theory]
    [InlineData(0xFF, 100)]
    [InlineData(0x80, 50)]
    [InlineData(0x00, 0)]
    public void ParseBrightness_ReturnsPercent(byte raw, int percent)
    {
        var response = RazerReport.Create(0x0F, 0x84, 0x03);
        response.Arguments[2] = raw;

        Assert.Equal(percent, LightingCommands.ParseBrightness(response));
    }

    [Fact]
    public void Catalog_ListsEffectsPerDevice()
    {
        Assert.Equal([DeviceRegistry.HuntsmanV2, DeviceRegistry.NagaTrinity, DeviceRegistry.FireflyV2, DeviceRegistry.BaseStationV2],
            LightingDevices.All.Select(d => d.ProductId));
        Assert.Equal([LightingEffect.Off, LightingEffect.Static, LightingEffect.Breathing, LightingEffect.Spectrum,
            LightingEffect.Wave, LightingEffect.Reactive, LightingEffect.Starlight], Huntsman.Effects);
        Assert.Equal([LightingEffect.Off, LightingEffect.Static, LightingEffect.Breathing, LightingEffect.Spectrum], Naga.Effects);
        Assert.Equal([LightingEffect.Off, LightingEffect.Static, LightingEffect.Breathing, LightingEffect.Spectrum,
            LightingEffect.Wave, LightingEffect.Reactive], Firefly.Effects);
        Assert.Equal([LightingEffect.Off, LightingEffect.Static, LightingEffect.Breathing, LightingEffect.Spectrum,
            LightingEffect.Wave], BaseStation.Effects);
        Assert.False(Naga.KeepsLighting);
        Assert.True(Huntsman.KeepsLighting && Firefly.KeepsLighting && BaseStation.KeepsLighting);
        Assert.True(Huntsman.CanReadBrightness && Naga.CanReadBrightness);
        Assert.False(Firefly.CanReadBrightness || BaseStation.CanReadBrightness);
    }

    [Fact]
    public void Catalog_SpeedsAndColourModes()
    {
        Assert.Equal(4, Huntsman.MaxSpeed(LightingEffect.Reactive));
        Assert.Equal(3, Huntsman.MaxSpeed(LightingEffect.Starlight));
        Assert.Equal(0, Huntsman.MaxSpeed(LightingEffect.Static));
        Assert.True(Huntsman.HasColorModes(LightingEffect.Breathing));
        Assert.True(Huntsman.HasColorModes(LightingEffect.Starlight));
        Assert.False(Huntsman.HasColorModes(LightingEffect.Static));
    }

    [Fact]
    public void Catalog_FindsDevicesByKey()
    {
        Assert.Equal("026C", LightingDevices.Key(DeviceRegistry.HuntsmanV2));
        Assert.Same(Huntsman, LightingDevices.FindByKey("026C"));
        Assert.Same(Naga, LightingDevices.FindByKey("0067"));
        Assert.Null(LightingDevices.FindByKey("BEEF"));
        Assert.Null(LightingDevices.FindByKey("not hex"));
    }

    [Theory]
    [InlineData("zzz")]
    [InlineData(null)]
    [InlineData("#12345")]
    [InlineData("")]
    public void Rgb_Parse_Garbage_FallsBack(string? text) =>
        Assert.Equal(Rgb.RazerGreen, Rgb.Parse(text, Rgb.RazerGreen));

    [Fact]
    public void Rgb_Parse_ReadsHex()
    {
        Assert.Equal(new Rgb(0xA1, 0xB2, 0xC3), Rgb.Parse("#a1b2c3", Rgb.RazerGreen));
        Assert.Equal("#A1B2C3", new Rgb(0xA1, 0xB2, 0xC3).ToHex());
    }
}
