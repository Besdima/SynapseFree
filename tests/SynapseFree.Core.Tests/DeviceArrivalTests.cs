using System.Runtime.InteropServices;
using SynapseFree.Core.Hid;

namespace SynapseFree.Core.Tests;

/// <summary>A device unplugged and plugged back in quickly must still count as having appeared.</summary>
public class DeviceArrivalTests
{
    [Fact]
    public void Appeared_IncludesQuickReplugs()
    {
        var appeared = Engine.Appeared(before: new HashSet<ushort> { 0x0067 }, now: new HashSet<ushort> { 0x0067 }, arrived: [0x0067]);

        Assert.Equal(new ushort[] { 0x0067 }, appeared);
    }

    [Fact]
    public void Appeared_IgnoresArrivalsThatLeftAgain()
    {
        var appeared = Engine.Appeared(before: new HashSet<ushort>(), now: new HashSet<ushort>(), arrived: [0x0067]);

        Assert.Empty(appeared);
    }

    [Fact]
    public void Appeared_IncludesNewDevices()
    {
        var appeared = Engine.Appeared(before: new HashSet<ushort>(), now: new HashSet<ushort> { 0x026C }, arrived: []);

        Assert.Equal(new ushort[] { 0x026C }, appeared);
    }

    [Fact]
    public void InterfacePath_ReadsTheDevicePathOfAnInterfaceArrival()
    {
        const string path = @"\\?\HID#VID_1532&PID_0067&MI_00#7&abc&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}";
        IntPtr message = Broadcast(deviceType: 5, path);
        try
        {
            Assert.Equal(path, DeviceBroadcast.InterfacePath(message));
        }
        finally
        {
            Marshal.FreeHGlobal(message);
        }
    }

    [Fact]
    public void InterfacePath_IgnoresOtherBroadcasts()
    {
        IntPtr message = Broadcast(deviceType: 2, "ignored"); // DBT_DEVTYP_VOLUME
        try
        {
            Assert.Null(DeviceBroadcast.InterfacePath(message));
            Assert.Null(DeviceBroadcast.InterfacePath(IntPtr.Zero));
        }
        finally
        {
            Marshal.FreeHGlobal(message);
        }
    }

    /// <summary>A DEV_BROADCAST_DEVICEINTERFACE_W: size, type, reserved, class GUID, then the name.</summary>
    private static IntPtr Broadcast(int deviceType, string name)
    {
        byte[] nameBytes = System.Text.Encoding.Unicode.GetBytes(name + "\0");
        int size = 28 + nameBytes.Length;
        IntPtr buffer = Marshal.AllocHGlobal(size);
        Marshal.WriteInt32(buffer, 0, size);
        Marshal.WriteInt32(buffer, 4, deviceType);
        Marshal.WriteInt32(buffer, 8, 0);
        Marshal.Copy(DeviceBroadcast.HidInterfaceClass.ToByteArray(), 0, buffer + 12, 16);
        Marshal.Copy(nameBytes, 0, buffer + 28, nameBytes.Length);
        return buffer;
    }
}
