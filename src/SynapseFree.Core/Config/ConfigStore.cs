using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace SynapseFree.Core.Config;

/// <summary>
/// Loads and saves <see cref="AppConfig"/> as JSON. Normally in %APPDATA%\SynapseFree\config.json; with admin
/// rights in a registry key only administrators can access (see <see cref="ForCurrentProcess"/>).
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

    /// <param name="path">Config file; defaults to %APPDATA%\SynapseFree\config.json.</param>
    /// <param name="legacyPath">
    /// Settings from an earlier name of the app (%APPDATA%\RazerArm\config.json by default). Copied over once when
    /// <paramref name="path"/> doesn't exist yet; the old file is left in place.
    /// </param>
    public ConfigStore(string? path = null, string? legacyPath = null)
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var file = new FileBackend(path ?? Path.Combine(appData, "SynapseFree", "config.json"));
        file.MigrateFrom(legacyPath ?? (path is null ? Path.Combine(appData, "RazerArm", "config.json") : null));
        _backend = file;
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
    /// The per-user settings opened read-only, for an elevated process importing them: no migration copies, corrupt
    /// data isn't moved, and the file is read with <see cref="Platform.SafeFileReader"/> so links in the user's profile
    /// can't redirect the read.
    /// </summary>
    public static ConfigStore ForUserReadOnly() => new(new FileBackend(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SynapseFree", "config.json"), readOnly: true));

    /// <summary>True for the admin-only store used with admin rights.</summary>
    public bool IsProtected => _backend is ProtectedRegistryBackend;

    /// <summary>Where the settings live, for display.</summary>
    public string Location => _backend.Location;

    /// <summary>The settings file (per-user store only).</summary>
    public string FilePath => (_backend as FileBackend)?.Path ?? throw new InvalidOperationException("Not a file store.");

    public bool Exists => _backend.Exists;

    public AppConfig Load() => Load(out _);

    /// <summary>
    /// Loads the config. Data that can't be parsed is moved aside and defaults are used, so damaged settings never
    /// stop the app from starting; <paramref name="warning"/> then explains what happened.
    /// </summary>
    public AppConfig Load(out string? warning)
    {
        warning = null;
        AppConfig config;
        if (!_backend.Exists)
        {
            config = new AppConfig();
        }
        else
        {
            try
            {
                config = Deserialize(_backend.Read());
            }
            catch (JsonException ex) when (_backend.IsReadOnly)
            {
                warning = $"Your settings couldn't be read ({ex.Message}).";
                config = new AppConfig();
            }
            catch (JsonException ex)
            {
                string aside = _backend.SetAside($"corrupt-{DateTime.Now:yyyyMMdd-HHmmss}"); // cwm:ignore AP004 -- local time in a name the user reads
                warning = $"Your settings couldn't be read ({ex.Message}). They were renamed to {aside} and default settings are used.";
                config = new AppConfig();
            }
        }
        config.Normalize();
        return config;
    }

    public void Save(AppConfig config) => _backend.Write(Serialize(config));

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
        string Read();
        void Write(string json);
        /// <summary>Moves the current data aside under a name with <paramref name="suffix"/>; returns that name.</summary>
        string SetAside(string suffix);
    }

    private sealed class FileBackend(string path, bool readOnly = false) : IBackend
    {
        public string Path { get; } = path;
        public string Location => Path;
        public bool IsReadOnly => readOnly;
        public bool Exists => File.Exists(Path);
        public string Read() => readOnly ? Platform.SafeFileReader.ReadAllText(Path) : File.ReadAllText(Path);

        /// <summary>Writes to a temp file and swaps it in, keeping the previous file as config.json.bak.</summary>
        public void Write(string json)
        {
            if (readOnly)
                throw new InvalidOperationException("This settings store is read-only.");
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            string temp = Path + ".tmp";
            File.WriteAllText(temp, json);
            if (File.Exists(Path))
                File.Replace(temp, Path, Path + ".bak", ignoreMetadataErrors: true);
            else
                File.Move(temp, Path);
        }

        public string SetAside(string suffix)
        {
            string aside = $"{Path}.{suffix}";
            File.Move(Path, aside, overwrite: true);
            return System.IO.Path.GetFileName(aside);
        }

        public void MigrateFrom(string? legacyPath)
        {
            if (legacyPath is null || File.Exists(Path) || !File.Exists(legacyPath))
                return;
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            File.Copy(legacyPath, Path);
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
                return key?.GetValue(ValueName) is string;
            }
        }

        public string Read()
        {
            using var key = Open(writable: false);
            return key?.GetValue(ValueName) as string ?? throw new InvalidOperationException("No protected settings.");
        }

        public void Write(string json)
        {
            using var key = CreateOrSecure();
            if (key.GetValue(ValueName) is string previous)
                key.SetValue(ValueName + ".bak", previous, RegistryValueKind.String);
            key.SetValue(ValueName, json, RegistryValueKind.String);
        }

        public string SetAside(string suffix)
        {
            using var key = CreateOrSecure();
            string name = $"{ValueName}.{suffix}";
            key.SetValue(name, key.GetValue(ValueName) as string ?? "", RegistryValueKind.String);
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
