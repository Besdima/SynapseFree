using SynapseFree.Core.Protocol;

namespace SynapseFree.Core.Tests;

public class ProtocolTests
{
    [Fact]
    public void FirmwareRequest_HasExpectedLayoutAndCrc()
    {
        var bytes = RazerCommands.GetFirmwareVersion().ToBytes();

        Assert.Equal(90, bytes.Length);
        Assert.Equal(0x00, bytes[0]);          // status
        Assert.Equal(0xFF, bytes[1]);          // transaction id
        Assert.Equal(0x02, bytes[5]);          // data size
        Assert.Equal(0x00, bytes[6]);          // class
        Assert.Equal(0x81, bytes[7]);          // id
        Assert.Equal(0x02 ^ 0x81, bytes[88]);  // crc = XOR of bytes 2..87
        Assert.Equal(0x00, bytes[89]);
    }

    [Fact]
    public void SetDpi_EncodesBigEndianXAndY()
    {
        var report = RazerCommands.SetDpi(1600, 800, RazerReport.VarStore);
        Assert.Equal(new byte[] { 0x01, 0x06, 0x40, 0x03, 0x20 }, report.Arguments[..5]);

        var bytes = report.ToBytes();
        byte expectedCrc = (byte)(0x07 ^ 0x04 ^ 0x05 ^ 0x01 ^ 0x06 ^ 0x40 ^ 0x03 ^ 0x20);
        Assert.Equal(expectedCrc, bytes[88]);
    }

    [Fact]
    public void SetDpi_DefaultsToLiveStorage()
    {
        // Storage 0 is the live DPI on the Naga Trinity; storage 1 alone does not change it.
        Assert.Equal(RazerReport.NoStore, RazerCommands.SetDpi(800, 800).Arguments[0]);
    }

    [Theory]
    [InlineData(1000, 0x01)]
    [InlineData(500, 0x02)]
    [InlineData(125, 0x08)]
    public void PollingRate_RoundTrips(int hz, byte code)
    {
        Assert.Equal(code, RazerCommands.PollingRateToByte(hz));
        Assert.Equal(hz, RazerCommands.PollingRateFromByte(code));
    }

    [Fact]
    public void PollingRate_RejectsUnsupportedValue() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => RazerCommands.PollingRateToByte(250));

    [Fact]
    public void Parse_ReadsBackWhatWasWritten()
    {
        var original = RazerCommands.GetButtonFunction(0x01, 0x40, 0x00);
        original.TransactionId = 0x1F;
        var parsed = RazerReport.Parse(original.ToBytes());

        Assert.Equal(0x1F, parsed.TransactionId);
        Assert.Equal(0x02, parsed.CommandClass);
        Assert.Equal(0x8C, parsed.CommandId);
        Assert.Equal(0x0A, parsed.DataSize);
        Assert.Equal(new byte[] { 0x01, 0x40, 0x00 }, parsed.Arguments[..3]);
    }

    [Fact]
    public void SetButtonFunction_MatchesPacketObservedOnNagaTrinity()
    {
        // Profile 1, button 0x4B, layer 0, keyboard F24: what the write test sent to the real mouse.
        var report = RazerCommands.SetButtonFunction(0x01, 0x4B, 0x00, ButtonFunction.Keyboard(HidUsages.F24));
        Assert.Equal(Convert.FromHexString("014B0002020073000000"), report.Arguments[..10]);
    }

    [Fact]
    public void CommitButtonFunctions_Packet()
    {
        var bytes = RazerCommands.CommitButtonFunctions().ToBytes();
        Assert.Equal(0x01, bytes[5]);   // data size
        Assert.Equal(0x00, bytes[6]);   // class
        Assert.Equal(0xB3, bytes[7]);   // id
        Assert.Equal(0x00, bytes[8]);   // argument
        Assert.Equal(0x01 ^ 0xB3, bytes[88]);
    }

    [Fact]
    public void ButtonFunction_ParsesHexFromDevice()
    {
        var function = ButtonFunction.FromHex("0202001E000000");
        Assert.True(function.IsKeyboard);
        Assert.Equal(0x1E, function.KeyUsage);
        Assert.Equal("1", function.ToString());
        Assert.Equal("0202001E000000", function.ToHex());
    }

    [Fact]
    public void ButtonFunction_EqualityComparesData()
    {
        Assert.Equal(ButtonFunction.Keyboard(0x68), ButtonFunction.FromHex("02020068000000"));
        Assert.NotEqual(ButtonFunction.Keyboard(0x68), ButtonFunction.Keyboard(0x69));
    }

    [Fact]
    public void NagaFactoryFunctions()
    {
        Assert.Equal(ButtonFunction.FromHex("0202001E000000"), Devices.NagaButtonTable.FactoryFunction(1));
        Assert.Equal(ButtonFunction.FromHex("02020027000000"), Devices.NagaButtonTable.FactoryFunction(10));
        Assert.Equal(ButtonFunction.FromHex("0202002E000000"), Devices.NagaButtonTable.FactoryFunction(12));
    }

    [Fact]
    public void NagaButtonTable_CoversAllPlatesAndTopButtons()
    {
        var all = Devices.NagaButtonTable.All;
        Assert.Equal(12 + 7 + 2 + 5, all.Count);
        Assert.Equal(all.Count, all.Select(b => b.Id).Distinct().Count());

        // Button N sends F12+N on every plate.
        Assert.All(all.Where(b => b.Plate is not null), b => Assert.Equal(HidUsages.F13 + b.Key - 1, b.SlotUsage));
        Assert.Equal(0x40, all.Single(b => b.Plate == Config.SidePlateKind.Twelve && b.Key == 1).Id);
        Assert.Equal(0x56, all.Single(b => b.Plate == Config.SidePlateKind.Seven && b.Key == 7).Id);
        Assert.Equal(0x05, all.Single(b => b.Plate == Config.SidePlateKind.Two && b.Key == 1).Id);

        // Top buttons use keys verified on the Naga Trinity.
        Assert.Equal(0x03, all.Single(b => b.Key == Config.NagaButton.WheelClick).Id);
        Assert.Equal(0x8A, all.Single(b => b.Key == Config.NagaButton.TiltRight).SlotUsage);
        Assert.Equal(0x92, all.Single(b => b.Key == Config.NagaButton.DpiUp).SlotUsage);
        Assert.Equal(0x93, all.Single(b => b.Key == Config.NagaButton.DpiDown).SlotUsage);
    }

    [Theory]
    [InlineData(0x03, Config.SidePlateKind.Twelve)]
    [InlineData(0x02, Config.SidePlateKind.Seven)]
    [InlineData(0x00, Config.SidePlateKind.Two)]
    [InlineData(0x01, Config.SidePlateKind.Two)]
    public void PlateCodes(byte code, Config.SidePlateKind plate) =>
        Assert.Equal(plate, Devices.NagaButtonTable.PlateFromCode(code));

    [Fact]
    public void GetSidePlate_Packet()
    {
        var bytes = RazerCommands.GetSidePlate().ToBytes();
        Assert.Equal(0x00, bytes[6]);
        Assert.Equal(0xB9, bytes[7]);
    }

    [Fact]
    public void StampTransactionId_UsesTransportId_ByDefault()
    {
        var report = RazerReport.Create(0x0F, 0x02, 0x06);

        RazerTransport.StampTransactionId(report, 0x1F);

        Assert.Equal(0x1F, report.TransactionId);
    }

    [Fact]
    public void StampTransactionId_KeepsOwnId_WhenRequested()
    {
        var report = RazerReport.Create(0x0F, 0x04, 0x03, transactionId: 0x3F);
        report.OwnTransactionId = true;

        RazerTransport.StampTransactionId(report, 0xFF);

        Assert.Equal(0x3F, report.TransactionId);
    }
}
