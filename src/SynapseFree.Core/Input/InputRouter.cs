using SynapseFree.Core.Config;

namespace SynapseFree.Core.Input;

/// <summary>A key event as seen by the low-level keyboard hook.</summary>
/// <param name="IsOwnInjection">True if this app injected the event (it is always passed through untouched).</param>
public readonly record struct KeyboardEvent(int Vk, bool IsUp, bool IsOwnInjection = false, int ScanCode = 0, bool IsExtended = false);

/// <summary>Receives binding activations. Implementations must return quickly (they run inside the hook).</summary>
public interface IBindingSink
{
    void Press(Binding binding, ModifierKeys heldModifiers);
    void Repeat(Binding binding);
    void Release(Binding binding);
}

/// <summary>Takes over keyboard input temporarily (macro recording, "press a key" capture). Return true to swallow.</summary>
public delegate bool KeyInterceptor(KeyboardEvent e, ModifierKeys heldModifiers);

/// <summary>
/// Decides, for each key event, whether it triggers a binding (and is swallowed) or passes through.
/// Pure logic with no Win32 dependencies so it can be unit tested.
/// <para>
/// The Naga's buttons are programmed in hardware to send keys no other device sends ("slots", see
/// <see cref="NagaSlots"/>), so a slot key always identifies a Naga button. While the buttons are claimed, slot keys
/// never reach applications: an unbound Naga button does nothing.
/// </para>
/// </summary>
public sealed class InputRouter
{
    private readonly object _gate = new();
    private readonly IBindingSink _sink;
    private readonly bool[] _physical = new bool[256];

    // Keys whose down was swallowed; their repeats and up must be swallowed too. Value null = no binding.
    private readonly Dictionary<int, Binding?> _consumed = new();

    private IReadOnlyList<Binding> _bindings = [];
    private int _hypershiftVk;
    private bool _nagaSlotsActive;
    private SidePlateKind? _currentPlate;
    private KeyInterceptor? _interceptor;

    public InputRouter(IBindingSink sink) => _sink = sink;

    /// <summary>
    /// Raised (on the hook thread) when a Naga button goes down or up, whether or not it is bound.
    /// Arguments: Naga button number, true for down.
    /// </summary>
    public event Action<int, bool>? NagaButtonEvent;

    /// <summary>
    /// Raised (on the hook thread) when a key goes down or up, whether or not it is bound, so the settings window
    /// can light up pressed keys. Not raised for auto-repeat, Naga button keys or this app's own injected keys.
    /// Display only: never log or store what it reports.
    /// </summary>
    public event Action<KeyboardEvent>? KeyEvent;

    /// <summary>When paused, new key presses pass through (held bindings still release normally).</summary>
    public bool Paused { get; set; }

    public KeyInterceptor? Interceptor
    {
        get { lock (_gate) return _interceptor; }
        set { lock (_gate) _interceptor = value; }
    }

    public bool NagaSlotsActive
    {
        get { lock (_gate) return _nagaSlotsActive; }
    }

    /// <summary>The attached side plate, or null if unknown. Selects plate-specific side-button bindings.</summary>
    public SidePlateKind? CurrentPlate
    {
        get { lock (_gate) return _currentPlate; }
        set { lock (_gate) _currentPlate = value; }
    }

    public void Configure(IEnumerable<Binding> bindings, int hypershiftVk, bool nagaSlotsActive)
    {
        lock (_gate)
        {
            _bindings = bindings.Where(b => b.Enabled).ToList();
            _hypershiftVk = hypershiftVk;
            _nagaSlotsActive = nagaSlotsActive;
        }
    }

    public bool IsPhysicallyDown(int vk)
    {
        lock (_gate) return vk is > 0 and < 256 && _physical[vk];
    }

    public ModifierKeys PhysicalModifiers
    {
        get { lock (_gate) return ComputeModifiers(excludeVk: 0); }
    }

    public bool HypershiftHeld
    {
        get { lock (_gate) return IsHypershiftHeld(); }
    }

    /// <summary>Returns true if the event must be swallowed.</summary>
    public bool Handle(KeyboardEvent e)
    {
        if (e.IsOwnInjection)
            return false;

        lock (_gate)
        {
            int vk = (_nagaSlotsActive ? NagaSlots.Normalize(e.Vk, e.ScanCode, e.IsExtended) : e.Vk) & 0xFF;
            e = e with { Vk = vk };

            bool wasDown = _physical[vk];
            _physical[vk] = !e.IsUp;
            int naga = _nagaSlotsActive ? NagaSlots.ButtonForVk(vk) : 0;
            if (e.IsUp || !wasDown)
            {
                if (naga != 0)
                    NagaButtonEvent?.Invoke(naga, !e.IsUp);
                else
                    KeyEvent?.Invoke(e);
            }

            var modifiers = ComputeModifiers(excludeVk: vk);

            if (e.IsUp && _consumed.Remove(vk, out var released))
            {
                if (released is not null)
                    _sink.Release(released);
                return true;
            }

            if (_interceptor is not null && _interceptor(e, modifiers))
                return true;

            if (e.IsUp)
                return naga != 0; // never leak a slot key's release

            if (_consumed.TryGetValue(vk, out var held))
            {
                // Typematic auto-repeat of a key we already own.
                if (held is not null)
                    _sink.Repeat(held);
                return true;
            }

            if (Paused)
                return false;

            if (_hypershiftVk != 0 && vk == _hypershiftVk)
            {
                _consumed[vk] = null;
                return true;
            }

            var binding = Find(vk, naga, modifiers);
            if (binding is null)
            {
                if (naga == 0)
                    return false;
                _consumed[vk] = null; // unbound Naga button: swallow, do nothing
                return true;
            }

            _consumed[vk] = binding;
            _sink.Press(binding, modifiers);
            return true;
        }
    }

    /// <summary>Forgets held keys (e.g. after the hook was reinstalled); does not call Release.</summary>
    public void Reset()
    {
        lock (_gate)
        {
            _consumed.Clear();
            Array.Clear(_physical);
        }
    }

    private bool IsHypershiftHeld() => _hypershiftVk != 0 && _consumed.ContainsKey(_hypershiftVk);

    private Binding? Find(int vk, int naga, ModifierKeys modifiers)
    {
        if (IsHypershiftHeld() && FindInLayer(BindingLayer.Hypershift, vk, naga, modifiers) is { } shifted)
            return shifted;
        return FindInLayer(BindingLayer.Normal, vk, naga, modifiers);
    }

    private Binding? FindInLayer(BindingLayer layer, int vk, int naga, ModifierKeys modifiers)
    {
        Binding? anyPlate = null;
        foreach (var binding in _bindings)
        {
            if (binding.Layer != layer)
                continue;
            var trigger = binding.Trigger;
            if (naga != 0)
            {
                if (trigger.Source != TriggerSource.NagaButton || trigger.Key != naga)
                    continue;
                if (!NagaButton.IsSide(naga) || trigger.Plate is null)
                {
                    if (!NagaButton.IsSide(naga))
                        return binding;
                    anyPlate ??= binding;
                }
                else if (_currentPlate is null || trigger.Plate == _currentPlate)
                {
                    return binding; // a binding for the attached plate wins over an any-plate one
                }
            }
            else if (trigger.Source == TriggerSource.Keyboard && VkMatches(trigger.Key, vk) && trigger.Modifiers == modifiers)
            {
                return binding;
            }
        }
        return anyPlate;
    }

    /// <summary>Generic Shift/Ctrl/Alt in a trigger match either side.</summary>
    public static bool VkMatches(int triggerVk, int eventVk) => triggerVk == eventVk || triggerVk switch
    {
        0x10 => eventVk is 0xA0 or 0xA1,
        0x11 => eventVk is 0xA2 or 0xA3,
        0x12 => eventVk is 0xA4 or 0xA5,
        _ => false,
    };

    private ModifierKeys ComputeModifiers(int excludeVk)
    {
        var result = ModifierKeys.None;
        foreach (int vk in (ReadOnlySpan<int>)[0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0x5B, 0x5C])
        {
            if (vk != excludeVk && vk != _hypershiftVk && _physical[vk])
                result |= KeyNames.ModifierFlag(vk);
        }
        return result;
    }
}
