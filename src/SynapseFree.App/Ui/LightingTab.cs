using SynapseFree.Core.Lighting;
using static SynapseFree.App.Ui.UiKit;

namespace SynapseFree.App.Ui;

/// <summary>
/// Chroma lighting for each Razer device: a built-in effect with its colours, speed or direction, and brightness.
/// Changes are saved and sent to the device right away (debounced, off the UI thread).
/// </summary>
internal sealed class LightingTab : TabPage
{
    private static readonly string[] ReactiveSpeeds = ["Short", "Medium", "Long", "Very long"];
    private static readonly string[] StarlightSpeeds = ["Fast", "Medium", "Slow"];

    private readonly SettingsContext _context;
    private readonly ComboBox _device = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 380 };
    private readonly FlowLayoutPanel _effects = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, MaximumSize = new Size(900, 0) };
    private readonly ComboBox _colorMode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    private readonly Button _color1 = SwatchButton();
    private readonly Button _color2 = SwatchButton();
    private readonly ComboBox _speed = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
    private readonly ComboBox _direction = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    private readonly TrackBar _brightness = new() { Minimum = 0, Maximum = 100, TickFrequency = 10, SmallChange = 5, LargeChange = 10, Width = 320, AutoSize = false, Height = 32 };
    private readonly Label _brightnessValue = Label("100%");
    private readonly Label _status = Label("", wrap: true);
    private readonly Label _colorLabel = Label("Colours:");
    private readonly FlowLayoutPanel _colorRow;
    private readonly FlowLayoutPanel _speedRow;
    private readonly FlowLayoutPanel _directionRow;
    private readonly System.Windows.Forms.Timer _debounce = new() { Interval = 150 };
    private LightingSetting _working = new();
    private LightingDevice _workingDevice = LightingDevices.All[0]; // the device _working belongs to
    private bool _loading;
    private int _deviceVersion;

    public LightingTab(SettingsContext context)
    {
        _context = context;
        Text = "Lighting";

        foreach (var device in LightingDevices.All)
            _device.Items.Add(device.Name);
        _device.SelectedIndexChanged += (_, _) =>
        {
            if (!_loading)
                LoadDevice();
        };

        _colorMode.Items.AddRange(["One colour", "Two colours", "Random colours"]);
        _colorMode.SelectedIndexChanged += (_, _) => Changed(s => s.Colors = (LightingColorMode)_colorMode.SelectedIndex);
        _color1.Click += (_, _) => PickColor(_color1, hex => _working.Color1 = hex);
        _color2.Click += (_, _) => PickColor(_color2, hex => _working.Color2 = hex);
        _speed.SelectedIndexChanged += (_, _) => Changed(s => s.Speed = _speed.SelectedIndex + 1);
        _direction.SelectedIndexChanged += (_, _) => Changed(s => s.Direction = _direction.SelectedIndex + 1);
        _brightness.ValueChanged += (_, _) =>
        {
            _brightnessValue.Text = $"{_brightness.Value}%";
            Changed(s => s.Brightness = _brightness.Value);
        };
        _debounce.Tick += (_, _) => Flush();

        _colorRow = Row(_colorLabel, _colorMode, _color1, _color2);
        _speedRow = Row(Label("Speed:"), _speed);
        _directionRow = Row(Label("Direction:"), _direction);
        _status.MaximumSize = new Size(900, 0);

        var deviceGroup = Group("Device", Column(
            Row(Label("Device:"), _device),
            Label("Effects run on the devices themselves, so they keep going without SynapseFree. Changes are sent " +
                  "straight away. A device you never change here keeps whatever lighting it has.", wrap: true)));
        var effectGroup = Group("Effect", Column(_effects, _colorRow, _speedRow, _directionRow,
            Row(Label("Brightness:"), _brightness, _brightnessValue)));
        deviceGroup.MinimumSize = effectGroup.MinimumSize = new Size(900, 0);
        var page = Page(deviceGroup, effectGroup, Column(Button("Apply to all devices", (_, _) => ApplyToAll()), _status));
        Controls.Add(page);

        OnDevicesChanged();
        _device.SelectedIndex = 0;
    }

    private LightingDevice Device => LightingDevices.All[Math.Max(0, _device.SelectedIndex)];

    /// <summary>Call when USB devices change: updates which devices show as connected.</summary>
    public void OnDevicesChanged()
    {
        _loading = true;
        for (int i = 0; i < LightingDevices.All.Count; i++)
        {
            var device = LightingDevices.All[i];
            bool present = _context.Engine.IsDevicePresent(device.ProductId);
            _device.Items[i] = $"{device.Kind}: {device.Name} ({(present ? "connected" : "not connected")})";
        }
        _loading = false;
    }

    private void LoadDevice()
    {
        if (_debounce.Enabled)
            Flush(); // send the previous device's pending change first (it still belongs to _workingDevice)
        var device = Device;
        _workingDevice = device;
        _working = _context.Engine.GetLighting(device.ProductId);
        ++_deviceVersion;

        _loading = true;
        _effects.Controls.Clear();
        foreach (var effect in device.Effects)
        {
            var radio = new RadioButton { Text = EffectName(device, effect), AutoSize = true, Checked = effect == _working.Effect, Tag = effect, Margin = new Padding(3, 3, 12, 3) };
            radio.CheckedChanged += (_, _) =>
            {
                if (radio.Checked)
                    Changed(s => s.Effect = (LightingEffect)radio.Tag!);
            };
            _effects.Controls.Add(radio);
        }
        _direction.Items.Clear();
        if (device.Direction1.Length > 0)
            _direction.Items.AddRange([device.Direction1, device.Direction2]);
        LoadValues();
        _loading = false;
        UpdateVisibility();
        _status.Text = "";
        ReadDeviceBrightness();
    }

    /// <summary>
    /// Shows the device's real brightness if it can tell us (e.g. after Fn-key changes on the keyboard). Runs when a
    /// device is picked and whenever the tab is shown (before that the tab has no window to show the result in).
    /// </summary>
    private void ReadDeviceBrightness()
    {
        var device = _workingDevice;
        int version = _deviceVersion;
        if (device.CanReadBrightness && _context.Engine.IsDevicePresent(device.ProductId))
        {
            Task.Run(() => _context.Engine.Lighting.TryReadBrightness(device)).ContinueWith(t =>
            {
                if (t.Result is not { } percent || IsDisposed || !IsHandleCreated)
                    return;
                BeginInvoke(() =>
                {
                    if (version != _deviceVersion || _debounce.Enabled)
                        return; // another device is shown, or the user is changing it right now
                    _working.Brightness = percent;
                    _loading = true;
                    _brightness.Value = Math.Clamp(percent, 0, 100);
                    _brightnessValue.Text = $"{percent}%";
                    _loading = false;
                });
            }, TaskScheduler.Default);
        }
    }

    private void LoadValues()
    {
        var effect = _working.Effect;
        _colorMode.SelectedIndex = (int)_working.Colors;
        SetSwatch(_color1, _working.Color1);
        SetSwatch(_color2, _working.Color2);
        _speed.Items.Clear();
        _speed.Items.AddRange(effect == LightingEffect.Starlight ? StarlightSpeeds : ReactiveSpeeds);
        _speed.SelectedIndex = Math.Clamp(_working.Speed, 1, _speed.Items.Count) - 1;
        if (_direction.Items.Count > 0)
            _direction.SelectedIndex = Math.Clamp(_working.Direction, 1, 2) - 1;
        _brightness.Value = Math.Clamp(_working.Brightness, 0, 100);
        _brightnessValue.Text = $"{_brightness.Value}%";
    }

    /// <summary>Shows only the choices the selected effect has.</summary>
    private void UpdateVisibility()
    {
        var device = _workingDevice;
        var effect = _working.Effect;
        bool colorModes = device.HasColorModes(effect);
        bool oneColor = effect is LightingEffect.Static or LightingEffect.Reactive;
        _colorRow.Visible = colorModes || oneColor;
        _colorMode.Visible = colorModes;
        _color1.Visible = oneColor || (colorModes && _working.Colors != LightingColorMode.Random);
        _color2.Visible = colorModes && _working.Colors == LightingColorMode.Two;
        _colorLabel.Text = _color2.Visible ? "Colours:" : "Colour:";
        _speedRow.Visible = device.MaxSpeed(effect) > 0;
        _directionRow.Visible = effect == LightingEffect.Wave && _direction.Items.Count > 0;
    }

    private void Changed(Action<LightingSetting> change)
    {
        if (_loading)
            return;
        var effectBefore = _working.Effect;
        change(_working);
        if (_working.Effect != effectBefore)
        {
            // Speed lists differ between reactive and starlight.
            _loading = true;
            LoadValues();
            _loading = false;
        }
        UpdateVisibility();
        _status.Text = "Sending…";
        _debounce.Stop();
        _debounce.Start();
    }

    /// <summary>Saves the pending change and sends it in the background.</summary>
    private void Flush()
    {
        _debounce.Stop();
        var engine = _context.Engine;
        ushort productId = _workingDevice.ProductId;
        engine.SetLighting(productId, _working);
        Task.Run(() => engine.ApplyLighting(productId)).ContinueWith(t =>
            ShowStatus(t.Result ?? $"Sent to {LightingDevices.Find(productId)!.Name}."), TaskScheduler.Default);
    }

    private void ApplyToAll()
    {
        if (_debounce.Enabled)
            Flush();
        else
            _context.Engine.SetLighting(_workingDevice.ProductId, _working);
        ushort productId = _workingDevice.ProductId;
        string name = _workingDevice.Name;
        var engine = _context.Engine;
        _status.Text = "Sending to all devices…";
        Task.Run(() =>
        {
            var first = engine.ApplyLighting(productId) ?? $"{name}: done.";
            return string.Join("\n", [first, .. engine.ApplyLightingToAll(productId)]);
        }).ContinueWith(t => ShowStatus(t.Result), TaskScheduler.Default);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible && IsHandleCreated)
            ReadDeviceBrightness();
    }

    private void ShowStatus(string text)
    {
        if (!IsDisposed && IsHandleCreated)
            BeginInvoke(() => _status.Text = text);
    }

    private void PickColor(Button swatch, Action<string> set)
    {
        using var dialog = new ColorDialog { Color = swatch.BackColor, FullOpen = true, AnyColor = true };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        var color = new Rgb(dialog.Color.R, dialog.Color.G, dialog.Color.B);
        SetSwatch(swatch, color.ToHex());
        Changed(_ => set(color.ToHex()));
    }

    private static void SetSwatch(Button swatch, string hex)
    {
        var rgb = Rgb.Parse(hex, Rgb.RazerGreen);
        swatch.BackColor = Color.FromArgb(rgb.R, rgb.G, rgb.B);
    }

    private static Button SwatchButton() => new()
    {
        Width = 56,
        Height = 26,
        FlatStyle = FlatStyle.Flat,
        Margin = new Padding(6, 3, 3, 3),
        Cursor = Cursors.Hand,
    };

    private static string EffectName(LightingDevice device, LightingEffect effect) => effect switch
    {
        LightingEffect.Spectrum => "Spectrum cycling",
        LightingEffect.Reactive => device.Kind == "Keyboard" ? "Reactive (keys light up when pressed)" : "Reactive",
        LightingEffect.Starlight => "Starlight (twinkling)",
        _ => effect.ToString(),
    };

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_debounce.Enabled)
                Flush();
            _debounce.Dispose();
        }
        base.Dispose(disposing);
    }
}
