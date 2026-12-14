using SynapseFree.Core.Protocol;

namespace SynapseFree.Core.Devices;

/// <summary>
/// Owns the connection to the Razer mouse. All device I/O is serialized here. A failed call triggers one reconnect
/// attempt, which covers unplug/replug.
/// </summary>
public sealed class MouseService : IDisposable
{
    private readonly object _gate = new();
    private RazerMouse? _mouse;

    public event Action? ConnectionChanged;

    public bool IsConnected
    {
        get { lock (_gate) return _mouse is not null; }
    }

    public string Description
    {
        get
        {
            lock (_gate)
            {
                return _mouse is null
                    ? "No supported Razer mouse found"
                    : $"{_mouse.Model.Name} (firmware {_mouse.FirmwareVersion})";
            }
        }
    }

    public RazerModel? Model
    {
        get { lock (_gate) return _mouse?.Model; }
    }

    /// <summary>Connects if not connected. Returns true if connected afterwards.</summary>
    public bool EnsureConnected()
    {
        bool changed = false;
        bool connected;
        lock (_gate)
        {
            if (_mouse is null)
            {
                _mouse = RazerMouse.TryOpenFirst();
                changed = _mouse is not null;
            }
            connected = _mouse is not null;
        }
        if (changed)
            ConnectionChanged?.Invoke();
        return connected;
    }

    /// <summary>Drops the connection and reconnects (after device changes).</summary>
    public bool Reconnect()
    {
        lock (_gate)
        {
            _mouse?.Dispose();
            _mouse = null;
        }
        bool connected = EnsureConnected();
        if (!connected)
            ConnectionChanged?.Invoke();
        return connected;
    }

    /// <summary>Runs an operation against the mouse, reconnecting once if it fails.</summary>
    public T Run<T>(Func<RazerMouse, T> operation)
    {
        for (int attempt = 0; ; attempt++)
        {
            RazerMouse mouse;
            lock (_gate)
            {
                if (_mouse is null)
                    _mouse = RazerMouse.TryOpenFirst();
                mouse = _mouse ?? throw new RazerException("No supported Razer mouse is connected.");

                try
                {
                    return operation(mouse);
                }
                catch (Exception ex) when (attempt == 0 && ex is RazerException or System.ComponentModel.Win32Exception)
                {
                    _mouse.Dispose();
                    _mouse = null;
                }
            }
        }
    }

    public void Run(Action<RazerMouse> operation) => Run<object?>(m =>
    {
        operation(m);
        return null;
    });

    public bool TryRun(Action<RazerMouse> operation, out string? error)
    {
        try
        {
            Run(operation);
            error = null;
            return true;
        }
        catch (Exception ex) when (ex is RazerException or System.ComponentModel.Win32Exception)
        {
            error = ex.Message;
            return false;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _mouse?.Dispose();
            _mouse = null;
        }
    }
}
