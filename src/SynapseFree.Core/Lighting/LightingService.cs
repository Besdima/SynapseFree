using System.ComponentModel;
using SynapseFree.Core.Protocol;

namespace SynapseFree.Core.Lighting;

/// <summary>Applies lighting settings to devices and holds the rules for when to send them again.</summary>
public sealed class LightingService(ILightingSender sender)
{
    /// <summary>
    /// Sends a setting to a device. Clears <see cref="LightingSetting.NeedsApply"/> on success and sets it on failure,
    /// so a device that wasn't reachable gets the setting when it appears.
    /// </summary>
    public bool TryApply(LightingDevice device, LightingSetting setting, out string? error)
    {
        try
        {
            sender.Send(device, LightingCommands.Build(device, setting));
            setting.NeedsApply = false;
            error = null;
            return true;
        }
        catch (Exception ex) when (IsDeviceError(ex))
        {
            setting.NeedsApply = true;
            error = ex.Message;
            return false;
        }
    }

    /// <summary>The device's brightness in percent, or null if it can't report it or didn't answer.</summary>
    public int? TryReadBrightness(LightingDevice device)
    {
        if (!device.CanReadBrightness)
            return null;
        try
        {
            return LightingCommands.ParseBrightness(sender.Query(device, LightingCommands.GetBrightness(device)));
        }
        catch (Exception ex) when (IsDeviceError(ex))
        {
            return null;
        }
    }

    /// <summary>
    /// Whether to send a device's saved lighting again (at startup, when it appears, after sleep): never for a device
    /// the user hasn't set up; always for one that can't keep its lighting; otherwise only if a change is pending.
    /// </summary>
    public static bool ShouldReapply(LightingDevice device, LightingSetting? setting) =>
        setting is not null && (!device.KeepsLighting || setting.NeedsApply);

    /// <summary>
    /// "Apply to all devices": copies a setting to every other device that has the same effect (marked to be sent);
    /// devices without that effect keep theirs.
    /// </summary>
    public static IReadOnlyList<(LightingDevice Device, bool Copied)> CopyToAll(
        LightingDevice from, LightingSetting source, IDictionary<string, LightingSetting> settings)
    {
        var result = new List<(LightingDevice, bool)>();
        foreach (var device in LightingDevices.All.Where(d => d.ProductId != from.ProductId))
        {
            bool copied = device.Supports(source.Effect);
            if (copied)
            {
                var copy = source.Clone();
                copy.NeedsApply = true;
                settings[LightingDevices.Key(device.ProductId)] = copy;
            }
            result.Add((device, copied));
        }
        return result;
    }

    /// <summary>Failures that mean "the device didn't take it" rather than a bug.</summary>
    internal static bool IsDeviceError(Exception ex) =>
        ex is RazerException or IOException or Win32Exception or UnauthorizedAccessException;
}
