using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using SynapseFree.Core.Config;
using SynapseFree.Core.Devices;
using SynapseFree.Core.Input;

namespace SynapseFree.App.Ui;

/// <summary>
/// A drawing of the Razer Huntsman V2 (full size), in US (ANSI) or UK/European (ISO) arrangement, with the media
/// keys and volume dial in the top-right corner. Bound keys are filled, the Hypershift key is marked, keys light up
/// while pressed, hovering lists the key's bindings, and clicking raises <see cref="KeyClicked"/> with the key's
/// virtual-key code.
/// </summary>
internal sealed class KeyboardDiagram : Control
{
    private const float Unit = 40;        // logical pixels per key unit
    private const float Edge = 8;
    private const float CaptionHeight = 30;
    private const float BodyPad = 12;
    private const float LegendHeight = 30;
    private const float KeysLeft = Edge + BodyPad;
    private const float KeysTop = Edge + CaptionHeight + BodyPad;
    private const float LogicalWidth = HuntsmanV2Layout.Width * Unit + 2 * KeysLeft;
    private const float LogicalHeight = KeysTop + HuntsmanV2Layout.Height * Unit + BodyPad + LegendHeight + Edge;

    private static readonly Color BodyFill = Color.FromArgb(28, 28, 31);
    private static readonly Color BodyEdge = Color.FromArgb(96, 96, 104);
    private static readonly Color KeyFill = Color.FromArgb(66, 66, 72);
    private static readonly Color KeyEdge = Color.FromArgb(104, 104, 112);
    private static readonly Color InternalFill = Color.FromArgb(44, 44, 48);
    private static readonly Color BoundFill = Color.FromArgb(52, 168, 36);
    private static readonly Color PressedFill = Color.FromArgb(255, 196, 0);
    private static readonly Color HypershiftFill = Color.FromArgb(138, 92, 230);
    private static readonly Color HoverEdge = Color.FromArgb(120, 200, 255);
    private static readonly Color CaptionColor = Color.FromArgb(60, 60, 60);
    private static readonly Color Dim = Color.FromArgb(120, 120, 128);
    private static readonly Color LightOff = Color.FromArgb(70, 70, 76);

    private const uint MapvkVscToVk = 1;

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKeyExW(uint uCode, uint uMapType, IntPtr dwhkl);

    [DllImport("user32.dll")]
    private static extern IntPtr GetKeyboardLayout(uint idThread);

    private readonly ToolTip _toolTip = new() { InitialDelay = 200, ReshowDelay = 100 };
    private readonly HashSet<KeyCap> _pressed = [];
    private readonly Dictionary<KeyCap, int> _vks = [];
    private IReadOnlyList<KeyCap> _keys = [];
    private PhysicalKeyboardLayout _layout = PhysicalKeyboardLayout.Ansi;
    private KeyCap? _hover;
    private string _caption = "";
    private int _hypershiftVk;

    public KeyboardDiagram()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        Height = 360;
        SetKeys();
    }

    /// <summary>Lines describing the bindings of a virtual key on the shown layer (empty if unbound).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<int, IReadOnlyList<string>>? DescribeBindings { get; set; }

    /// <summary>A key was clicked; the argument is its virtual-key code. Not raised for Fn.</summary>
    public event Action<int>? KeyClicked;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public PhysicalKeyboardLayout PhysicalLayout
    {
        get => _layout;
        set
        {
            if (_layout == value)
                return;
            _layout = value;
            SetKeys();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Caption
    {
        get => _caption;
        set
        {
            _caption = value;
            Invalidate();
        }
    }

    /// <summary>The Hypershift key (0 = none); it is drawn in its own colour.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int HypershiftVk
    {
        get => _hypershiftVk;
        set
        {
            _hypershiftVk = value;
            Invalidate();
        }
    }

    /// <summary>Lights a key up (or turns it off) for a key event from the hook.</summary>
    public void OnKey(KeyboardEvent e)
    {
        var key = HuntsmanV2Layout.Find(_keys, e.Vk, e.ScanCode, e.IsExtended, VkOf);
        if (key is null)
            return;
        if (e.IsUp ? _pressed.Remove(key) : _pressed.Add(key))
            Invalidate();
    }

    public void ClearPressed()
    {
        if (_pressed.Count == 0)
            return;
        _pressed.Clear();
        Invalidate();
    }

    /// <summary>
    /// Works out the letters', digits' and punctuation's virtual keys from the Windows keyboard layout in use (so a
    /// French or German layout gets its own letter positions). Call when the input language may have changed.
    /// </summary>
    public void RefreshKeyMap()
    {
        IntPtr layout = GetKeyboardLayout(0);
        _vks.Clear();
        foreach (var key in _keys)
        {
            int vk = key.Vk;
            if (key.LayoutDependent)
            {
                uint mapped = MapVirtualKeyExW((uint)key.ScanCode, MapvkVscToVk, layout);
                if (mapped is > 0 and < 0xFF)
                    vk = (int)mapped;
            }
            _vks[key] = vk;
        }
        Invalidate();
    }

    private void SetKeys()
    {
        _keys = HuntsmanV2Layout.Keys(_layout);
        _pressed.Clear();
        _hover = null;
        RefreshKeyMap();
    }

    private int VkOf(KeyCap key) => _vks.TryGetValue(key, out int vk) ? vk : key.Vk;

    // ---- geometry ----

    private static RectangleF KeyBounds(KeyCap key) =>
        new(KeysLeft + key.X * Unit, KeysTop + key.Y * Unit, key.Width * Unit, key.Height * Unit);

    private static PointF DialCenter
    {
        get
        {
            var (x, y, _) = HuntsmanV2Layout.Dial;
            return new PointF(KeysLeft + x * Unit, KeysTop + y * Unit);
        }
    }

    private static float DialRadius => HuntsmanV2Layout.Dial.Radius * Unit;

    private (float Scale, PointF Offset) Transform()
    {
        float scale = Math.Min(Width / LogicalWidth, Height / LogicalHeight);
        return (scale, new PointF((Width - LogicalWidth * scale) / 2, (Height - LogicalHeight * scale) / 2));
    }

    private KeyCap? HitTest(Point p)
    {
        var (scale, offset) = Transform();
        var q = new PointF((p.X - offset.X) / scale, (p.Y - offset.Y) / scale);

        // The dial: centre presses, the ring turns left or right.
        float dx = q.X - DialCenter.X, dy = q.Y - DialCenter.Y;
        float distance = MathF.Sqrt(dx * dx + dy * dy);
        if (distance <= DialRadius)
        {
            var kind = distance <= DialRadius * 0.55f ? KeyCapKind.DialPress : dx < 0 ? KeyCapKind.DialLeft : KeyCapKind.DialRight;
            return _keys.FirstOrDefault(k => k.Kind == kind);
        }

        foreach (var key in _keys)
        {
            if (key.IsDial)
                continue;
            var bounds = KeyBounds(key);
            if (!bounds.Contains(q))
                continue;
            // The ISO Enter's lower part is narrower than its upper part.
            if (key.Kind == KeyCapKind.IsoEnter && q.Y > bounds.Y + Unit && q.X < bounds.X + 0.25f * Unit)
                continue;
            return key;
        }
        return null;
    }

    // ---- painting ----

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        var (scale, offset) = Transform();
        g.TranslateTransform(offset.X, offset.Y);
        g.ScaleTransform(scale, scale);

        // Pixel-sized fonts scale with the drawing rather than with the screen DPI.
        using var captionFont = new Font(Font.FontFamily, 17f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var legendFont = new Font(Font.FontFamily, 13f, FontStyle.Regular, GraphicsUnit.Pixel);
        using var captionBrush = new SolidBrush(CaptionColor);
        using var dimBrush = new SolidBrush(Dim);

        g.DrawString(_caption, captionFont, captionBrush, Edge, Edge);

        // Keyboard body.
        var body = new RectangleF(Edge, Edge + CaptionHeight, LogicalWidth - 2 * Edge,
            HuntsmanV2Layout.Height * Unit + 2 * BodyPad);
        using (var path = RoundedRect(body, 14))
        using (var fill = new SolidBrush(BodyFill))
        using (var edge = new Pen(BodyEdge, 2))
        {
            g.FillPath(fill, path);
            g.DrawPath(edge, path);
        }

        // Status lights under Delete/End/Page Down.
        using (var light = new SolidBrush(LightOff))
        {
            foreach (var (x, y) in HuntsmanV2Layout.StatusLights())
                g.FillEllipse(light, KeysLeft + x * Unit - 3, KeysTop + y * Unit - 3, 6, 6);
        }

        foreach (var key in _keys)
        {
            if (!key.IsDial)
                DrawKey(g, key);
        }
        DrawDial(g);
        DrawLegend(g, legendFont, captionBrush, dimBrush);
    }

    private Color FillFor(KeyCap key)
    {
        if (_pressed.Contains(key))
            return PressedFill;
        if (key.Kind == KeyCapKind.Internal)
            return InternalFill;
        int vk = VkOf(key);
        if (_hypershiftVk != 0 && InputRouter.VkMatches(_hypershiftVk, vk))
            return HypershiftFill;
        return DescribeBindings?.Invoke(vk) is { Count: > 0 } ? BoundFill : KeyFill;
    }

    private void DrawKey(Graphics g, KeyCap key)
    {
        var bounds = KeyBounds(key);
        bounds.Inflate(-3, -3);
        var fillColor = FillFor(key);
        bool hover = key == _hover;
        using var fill = new SolidBrush(fillColor);
        using var edge = new Pen(hover ? HoverEdge : KeyEdge, hover ? 2.5f : 1f);
        bool round = key.Kind is KeyCapKind.MediaPrevious or KeyCapKind.MediaPlayPause or KeyCapKind.MediaNext;

        using (var path = round ? Ellipse(bounds) : key.Kind == KeyCapKind.IsoEnter ? IsoEnterPath(bounds) : RoundedRect(bounds, 5))
        {
            g.FillPath(fill, path);
            g.DrawPath(edge, path);
        }

        var ink = fillColor == PressedFill ? Color.Black : key.Kind == KeyCapKind.Internal ? Dim : Color.White;
        if (round)
        {
            DrawMediaGlyph(g, key.Kind, bounds, ink);
            return;
        }

        string label = key.Label ?? KeyNames.Name(VkOf(key));
        if (label.Length == 0)
            return;
        float size = label.Length <= 1 ? 15f : label.Length <= 3 ? 12f : 10.5f;
        using var font = new Font(Font.FontFamily, size, label.Length <= 3 ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(ink);
        var textArea = key.Kind == KeyCapKind.IsoEnter ? bounds with { Height = Unit - 6 } : bounds;
        using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(label, font, brush, textArea, format);
    }

    private static void DrawMediaGlyph(Graphics g, KeyCapKind kind, RectangleF r, Color ink)
    {
        using var brush = new SolidBrush(ink);
        float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, s = r.Width * 0.16f;

        void Triangle(float x, bool right) => g.FillPolygon(brush, right
            ? new[] { new PointF(x, cy - s), new PointF(x + s * 1.3f, cy), new PointF(x, cy + s) }
            : new[] { new PointF(x + s * 1.3f, cy - s), new PointF(x, cy), new PointF(x + s * 1.3f, cy + s) });

        switch (kind)
        {
            case KeyCapKind.MediaPrevious:
                g.FillRectangle(brush, cx - s * 1.6f, cy - s, s * 0.35f, 2 * s);
                Triangle(cx - s * 1.2f, right: false);
                Triangle(cx + s * 0.1f, right: false);
                break;
            case KeyCapKind.MediaNext:
                Triangle(cx - s * 1.4f, right: true);
                Triangle(cx - s * 0.1f, right: true);
                g.FillRectangle(brush, cx + s * 1.25f, cy - s, s * 0.35f, 2 * s);
                break;
            default: // play/pause
                Triangle(cx - s * 1.5f, right: true);
                g.FillRectangle(brush, cx + s * 0.1f, cy - s, s * 0.4f, 2 * s);
                g.FillRectangle(brush, cx + s * 0.8f, cy - s, s * 0.4f, 2 * s);
                break;
        }
    }

    private void DrawDial(Graphics g)
    {
        var center = DialCenter;
        float r = DialRadius, inner = r * 0.55f;
        var outer = new RectangleF(center.X - r, center.Y - r, 2 * r, 2 * r);
        var left = _keys.First(k => k.Kind == KeyCapKind.DialLeft);
        var right = _keys.First(k => k.Kind == KeyCapKind.DialRight);
        var press = _keys.First(k => k.Kind == KeyCapKind.DialPress);

        using (var fill = new SolidBrush(FillFor(left)))
            g.FillPie(fill, outer.X, outer.Y, outer.Width, outer.Height, 90, 180);
        using (var fill = new SolidBrush(FillFor(right)))
            g.FillPie(fill, outer.X, outer.Y, outer.Width, outer.Height, 270, 180);
        using (var groove = new Pen(BodyFill, 2))
        {
            g.DrawLine(groove, center.X, center.Y - r, center.X, center.Y + r);
            g.DrawEllipse(groove, center.X - inner - 2, center.Y - inner - 2, 2 * inner + 4, 2 * inner + 4);
        }
        using (var fill = new SolidBrush(FillFor(press)))
            g.FillEllipse(fill, center.X - inner, center.Y - inner, 2 * inner, 2 * inner);

        bool anyHover = _hover is { IsDial: true };
        using (var edge = new Pen(anyHover ? HoverEdge : KeyEdge, anyHover ? 2.5f : 1f))
            g.DrawEllipse(edge, outer);

        // "−" and "+" on the ring, a speaker in the middle.
        using var font = new Font(Font.FontFamily, 13f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        float ring = (r + inner) / 2;
        using (var ink = new SolidBrush(InkOn(FillFor(left))))
            g.DrawString("−", font, ink, new RectangleF(center.X - ring - 8, center.Y - 8, 16, 16), format);
        using (var ink = new SolidBrush(InkOn(FillFor(right))))
            g.DrawString("+", font, ink, new RectangleF(center.X + ring - 8, center.Y - 8, 16, 16), format);
        using (var ink = new SolidBrush(InkOn(FillFor(press))))
        {
            float s = inner * 0.45f;
            g.FillRectangle(ink, center.X - s * 1.1f, center.Y - s * 0.45f, s * 0.6f, s * 0.9f);
            g.FillPolygon(ink, new[]
            {
                new PointF(center.X - s * 0.6f, center.Y - s * 0.45f), new PointF(center.X + s * 0.3f, center.Y - s * 1.1f),
                new PointF(center.X + s * 0.3f, center.Y + s * 1.1f), new PointF(center.X - s * 0.6f, center.Y + s * 0.45f),
            });
        }
    }

    private static Color InkOn(Color fill) => fill == PressedFill ? Color.Black : Color.White;

    private static void DrawLegend(Graphics g, Font font, Brush brush, Brush dimBrush)
    {
        float y = LogicalHeight - Edge - LegendHeight + 8;
        float x = Edge + 4;
        foreach (var (color, text) in new[]
                 {
                     (BoundFill, "bound (hover to see)"), (KeyFill, "not bound (click to bind)"),
                     (PressedFill, "pressed now"), (HypershiftFill, "Hypershift key"),
                 })
        {
            using (var fill = new SolidBrush(color))
            using (var path = RoundedRect(new RectangleF(x, y + 1, 18, 15), 4))
                g.FillPath(fill, path);
            g.DrawString(text, font, brush, x + 24, y);
            x += 24 + g.MeasureString(text, font).Width + 22;
        }
        g.DrawString("Fn works inside the keyboard and can't be bound.", font, dimBrush, x, y);
    }

    private static GraphicsPath Ellipse(RectangleF r)
    {
        var path = new GraphicsPath();
        path.AddEllipse(r);
        return path;
    }

    private static GraphicsPath IsoEnterPath(RectangleF r)
    {
        // Upper part full width, lower part 0.25 units narrower on the left.
        float step = 0.25f * Unit, mid = r.Y + Unit - 6;
        var path = new GraphicsPath();
        path.AddPolygon(new[]
        {
            new PointF(r.Left, r.Top), new PointF(r.Right, r.Top), new PointF(r.Right, r.Bottom),
            new PointF(r.Left + step, r.Bottom), new PointF(r.Left + step, mid), new PointF(r.Left, mid),
        });
        return path;
    }

    private static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    // ---- interaction ----

    private string Describe(KeyCap key)
    {
        if (key.Kind == KeyCapKind.Internal)
            return "Fn\nHandled inside the keyboard (media and lighting shortcuts); Windows never sees it, so it can't be bound.";

        int vk = VkOf(key);
        string name = key.Kind switch
        {
            KeyCapKind.DialLeft => "Volume dial, turned left (Volume Down)",
            KeyCapKind.DialRight => "Volume dial, turned right (Volume Up)",
            KeyCapKind.DialPress => "Volume dial, pressed (Volume Mute)",
            _ => key.IsNumpad ? "Number pad " + (key.Label ?? KeyNames.Name(vk)) : KeyNames.Name(vk),
        };
        var lines = new List<string> { name };
        if (_hypershiftVk != 0 && InputRouter.VkMatches(_hypershiftVk, vk))
        {
            lines.Add("This is the Hypershift key: hold it to use the Hypershift layer.");
            return string.Join("\n", lines);
        }

        var bindings = DescribeBindings?.Invoke(vk) ?? [];
        if (bindings.Count == 0)
            lines.Add("not bound (works as usual) — click to bind");
        else
            lines.AddRange(bindings);

        if (key.Id == "NumEnter" || key.Id == "Enter")
            lines.Add("Both Enter keys send the same key, so they share bindings.");
        else if (key.IsNumpad && key.Label is { Length: 1 } && (char.IsDigit(key.Label[0]) || key.Label == "."))
            lines.Add("Bindings work while Num Lock is on (with it off, this key acts as an arrow/navigation key).");
        else if (key.Kind is KeyCapKind.DialLeft or KeyCapKind.DialRight)
            lines.Add("Each step of the dial counts as one key press.");
        return string.Join("\n", lines);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var hit = HitTest(e.Location);
        if (hit == _hover)
            return;
        _hover = hit;
        Cursor = hit is { Bindable: true } ? Cursors.Hand : Cursors.Default;
        if (hit is null)
            _toolTip.Hide(this);
        else
            _toolTip.Show(Describe(hit), this, e.X + 16, e.Y + 16);
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = null;
        _toolTip.Hide(this);
        Invalidate();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Left && HitTest(e.Location) is { Bindable: true } key)
            KeyClicked?.Invoke(VkOf(key));
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        _pressed.Clear();
        if (Visible)
            RefreshKeyMap();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _toolTip.Dispose();
        base.Dispose(disposing);
    }
}
