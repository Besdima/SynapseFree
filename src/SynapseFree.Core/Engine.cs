using SynapseFree.Core.Config;
using SynapseFree.Core.Devices;
using SynapseFree.Core.Diagnostics;
using SynapseFree.Core.Input;
using SynapseFree.Core.Lighting;

namespace SynapseFree.Core;

/// <summary>
/// The running app: config, keyboard hook, router, action executor and mouse. UI-agnostic. Events may be raised
/// on background threads, so UI subscribers must marshal to their own thread.
/// </summary>
public sealed class Engine : IActionHost, IDisposable
{
    private readonly ConfigStore _store;
    private readonly object _gate = new();
    private KeyboardHook? _hook;
    private int? _sniperRestoreDpi;
    private string? _autoProfile;
    private IReadOnlySet<ushort> _presentDevices = new HashSet<ushort>();
    private Timer? _hookFrontTimer;
    private readonly HidLightingSender _lightingSender;
    private bool _remoteDesktopInFront;

    /// <summary>
    /// Remote Desktop clients that grab the keyboard with their own low-level hook while their window is in front
    /// (Windows App / Azure Virtual Desktop client, and the classic Remote Desktop Connection). Process names.
    /// </summary>
    private static readonly string[] KeyboardGrabbingApps = ["msrdc", "mstsc"];

    public Engine(ConfigStore? store = null)
    {
        _store = store ?? ConfigStore.ForCurrentProcess();
        NeedsProtectedImport = _store.IsProtected && !_store.Exists;
        Config = _store.Load(out var loadWarning);
        LoadWarning = loadWarning;
        Injector = new InputInjector();
        Router = new InputRouter(new SinkProxy(this));
        Executor = new ActionExecutor(Injector, this, Router.IsPhysicallyDown);
        Mouse = new MouseService();
        _lightingSender = new HidLightingSender(Mouse);
        Lighting = new LightingService(_lightingSender);
    }

    public AppConfig Config { get; private set; }
    public InputRouter Router { get; }
    public ActionExecutor Executor { get; }
    public InputInjector Injector { get; }
    public MouseService Mouse { get; }
    public LightingService Lighting { get; }
    /// <summary>Where the settings live (a file, or the admin-only registry key in admin mode).</summary>
    public string ConfigPath => _store.Location;

    /// <summary>Running with admin rights: settings come from the admin-only store.</summary>
    public bool UsesProtectedSettings => _store.IsProtected;

    /// <summary>Admin mode started with an empty protected store; offer to import the normal settings.</summary>
    public bool NeedsProtectedImport { get; private set; }

    /// <summary>Replaces all settings (used when importing into the protected store), applies and saves them.</summary>
    public void ReplaceConfig(AppConfig config)
    {
        config.Normalize();
        Log.Info($"Settings imported: {config.Profiles.Count} profiles, {config.Profiles.Sum(p => p.Bindings.Count)} bindings, {config.Macros.Count} macros.");
        lock (_gate)
        {
            Executor.ReleaseAll();
            Config = config;
            NeedsProtectedImport = false;
            ApplyBindings();
        }
        Save();
        SyncNagaState();
        ApplyBindings();
        ApplyDeviceSettings(Config.Active);
        ProfileChanged?.Invoke(Config.Active);
    }

    /// <summary>Set when the settings file was damaged and defaults are in use (show it to the user once).</summary>
    public string? LoadWarning { get; }

    /// <summary>A short message for the user (errors from actions or devices).</summary>
    public event Action<string>? Notification;

    /// <summary>The active profile changed (manual, automatic or by a binding).</summary>
    public event Action<Profile>? ProfileChanged;

    /// <summary>DPI changed through a binding (stage switch or sniper).</summary>
    public event Action<int>? DpiChanged;

    public bool Paused
    {
        get => Router.Paused;
        set
        {
            Router.Paused = value;
            if (value)
                Executor.ReleaseAll();
        }
    }

    /// <summary>Raised when the attached side plate changes (null = unknown). May be raised on a background thread.</summary>
    public event Action<SidePlateKind?>? PlateChanged;

    /// <summary>How many of the Naga's buttons SynapseFree has taken over (read from the mouse).</summary>
    public NagaClaimState NagaState { get; private set; } = NagaClaimState.None;

    /// <summary>Every Naga button (all plates and the top buttons) is taken over.</summary>
    public bool NagaClaimed => NagaState == NagaClaimState.Full;

    /// <summary>At least some Naga buttons send slot keys, so the router must handle them.</summary>
    public bool NagaSlotsActive => Config.Naga.Claimed;

    /// <summary>The attached side plate, or null if unknown (mouse not connected).</summary>
    public SidePlateKind? CurrentPlate => Router.CurrentPlate;

    /// <summary>Whether a Razer device (by product ID) is plugged in. Updated at start and when USB devices change.</summary>
    public bool IsDevicePresent(ushort productId) => Volatile.Read(ref _presentDevices).Contains(productId);

    public void Start()
    {
        bool firstRun = !_store.Exists;
        _hook = new KeyboardHook(Router);
        _hook.Start();
        Log.Info("Keyboard hook installed.");
        RefreshPresentDevices();
        Log.Info($"Settings: {_store.Location} (encrypted), {Config.Profiles.Count} profiles, active \"{Config.ActiveProfile}\".");
        if (Mouse.EnsureConnected() && firstRun)
            SeedFromMouse();
        Log.Info($"Mouse: {Mouse.Description}.");
        SyncNagaState();
        ApplyBindings();
        ApplyDeviceSettings(Config.Active);
        ReapplyLighting(LightingDevices.All.Select(d => d.ProductId));
    }

    public void Save()
    {
        lock (_gate)
            _store.Save(Config);
    }

    /// <summary>Pushes the active profile's bindings to the router. Call after editing bindings or macros.</summary>
    public void ApplyBindings()
    {
        // Snapshot first: this can run on the action thread (profile switch by a binding) while the UI edits the list.
        var bindings = Config.Active.Bindings.ToArray();
        foreach (var binding in bindings)
        {
            if (binding.Action is MacroAction macroAction)
                macroAction.MacroName = Config.FindMacro(macroAction.MacroId)?.Name;
        }
        Router.Configure(bindings, Config.HypershiftKey, Config.Naga.Claimed);
    }

    /// <summary>Applies DPI and polling rate from a profile to the mouse (if connected).</summary>
    public void ApplyDeviceSettings(Profile profile, bool persist = false)
    {
        if (!Mouse.IsConnected && !Mouse.EnsureConnected())
            return;
        int dpi = profile.DpiStages[Math.Clamp(profile.ActiveDpiStage, 0, profile.DpiStages.Count - 1)];
        if (!Mouse.TryRun(m =>
            {
                m.SetDpi(dpi, persist);
                if (profile.PollingRate is int hz && m.Model.PollingRates?.Contains(hz) == true)
                    m.SetPollingRate(hz);
            }, out var error))
        {
            Notify($"Could not apply mouse settings: {error}");
        }
    }

    /// <summary>First run: build the default profile around the DPI the mouse already uses, so nothing changes.</summary>
    private void SeedFromMouse()
    {
        try
        {
            int current = Mouse.Run(m => m.GetDpi().X);
            var profile = Config.Active;
            var stages = new List<int> { 800, 1600, 3200 };
            if (!stages.Contains(current))
                stages.Add(current);
            stages.Sort();
            profile.DpiStages = stages;
            profile.ActiveDpiStage = stages.IndexOf(current);
            Save();
        }
        catch (Exception ex) when (IsDeviceError(ex))
        {
            Notify($"Could not read the mouse's current DPI: {ex.Message}");
        }
    }

    /// <summary>
    /// Re-reads which Naga buttons are taken over (the mouse may have been reprogrammed elsewhere) and which side
    /// plate is attached, and starts listening for plate swaps.
    /// </summary>
    public void SyncNagaState()
    {
        if (!Mouse.IsConnected)
            return;
        try
        {
            var state = Mouse.Run(m => NagaButtonTable.Supports(m) ? NagaButtonTable.ReadClaimState(m) : NagaClaimState.None);
            NagaState = state;
            if (state != NagaClaimState.None)
            {
                // Make sure the stored table is the one the firmware runs (a table written without a commit
                // stays inactive until the mouse is replugged).
                if (!Mouse.TryRun(m => m.CommitButtonFunctions(), out var commitError))
                    Notify($"The Naga didn't accept the button update ({commitError}). Unplug and replug the mouse to apply it.");
            }
            bool active = state != NagaClaimState.None;
            if (active != Config.Naga.Claimed)
            {
                Config.Naga.Claimed = active;
                Save();
            }
        }
        catch (Exception ex) when (IsDeviceError(ex))
        {
            Notify($"Could not read the Naga's buttons: {ex.Message}");
        }
        RefreshPlate();
        EnsurePlateListener();
    }

    private NagaEventListener? _plateListener;

    /// <summary>Errors a device call can raise when the mouse is unplugged or busy.</summary>
    private static bool IsDeviceError(Exception ex) =>
        ex is Protocol.RazerException or System.ComponentModel.Win32Exception or InvalidOperationException;

    /// <summary>Asks the mouse which side plate is attached.</summary>
    public void RefreshPlate()
    {
        try
        {
            byte? code = Mouse.Run(m => NagaButtonTable.Supports(m) ? m.GetSidePlateCode() : (byte?)null);
            SetPlate(code is byte c ? NagaButtonTable.PlateFromCode(c) : null);
        }
        catch (Exception ex) when (IsDeviceError(ex))
        {
            SetPlate(null);
        }
    }

    /// <summary>The mouse announces plate swaps on its event interface; listen so bindings follow instantly.</summary>
    private void EnsurePlateListener()
    {
        if (_plateListener is { IsRunning: true })
            return;
        _plateListener?.Dispose();
        _plateListener = NagaEventListener.TryStart();
        if (_plateListener is not null)
            _plateListener.PlateCodeReported += code => SetPlate(NagaButtonTable.PlateFromCode(code));
    }

    private void SetPlate(SidePlateKind? plate)
    {
        if (Router.CurrentPlate == plate)
            return;
        Router.CurrentPlate = plate;
        Log.Info($"Side plate: {(plate is null ? "unknown" : NagaButton.PlateName(plate))}.");
        PlateChanged?.Invoke(plate);
    }

    /// <summary>
    /// Devices that (re)appeared: new since the last check, plus any reported as arrived that are still here (an unplug
    /// and replug within the device-change debounce leaves the before/after lists identical).
    /// </summary>
    internal static IReadOnlySet<ushort> Appeared(IReadOnlySet<ushort> before, IReadOnlySet<ushort> now, IEnumerable<ushort> arrived)
    {
        var appeared = now.Except(before).ToHashSet();
        appeared.UnionWith(arrived.Where(now.Contains));
        return appeared;
    }

    /// <summary>Updates which Razer devices are plugged in; returns the ones that appeared (see <see cref="Appeared"/>).</summary>
    private IReadOnlySet<ushort> RefreshPresentDevices(IEnumerable<ushort>? arrived = null)
    {
        var now = Hid.HidDeviceEnumerator.PresentProductIds();
        var before = Interlocked.Exchange(ref _presentDevices, now);
        if (!now.SetEquals(before))
            _lightingSender.Forget();
        // The mouse logs its own connection; note the keyboards here.
        foreach (var model in DeviceRegistry.Models.Values.Where(m => m.Kind == RazerDeviceKind.Keyboard))
        {
            bool present = now.Contains(model.ProductId);
            if (present != before.Contains(model.ProductId))
                Log.Info($"{model.Name} {(present ? "connected" : "disconnected")}.");
        }
        return Appeared(before, now, arrived ?? []);
    }

    /// <summary>Called after USB devices change: reconnect and reapply settings.</summary>
    /// <param name="arrived">Razer product IDs Windows reported as arriving since the last call.</param>
    public void OnDevicesChanged(IReadOnlyCollection<ushort>? arrived = null)
    {
        var appeared = RefreshPresentDevices(arrived);
        bool wasConnected = Mouse.IsConnected;
        bool connected = Mouse.Reconnect();
        if (connected != wasConnected)
            Log.Info(connected ? $"Mouse connected: {Mouse.Description}." : "Mouse disconnected.");
        if (connected)
        {
            SyncNagaState();
            ApplyBindings();
            ApplyDeviceSettings(Config.Active);
            if (!wasConnected)
                Notify($"{Mouse.Description} connected.");
        }
        ReapplyLighting(appeared);
    }

    // ---- lighting ----

    /// <summary>A device's saved lighting (a copy), or the default if it has none. Doesn't save anything.</summary>
    public LightingSetting GetLighting(ushort productId)
    {
        lock (_gate)
        {
            return Config.Lighting.TryGetValue(LightingDevices.Key(productId), out var saved)
                ? saved.Clone()
                : new LightingSetting();
        }
    }

    /// <summary>Saves a device's lighting (marked to be sent). Call <see cref="ApplyLighting"/> to send it.</summary>
    public void SetLighting(ushort productId, LightingSetting setting)
    {
        var copy = setting.Clone();
        copy.NeedsApply = true;
        lock (_gate)
            Config.Lighting[LightingDevices.Key(productId)] = copy;
        Save();
    }

    /// <summary>
    /// Sends a device's saved lighting if it's plugged in. Blocks on device I/O, so call it off the UI thread.
    /// Returns null on success, otherwise a message for the user.
    /// </summary>
    public string? ApplyLighting(ushort productId)
    {
        if (LightingDevices.Find(productId) is not { } device)
            return "SynapseFree can't set this device's lighting.";
        string key = LightingDevices.Key(productId);
        LightingSetting saved;
        lock (_gate)
        {
            if (!Config.Lighting.TryGetValue(key, out saved!))
                return null;
        }
        if (!IsDevicePresent(productId))
            return $"{device.Name} isn't connected; its lighting will be set when it's plugged in.";

        var sent = saved.Clone();
        bool ok = Lighting.TryApply(device, sent, out string? error);
        bool changed;
        lock (_gate)
        {
            // Only if the setting wasn't replaced meanwhile (a newer one is still waiting to be sent).
            changed = Config.Lighting.TryGetValue(key, out var current) && ReferenceEquals(current, saved) &&
                      current.NeedsApply != sent.NeedsApply;
            if (changed)
                saved.NeedsApply = sent.NeedsApply;
        }
        if (changed)
            Save();
        if (ok)
            Log.Info($"Lighting: {device.Name} set to {sent.Effect}.");
        else
            Log.Warn($"Lighting: {device.Name} didn't take its lighting: {error}");
        return ok ? null : $"{device.Name}: {error}";
    }

    /// <summary>"Apply to all devices": copies one device's lighting to the others that have that effect and sends it.</summary>
    public IReadOnlyList<string> ApplyLightingToAll(ushort fromProductId)
    {
        if (LightingDevices.Find(fromProductId) is not { } from)
            return [];
        IReadOnlyList<(LightingDevice Device, bool Copied)> copies;
        LightingEffect effect;
        lock (_gate)
        {
            var source = Config.Lighting.TryGetValue(LightingDevices.Key(fromProductId), out var saved) ? saved : new LightingSetting();
            effect = source.Effect;
            copies = LightingService.CopyToAll(from, source, Config.Lighting);
        }
        Save();
        var lines = new List<string>();
        foreach (var (device, copied) in copies)
        {
            lines.Add(copied
                ? ApplyLighting(device.ProductId) ?? $"{device.Name}: done."
                : $"{device.Name}: skipped (it has no {effect.ToString().ToLowerInvariant()} effect).");
        }
        return lines;
    }

    /// <summary>Sends lighting again to those of these devices that need it (see <see cref="LightingService.ShouldReapply"/>).</summary>
    public void ReapplyLighting(IEnumerable<ushort> productIds)
    {
        foreach (ushort productId in productIds)
        {
            if (LightingDevices.Find(productId) is not { } device || !IsDevicePresent(productId))
                continue;
            LightingSetting? saved;
            lock (_gate)
                saved = Config.Lighting.GetValueOrDefault(LightingDevices.Key(productId));
            if (LightingService.ShouldReapply(device, saved))
                ApplyLighting(productId);
        }
    }

    /// <summary>After the PC wakes up: devices that can't keep their lighting may have lost it.</summary>
    public async Task OnResumeAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(3)).ConfigureAwait(false); // let USB devices come back first
        Log.Info("Resumed from sleep: setting lighting again where needed.");
        ReapplyLighting(LightingDevices.All.Select(d => d.ProductId));
    }

    /// <summary>
    /// Takes over every Naga button. What each newly taken-over button did before (a key, media key, mouse button,
    /// DPI step) is added as a binding to every profile that doesn't bind it yet, so nothing changes until the user
    /// rebinds it. Returns the buttons whose function couldn't be carried over (macros stored on the mouse).
    /// </summary>
    public IReadOnlyList<string> ClaimNagaButtons()
    {
        var naga = Config.Naga;
        InitImportedIds(naga); // before Claim adds new backups
        Log.Info("Enabling button remapping.");

        List<string> notImported;
        try
        {
            Mouse.Run(m =>
            {
                if (!NagaButtonTable.Supports(m))
                    throw new InvalidOperationException($"{m.Model.Name} has no remappable buttons.");
                NagaButtonTable.Claim(m, naga);
            });
            NagaState = NagaClaimState.Full;
            Log.Info("Button remapping enabled.");
        }
        catch (Exception ex)
        {
            Log.Error("Enabling button remapping failed.", ex);
            throw;
        }
        finally
        {
            // Even after a partial failure: carry over every backed-up button not carried over yet (this also covers
            // buttons changed by an earlier, interrupted attempt), and save so no backup is lost.
            var pending = PendingImports(naga);
            notImported = ImportOriginalFunctions(Config, pending);
            if (pending.Count > 0)
                Log.Info($"Carried over {pending.Count - notImported.Count} button functions; not possible for: {(notImported.Count == 0 ? "none" : string.Join(", ", notImported))}.");
            foreach (var (button, _) in pending)
                InitImportedIds(naga).Add(button.Id.ToString("X2"));
            Save();
            ApplyBindings();
        }
        return notImported;
    }

    /// <summary>
    /// Configs from older versions: their 12- and 7-button plates were taken over without carrying anything over, and
    /// the user has bound those buttons since, so they count as carried over. Must run before a claim adds backups.
    /// </summary>
    internal static HashSet<string> InitImportedIds(NagaHardwareState naga) =>
        naga.ImportedIds ??= naga.OriginalFunctions.Keys
            .Where(id => NagaButtonTable.All.Any(b => b.Id.ToString("X2") == id && b.Plate is SidePlateKind.Twelve or SidePlateKind.Seven))
            .ToHashSet();

    /// <summary>Backed-up buttons whose original function hasn't been carried over into the bindings yet.</summary>
    internal static List<(HardwareButton Button, Protocol.ButtonFunction Original)> PendingImports(NagaHardwareState naga)
    {
        var imported = InitImportedIds(naga);
        return NagaButtonTable.All
            .Where(b => naga.OriginalFunctions.ContainsKey(b.Id.ToString("X2")) && !imported.Contains(b.Id.ToString("X2")))
            .Select(b => (b, Protocol.ButtonFunction.FromHex(naga.OriginalFunctions[b.Id.ToString("X2")])))
            .ToList();
    }

    internal static List<string> ImportOriginalFunctions(AppConfig config, List<(HardwareButton Button, Protocol.ButtonFunction Original)> changed)
    {
        var notImported = new List<string>();
        foreach (var (button, original) in changed)
        {
            string name = button.Plate is null ? NagaButton.Name(button.Key) : $"{NagaButton.PlateName(button.Plate)} button {button.Key}";
            var action = FunctionImporter.ToAction(original);
            if (action is null)
            {
                if (FunctionImporter.IsOnMouseMacro(original))
                    notImported.Add(name);
                continue;
            }
            foreach (var profile in config.Profiles)
            {
                // Side buttons get a binding for their own plate even if an any-plate binding exists: the plate-specific
                // one wins, so the button keeps doing exactly what it did. Only an existing binding for the same plate
                // (or, for top buttons, any binding) is left alone.
                bool alreadyBound = profile.Bindings.Any(b =>
                    b.Layer == BindingLayer.Normal && b.Trigger.Source == TriggerSource.NagaButton && b.Trigger.Key == button.Key &&
                    (button.Plate is null || b.Trigger.Plate == button.Plate));
                if (alreadyBound)
                    continue;
                profile.Bindings.Add(new Binding
                {
                    Trigger = new Trigger { Source = TriggerSource.NagaButton, Key = button.Key, Plate = button.Plate },
                    Action = action,
                });
            }
        }
        return notImported;
    }

    public void RestoreNagaButtons()
    {
        try
        {
            // ImportedIds is kept: the carried-over bindings stay in the profiles, so enabling again must not add
            // them a second time over bindings the user may have edited since.
            Mouse.Run(m => NagaButtonTable.Restore(m, Config.Naga));
            NagaState = NagaClaimState.None;
            Log.Info("Original buttons restored.");
        }
        catch (Exception ex)
        {
            Log.Error("Restoring the original buttons failed.", ex);
            throw;
        }
        finally
        {
            Save();
            ApplyBindings();
        }
    }

    public void SwitchProfile(string name, bool manual = true)
    {
        Profile? profile;
        lock (_gate)
        {
            profile = Config.FindProfile(name);
            if (profile is null || profile == Config.Active)
                return;
            Executor.ReleaseAll();
            Config.ActiveProfile = profile.Name;
            if (manual)
                _autoProfile = null;
            ApplyBindings();
        }
        Log.Info($"Profile switched to \"{profile.Name}\" ({(manual ? "manually" : "automatically")}).");
        ApplyDeviceSettings(profile);
        ProfileChanged?.Invoke(profile);
    }

    /// <summary>Writes the current settings as plain JSON for troubleshooting (see <see cref="ConfigStore.ExportUnencrypted"/>).</summary>
    public void ExportSettingsUnencrypted(string path)
    {
        ConfigStore.ExportUnencrypted(Config, path);
        Log.Info("Settings exported unencrypted (at the user's request).");
    }

    /// <summary>Foreground app changed: switch to the profile linked to it, or back to the default profile.</summary>
    public void OnForegroundApp(string processName)
    {
        KeepHookInFront(IsKeyboardGrabbingApp(processName));
        if (!Config.AutoSwitchProfiles || string.IsNullOrEmpty(processName))
            return;
        var linked = Config.Profiles.FirstOrDefault(p =>
            p.LinkedApps.Any(a => string.Equals(Path.GetFileNameWithoutExtension(a), processName, StringComparison.OrdinalIgnoreCase)));

        if (linked is not null)
        {
            _autoProfile = linked.Name;
            SwitchProfile(linked.Name, manual: false);
        }
        else if (_autoProfile is not null)
        {
            // Leaving an app that auto-selected a profile: go back to the default.
            _autoProfile = null;
            SwitchProfile(Config.DefaultProfile, manual: false);
        }
    }

    /// <summary>True for apps that put their own keyboard hook in front of SynapseFree's (see <see cref="KeyboardHook"/>).</summary>
    public static bool IsKeyboardGrabbingApp(string? processName) =>
        processName is not null && KeyboardGrabbingApps.Contains(processName, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// While a Remote Desktop window is in front, its client hooks the keyboard and would forward the Naga's keys to
    /// the remote PC untouched (where they do nothing) before SynapseFree sees them. Keep moving our hook back in
    /// front: right away, and every second in case the client hooks in again (it does when it gets the focus).
    /// </summary>
    private void KeepHookInFront(bool remoteDesktop)
    {
        if (remoteDesktop == _remoteDesktopInFront || _hook is null)
            return;
        _remoteDesktopInFront = remoteDesktop;
        if (remoteDesktop)
        {
            Log.Info("Remote Desktop is in front: keeping SynapseFree's keyboard hook ahead of it so bindings work in the session.");
            _hook.MoveToFront();
            _hookFrontTimer ??= new Timer(_ => _hook?.MoveToFront());
            _hookFrontTimer.Change(TimeSpan.FromMilliseconds(250), TimeSpan.FromSeconds(1));
        }
        else
        {
            _hookFrontTimer?.Change(Timeout.Infinite, Timeout.Infinite);
        }
    }

    // ---- IActionHost ----

    Macro? IActionHost.FindMacro(Guid id) => Config.FindMacro(id);

    void IActionHost.RunProfileAction(ProfileAction action)
    {
        var profiles = Config.Profiles;
        int index = profiles.IndexOf(Config.Active);
        string? target = action.Operation switch
        {
            ProfileOperation.Next => profiles[(index + 1) % profiles.Count].Name,
            ProfileOperation.Previous => profiles[(index - 1 + profiles.Count) % profiles.Count].Name,
            _ => action.ProfileName,
        };
        if (target is not null)
            SwitchProfile(target);
    }

    void IActionHost.RunDpiAction(DpiAction action, bool pressed)
    {
        var profile = Config.Active;
        var stages = profile.DpiStages;
        int dpi;
        switch (action.Operation)
        {
            case DpiOperation.Sniper when pressed:
                _sniperRestoreDpi = stages[profile.ActiveDpiStage];
                dpi = action.Value;
                break;
            case DpiOperation.Sniper:
                dpi = _sniperRestoreDpi ?? stages[profile.ActiveDpiStage];
                _sniperRestoreDpi = null;
                break;
            case DpiOperation.NextStage:
                profile.ActiveDpiStage = Math.Min(profile.ActiveDpiStage + 1, stages.Count - 1);
                dpi = stages[profile.ActiveDpiStage];
                break;
            case DpiOperation.PreviousStage:
                profile.ActiveDpiStage = Math.Max(profile.ActiveDpiStage - 1, 0);
                dpi = stages[profile.ActiveDpiStage];
                break;
            case DpiOperation.SetStage:
                profile.ActiveDpiStage = Math.Clamp(action.Value - 1, 0, stages.Count - 1);
                dpi = stages[profile.ActiveDpiStage];
                break;
            default: // CycleStage
                profile.ActiveDpiStage = (profile.ActiveDpiStage + 1) % stages.Count;
                dpi = stages[profile.ActiveDpiStage];
                break;
        }

        if (Mouse.TryRun(m => m.SetDpi(dpi), out var error))
            DpiChanged?.Invoke(dpi);
        else
            Notify($"Could not set DPI: {error}");
    }

    void IActionHost.ReportError(string message) => Notify(message);

    private void Notify(string message)
    {
        Log.Warn(message);
        Notification?.Invoke(message);
    }

    public void Dispose()
    {
        _hookFrontTimer?.Dispose();
        _plateListener?.Dispose();
        _hook?.Dispose();
        Executor.Dispose();
        Mouse.Dispose();
    }

    /// <summary>Breaks the construction cycle between router and executor.</summary>
    private sealed class SinkProxy(Engine engine) : IBindingSink
    {
        public void Press(Binding binding, ModifierKeys heldModifiers) => engine.Executor.Press(binding, heldModifiers);
        public void Repeat(Binding binding) => engine.Executor.Repeat(binding);
        public void Release(Binding binding) => engine.Executor.Release(binding);
    }
}
