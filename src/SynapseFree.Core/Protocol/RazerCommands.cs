namespace SynapseFree.Core.Protocol;

/// <summary>Builders for the Razer commands this app uses. Layouts follow OpenRazer's public driver sources.</summary>
public static class RazerCommands
{
    public static RazerReport GetFirmwareVersion() => RazerReport.Create(0x00, 0x81, 0x02);

    public static RazerReport GetSerial() => RazerReport.Create(0x00, 0x82, 0x16);

    public static RazerReport GetDeviceMode() => RazerReport.Create(0x00, 0x84, 0x02);

    public static RazerReport GetPollingRate() => RazerReport.Create(0x00, 0x85, 0x01);

    public static RazerReport SetPollingRate(int hz)
    {
        var report = RazerReport.Create(0x00, 0x05, 0x01);
        report.Arguments[0] = PollingRateToByte(hz);
        return report;
    }

    public static byte PollingRateToByte(int hz) => hz switch
    {
        1000 => 0x01,
        500 => 0x02,
        125 => 0x08,
        _ => throw new ArgumentOutOfRangeException(nameof(hz), hz, "Supported polling rates are 125, 500 and 1000 Hz."),
    };

    public static int PollingRateFromByte(byte value) => value switch
    {
        0x01 => 1000,
        0x02 => 500,
        0x08 => 125,
        _ => 0,
    };

    public static RazerReport GetDpi(byte storage = RazerReport.NoStore)
    {
        var report = RazerReport.Create(0x04, 0x85, 0x07);
        report.Arguments[0] = storage;
        return report;
    }

    public static RazerReport SetDpi(int dpiX, int dpiY, byte storage = RazerReport.NoStore)
    {
        dpiX = Math.Clamp(dpiX, 100, 50000);
        dpiY = Math.Clamp(dpiY, 100, 50000);
        var report = RazerReport.Create(0x04, 0x05, 0x07);
        report.Arguments[0] = storage;
        report.Arguments[1] = (byte)(dpiX >> 8);
        report.Arguments[2] = (byte)dpiX;
        report.Arguments[3] = (byte)(dpiY >> 8);
        report.Arguments[4] = (byte)dpiY;
        return report;
    }

    public static (int X, int Y) ParseDpi(RazerReport response) =>
        ((response.Arguments[1] << 8) | response.Arguments[2], (response.Arguments[3] << 8) | response.Arguments[4]);

    /// <summary>Reads the function bound to a physical button (class 0x02, id 0x8C).</summary>
    public static RazerReport GetButtonFunction(byte profile, byte buttonId, byte layer)
    {
        var report = RazerReport.Create(0x02, 0x8C, 0x0A);
        report.Arguments[0] = profile;
        report.Arguments[1] = buttonId;
        report.Arguments[2] = layer;
        return report;
    }

    /// <summary>Binds a function to a physical button (class 0x02, id 0x0C).</summary>
    public static RazerReport SetButtonFunction(byte profile, byte buttonId, byte layer, ButtonFunction function)
    {
        var report = RazerReport.Create(0x02, 0x0C, 0x0A);
        report.Arguments[0] = profile;
        report.Arguments[1] = buttonId;
        report.Arguments[2] = layer;
        function.WriteTo(report.Arguments.AsSpan(3, ButtonFunction.EncodedLength));
        return report;
    }

    /// <summary>
    /// Makes the firmware start using the button table in its memory (class 0x00, id 0xB3, argument 00). Without it,
    /// new button functions are stored but stay inactive until the mouse is replugged.
    /// </summary>
    public static RazerReport CommitButtonFunctions() => RazerReport.Create(0x00, 0xB3, 0x01);

    /// <summary>Naga Trinity: which side plate is attached (3 = 12-button, 2 = 7-button, 0 = 2-button or none).</summary>
    public static RazerReport GetSidePlate() => RazerReport.Create(0x00, 0xB9, 0x01);

    public static ButtonFunction ParseButtonFunction(RazerReport response) =>
        ButtonFunction.Read(response.Arguments.AsSpan(3, ButtonFunction.EncodedLength));
}
