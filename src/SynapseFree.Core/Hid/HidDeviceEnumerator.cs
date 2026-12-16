using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace SynapseFree.Core.Hid;

/// <summary>Lists HID collections through SetupAPI and reads their attributes and capabilities.</summary>
public static partial class HidDeviceEnumerator
{
    public const ushort RazerVendorId = 0x1532;

    [GeneratedRegex(@"[#&\\]mi_([0-9a-f]{2})", RegexOptions.IgnoreCase)]
    private static partial Regex InterfaceRegex();

    [GeneratedRegex(@"&col([0-9a-f]{2})", RegexOptions.IgnoreCase)]
    private static partial Regex CollectionRegex();

    /// <summary>Returns all present HID collections whose path contains the given vendor ID.</summary>
    public static IReadOnlyList<HidCollectionInfo> Enumerate(ushort vendorId = RazerVendorId)
    {
        var results = new List<HidCollectionInfo>();
        string vidToken = $"vid_{vendorId:x4}";
        foreach (string path in EnumeratePaths())
        {
            if (!path.Contains(vidToken, StringComparison.OrdinalIgnoreCase))
                continue;
            var info = Describe(path);
            if (info is not null && info.VendorId == vendorId)
                results.Add(info);
        }

        return results
            .OrderBy(r => r.ProductId)
            .ThenBy(r => r.InterfaceNumber ?? -1)
            .ThenBy(r => r.CollectionNumber ?? -1)
            .ToList();
    }

    /// <summary>
    /// Product IDs of the vendor's devices that are plugged in, read from the device paths. Cheap: no device is
    /// opened, so it works for devices Windows holds exclusively.
    /// </summary>
    public static IReadOnlySet<ushort> PresentProductIds(ushort vendorId = RazerVendorId)
    {
        var ids = new HashSet<ushort>();
        foreach (string path in EnumeratePaths())
        {
            if (ProductIdFromPath(path, vendorId) is { } id)
                ids.Add(id);
        }
        return ids;
    }

    /// <summary>The product ID in a USB HID device path (…vid_1532&amp;pid_026c…), if it is the vendor's.</summary>
    internal static ushort? ProductIdFromPath(string path, ushort vendorId)
    {
        var match = ProductRegex().Match(path);
        return match.Success && Convert.ToUInt16(match.Groups[1].Value, 16) == vendorId
            ? Convert.ToUInt16(match.Groups[2].Value, 16)
            : null;
    }

    [GeneratedRegex(@"vid_([0-9a-f]{4})&pid_([0-9a-f]{4})", RegexOptions.IgnoreCase)]
    private static partial Regex ProductRegex();

    public static IEnumerable<string> EnumeratePaths()
    {
        HidNative.HidD_GetHidGuid(out Guid hidGuid);
        IntPtr set = HidNative.SetupDiGetClassDevs(ref hidGuid, IntPtr.Zero, IntPtr.Zero,
            HidNative.DIGCF_PRESENT | HidNative.DIGCF_DEVICEINTERFACE);
        if (set == IntPtr.Zero || set == new IntPtr(-1))
            yield break;

        try
        {
            var data = new HidNative.SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf<HidNative.SP_DEVICE_INTERFACE_DATA>() };
            for (uint index = 0; HidNative.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref hidGuid, index, ref data); index++)
            {
                string? path = GetDevicePath(set, ref data);
                if (path is not null)
                    yield return path;
            }
        }
        finally
        {
            HidNative.SetupDiDestroyDeviceInfoList(set);
        }
    }

    private static string? GetDevicePath(IntPtr set, ref HidNative.SP_DEVICE_INTERFACE_DATA data)
    {
        HidNative.SetupDiGetDeviceInterfaceDetail(set, ref data, IntPtr.Zero, 0, out int required, IntPtr.Zero);
        if (required <= 0)
            return null;

        IntPtr buffer = Marshal.AllocHGlobal(required);
        try
        {
            // SP_DEVICE_INTERFACE_DETAIL_DATA_W.cbSize: 8 on 64-bit (ARM64/x64), 6 on 32-bit.
            Marshal.WriteInt32(buffer, IntPtr.Size == 8 ? 8 : 6);
            if (!HidNative.SetupDiGetDeviceInterfaceDetail(set, ref data, buffer, required, out _, IntPtr.Zero))
                return null;
            return Marshal.PtrToStringUni(buffer + 4);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>Opens a collection briefly and reads its attributes and caps. Returns null if it can't be opened.</summary>
    public static HidCollectionInfo? Describe(string path)
    {
        using var device = HidDevice.TryOpen(path);
        if (device is null)
            return null;

        var attributes = new HidNative.HIDD_ATTRIBUTES { Size = Marshal.SizeOf<HidNative.HIDD_ATTRIBUTES>() };
        if (!HidNative.HidD_GetAttributes(device.Handle, ref attributes))
            return null;

        HidNative.HIDP_CAPS caps = default;
        if (HidNative.HidD_GetPreparsedData(device.Handle, out IntPtr preparsed))
        {
            try
            {
                if (HidNative.HidP_GetCaps(preparsed, out caps) != HidNative.HIDP_STATUS_SUCCESS)
                    caps = default;
            }
            finally
            {
                HidNative.HidD_FreePreparsedData(preparsed);
            }
        }

        string? product = null;
        var nameBuffer = new char[128];
        if (HidNative.HidD_GetProductString(device.Handle, nameBuffer, nameBuffer.Length * sizeof(char)))
            product = new string(nameBuffer).TrimEnd('\0');

        return new HidCollectionInfo(
            path,
            attributes.VendorID,
            attributes.ProductID,
            ParseHex(InterfaceRegex(), path),
            ParseHex(CollectionRegex(), path),
            caps.UsagePage,
            caps.Usage,
            caps.InputReportByteLength,
            caps.OutputReportByteLength,
            caps.FeatureReportByteLength,
            string.IsNullOrWhiteSpace(product) ? null : product,
            device.IsReadWrite);
    }

    internal static int? ParseHex(Regex regex, string path)
    {
        var match = regex.Match(path);
        return match.Success ? Convert.ToInt32(match.Groups[1].Value, 16) : null;
    }

}
