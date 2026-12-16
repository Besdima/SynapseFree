using System.ComponentModel;
using System.Drawing.Drawing2D;
using SynapseFree.Core.Config;

namespace SynapseFree.App.Ui;

/// <summary>
/// A schematic drawing of the Naga Trinity seen from above (cable at the top), laid out like the real mouse: the
/// wheel with its tilt arrows and the two buttons below it in the middle, and the selected side plate on the left
/// (thumb) side. Bound buttons are filled, the button being pressed lights up, hovering shows the binding, and
/// clicking raises <see cref="ButtonClicked"/>.
/// <para>
/// Button positions follow the real plates: the 12-button grid has 4 rows of 3 (1-2-3 at the front, 3-6-9-12 toward
/// the top of the mouse); the 7-button ring reads 1, 2, 3, 7, 6, 5, 4 clockwise from the top; the 2-button plate
/// has button 1 in front of button 2.
/// </para>
/// </summary>
internal sealed class NagaDiagram : Control
{
    private const float LogicalWidth = 600;
    private const float LogicalHeight = 470;

    private static readonly Color BodyFill = Color.FromArgb(38, 38, 42);
    private static readonly Color BodyEdge = Color.FromArgb(96, 96, 104);
    private static readonly Color PlateFill = Color.FromArgb(30, 30, 33);
    private static readonly Color ButtonFill = Color.FromArgb(72, 72, 78);
    private static readonly Color BoundFill = Color.FromArgb(52, 168, 36);
    private static readonly Color PressedFill = Color.FromArgb(255, 196, 0);
    private static readonly Color HoverEdge = Color.FromArgb(120, 200, 255);
    private static readonly Color Caption = Color.FromArgb(60, 60, 60);
    private static readonly Color Dim = Color.FromArgb(140, 140, 148);

    /// <summary>Clockwise order of the 7-button ring starting at the top, as numbered on the plate.</summary>
    private static readonly int[] SevenRingOrder = [1, 2, 3, 7, 6, 5, 4];

    private readonly ToolTip _toolTip = new() { InitialDelay = 200, ReshowDelay = 100 };
    private readonly HashSet<int> _pressed = [];
    private int _hover;
    private SidePlateKind _plate = SidePlateKind.Twelve;
    private string _plateCaption = "";

    public NagaDiagram()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        Height = 360;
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

    // ---- geometry (logical coordinates; the mouse points up, thumb side on the left) ----

    private enum Shape { Rect, Circle }

    private sealed record Hotspot(int Button, Shape Shape, RectangleF Bounds, string Label);

    private IEnumerable<Hotspot> Hotspots()
    {
        // Top of the mouse: the wheel (click), its tilt arrows, and the two buttons in a line below it.
        yield return new(NagaButton.WheelClick, Shape.Rect, new RectangleF(212, 80, 26, 76), "");
        yield return new(NagaButton.TiltLeft, Shape.Rect, new RectangleF(190, 104, 16, 28), "‹");
        yield return new(NagaButton.TiltRight, Shape.Rect, new RectangleF(244, 104, 16, 28), "›");
        yield return new(NagaButton.DpiUp, Shape.Rect, new RectangleF(216, 170, 18, 34), "");
        yield return new(NagaButton.DpiDown, Shape.Rect, new RectangleF(216, 210, 18, 34), "");

        switch (_plate)
        {
            case SidePlateKind.Twelve:
                // 4 rows of 3: row 1-2-3 nearest the front, 10-11-12 at the back; each row rises slightly toward
                // the top of the mouse, like the real grid seen from above.
                for (int row = 0; row < 4; row++)
                {
                    for (int col = 0; col < 3; col++)
                    {
                        int number = row * 3 + col + 1;
                        float x = 44 + col * 36 + row * 3;
                        float y = 226 + row * 42 - col * 6;
                        yield return new(number, Shape.Rect, new RectangleF(x, y, 33, 37), number.ToString());
                    }
                }
                break;

            case SidePlateKind.Seven:
                for (int i = 0; i < SevenRingOrder.Length; i++)
                {
                    double angle = (-90 + i * 360.0 / 7) * Math.PI / 180;
                    float cx = SevenCenter.X + (float)Math.Cos(angle) * 50, cy = SevenCenter.Y + (float)Math.Sin(angle) * 50;
                    int number = SevenRingOrder[i];
                    yield return new(number, Shape.Circle, new RectangleF(cx - 18, cy - 18, 36, 36), number.ToString());
                }
                break;

            default:
                // Two large buttons, one in front of the other.
                yield return new(1, Shape.Rect, new RectangleF(46, 234, 44, 72), "1");
                yield return new(2, Shape.Rect, new RectangleF(50, 312, 44, 72), "2");
                break;
        }
    }

    private static readonly PointF SevenCenter = new(106, 306);

    private static GraphicsPath BodyPath()
    {
        var path = new GraphicsPath();
        path.AddBezier(118, 70, 140, 36, 180, 22, 225, 22);   // front-left to front-centre
        path.AddBezier(225, 22, 272, 22, 316, 56, 326, 120);  // front-centre to front-right
        path.AddBezier(326, 120, 338, 200, 342, 300, 332, 360); // right side
        path.AddBezier(332, 360, 320, 430, 270, 458, 214, 458); // back, right half
        path.AddBezier(214, 458, 150, 458, 92, 440, 64, 400);   // back, left half
        path.AddBezier(64, 400, 32, 356, 28, 262, 52, 205);     // thumb side (where the plate sits)
        path.AddBezier(52, 205, 70, 150, 92, 100, 118, 70);     // up to the front-left
        path.CloseFigure();
        return path;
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

        using var titleFont = new Font(Font.FontFamily, 13f, FontStyle.Bold);
        using var labelFont = new Font(Font.FontFamily, 9.5f, FontStyle.Bold);
        using var smallFont = new Font(Font.FontFamily, 8f);
        using var legendFont = new Font(Font.FontFamily, 11f);
        using var captionBrush = new SolidBrush(Caption);
        using var dimBrush = new SolidBrush(Dim);
        var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

        // Cable and body.
        using (var cable = new Pen(Color.FromArgb(60, 60, 66), 5))
            g.DrawLine(cable, 225, 0, 225, 24);
        using (var body = BodyPath())
        using (var fill = new SolidBrush(BodyFill))
        using (var edge = new Pen(BodyEdge, 2))
        {
            g.FillPath(fill, body);
            g.DrawPath(edge, body);
        }

        // Seams: the channel between the left and right buttons, and the short line below the top buttons.
        using (var seam = new Pen(Color.FromArgb(70, 70, 78), 1.5f))
        {
            g.DrawLine(seam, 225, 24, 225, 78);
            g.DrawLine(seam, 225, 248, 225, 268);
            g.DrawBezier(seam, 76, 196, 130, 214, 180, 236, 206, 246);
        }
        g.DrawString("L", smallFont, dimBrush, new RectangleF(140, 90, 30, 16), center);
        g.DrawString("R", smallFont, dimBrush, new RectangleF(272, 90, 30, 16), center);

        // The side plate area behind its buttons.
        using (var plate = new SolidBrush(PlateFill))
        {
            if (_plate == SidePlateKind.Seven)
            {
                g.FillEllipse(plate, SevenCenter.X - 76, SevenCenter.Y - 76, 152, 152);
                using var pad = new SolidBrush(Color.FromArgb(52, 52, 58));
                g.FillEllipse(pad, SevenCenter.X - 26, SevenCenter.Y - 26, 52, 52);
            }
            else
            {
                using var area = _plate == SidePlateKind.Two
                    ? RoundedRect(new RectangleF(38, 222, 68, 174), 18)
                    : RoundedRect(new RectangleF(38, 214, 128, 182), 18);
                g.FillPath(plate, area);
            }
        }

        foreach (var spot in Hotspots())
            DrawButton(g, spot, labelFont, center);

        // Legend and orientation on the right.
        float lx = 368;
        g.DrawString(string.IsNullOrEmpty(_plateCaption) ? "Side plate" : _plateCaption, titleFont, captionBrush, lx, 36);
        g.DrawString("Seen from above, cable at the top.\nSide buttons are on the left (thumb) side.", legendFont, dimBrush, lx, 66);
        DrawLegend(g, lx, 132, BoundFill, "bound (hover to see what it does)", legendFont, captionBrush);
        DrawLegend(g, lx, 162, ButtonFill, "not bound (click to bind)", legendFont, captionBrush);
        DrawLegend(g, lx, 192, PressedFill, "pressed on the mouse right now", legendFont, captionBrush);
        g.DrawString("Top: wheel click, tilt ‹ ›, and the\ntwo buttons below the wheel.", legendFont, dimBrush, lx, 232);
    }

    private static void DrawLegend(Graphics g, float x, float y, Color color, string text, Font font, Brush brush)
    {
        using var fill = new SolidBrush(color);
        using var path = RoundedRect(new RectangleF(x, y + 2, 18, 16), 4);
        g.FillPath(fill, path);
        g.DrawString(text, font, brush, x + 26, y);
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
