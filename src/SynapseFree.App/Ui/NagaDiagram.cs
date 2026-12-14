using System.ComponentModel;
using System.Drawing.Drawing2D;
using SynapseFree.Core.Config;

namespace SynapseFree.App.Ui;

/// <summary>
/// A schematic drawing of the Naga Trinity: top view (wheel click, tilt, the two buttons behind the wheel) and the
/// thumb side with the selected side plate. Bound buttons are filled, the button being pressed lights up, hovering
/// shows the binding, and clicking raises <see cref="ButtonClicked"/>.
/// </summary>
internal sealed class NagaDiagram : Control
{
    private const float LogicalWidth = 540;
    private const float LogicalHeight = 290;

    private static readonly Color BodyFill = Color.FromArgb(46, 46, 50);
    private static readonly Color BodyEdge = Color.FromArgb(90, 90, 96);
    private static readonly Color ButtonFill = Color.FromArgb(70, 70, 76);
    private static readonly Color BoundFill = Color.FromArgb(52, 168, 36);
    private static readonly Color PressedFill = Color.FromArgb(255, 196, 0);
    private static readonly Color HoverEdge = Color.FromArgb(120, 200, 255);
    private static readonly Color Caption = Color.FromArgb(70, 70, 70);

    private readonly ToolTip _toolTip = new() { InitialDelay = 200, ReshowDelay = 100 };
    private readonly HashSet<int> _pressed = [];
    private int _hover;
    private SidePlateKind _plate = SidePlateKind.Twelve;
    private string _plateCaption = "";

    public NagaDiagram()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        Height = 300;
        Cursor = Cursors.Default;
    }

    /// <summary>Describes the binding for a Naga button on the shown plate, or null if unbound.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<int, string?>? DescribeBinding { get; set; }

    public event Action<int>? ButtonClicked;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public SidePlateKind Plate
    {
        get => _plate;
        set
        {
            _plate = value;
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string PlateCaption
    {
        get => _plateCaption;
        set
        {
            _plateCaption = value;
            Invalidate();
        }
    }

    public void SetPressed(int button, bool down)
    {
        if (down ? _pressed.Add(button) : _pressed.Remove(button))
            Invalidate();
    }

    // ---- geometry (logical coordinates) ----

    private enum Shape { Rect, Circle }

    private sealed record Hotspot(int Button, Shape Shape, RectangleF Bounds, string Label);

    private IEnumerable<Hotspot> Hotspots()
    {
        // Top view: wheel, tilt arrows, the two buttons behind the wheel.
        yield return new(NagaButton.WheelClick, Shape.Rect, new RectangleF(100, 46, 20, 46), "");
        yield return new(NagaButton.TiltLeft, Shape.Rect, new RectangleF(82, 56, 15, 26), "‹");
        yield return new(NagaButton.TiltRight, Shape.Rect, new RectangleF(123, 56, 15, 26), "›");
        yield return new(NagaButton.DpiUp, Shape.Rect, new RectangleF(99, 100, 22, 14), "");
        yield return new(NagaButton.DpiDown, Shape.Rect, new RectangleF(99, 118, 22, 14), "");

        switch (_plate)
        {
            case SidePlateKind.Twelve:
                // Phone-keypad layout, front of the mouse on the left.
                for (int i = 0; i < 12; i++)
                {
                    int row = i / 3, col = i % 3;
                    yield return new(i + 1, Shape.Rect, new RectangleF(318 + col * 42, 92 + row * 34, 38, 30), (i + 1).ToString());
                }
                break;
            case SidePlateKind.Seven:
                for (int i = 0; i < 7; i++)
                {
                    double angle = -Math.PI / 2 + i * 2 * Math.PI / 7;
                    float cx = 381 + (float)Math.Cos(angle) * 48, cy = 160 + (float)Math.Sin(angle) * 48;
                    yield return new(i + 1, Shape.Circle, new RectangleF(cx - 17, cy - 17, 34, 34), (i + 1).ToString());
                }
                break;
            default:
                yield return new(1, Shape.Rect, new RectangleF(322, 142, 54, 34), "1");
                yield return new(2, Shape.Rect, new RectangleF(386, 142, 54, 34), "2");
                break;
        }
    }

    private (float Scale, PointF Offset) Transform()
    {
        float scale = Math.Min(Width / LogicalWidth, Height / LogicalHeight);
        return (scale, new PointF((Width - LogicalWidth * scale) / 2, (Height - LogicalHeight * scale) / 2));
    }

    private int HitTest(Point p)
    {
        var (scale, offset) = Transform();
        var logical = new PointF((p.X - offset.X) / scale, (p.Y - offset.Y) / scale);
        foreach (var spot in Hotspots())
        {
            if (spot.Shape == Shape.Circle)
            {
                float dx = logical.X - (spot.Bounds.X + spot.Bounds.Width / 2), dy = logical.Y - (spot.Bounds.Y + spot.Bounds.Height / 2);
                if (dx * dx + dy * dy <= spot.Bounds.Width * spot.Bounds.Width / 4)
                    return spot.Button;
            }
            else if (spot.Bounds.Contains(logical))
            {
                return spot.Button;
            }
        }
        return 0;
    }

    // ---- painting ----

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        var (scale, offset) = Transform();
        g.TranslateTransform(offset.X, offset.Y);
        g.ScaleTransform(scale, scale);

        using var captionFont = new Font(Font.FontFamily, 9f, FontStyle.Bold);
        using var labelFont = new Font(Font.FontFamily, 9.5f, FontStyle.Bold);
        using var smallFont = new Font(Font.FontFamily, 7.5f);
        using var captionBrush = new SolidBrush(Caption);
        var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

        // Top view body.
        g.DrawString("Top", captionFont, captionBrush, new RectangleF(30, 0, 160, 18), center);
        using (var body = RoundedRect(new RectangleF(45, 22, 130, 262), 58))
        using (var fill = new SolidBrush(BodyFill))
        using (var edge = new Pen(BodyEdge, 2))
        using (var seam = new Pen(BodyEdge, 1.5f))
        {
            g.FillPath(fill, body);
            g.DrawPath(edge, body);
            g.DrawLine(seam, 110, 24, 110, 40);
            g.DrawLine(seam, 110, 138, 110, 150);
            g.DrawArc(seam, 45, 110, 130, 60, 200, 140);
        }
        using (var dim = new SolidBrush(Color.FromArgb(150, 150, 156)))
        {
            g.DrawString("L", smallFont, dim, new RectangleF(55, 70, 25, 16), center);
            g.DrawString("R", smallFont, dim, new RectangleF(140, 70, 25, 16), center);
            var right = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };
            var left = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center };
            g.DrawString("wheel ›", smallFont, captionBrush, new RectangleF(-20, 61, 62, 16), right);
            g.DrawString("‹ top\n   buttons", smallFont, captionBrush, new RectangleF(178, 100, 70, 32), left);
        }

        // Side view body and plate.
        g.DrawString(string.IsNullOrEmpty(_plateCaption) ? "Thumb side" : $"Thumb side — {_plateCaption}", captionFont, captionBrush,
            new RectangleF(230, 0, 310, 18), center);
        using (var side = RoundedRect(new RectangleF(250, 60, 280, 200), 80))
        using (var fill = new SolidBrush(BodyFill))
        using (var edge = new Pen(BodyEdge, 2))
        {
            g.FillPath(fill, side);
            g.DrawPath(edge, side);
        }
        using (var front = new SolidBrush(Color.FromArgb(150, 150, 156)))
        {
            g.DrawString("front", smallFont, front, new RectangleF(255, 150, 50, 16), center);
            g.DrawString("back", smallFont, front, new RectangleF(475, 150, 50, 16), center);
        }

        foreach (var spot in Hotspots())
            DrawButton(g, spot, labelFont, center);
    }

    private void DrawButton(Graphics g, Hotspot spot, Font font, StringFormat center)
    {
        bool bound = DescribeBinding?.Invoke(spot.Button) is not null;
        bool pressed = _pressed.Contains(spot.Button);
        var fillColor = pressed ? PressedFill : bound ? BoundFill : ButtonFill;
        using var fill = new SolidBrush(fillColor);
        using var edge = new Pen(spot.Button == _hover ? HoverEdge : BodyEdge, spot.Button == _hover ? 2.5f : 1.2f);

        if (spot.Shape == Shape.Circle)
        {
            g.FillEllipse(fill, spot.Bounds);
            g.DrawEllipse(edge, spot.Bounds);
        }
        else
        {
            using var path = RoundedRect(spot.Bounds, Math.Min(spot.Bounds.Width, spot.Bounds.Height) / 3);
            g.FillPath(fill, path);
            g.DrawPath(edge, path);
        }

        if (spot.Label.Length > 0)
        {
            using var text = new SolidBrush(pressed ? Color.Black : Color.White);
            g.DrawString(spot.Label, font, text, spot.Bounds, center);
        }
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

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int hit = HitTest(e.Location);
        if (hit == _hover)
            return;
        _hover = hit;
        Cursor = hit != 0 ? Cursors.Hand : Cursors.Default;
        if (hit == 0)
        {
            _toolTip.Hide(this);
        }
        else
        {
            string name = NagaButton.Name(hit);
            string binding = DescribeBinding?.Invoke(hit) ?? "not bound (does nothing) — click to bind";
            _toolTip.Show($"{name}\n{binding}", this, e.X + 16, e.Y + 16);
        }
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = 0;
        _toolTip.Hide(this);
        Invalidate();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        int hit = HitTest(e.Location);
        if (hit != 0 && e.Button == MouseButtons.Left)
            ButtonClicked?.Invoke(hit);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _toolTip.Dispose();
        base.Dispose(disposing);
    }
}
