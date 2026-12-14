using SynapseFree.Core.Config;

namespace SynapseFree.Core.Input;

/// <summary>
/// "Press the key or button to bind": captures the next chord through the router's interceptor and converts it to a
/// <see cref="Trigger"/>. A Naga button arrives as a slot key (see <see cref="NagaSlots"/>) and becomes a Naga trigger
/// for the attached plate.
/// A modifier pressed and released on its own is captured as that key.
/// </summary>
public sealed class KeyCapture : IDisposable
{
    private readonly InputRouter _router;
    private readonly HashSet<int> _swallowUntilUp = [];
    private int _lonelyModifier;
    private bool _done;

    public KeyCapture(InputRouter router) => _router = router;

    /// <summary>Raised once, on the hook thread, with the captured trigger.</summary>
    public event Action<Trigger>? Captured;

    public void Start() => _router.Interceptor = Intercept;

    public void Cancel()
    {
        if (_router.Interceptor == Intercept)
            _router.Interceptor = null;
    }

    private bool Intercept(KeyboardEvent e, ModifierKeys modifiers)
    {
        if (_done)
        {
            // Swallow the release of the captured key, then step aside.
            if (e.IsUp && _swallowUntilUp.Remove(e.Vk))
            {
                if (_swallowUntilUp.Count == 0)
                    Cancel();
                return true;
            }
            return false;
        }

        if (KeyNames.IsModifier(e.Vk))
        {
            if (!e.IsUp)
            {
                _lonelyModifier = e.Vk;
                return false; // let modifiers through so the system's modifier state stays consistent
            }
            if (_lonelyModifier == e.Vk)
                Finish(new Trigger { Source = TriggerSource.Keyboard, Key = e.Vk, Modifiers = modifiers }, swallowVk: 0);
            return false;
        }

        if (e.IsUp)
            return false;

        _lonelyModifier = 0;
        int naga = _router.NagaSlotsActive ? NagaSlots.ButtonForVk(e.Vk) : 0;
        var trigger = naga > 0
            ? new Trigger
            {
                Source = TriggerSource.NagaButton,
                Key = naga,
                Plate = NagaButton.IsSide(naga) ? _router.CurrentPlate : null,
            }
            : new Trigger { Source = TriggerSource.Keyboard, Key = e.Vk, Modifiers = modifiers };
        Finish(trigger, e.Vk);
        return true;
    }

    private void Finish(Trigger trigger, int swallowVk)
    {
        _done = true;
        if (swallowVk != 0)
            _swallowUntilUp.Add(swallowVk);
        else
            Cancel();
        Captured?.Invoke(trigger);
    }

    public void Dispose() => Cancel();
}
