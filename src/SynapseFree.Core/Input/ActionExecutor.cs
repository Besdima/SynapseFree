using System.Collections.Concurrent;
using System.Diagnostics;
using SynapseFree.Core.Config;

namespace SynapseFree.Core.Input;

/// <summary>Services the executor needs from the application (devices, profiles, macro lookup).</summary>
public interface IActionHost
{
    Macro? FindMacro(Guid id);
    void RunDpiAction(DpiAction action, bool pressed);
    void RunProfileAction(ProfileAction action);
    void ReportError(string message);
}

/// <summary>
/// Turns binding activations into output. Hook callbacks only enqueue; a dedicated worker thread does the work,
/// and macros play on their own tasks so a long macro never blocks other bindings.
/// </summary>
public sealed class ActionExecutor : IBindingSink, IDisposable
{
    /// <summary>VK 0xE8 is unassigned. Tapping it while Win/Alt is held stops the Start menu / menu bar from opening.</summary>
    internal const int MenuMaskVk = 0xE8;

    private static readonly int[] ModifierVks = [0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0x5B, 0x5C];

    private readonly IInputInjector _injector;
    private readonly IActionHost _host;
    private readonly Func<int, bool> _isPhysicallyDown;
    private readonly BlockingCollection<Action> _queue = new();
    private readonly Thread _worker;

    // State below is only touched on the worker thread.
    private readonly Dictionary<Binding, HeldKeys> _heldKeys = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Binding, CancellationTokenSource> _runningMacros = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Binding, MouseButton> _heldButtons = new(ReferenceEqualityComparer.Instance);

    public ActionExecutor(IInputInjector injector, IActionHost host, Func<int, bool> isPhysicallyDown)
    {
        _injector = injector;
        _host = host;
        _isPhysicallyDown = isPhysicallyDown;
        _worker = new Thread(WorkLoop) { IsBackground = true, Name = "ActionExecutor" };
        _worker.Start();
    }

    public void Press(Binding binding, ModifierKeys heldModifiers) => Post(() => OnPress(binding, heldModifiers));

    public void Repeat(Binding binding) => Post(() => OnRepeat(binding));

    public void Release(Binding binding) => Post(() => OnRelease(binding));

    /// <summary>Releases everything held and stops all macros (profile switch, pause, exit).</summary>
    public void ReleaseAll() => Post(ReleaseAllNow);

    private bool Post(Action work)
    {
        try
        {
            _queue.Add(work);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false; // shutting down
        }
    }

    private void WorkLoop()
    {
        foreach (var work in _queue.GetConsumingEnumerable())
        {
            try
            {
                work();
            }
            catch (Exception ex) // cwm:ignore AP005 -- worker-thread boundary: one failing action must not stop all bindings
            {
                _host.ReportError(ex.Message);
            }
        }
    }

    private void OnPress(Binding binding, ModifierKeys heldModifiers)
    {
        if ((heldModifiers & (ModifierKeys.Alt | ModifierKeys.Win)) != 0)
            TapMenuMask();

        switch (binding.Action)
        {
            case KeyComboAction key:
                PressKeyCombo(binding, key);
                break;
            case MouseClickAction mouse:
                _injector.MouseDown(mouse.Button);
                _heldButtons[binding] = mouse.Button;
                break;
            case TextAction text:
                WithModifiersLifted(() => _injector.TypeText(text.Text));
                break;
            case MacroAction macro:
                StartMacro(binding, macro);
                break;
            case LaunchAction launch:
                Launch(launch);
                break;
            case DpiAction dpi:
                _host.RunDpiAction(dpi, pressed: true);
                break;
            case ProfileAction profile:
                _host.RunProfileAction(profile);
                break;
        }
    }

    private void OnRepeat(Binding binding)
    {
        if (binding.Action is KeyComboAction { Vk: not 0 } key && _heldKeys.ContainsKey(binding))
            _injector.KeyDown(key.Vk);
    }

    private void OnRelease(Binding binding)
    {
        switch (binding.Action)
        {
            case KeyComboAction:
                ReleaseKeyCombo(binding);
                break;
            case MouseClickAction:
                if (_heldButtons.Remove(binding, out var button))
                    _injector.MouseUp(button);
                break;
            case MacroAction { Playback: MacroPlayback.WhileHeld }:
                StopMacro(binding);
                break;
            case DpiAction { Operation: DpiOperation.Sniper } dpi:
                _host.RunDpiAction(dpi, pressed: false);
                break;
        }
    }

    private sealed record HeldKeys(int Vk, List<int> PressedModifiers, List<int> LiftedModifiers);

    private void PressKeyCombo(Binding binding, KeyComboAction key)
    {
        if (_heldKeys.ContainsKey(binding))
            ReleaseKeyCombo(binding);

        // Lift physically held modifiers the target doesn't want (e.g. Ctrl+1 → F5 must not send Ctrl+F5).
        var lifted = new List<int>();
        foreach (int vk in ModifierVks)
        {
            if (_isPhysicallyDown(vk) && (key.Modifiers & KeyNames.ModifierFlag(vk)) == 0)
            {
                _injector.KeyUp(vk);
                lifted.Add(vk);
            }
        }

        var pressed = new List<int>();
        foreach (int vk in KeyNames.ModifierVks(key.Modifiers))
        {
            _injector.KeyDown(vk);
            pressed.Add(vk);
        }
        if (key.Vk != 0)
            _injector.KeyDown(key.Vk);
        _heldKeys[binding] = new HeldKeys(key.Vk, pressed, lifted);
    }

    private void ReleaseKeyCombo(Binding binding)
    {
        if (!_heldKeys.Remove(binding, out var held))
            return;
        if (held.Vk != 0)
            _injector.KeyUp(held.Vk);
        for (int i = held.PressedModifiers.Count - 1; i >= 0; i--)
            _injector.KeyUp(held.PressedModifiers[i]);
        RestoreLifted(held.LiftedModifiers);
    }

    private void WithModifiersLifted(Action action)
    {
        var lifted = new List<int>();
        foreach (int vk in ModifierVks)
        {
            if (_isPhysicallyDown(vk))
            {
                _injector.KeyUp(vk);
                lifted.Add(vk);
            }
        }
        try
        {
            action();
        }
        finally
        {
            RestoreLifted(lifted);
        }
    }

    /// <summary>Puts modifiers back down only if the user is still physically holding them.</summary>
    private void RestoreLifted(List<int> lifted)
    {
        foreach (int vk in lifted)
        {
            if (_isPhysicallyDown(vk))
                _injector.KeyDown(vk);
        }
    }

    private void TapMenuMask()
    {
        _injector.KeyDown(MenuMaskVk);
        _injector.KeyUp(MenuMaskVk);
    }

    private void StartMacro(Binding binding, MacroAction action)
    {
        if (_runningMacros.ContainsKey(binding))
        {
            // Toggle: a second press stops it. Other modes: ignore presses while it is still playing.
            if (action.Playback == MacroPlayback.Toggle)
                StopMacro(binding);
            return;
        }

        var macro = _host.FindMacro(action.MacroId);
        if (macro is null)
        {
            _host.ReportError($"Macro {action.MacroId} no longer exists.");
            return;
        }

        int iterations = action.Playback switch
        {
            MacroPlayback.RepeatCount => Math.Max(1, action.RepeatCount),
            MacroPlayback.WhileHeld or MacroPlayback.Toggle => int.MaxValue,
            _ => 1,
        };

        var cts = new CancellationTokenSource();
        _runningMacros[binding] = cts;
        Task.Run(() =>
        {
            try
            {
                WithModifiersLiftedForMacro(() => MacroPlayer.Play(macro, _injector, iterations, cts.Token));
            }
            catch (Exception ex) // cwm:ignore AP005 -- task boundary: report the failure instead of losing it
            {
                _host.ReportError($"Macro \"{macro.Name}\" failed: {ex.Message}");
            }
            finally
            {
                // Hand the bookkeeping back to the worker thread.
                Post(() =>
                {
                    if (_runningMacros.TryGetValue(binding, out var current) && current == cts)
                        _runningMacros.Remove(binding);
                    cts.Dispose();
                });
            }
        });
    }

    private void WithModifiersLiftedForMacro(Action play)
    {
        // Runs on the macro's task; injection is thread-safe, physical state is read through the router.
        var lifted = ModifierVks.Where(_isPhysicallyDown).ToList();
        foreach (int vk in lifted)
            _injector.KeyUp(vk);
        try
        {
            play();
        }
        finally
        {
            foreach (int vk in lifted)
            {
                if (_isPhysicallyDown(vk))
                    _injector.KeyDown(vk);
            }
        }
    }

    private void StopMacro(Binding binding)
    {
        if (_runningMacros.Remove(binding, out var cts))
            cts.Cancel();
    }

    private void Launch(LaunchAction launch)
    {
        if (string.IsNullOrWhiteSpace(launch.Path))
            return;
        Task.Run(() =>
        {
            try
            {
                if (Platform.StartupManager.IsProcessElevated())
                {
                    // Don't hand admin rights to whatever a binding names: let the (non-elevated) desktop shell start it.
                    // Explorer only takes the file, so arguments can't be passed in this mode.
                    if (!string.IsNullOrWhiteSpace(launch.Arguments))
                        _host.ReportError($"Arguments for {Path.GetFileName(launch.Path)} were ignored: SynapseFree runs as administrator and starts programs without admin rights.");
                    Process.Start(new ProcessStartInfo("explorer.exe", $"\"{launch.Path}\"") { UseShellExecute = false })?.Dispose();
                }
                else
                {
                    Process.Start(new ProcessStartInfo(launch.Path, launch.Arguments ?? "") { UseShellExecute = true })?.Dispose();
                }
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException)
            {
                _host.ReportError($"Could not launch {launch.Path}: {ex.Message}");
            }
        });
    }

    private void ReleaseAllNow()
    {
        foreach (var binding in _heldKeys.Keys.ToList())
            ReleaseKeyCombo(binding);
        foreach (var button in _heldButtons.Values)
            _injector.MouseUp(button);
        _heldButtons.Clear();
        foreach (var cts in _runningMacros.Values)
            cts.Cancel();
        _runningMacros.Clear();
    }

    /// <summary>Waits until all queued work has run (used by tests and on shutdown).</summary>
    public void Flush(TimeSpan timeout)
    {
        using var done = new ManualResetEventSlim();
        if (Post(done.Set))
            done.Wait(timeout);
    }

    public void Dispose()
    {
        ReleaseAll();
        Flush(TimeSpan.FromSeconds(1));
        _queue.CompleteAdding();
        _worker.Join(TimeSpan.FromSeconds(1));
    }
}
