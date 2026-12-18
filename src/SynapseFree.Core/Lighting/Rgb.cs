using System.Globalization;

namespace SynapseFree.Core.Lighting;

/// <summary>A colour, stored in the settings as "#RRGGBB".</summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static readonly Rgb RazerGreen = new(0x44, 0xD6, 0x2C);
    public static readonly Rgb Black = new(0, 0, 0);

    /// <summary>Reads "#RRGGBB" (the # is optional); anything else gives <paramref name="fallback"/>.</summary>
    public static Rgb Parse(string? text, Rgb fallback)
    {
        var hex = (text ?? "").Trim().TrimStart('#');
        return hex.Length == 6 && uint.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint value)
            ? new Rgb((byte)(value >> 16), (byte)(value >> 8), (byte)value)
            : fallback;
    }

    public string ToHex() => $"#{R:X2}{G:X2}{B:X2}";
}
