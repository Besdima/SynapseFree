using System.Diagnostics;
using SynapseFree.Core.Config;

namespace SynapseFree.Core.Input;

/// <summary>
/// Records keystrokes (with the delays between them) by temporarily taking over the router's interceptor.
/// Recorded keys are swallowed so they don't type into other windows or trigger bindings.
/// </summary>
public sealed class MacroRecorder : IDisposable
{
    private readonly InputRouter _router;
    private readonly bool _recordDelays;
    private readonly object _gate = new();
    private readonly List<MacroStep> _steps = [];
    private readonly HashSet<int> _down = [];
    private readonly Stopwatch _clock = new();
    private bool _active;

    public MacroRecorder(InputRouter router, bool recordDelays = true)
    {
        _router = router;
        _recordDelays = recordDelays;
    }

    /// <summary>Raised (on the hook thread) after each recorded step.</summary>
    public event Action<MacroStep>? StepRecorded;

    public void Start()
    {
        lock (_gate)
        {
            _steps.Clear();
            _down.Clear();
            _clock.Reset();
            _active = true;
        }
        _router.Interceptor = Intercept;
    }

    /// <summary>Stops recording and returns the steps, with any still-held keys released at the end.</summary>
    public List<MacroStep> Stop()
    {
        if (_router.Interceptor == Intercept)
            _router.Interceptor = null;
        lock (_gate)
        {
            _active = false;
            foreach (int vk in _down)
                _steps.Add(MacroStep.Up(vk));
            _down.Clear();
            return [.. _steps];
        }
    }

    private bool Intercept(KeyboardEvent e, ModifierKeys modifiers)
    {
        MacroStep? recorded = null;
        lock (_gate)
        {
            if (!_active)
                return false;

            if (_router.NagaSlotsActive && NagaSlots.ButtonForVk(e.Vk) != 0)
                return true; // Naga buttons can't be replayed as keys: swallow, don't record

            if (!e.IsUp && !_down.Add(e.Vk))
                return true; // auto-repeat: swallow, don't record

            if (e.IsUp && !_down.Remove(e.Vk))
                return true; // release of a key pressed before recording started

            if (_recordDelays && _clock.IsRunning)
            {
                int delay = (int)_clock.ElapsedMilliseconds;
                if (delay > 0)
                    _steps.Add(MacroStep.Wait(delay));
            }
            _clock.Restart();

            recorded = e.IsUp ? MacroStep.Up(e.Vk) : MacroStep.Down(e.Vk);
            _steps.Add(recorded);
        }
        StepRecorded?.Invoke(recorded);
        return true;
    }

    public void Dispose() => Stop();
}
