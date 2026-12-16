using SynapseFree.Core.Config;
using SynapseFree.Core.Devices;
using SynapseFree.Core.Hid;

namespace SynapseFree.Core.Tests;

public class KeyboardLayoutTests
{
    private static IReadOnlyList<KeyCap> Ansi => HuntsmanV2Layout.Keys(PhysicalKeyboardLayout.Ansi);
    private static IReadOnlyList<KeyCap> Iso => HuntsmanV2Layout.Keys(PhysicalKeyboardLayout.Iso);

    /// <summary>The ordinary keys: everything but the media keys and the dial.</summary>
    private static List<KeyCap> MainBlock(IReadOnlyList<KeyCap> keys) =>
        keys.Where(k => k.Kind is KeyCapKind.Key or KeyCapKind.IsoEnter or KeyCapKind.Internal).ToList();

    [Fact]
    public void Ansi_HasTheStandard104Keys_WithFnInsteadOfRightWin()
    {
        var keys = MainBlock(Ansi);

        Assert.Equal(104, keys.Count);
        Assert.Contains(keys, k => k.Id == "Fn" && !k.Bindable);
        Assert.DoesNotContain(keys, k => k.Vk == 0x5C);
    }

    [Fact]
    public void Iso_HasTheStandard105Keys_WithTheExtraKeyAndTallEnter()
    {
        var keys = MainBlock(Iso);

        Assert.Equal(105, keys.Count);
        Assert.Contains(keys, k => k.ScanCode == 0x56 && k.Vk == 0xE2);
        Assert.Contains(keys, k => k.Id == "Enter" && k.Kind == KeyCapKind.IsoEnter && k.Height == 2);
        Assert.DoesNotContain(MainBlock(Ansi), k => k.ScanCode == 0x56);
    }

    [Fact]
    public void MediaKeysAndDial_SendTheWindowsMediaKeys()
    {
        var vks = Ansi.Where(k => k.Kind is not (KeyCapKind.Key or KeyCapKind.IsoEnter or KeyCapKind.Internal))
            .Select(k => k.Vk).Order().ToArray();

        // Volume Mute/Down/Up (dial), Next, Previous, Play/Pause.
        Assert.Equal([0xAD, 0xAE, 0xAF, 0xB0, 0xB1, 0xB3], vks);
    }

    [Theory]
    [InlineData(PhysicalKeyboardLayout.Ansi)]
    [InlineData(PhysicalKeyboardLayout.Iso)]
    public void Keys_DoNotOverlap_AndStayInsideTheKeyboard(PhysicalKeyboardLayout layout)
    {
        var keys = HuntsmanV2Layout.Keys(layout).Where(k => !k.IsDial).ToList();
        foreach (var key in keys)
        {
            Assert.InRange(key.X, 0, HuntsmanV2Layout.Width - key.Width + 0.001f);
            Assert.InRange(key.Y, 0, HuntsmanV2Layout.Height - key.Height + 0.001f);
        }

        // The ISO Enter is an L: full width on the upper row, 0.25 narrower on the left below.
        var parts = keys.SelectMany(k => k.Kind == KeyCapKind.IsoEnter
            ? new[] { (k.Id, k.X, k.Y, k.Width, H: 1f), (k.Id, X: k.X + 0.25f, Y: k.Y + 1, Width: k.Width - 0.25f, H: 1f) }
            : [(k.Id, k.X, k.Y, k.Width, H: k.Height)]).ToList();
        for (int i = 0; i < parts.Count; i++)
        {
            for (int j = i + 1; j < parts.Count; j++)
            {
                var a = parts[i];
                var b = parts[j];
                bool overlap = a.Id != b.Id &&
                               a.X < b.X + b.Width - 0.001f && b.X < a.X + a.Width - 0.001f &&
                               a.Y < b.Y + b.H - 0.001f && b.Y < a.Y + a.H - 0.001f;
                Assert.False(overlap, $"{a.Id} overlaps {b.Id}");
            }
        }
    }

    [Theory]
    [InlineData(PhysicalKeyboardLayout.Ansi)]
    [InlineData(PhysicalKeyboardLayout.Iso)]
    public void EveryKeyWindowsSees_HasItsOwnScanCode(PhysicalKeyboardLayout layout)
    {
        var keys = HuntsmanV2Layout.Keys(layout).Where(k => k.Bindable).ToList();

        Assert.Equal(keys.Count, keys.Select(k => (k.ScanCode, k.Extended)).Distinct().Count());
        Assert.Equal(keys.Count, keys.Select(k => k.Id).Distinct().Count());
    }

    [Theory]
    [InlineData(0x0D, 0x1C, false, "Enter")]
    [InlineData(0x0D, 0x1C, true, "NumEnter")]
    [InlineData(0x90, 0x45, true, "NumLock")]       // the hook reports NumLock as extended…
    [InlineData(0x13, 0x45, false, "Pause")]        // …and Pause as not
    [InlineData(0x24, 0x47, false, "Num7")]         // number pad 7 with Num Lock off
    [InlineData(0x24, 0x47, true, "Home")]
    [InlineData(0xA1, 0x36, true, "RightShift")]    // unexpected flag: found by virtual key
    [InlineData(0xB3, 0x22, true, "MediaPlayPause")]
    [InlineData(0xAF, 0x30, true, "DialRight")]
    public void Find_MatchesHookEventsToKeys(int vk, int scanCode, bool extended, string expected)
    {
        var key = HuntsmanV2Layout.Find(Ansi, vk, scanCode, extended, k => k.Vk);

        Assert.Equal(expected, key?.Id);
    }

    [Fact]
    public void Find_ReturnsNull_ForKeysTheKeyboardDoesNotHave()
    {
        Assert.Null(HuntsmanV2Layout.Find(Ansi, 0x7C, 0x64, false, k => k.Vk)); // F13
    }

    [Theory]
    [InlineData(@"\\?\hid#vid_1532&pid_026c&mi_03&col01#7&1a2b3c&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}", (ushort)0x026C)]
    [InlineData(@"\\?\HID#VID_1532&PID_0067&MI_00#7&abc&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}", (ushort)0x0067)]
    public void ProductIdFromPath_ReadsTheProductId(string path, ushort expected)
    {
        Assert.Equal(expected, HidDeviceEnumerator.ProductIdFromPath(path, HidDeviceEnumerator.RazerVendorId));
    }

    [Fact]
    public void ProductIdFromPath_IgnoresOtherVendors()
    {
        Assert.Null(HidDeviceEnumerator.ProductIdFromPath(@"\\?\hid#vid_046d&pid_c52b&mi_00#x", HidDeviceEnumerator.RazerVendorId));
    }

    [Fact]
    public void KeyboardLayout_IsSaved()
    {
        var json = ConfigStore.Serialize(new AppConfig { KeyboardLayout = PhysicalKeyboardLayout.Iso });

        Assert.Contains("\"keyboardLayout\": \"iso\"", json);
        Assert.Equal(PhysicalKeyboardLayout.Iso, ConfigStore.Deserialize(json).KeyboardLayout);
        Assert.Equal(PhysicalKeyboardLayout.Ansi, ConfigStore.Deserialize("{}").KeyboardLayout);
    }
}
