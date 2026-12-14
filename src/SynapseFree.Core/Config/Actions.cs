using System.Text.Json.Serialization;

namespace SynapseFree.Core.Config;

[Flags]
public enum ModifierKeys
{
    None = 0,
    Ctrl = 1,
    Shift = 2,
    Alt = 4,
    Win = 8,
}

public enum MouseButton
{
    Left,
    Right,
    Middle,
    Back,
    Forward,
}

/// <summary>What a binding does. Serialized polymorphically with a "type" discriminator.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(KeyComboAction), "key")]
[JsonDerivedType(typeof(TextAction), "text")]
[JsonDerivedType(typeof(MacroAction), "macro")]
[JsonDerivedType(typeof(LaunchAction), "launch")]
[JsonDerivedType(typeof(MouseClickAction), "mouse")]
[JsonDerivedType(typeof(DpiAction), "dpi")]
[JsonDerivedType(typeof(ProfileAction), "profile")]
[JsonDerivedType(typeof(DisabledAction), "disabled")]
public abstract class ActionBase
{
    public abstract string Describe();
    public override string ToString() => Describe();
}

/// <summary>Presses a key (with modifiers) for as long as the trigger is held. Also covers media keys.</summary>
public sealed class KeyComboAction : ActionBase
{
    public int Vk { get; set; }
    public ModifierKeys Modifiers { get; set; }

    public override string Describe() => "Key: " + KeyNames.Chord(Vk, Modifiers);
}

/// <summary>Types a piece of text (Unicode, so any characters work regardless of keyboard layout).</summary>
public sealed class TextAction : ActionBase
{
    public string Text { get; set; } = "";

    public override string Describe() => $"Text: \"{(Text.Length > 30 ? Text[..30] + "…" : Text)}\"";
}

public enum MacroPlayback
{
    /// <summary>Play once per press.</summary>
    Once,
    /// <summary>Play <see cref="MacroAction.RepeatCount"/> times per press.</summary>
    RepeatCount,
    /// <summary>Repeat for as long as the trigger is held.</summary>
    WhileHeld,
    /// <summary>First press starts repeating, second press stops.</summary>
    Toggle,
}

public sealed class MacroAction : ActionBase
{
    public Guid MacroId { get; set; }
    public MacroPlayback Playback { get; set; } = MacroPlayback.Once;
    public int RepeatCount { get; set; } = 1;

    [JsonIgnore]
    public string? MacroName { get; set; }

    public override string Describe() => Playback switch
    {
        MacroPlayback.RepeatCount => $"Macro: {MacroName ?? MacroId.ToString()} ×{RepeatCount}",
        MacroPlayback.WhileHeld => $"Macro: {MacroName ?? MacroId.ToString()} (while held)",
        MacroPlayback.Toggle => $"Macro: {MacroName ?? MacroId.ToString()} (toggle)",
        _ => $"Macro: {MacroName ?? MacroId.ToString()}",
    };
}

public sealed class LaunchAction : ActionBase
{
    public string Path { get; set; } = "";
    public string? Arguments { get; set; }

    public override string Describe() => $"Launch: {System.IO.Path.GetFileName(Path)}";
}

public sealed class MouseClickAction : ActionBase
{
    public MouseButton Button { get; set; }

    public override string Describe() => $"Mouse: {Button} button";
}

public enum DpiOperation
{
    NextStage,
    PreviousStage,
    CycleStage,
    SetStage,
    /// <summary>Use <see cref="DpiAction.Value"/> DPI while held, restore on release.</summary>
    Sniper,
}

public sealed class DpiAction : ActionBase
{
    public DpiOperation Operation { get; set; } = DpiOperation.CycleStage;

    /// <summary>Stage number (1-based) for SetStage, DPI value for Sniper.</summary>
    public int Value { get; set; }

    public override string Describe() => Operation switch
    {
        DpiOperation.SetStage => $"DPI: stage {Value}",
        DpiOperation.Sniper => $"DPI: sniper {Value} while held",
        DpiOperation.NextStage => "DPI: next stage",
        DpiOperation.PreviousStage => "DPI: previous stage",
        _ => "DPI: cycle stages",
    };
}

public enum ProfileOperation
{
    Next,
    Previous,
    Switch,
}

public sealed class ProfileAction : ActionBase
{
    public ProfileOperation Operation { get; set; } = ProfileOperation.Next;
    public string? ProfileName { get; set; }

    public override string Describe() => Operation switch
    {
        ProfileOperation.Switch => $"Profile: {ProfileName}",
        ProfileOperation.Previous => "Profile: previous",
        _ => "Profile: next",
    };
}

public sealed class DisabledAction : ActionBase
{
    public override string Describe() => "Disabled";
}
