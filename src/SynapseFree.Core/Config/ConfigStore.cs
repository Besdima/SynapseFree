using System.Text.Json;
using System.Text.Json.Serialization;

namespace SynapseFree.Core.Config;

/// <summary>Loads and saves <see cref="AppConfig"/> as JSON in %APPDATA%\SynapseFree\config.json.</summary>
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

    /// <param name="path">Config file; defaults to %APPDATA%\SynapseFree\config.json.</param>
    /// <param name="legacyPath">
    /// Settings from an earlier name of the app (%APPDATA%\RazerArm\config.json by default). Copied over once when
    /// <paramref name="path"/> doesn't exist yet; the old file is left in place.
    /// </param>
    public ConfigStore(string? path = null, string? legacyPath = null)
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        FilePath = path ?? Path.Combine(appData, "SynapseFree", "config.json");
        LegacyFilePath = legacyPath ?? (path is null ? Path.Combine(appData, "RazerArm", "config.json") : null);
        MigrateLegacy();
    }

    /// <summary>
    /// The store for this process. With admin rights the settings live in a folder only administrators can change
    /// (see <see cref="Platform.ProtectedConfigFolder"/>), seeded once from the normal per-user settings.
    /// </summary>
    public static ConfigStore ForCurrentProcess()
    {
        if (!Platform.StartupManager.IsProcessElevated())
            return new ConfigStore();
        string? warning;
        try
        {
            warning = Platform.ProtectedConfigFolder.Secure();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.AccessControl.PrivilegeNotHeldException)
        {
            // Shouldn't happen for an administrator; fall back to the per-user settings and say so.
            return new ConfigStore()
            {
                SecurityWarning = $"The protected admin-mode settings folder couldn't be set up ({ex.Message}). The normal per-user settings are used.",
            };
        }
        string userConfig = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SynapseFree", "config.json");
        return new ConfigStore(Path.Combine(Platform.ProtectedConfigFolder.FolderPath, "config.json"), userConfig) { SecurityWarning = warning };
    }

    /// <summary>Set when <see cref="ForCurrentProcess"/> found an untrusted admin-mode settings file.</summary>
    public string? SecurityWarning { get; init; }

    public string FilePath { get; }

    public string? LegacyFilePath { get; }

    public bool Exists => File.Exists(FilePath);

    private void MigrateLegacy()
    {
        if (LegacyFilePath is null || File.Exists(FilePath) || !File.Exists(LegacyFilePath))
            return;
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.Copy(LegacyFilePath, FilePath);
    }

    public AppConfig Load() => Load(out _);

    /// <summary>
    /// Loads the config. A file that can't be parsed is moved aside (config.json.corrupt-…) and defaults are used, so
    /// a damaged file never stops the app from starting; <paramref name="warning"/> then explains what happened.
    /// </summary>
    public AppConfig Load(out string? warning)
    {
        warning = null;
        AppConfig config;
        if (!File.Exists(FilePath))
        {
            config = new AppConfig();
        }
        else
        {
            try
            {
                config = Deserialize(File.ReadAllText(FilePath));
            }
            catch (JsonException ex)
            {
                string aside = $"{FilePath}.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}"; // cwm:ignore AP004 -- local time for a file name the user reads
                File.Move(FilePath, aside, overwrite: true);
                warning = $"Your settings file couldn't be read ({ex.Message}). It was renamed to " +
                          $"{Path.GetFileName(aside)} and default settings are used.";
                config = new AppConfig();
            }
        }
        config.Normalize();
        return config;
    }

    /// <summary>Writes to a temp file and swaps it in, keeping the previous file as config.json.bak.</summary>
    public void Save(AppConfig config)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        string temp = FilePath + ".tmp";
        File.WriteAllText(temp, Serialize(config));
        if (File.Exists(FilePath))
            File.Replace(temp, FilePath, FilePath + ".bak", ignoreMetadataErrors: true);
        else
            File.Move(temp, FilePath);
    }

    public static string Serialize(AppConfig config) => JsonSerializer.Serialize(config, JsonOptions);

    public static AppConfig Deserialize(string json) =>
        JsonSerializer.Deserialize<AppConfig>(json, JsonOptions) ?? new AppConfig();
}
