using SynapseFree.Core;
using SynapseFree.Core.Config;

namespace SynapseFree.App.Ui;

/// <summary>State shared by the settings pages: the engine and which profile is being edited.</summary>
internal sealed class SettingsContext(Engine engine)
{
    public Engine Engine { get; } = engine;
    public AppConfig Config => Engine.Config;
    public Profile EditedProfile { get; private set; } = engine.Config.Active;

    public event Action? EditedProfileChanged;
    public event Action? ProfilesChanged;
    public event Action? MacrosChanged;

    public void SelectProfile(Profile profile)
    {
        if (profile == EditedProfile)
            return;
        EditedProfile = profile;
        EditedProfileChanged?.Invoke();
    }

    /// <summary>Pushes edits to the running engine and saves them.</summary>
    public void Commit()
    {
        Engine.ApplyBindings();
        try
        {
            Engine.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Core.Diagnostics.Log.Error("Saving settings failed.", ex);
            MessageBox.Show($"Could not save settings:\n{ex.Message}", "SynapseFree", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    public void RaiseProfilesChanged()
    {
        if (!Config.Profiles.Contains(EditedProfile))
            EditedProfile = Config.Active;
        ProfilesChanged?.Invoke();
        EditedProfileChanged?.Invoke();
    }

    public void RaiseMacrosChanged() => MacrosChanged?.Invoke();
}
