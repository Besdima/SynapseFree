using SynapseFree.Core.Config;
using SynapseFree.Core.Input;

namespace SynapseFree.App.Ui;

/// <summary>A button that, when clicked, waits for the next key/chord (or Naga button) and reports it.</summary>
internal sealed class KeyCaptureButton : Button
{
    private readonly InputRouter _router;
    private readonly string _idleText;
    private readonly System.Windows.Forms.Timer _timeout = new() { Interval = 10_000 };
    private KeyCapture? _capture;

    public KeyCaptureButton(InputRouter router, string idleText = "Press to capture…")
    {
        _router = router;
        _idleText = idleText;
        Text = idleText;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(6, 2, 6, 2);
        _timeout.Tick += (_, _) => StopCapture(captured: false);
        Click += (_, _) =>
        {
            if (_capture is null)
                StartCapture();
            else
                StopCapture(captured: false);
        };
    }

    /// <summary>Raised on the UI thread with the captured trigger.</summary>
    public event Action<Trigger>? Captured;

    private void StartCapture()
    {
        _capture = new KeyCapture(_router);
        _capture.Captured += trigger => BeginInvoke(() =>
        {
            StopCapture(captured: true);
            Captured?.Invoke(trigger);
        });
        Text = "Press a key or Naga button… (click to cancel)";
        _capture.Start();
        _timeout.Start();
    }

    private void StopCapture(bool captured)
    {
        _timeout.Stop();
        // After a successful capture the KeyCapture stays installed just long enough to swallow the key release,
        // then removes itself. A cancelled capture is removed right away.
        if (!captured)
            _capture?.Cancel();
        _capture = null;
        Text = _idleText;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _capture?.Cancel();
            _timeout.Dispose();
        }
        base.Dispose(disposing);
    }
}
