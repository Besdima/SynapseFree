using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace SynapseFree.Core.Config;

/// <summary>
/// Loads and saves <see cref="AppConfig"/>, encrypted with <see cref="ConfigProtector"/> (DPAPI, current Windows
/// account). Normally in %APPDATA%\SynapseFree\config.dat; with admin rights in a registry key only administrators can
/// access (see <see cref="ForCurrentProcess"/>). Plain JSON from older versions is read once and re-saved encrypted.
/// </summary>
public sealed class ConfigStore
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    private readonly IBackend _backend;

    /// <param name="path">Encrypted settings file; defaults to %APPDATA%\SynapseFree\config.dat.</param>
    /// <param name="legacyPath">
    /// Plain settings from an older version, read when <paramref name="path"/> doesn't exist yet and left in place.
    /// By default: SynapseFree's own old config.json (deleted once encrypted) and %APPDATA%\RazerArm\config.json.
    /// </param>
    public ConfigStore(string? path = null, string? legacyPath = null)
    {
        _backend = path is null
            ? DefaultBackend(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData))
            : new FileBackend(path, legacyPath is null ? [] : [new LegacyFile(legacyPath, DeleteOnceEncrypted: false)]);
    }

    /// <summary>The default per-user layout below another app-data folder (for tests).</summary>
    internal static ConfigStore ForAppData(string appData) => new(DefaultBackend(appData));

    private static FileBackend DefaultBackend(string appData)
    {
        string folder = Path.Combine(appData, "SynapseFree");
        return new FileBackend(Path.Combine(folder, "config.dat"),
        [
            new LegacyFile(Path.Combine(folder, "config.json"), DeleteOnceEncrypted: true),
            new LegacyFile(Path.Combine(appData, "RazerArm", "config.json"), DeleteOnceEncrypted: false),
        ]);
    }

    private ConfigStore(IBackend backend) => _backend = backend;

    /// <summary>
    /// The store for this process. Without admin rights: the per-user file. With admin rights (where SynapseFree types
    /// into admin windows): a registry key under HKLM\SOFTWARE that only administrators and SYSTEM can open. Ordinary
    /// users can't create keys there, so it can't be pre-created or redirected by a program without admin rights, and
    /// nothing is copied into it automatically; the user imports their normal settings explicitly.
    /// </summary>
    public static ConfigStore ForCurrentProcess() =>
        Platform.StartupManager.IsProcessElevated() ? new ConfigStore(new ProtectedRegistryBackend()) : new ConfigStore();

    /// <summary>The per-user settings (what a non-elevated instance uses).</summary>
    public static ConfigStore ForUser() => new();

    /// <summary>
    /// The per-user settings opened read-only, for an elevated process importing them: nothing is migrated, written or
    /// moved, and files are read with <see cref="Platform.SafeFileReader"/> so links in the user's profile can't
    /// redirect the read.
    /// </summary>
    public static ConfigStore ForUserReadOnly()
    {
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SynapseFree");
        return new ConfigStore(new FileBackend(Path.Combine(folder, "config.dat"),
            [new LegacyFile(Path.Combine(folder, "config.json"), DeleteOnceEncrypted: false)], readOnly: true));
    }

    /// <summary>True for the admin-only store used with admin rights.</summary>
    public bool IsProtected => _backend is ProtectedRegistryBackend;

    /// <summary>Where the settings live, for display.</summary>
    public string Location => _backend.Location;

    /// <summary>The settings file (per-user store only).</summary>
    public string FilePath => (_backend as FileBackend)?.Path ?? throw new InvalidOperationException("Not a file store.");

    public bool Exists => _backend.Exists;

    public AppConfig Load() => Load(out _);

    /// <summary>
    /// Loads the config. Data that can't be decrypted or parsed is moved aside and defaults are used, so damaged
    /// settings never stop the app from starting; <paramref name="warning"/> then explains what happened. Plain JSON
    /// (older versions) is re-saved encrypted straight away.
    /// </summary>
    public AppConfig Load(out string? warning)
    {
        warning = null;
        if (!_backend.Exists)
        {
            var fresh = new AppConfig();
            fresh.Normalize();
            return fresh;
        }

        AppConfig config;
        try
        {
            string json = ConfigProtector.Unprotect(_backend.Read(), out bool wasEncrypted);
            config = Deserialize(json);
            config.Normalize();
            if (!_backend.IsReadOnly && (!wasEncrypted || _backend.ReadFromLegacy))
                Save(config); // encrypt settings that were stored in plain text
            return config;
        }
        catch (Exception ex) when (ex is JsonException or CryptographicException)
        {
            string reason = ex is CryptographicException
                ? "they were encrypted by another Windows account or PC, or are damaged"
                : ex.Message;
            if (_backend.IsReadOnly)
            {
                warning = $"Your settings couldn't be read ({reason}).";
            }
            else
            {
                string aside = _backend.SetAside($"unreadable-{DateTime.Now:yyyyMMdd-HHmmss}"); // cwm:ignore AP004 -- local time in a name the user reads
                warning = $"Your settings couldn't be read ({reason}). They were renamed to {aside} and default settings are used.";
            }
            config = new AppConfig();
        }
        config.Normalize();
        return config;
    }

    /// <summary>Saves the settings encrypted.</summary>
    public void Save(AppConfig config) => _backend.Write(ConfigProtector.Protect(Serialize(config)));

    /// <summary>
    /// Writes the settings as plain, readable JSON (for troubleshooting or moving to another PC). The file is not
    /// encrypted and contains everything, including text that bindings and macros type.
    /// </summary>
    public static void ExportUnencrypted(AppConfig config, string path)
    {
        string json = Serialize(config);
        // Written without admin rights even in admin mode, so a link at the chosen path can only lead somewhere the user
        // could write anyway; and a link that is already there is refused.
        Platform.ReducedRights.Run(() =>
        {
            if (File.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                throw new IOException($"{path} is a link; choose another file name.");
            File.WriteAllText(path, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        });
    }

    public static string Serialize(AppConfig config) => JsonSerializer.Serialize(config, JsonOptions);

    public static AppConfig Deserialize(string json) =>
        JsonSerializer.Deserialize<AppConfig>(json, JsonOptions) ?? new AppConfig();

    /// <summary>
    /// Everything that will be able to act on admin windows once imported into the protected store: every binding
    /// (programs it starts, text it types in full, keys it presses) and every macro's steps. Control characters are
    /// shown as visible symbols so nothing can be hidden or made to look like a different line.
    /// </summary>
    public static string DescribeForImport(AppConfig config)
    {
        var bindings = config.Profiles.SelectMany(p => p.Bindings.Select(b => (Profile: p.Name, Binding: b))).ToList();
        var text = new StringBuilder();
        text.AppendLine($"Profiles: {string.Join(", ", config.Profiles.Select(p => Visible(p.Name)))}");
        text.AppendLine($"Bindings: {bindings.Count}    Macros: {config.Macros.Count}");

        void Section(string title, IEnumerable<string> lines)
        {
            var list = lines.ToList();
            text.AppendLine();
            text.AppendLine($"{title}: {(list.Count == 0 ? "none" : "")}");
            foreach (var line in list)
                text.AppendLine("  • " + line);
        }

        string Where((string Profile, Binding Binding) b) => $"[{Visible(b.Profile)}] {Visible(b.Binding.Trigger.ToString())}";

        Section("Bindings that START PROGRAMS (check you recognise every one)", bindings
            .Where(b => b.Binding.Action is LaunchAction)
            .Select(b => $"{Where(b)}: {Visible(((LaunchAction)b.Binding.Action).Path)} {Visible(((LaunchAction)b.Binding.Action).Arguments)}".TrimEnd()));
        Section("Bindings that TYPE TEXT", bindings
            .Where(b => b.Binding.Action is TextAction)
            .Select(b => $"{Where(b)}: \"{Visible(((TextAction)b.Binding.Action).Text)}\""));
        Section("Bindings that run MACROS (steps below)", bindings
            .Where(b => b.Binding.Action is MacroAction)
            .Select(b => $"{Where(b)}: {Visible(config.FindMacro(((MacroAction)b.Binding.Action).MacroId)?.Name ?? "(missing macro)")}"));
        Section("Other bindings (keys, mouse buttons, DPI, profiles)", bindings
            .Where(b => b.Binding.Action is not (LaunchAction or TextAction or MacroAction))
            .Select(b => $"{Where(b)}: {Visible(b.Binding.Action.Describe())}"));
        Section("Macros", config.Macros.Select(m =>
            $"{Visible(m.Name)}: {(m.Steps.Count == 0 ? "(empty)" : string.Join(", ", m.Steps.Select(s => Visible(s.ToString()))))}"));
        return text.ToString();
    }

    /// <summary>Replaces control characters with visible symbols (⏎ for a line break, → for a tab, · otherwise).</summary>
    internal static string Visible(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return "";
        // Same line-break handling as InputInjector.TypeText: \r\n and a lone \r both press Enter, so both show as ⏎.
        value = value.Replace("\r\n", "\n").Replace('\r', '\n');
        var result = new StringBuilder(value.Length);
        foreach (char c in value)
        {
            result.Append(c switch
            {
                '\n' => '⏎',
                '\t' => '→',
                _ when char.IsControl(c) || char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.Format
                    or System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator => '·',
                _ => c,
            });
        }
        return result.ToString();
    }


    private interface IBackend
    {
        string Location { get; }
        bool IsReadOnly => false;
        bool Exists { get; }
        /// <summary>True if the last <see cref="Read"/> came from an older location (to be re-saved here).</summary>
        bool ReadFromLegacy => false;
        byte[] Read();
        void Write(byte[] data);
        /// <summary>Moves the data last read aside under a name with <paramref name="suffix"/>; returns that name.</summary>
        string SetAside(string suffix);
    }

    private sealed record LegacyFile(string Path, bool DeleteOnceEncrypted);

    private sealed class FileBackend(string path, IReadOnlyList<LegacyFile> legacy, bool readOnly = false) : IBackend
    {
        private string? _readFrom;

        public string Path { get; } = path;
        public string Location => Path;
        public bool IsReadOnly => readOnly;
        public bool Exists => File.Exists(Path) || legacy.Any(l => File.Exists(l.Path));
        public bool ReadFromLegacy => _readFrom is not null && _readFrom != Path;

        public byte[] Read()
        {
            _readFrom = File.Exists(Path) ? Path : legacy.First(l => File.Exists(l.Path)).Path;
            string source = _readFrom;
            // The read-only store is used by admin mode to read the user's file: read it without admin rights as well.
            return readOnly ? Platform.ReducedRights.Run(() => Platform.SafeFileReader.ReadAllBytes(source)) : File.ReadAllBytes(source);
        }

        /// <summary>Writes to a temp file and swaps it in, keeping the previous file as .bak.</summary>
        public void Write(byte[] data)
        {
            if (readOnly)
                throw new InvalidOperationException("This settings store is read-only.");
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            string temp = Path + ".tmp";
            File.WriteAllBytes(temp, data);
            if (File.Exists(Path))
                File.Replace(temp, Path, Path + ".bak", ignoreMetadataErrors: true);
            else
                File.Move(temp, Path);
            _readFrom = Path;

            // The encrypted file is now authoritative: remove plain-text copies an older version left behind.
            foreach (var old in legacy.Where(l => l.DeleteOnceEncrypted))
            {
                foreach (string file in new[] { old.Path, old.Path + ".bak", old.Path + ".tmp" })
                    File.Delete(file);
            }
        }

        public string SetAside(string suffix)
        {
            string source = _readFrom ?? Path;
            string aside = $"{source}.{suffix}";
            File.Move(source, aside, overwrite: true);
            return System.IO.Path.GetFileName(aside);
        }
    }

    /// <summary>HKLM\SOFTWARE\SynapseFree, readable and writable by Administrators and SYSTEM only.</summary>
    private sealed class ProtectedRegistryBackend : IBackend
    {
        private const string KeyPath = @"SOFTWARE\SynapseFree";
        private const string ValueName = "Config";

        public string Location => @"HKEY_LOCAL_MACHINE\SOFTWARE\SynapseFree (administrators only)";

        public bool Exists
        {
            get
            {
                using var key = Open(writable: false);
                return key?.GetValue(ValueName) is byte[] or string;
            }
        }

        /// <summary>Encrypted data is stored as binary; plain JSON from version 0.1/0.2 as a string.</summary>
        public byte[] Read()
        {
            using var key = Open(writable: false);
            return key?.GetValue(ValueName) switch
            {
                byte[] data => data,
                string json => Encoding.UTF8.GetBytes(json),
                _ => throw new InvalidOperationException("No protected settings."),
            };
        }

        public void Write(byte[] data)
        {
            using var key = CreateOrSecure();
            if (key.GetValue(ValueName) is { } previous)
                key.SetValue(ValueName + ".bak", previous, key.GetValueKind(ValueName));
            key.SetValue(ValueName, data, RegistryValueKind.Binary);
        }

        public string SetAside(string suffix)
        {
            using var key = CreateOrSecure();
            string name = $"{ValueName}.{suffix}";
            if (key.GetValue(ValueName) is { } current)
                key.SetValue(name, current, key.GetValueKind(ValueName));
            key.DeleteValue(ValueName, throwOnMissingValue: false);
            return $@"HKLM\{KeyPath}\{name}";
        }

        private static RegistryKey BaseKey() => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);

        private static RegistryKey? Open(bool writable)
        {
            using var hklm = BaseKey();
            return hklm.OpenSubKey(KeyPath, writable);
        }

        /// <summary>Creates the key with an admin-only ACL, or re-applies that ACL to the existing key.</summary>
        private static RegistryKey CreateOrSecure()
        {
            var security = new RegistrySecurity();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            foreach (var sid in new[] { WellKnownSidType.BuiltinAdministratorsSid, WellKnownSidType.LocalSystemSid })
            {
                security.AddAccessRule(new RegistryAccessRule(new SecurityIdentifier(sid, null), RegistryRights.FullControl,
                    InheritanceFlags.ContainerInherit, PropagationFlags.None, AccessControlType.Allow));
            }
            using var hklm = BaseKey();
            var key = hklm.CreateSubKey(KeyPath, RegistryKeyPermissionCheck.ReadWriteSubTree, security);
            key.SetAccessControl(security);
            return key;
        }
    }
}
