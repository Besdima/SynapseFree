using SynapseFree.Core.Protocol;

namespace SynapseFree.Core.Lighting;

/// <summary>
/// Builds the lighting reports for a device: Razer's "extended matrix" effect command (class 0x0F, id 0x02), the
/// brightness commands (0x0F/0x04 set, 0x0F/0x84 get) and, for the Naga Trinity, its custom-frame static colour.
/// Byte layouts follow OpenRazer's razerchromacommon.c. Every report carries the device's own transaction ID.
/// </summary>
public static class LightingCommands
{
    private const byte WaveSpeed = 0x28; // OpenRazer's fixed wave speed (lower is faster)

    private enum EffectId : byte
    {
        None = 0x00,
        Static = 0x01,
        Breathing = 0x02,
        Spectrum = 0x03,
        Wave = 0x04,
        Reactive = 0x05,
        Starlight = 0x07,
        CustomFrame = 0x08,
    }

    /// <summary>The reports that set a device to a lighting setting: the effect, then the brightness.</summary>
    public static IReadOnlyList<RazerReport> Build(LightingDevice device, LightingSetting setting)
    {
        var reports = device.IsNaga ? NagaEffect(device, setting) : [Effect(device, setting)];
        reports.AddRange(SetBrightness(device, setting.Brightness));
        return reports;
    }

    /// <summary>Brightness for each of the device's brightness LEDs (one for most devices, three zones on the Naga).</summary>
    public static IReadOnlyList<RazerReport> SetBrightness(LightingDevice device, int percent)
    {
        byte value = (byte)Math.Round(Math.Clamp(percent, 0, 100) * 255 / 100.0);
        return device.BrightnessLeds.Select(led =>
        {
            var report = Report(0x04, 0x03, device.BrightnessTransactionId);
            report.Arguments[0] = RazerReport.VarStore;
            report.Arguments[1] = led;
            report.Arguments[2] = value;
            return report;
        }).ToList();
    }

    public static RazerReport GetBrightness(LightingDevice device)
    {
        var report = Report(0x84, 0x03, device.BrightnessTransactionId);
        report.Arguments[0] = RazerReport.VarStore;
        report.Arguments[1] = device.BrightnessLeds[0];
        return report;
    }

    /// <summary>Brightness in percent from a <see cref="GetBrightness"/> response.</summary>
    public static int ParseBrightness(RazerReport response) => (int)Math.Round(response.Arguments[2] * 100 / 255.0);

    private static RazerReport Effect(LightingDevice device, LightingSetting setting)
    {
        var color1 = Rgb.Parse(setting.Color1, Rgb.RazerGreen);
        var color2 = Rgb.Parse(setting.Color2, Rgb.RazerGreen);
        switch (setting.Effect)
        {
            case LightingEffect.Static:
                {
                    var report = EffectReport(device, 0x09, EffectId.Static);
                    report.Arguments[5] = 0x01;
                    Put(report, 6, color1);
                    return report;
                }
            case LightingEffect.Breathing:
                return Breathing(EffectReport(device, Sized(setting.Colors), EffectId.Breathing), setting.Colors, color1, color2);
            case LightingEffect.Spectrum:
                return EffectReport(device, 0x06, EffectId.Spectrum);
            case LightingEffect.Wave:
                {
                    var report = EffectReport(device, 0x06, EffectId.Wave);
                    report.Arguments[3] = (byte)Math.Clamp(setting.Direction, 1, 2);
                    report.Arguments[4] = WaveSpeed;
                    return report;
                }
            case LightingEffect.Reactive:
                {
                    var report = EffectReport(device, 0x09, EffectId.Reactive);
                    report.Arguments[4] = (byte)Math.Clamp(setting.Speed, 1, 4);
                    report.Arguments[5] = 0x01;
                    Put(report, 6, color1);
                    return report;
                }
            case LightingEffect.Starlight:
                {
                    var report = EffectReport(device, Sized(setting.Colors), EffectId.Starlight);
                    report.Arguments[4] = (byte)Math.Clamp(setting.Speed, 1, 3);
                    if (setting.Colors != LightingColorMode.Random)
                    {
                        report.Arguments[5] = setting.Colors == LightingColorMode.Two ? (byte)0x02 : (byte)0x01;
                        Put(report, 6, color1);
                        if (setting.Colors == LightingColorMode.Two)
                            Put(report, 9, color2);
                    }
                    return report;
                }
            default:
                return EffectReport(device, 0x06, EffectId.None);
        }
    }

    /// <summary>
    /// The Naga Trinity: static (and Off, as black) is a 3-LED custom frame after switching to custom mode; spectrum
    /// and breathing use the effect command with storage and LED 0.
    /// </summary>
    private static List<RazerReport> NagaEffect(LightingDevice device, LightingSetting setting)
    {
        switch (setting.Effect)
        {
            case LightingEffect.Spectrum:
            case LightingEffect.Breathing:
                return [Effect(device, setting)];
            default:
                {
                    var color = setting.Effect == LightingEffect.Static ? Rgb.Parse(setting.Color1, Rgb.RazerGreen) : Rgb.Black;
                    var mode = EffectReport(device, 0x06, EffectId.CustomFrame); // storage and LED are 0 on the Naga
                    var frame = Report(0x03, 0x0E, device.TransactionId);
                    frame.Arguments[4] = 0x02; // last LED of the frame (three zones: 0..2)
                    for (int zone = 0; zone < 3; zone++)
                        Put(frame, 5 + zone * 3, color);
                    return [mode, frame];
                }
        }
    }

    private static RazerReport Breathing(RazerReport report, LightingColorMode mode, Rgb color1, Rgb color2)
    {
        if (mode == LightingColorMode.Random)
            return report;
        byte count = mode == LightingColorMode.Two ? (byte)0x02 : (byte)0x01;
        report.Arguments[3] = count;
        report.Arguments[5] = count;
        Put(report, 6, color1);
        if (mode == LightingColorMode.Two)
            Put(report, 9, color2);
        return report;
    }

    private static byte Sized(LightingColorMode mode) => mode switch
    {
        LightingColorMode.Random => 0x06,
        LightingColorMode.Two => 0x0C,
        _ => 0x09,
    };

    private static RazerReport EffectReport(LightingDevice device, byte size, EffectId effect)
    {
        var report = Report(0x02, size, device.TransactionId);
        report.Arguments[0] = device.Storage;
        report.Arguments[1] = device.Led;
        report.Arguments[2] = (byte)effect;
        return report;
    }

    private static RazerReport Report(byte id, byte size, byte transactionId)
    {
        var report = RazerReport.Create(0x0F, id, size, transactionId);
        report.OwnTransactionId = true;
        return report;
    }

    private static void Put(RazerReport report, int index, Rgb color)
    {
        report.Arguments[index] = color.R;
        report.Arguments[index + 1] = color.G;
        report.Arguments[index + 2] = color.B;
    }
}
