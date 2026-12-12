using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace FovCorrection;

/// <summary>
/// Click-through window over the target that darkens the edges of the view with a soft elliptical
/// vignette. It uses per-pixel alpha (UpdateLayeredWindow), so the center stays fully clear.
/// </summary>
internal sealed class VignetteOverlay : Form
{
    private const float Feather = 0.38f;
    private const byte EdgeAlpha = 240;

    private Bitmap? canvas;
    private IntPtr memoryDc;
    private IntPtr bitmap;
    private IntPtr previousBitmap;
    private Rectangle lastBounds;
    private double drawnRestriction = -1;

    public VignetteOverlay()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams parameters = base.CreateParams;
            parameters.ExStyle |= NativeMethods.WsExLayered | NativeMethods.WsExTransparent | NativeMethods.WsExNoActivate |
                                  NativeMethods.WsExToolWindow | NativeMethods.WsExTopmost;
            return parameters;
        }
    }

    protected override bool ShowWithoutActivation => true;

    public void Conceal()
    {
        lastBounds = Rectangle.Empty;
        if (Visible) Hide();
    }

    /// <summary>Presents the vignette over <paramref name="bounds"/> when its opacity or bounds change.</summary>
    public bool Render(Rectangle bounds, double restriction)
    {
        if (bounds.Width < 8 || bounds.Height < 8) return false;
        if (!EnsureSurface(bounds.Size)) return false;

        bool redraw = Math.Abs(restriction - drawnRestriction) >= 0.003;
        if (redraw)
        {
            DrawMask(canvas!, restriction);
            drawnRestriction = restriction;
        }
        else if (bounds == lastBounds)
            return true;

        var size = new NativeMethods.NativeSize { Width = bounds.Width, Height = bounds.Height };
        var source = new NativeMethods.NativePoint();
        var destination = new NativeMethods.NativePoint { X = bounds.X, Y = bounds.Y };
        var blend = new NativeMethods.BlendFunction
        {
            BlendOp = NativeMethods.AcSrcOver,
            SourceConstantAlpha = 255,
            AlphaFormat = NativeMethods.AcSrcAlpha
        };
        bool presented = NativeMethods.UpdateLayeredWindow(Handle, IntPtr.Zero, ref destination, ref size,
            memoryDc, ref source, 0, ref blend, NativeMethods.UlwAlpha);
        lastBounds = presented ? bounds : Rectangle.Empty;
        return presented;
    }

    private static void DrawMask(Bitmap surface, double restriction)
    {
        using var g = Graphics.FromImage(surface);
        g.CompositingMode = CompositingMode.SourceCopy;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.FromArgb(EdgeAlpha, 0, 0, 0));
        // At restriction 0 the clear core of the ellipse reaches the window corners, so nothing is darkened.
        double scale = Math.Sqrt(2) / (1 - Feather) * (1 - Math.Clamp(restriction, 0, 0.95));
        float cx = surface.Width / 2f;
        float cy = surface.Height / 2f;
        float rx = (float)(cx * scale);
        float ry = (float)(cy * scale);
        using var path = new GraphicsPath();
        path.AddEllipse(cx - rx, cy - ry, rx * 2, ry * 2);
        using var brush = new PathGradientBrush(path)
        {
            CenterPoint = new PointF(cx, cy),
            InterpolationColors = new ColorBlend
            {
                Colors = [Color.FromArgb(EdgeAlpha, 0, 0, 0), Color.FromArgb(EdgeAlpha / 2, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(0, 0, 0, 0)],
                Positions = [0f, Feather * 0.45f, Feather, 1f]
            }
        };
        g.FillPath(brush, path);
    }

    private bool EnsureSurface(Size size)
    {
        if (canvas?.Size == size) return true;
        ReleaseSurface();
        var info = new NativeMethods.BitmapInfoHeader
        {
            Size = System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.BitmapInfoHeader>(),
            Width = size.Width,
            Height = -size.Height,
            Planes = 1,
            BitCount = 32
        };
        memoryDc = NativeMethods.CreateCompatibleDC(IntPtr.Zero);
        if (memoryDc != IntPtr.Zero)
        {
            bitmap = NativeMethods.CreateDIBSection(memoryDc, ref info, 0, out IntPtr bits, IntPtr.Zero, 0);
            if (bitmap != IntPtr.Zero)
            {
                previousBitmap = NativeMethods.SelectObject(memoryDc, bitmap);
                if (previousBitmap != IntPtr.Zero)
                {
                    // GDI+ draws directly into the reusable, top-down premultiplied DIB.
                    canvas = new Bitmap(size.Width, size.Height, size.Width * 4, PixelFormat.Format32bppPArgb, bits);
                    return true;
                }
            }
        }
        ReleaseSurface();
        return false;
    }

    private void ReleaseSurface()
    {
        canvas?.Dispose();
        canvas = null;
        if (previousBitmap != IntPtr.Zero) NativeMethods.SelectObject(memoryDc, previousBitmap);
        if (bitmap != IntPtr.Zero) NativeMethods.DeleteObject(bitmap);
        if (memoryDc != IntPtr.Zero) NativeMethods.DeleteDC(memoryDc);
        previousBitmap = bitmap = memoryDc = IntPtr.Zero;
        lastBounds = Rectangle.Empty;
        drawnRestriction = -1;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ReleaseSurface();
        base.Dispose(disposing);
    }
}
