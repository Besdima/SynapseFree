using System.Text.Json.Serialization;
using SynapseFree.Core.Lighting;

namespace SynapseFree.Core.Config;

public enum TriggerSource
{
    /// <summary>Any keyboard key (with modifiers).</summary>
    Keyboard,
    /// <summary>A Naga Trinity button (see <see cref="Config.NagaButton"/>): side buttons 1..12, top buttons 101..105.</summary>
    NagaButton,
}

public enum BindingLayer
{
    Normal,
    Hypershift,
}

/// <summary>Physical key arrangement of a keyboard (only changes how the keyboard is drawn).</summary>
public enum PhysicalKeyboardLayout
{
    /// <summary>US style: wide Enter, long left Shift, backslash above Enter.</summary>
    Ansi,
    /// <summary>UK/European style: tall Enter, short left Shift with an extra key beside it.</summary>
    Iso,
}

public sealed class Trigger
{
    public TriggerSource Source { get; set; }

    /// <summary>Virtual-key code for keyboard triggers; <see cref="Config.NagaButton"/> number for Naga triggers.</summary>
    public int Key { get; set; }

    /// <summary>Required modifiers (keyboard triggers only; Naga triggers ignore modifiers).</summary>
    public ModifierKeys Modifiers { get; set; }

    /// <summary>
    /// For Naga side buttons: the plate this binding is for, or null for any plate. A plate-specific binding wins
    /// over an any-plate one while that plate is attached. Ignored for top buttons and keyboard triggers.
    /// </summary>
    public SidePlateKind? Plate { get; set; }

    [JsonIgnore]
    public bool IsNagaSide => Source == TriggerSource.NagaButton && Config.NagaButton.IsSide(Key);

    public override string ToString() => Source != TriggerSource.NagaButton
        ? KeyNames.Chord(Key, Modifiers)
        : Config.NagaButton.IsSide(Key)
            ? $"Naga side {Key}" + (Plate is null ? "" : $" ({Config.NagaButton.PlateName(Plate)})")
            : "Naga " + Config.NagaButton.Name(Key).ToLowerInvariant();
}

public sealed class Binding
{
    public Trigger Trigger { get; set; } = new();
    public BindingLayer Layer { get; set; } = BindingLayer.Normal;
    public ActionBase Action { get; set; } = new DisabledAction();
    public bool Enabled { get; set; } = true;

    public override string ToString() => $"{(Layer == BindingLayer.Hypershift ? "[Hypershift] " : "")}{Trigger} → {Action}";
}

public sealed class Profile
{
    public string Name { get; set; } = "Default";

    /// <summary>Process names (without .exe) that activate this profile when their window is in the foreground.</summary>
    public List<string> LinkedApps { get; set; } = [];

    public List<int> DpiStages { get; set; } = [800, 1600, 3200];

    /// <summary>Zero-based index into <see cref="DpiStages"/>.</summary>
    public int ActiveDpiStage { get; set; } = 1;

    /// <summary>Polling rate to apply with this profile, or null to leave the mouse as it is.</summary>
    public int? PollingRate { get; set; }

    public List<Binding> Bindings { get; set; } = [];

    public Profile Clone(string newName)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(this, ConfigStore.JsonOptions);
        var copy = System.Text.Json.JsonSerializer.Deserialize<Profile>(json, ConfigStore.JsonOptions)!;
        copy.Name = newName;
        copy.LinkedApps = [];
        return copy;
    }
}

public enum MacroStepKind
{
    KeyDown,
    KeyUp,
    Delay,
    Text,
    MouseDown,
    MouseUp,
}

public sealed class MacroStep
{
    public MacroStepKind Kind { get; set; }
    public int Vk { get; set; }
    public int DelayMs { get; set; }
    public string? Text { get; set; }
    public MouseButton Button { get; set; }

    public static MacroStep Down(int vk) => new() { Kind = MacroStepKind.KeyDown, Vk = vk };
    public static MacroStep Up(int vk) => new() { Kind = MacroStepKind.KeyUp, Vk = vk };
    public static MacroStep Wait(int ms) => new() { Kind = MacroStepKind.Delay, DelayMs = ms };
    public static MacroStep Type(string text) => new() { Kind = MacroStepKind.Text, Text = text };

    public override string ToString() => Kind switch
    {
        MacroStepKind.KeyDown => $"↓ {KeyNames.Name(Vk)}",
        MacroStepKind.KeyUp => $"↑ {KeyNames.Name(Vk)}",
        MacroStepKind.Delay => $"wait {DelayMs} ms",
        MacroStepKind.Text => $"type \"{Text}\"",
        MacroStepKind.MouseDown => $"↓ mouse {Button}",
        MacroStepKind.MouseUp => $"↑ mouse {Button}",
        _ => Kind.ToString(),
    };
}

public sealed class Macro
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "New macro";
    public List<MacroStep> Steps { get; set; } = [];

    public override string ToString() => Name;
}

/// <summary>What was on the Naga's side buttons before this app claimed them, so they can be restored.</summary>
public sealed class NagaHardwareState
{
    public string? Serial { get; set; }
    public bool Claimed { get; set; }

    /// <summary>Button ID (hex, e.g. "40") → original 7-byte function block (hex).</summary>
    public Dictionary<string, string> OriginalFunctions { get; set; } = [];

    /// <summary>
    /// Button IDs whose original function has been carried over into the bindings (or couldn't be). Null in configs
    /// from versions before this existed.
    /// </summary>
    public HashSet<string>? ImportedIds { get; set; }
}

public sealed class AppConfig
{
    public int Version { get; set; } = 1;
    public string ActiveProfile { get; set; } = "Default";

    /// <summary>When true, the foreground app picks the profile (falls back to <see cref="DefaultProfile"/>).</summary>
    public bool AutoSwitchProfiles { get; set; } = true;
    public string DefaultProfile { get; set; } = "Default";

    /// <summary>Virtual key that activates the Hypershift layer while held (0 = none).</summary>
    public int HypershiftKey { get; set; }

    /// <summary>How the keyboard is drawn on the Bindings tab.</summary>
    public PhysicalKeyboardLayout KeyboardLayout { get; set; } = PhysicalKeyboardLayout.Ansi;

    public NagaHardwareState Naga { get; set; } = new();
    public List<Profile> Profiles { get; set; } = [new Profile()];
    public List<Macro> Macros { get; set; } = [];

    /// <summary>
    /// Lighting per device, keyed by product ID in hex ("026C"). Global, not per profile. A device without an entry
    /// is never touched.
    /// </summary>
    public Dictionary<string, LightingSetting> Lighting { get; set; } = [];

    [JsonIgnore]
    public Profile Active => FindProfile(ActiveProfile) ?? Profiles[0];

    public Profile? FindProfile(string? name) =>
        Profiles.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

    public Macro? FindMacro(Guid id) => Macros.FirstOrDefault(m => m.Id == id);

    /// <summary>Keeps a device's lighting within what it accepts (hand-edited or older settings).</summary>
    private static void NormalizeLighting(LightingDevice device, LightingSetting setting)
    {
        if (!device.Supports(setting.Effect))
            setting.Effect = LightingEffect.Static;
        if (!Enum.IsDefined(setting.Colors))
            setting.Colors = LightingColorMode.One;
        setting.Brightness = Math.Clamp(setting.Brightness, 0, 100);
        setting.Speed = Math.Clamp(setting.Speed, 1, 4);
        setting.Direction = Math.Clamp(setting.Direction, 1, 2);
        setting.Color1 = Rgb.Parse(setting.Color1, Rgb.RazerGreen).ToHex();
        setting.Color2 = Rgb.Parse(setting.Color2, Rgb.RazerGreen).ToHex();
    }

    /// <summary>Repairs invariants after loading (at least one profile, valid names and stages).</summary>
    public void Normalize()
    {
        if (Profiles.Count == 0)
            Profiles.Add(new Profile());
        foreach (var profile in Profiles)
        {
            profile.DpiStages = profile.DpiStages.Where(d => d >= 100).Take(5).ToList();
            if (profile.DpiStages.Count == 0)
                profile.DpiStages = [800, 1600, 3200];
            profile.ActiveDpiStage = Math.Clamp(profile.ActiveDpiStage, 0, profile.DpiStages.Count - 1);
        }
        Lighting ??= [];
        foreach (var empty in Lighting.Where(p => p.Value is null).Select(p => p.Key).ToList())
            Lighting.Remove(empty);
        foreach (var (key, setting) in Lighting)
        {
            if (LightingDevices.FindByKey(key) is { } device)
                NormalizeLighting(device, setting);
        }
        if (FindProfile(ActiveProfile) is null)
            ActiveProfile = Profiles[0].Name;
        if (FindProfile(DefaultProfile) is null)
            DefaultProfile = Profiles[0].Name;
    }
}
