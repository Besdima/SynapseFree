namespace SynapseFree.Core.Hid;

/// <summary>One HID top-level collection as exposed by Windows (one device interface path).</summary>
public sealed record HidCollectionInfo(
    string Path,
    ushort VendorId,
    ushort ProductId,
    int? InterfaceNumber,
    int? CollectionNumber,
    ushort UsagePage,
    ushort Usage,
    int InputReportLength,
    int OutputReportLength,
    int FeatureReportLength,
    string? ProductName,
    bool OpenedReadWrite)
{
    public string ShortName =>
        $"{VendorId:X4}:{ProductId:X4} MI_{(InterfaceNumber?.ToString("X2") ?? "--")} COL{(CollectionNumber?.ToString("X2") ?? "--")}";

    public string UsageDescription => (UsagePage, Usage) switch
    {
        (0x01, 0x02) => "Generic Desktop / Mouse",
        (0x01, 0x06) => "Generic Desktop / Keyboard",
        (0x01, 0x80) => "Generic Desktop / System Control",
        (0x0C, 0x01) => "Consumer Control",
        _ when UsagePage >= 0xFF00 => $"Vendor 0x{UsagePage:X4} / 0x{Usage:X2}",
        _ => $"0x{UsagePage:X4} / 0x{Usage:X2}",
    };
}
