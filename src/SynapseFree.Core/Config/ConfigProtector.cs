using System.Security.Cryptography;
using System.Text;

namespace SynapseFree.Core.Config;

/// <summary>
/// Encrypts settings with Windows DPAPI for the current Windows account. The data is unreadable to other accounts,
/// on other PCs, and in copies such as backups or OneDrive sync. (Programs running as the same account can still
/// decrypt it; DPAPI doesn't defend against that.) Encrypted data starts with a short marker so plain JSON from older
/// versions or exports can still be recognised and migrated.
/// </summary>
public static class ConfigProtector
{
    private static readonly byte[] Marker = "SynapseFree.Encrypted.v1\n"u8.ToArray();
    private static readonly byte[] Entropy = "SynapseFree settings"u8.ToArray();

    public static byte[] Protect(string json)
    {
        byte[] encrypted = ProtectedData.Protect(Encoding.UTF8.GetBytes(json), Entropy, DataProtectionScope.CurrentUser);
        return [.. Marker, .. encrypted];
    }

    public static bool IsEncrypted(ReadOnlySpan<byte> data) => data.StartsWith(Marker);

    /// <summary>Returns the JSON text; plain (unencrypted) JSON is passed through and reported via <paramref name="wasEncrypted"/>.</summary>
    /// <exception cref="CryptographicException">Encrypted for another Windows account or PC, or damaged.</exception>
    public static string Unprotect(byte[] data, out bool wasEncrypted)
    {
        wasEncrypted = IsEncrypted(data);
        if (wasEncrypted)
        {
            byte[] plain = ProtectedData.Unprotect(data[Marker.Length..], Entropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plain);
        }
        using var reader = new StreamReader(new MemoryStream(data), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }
}
