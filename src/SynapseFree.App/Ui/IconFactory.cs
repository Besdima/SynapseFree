using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace SynapseFree.App.Ui;

/// <summary>Draws the tray/window icon at runtime (a green or grey rounded square with an "R").</summary>
internal static class IconFactory
{
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public static Icon Create(bool paused, int size = 32)
    {
        using var bitmap = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            var fill = paused ? Color.FromArgb(120, 120, 120) : Color.FromArgb(68, 214, 44);
            using var path = RoundedRect(new RectangleF(1, 1, size - 2, size - 2), size / 5f);
            using var brush = new SolidBrush(Color.FromArgb(24, 24, 24));
            using var pen = new Pen(fill, size / 10f);
            g.FillPath(brush, path);
            g.DrawPath(pen, path);

            using var font = new Font("Segoe UI", size * 0.5f, FontStyle.Bold, GraphicsUnit.Pixel);
            using var textBrush = new SolidBrush(fill);
            var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("S", font, textBrush, new RectangleF(0, 1, size, size), format);
        }

        IntPtr handle = bitmap.GetHicon();
        try
        {
            return (Icon)Icon.FromHandle(handle).Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    private static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
