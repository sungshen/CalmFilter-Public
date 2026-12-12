using System.Drawing.Drawing2D;
using System.Diagnostics;

namespace CalmFilter;

internal sealed class OverlayForm : Form
{
    private readonly IntPtr targetWindow;
    private readonly System.Windows.Forms.Timer followTimer = new() { Interval = 50 };
    private readonly System.Windows.Forms.Timer transitionTimer = new() { Interval = 16 };
    private readonly Stopwatch transitionClock = Stopwatch.StartNew();
    private double currentOpacity = 0.02;
    private double targetOpacity = 0.02;
    private Color currentColor = Color.FromArgb(244, 224, 190);
    private Color targetColor = Color.FromArgb(244, 224, 190);
    private double currentRed = 244;
    private double currentGreen = 224;
    private double currentBlue = 190;
    private double lastTransitionTime;

    public bool ShowReferencePoint { get; set; } = true;
    public int ReferenceSize { get; set; } = 10;
    public Color ReferenceColor { get; set; } = Color.White;

    public OverlayForm(IntPtr targetWindow)
    {
        this.targetWindow = targetWindow;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = currentColor;
        Opacity = currentOpacity;
        DoubleBuffered = true;
        followTimer.Tick += (_, _) => FollowTarget();
        transitionTimer.Tick += (_, _) => AnimateFilter();
        followTimer.Start();
        transitionTimer.Start();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams parameters = base.CreateParams;
            parameters.ExStyle |= (int)(NativeMethods.WsExTransparent | NativeMethods.WsExLayered |
                                        NativeMethods.WsExNoActivate | NativeMethods.WsExToolWindow);
            return parameters;
        }
    }

    protected override bool ShowWithoutActivation => true;

    public void SetFilter(Color color, double opacity, double colorReduction)
    {
        double tint = Math.Clamp(opacity, 0.02, 0.28) * (1 - colorReduction);
        targetOpacity = tint + colorReduction;
        int Blend(int channel) => (int)Math.Round((channel * tint + 128 * colorReduction) / targetOpacity);
        targetColor = Color.FromArgb(Blend(color.R), Blend(color.G), Blend(color.B));
    }

    private void AnimateFilter()
    {
        double now = transitionClock.Elapsed.TotalSeconds;
        double elapsed = Math.Clamp(now - lastTransitionTime, 0, 0.1);
        lastTransitionTime = now;
        if (elapsed <= 0) return;
        double colorResponse = 1 - Math.Exp(-elapsed / 1.4);
        double opacityResponse = 1 - Math.Exp(-elapsed / 1.0);
        currentRed += (targetColor.R - currentRed) * colorResponse;
        currentGreen += (targetColor.G - currentGreen) * colorResponse;
        currentBlue += (targetColor.B - currentBlue) * colorResponse;
        currentOpacity += (targetOpacity - currentOpacity) * opacityResponse;
        Color nextColor = Color.FromArgb((int)Math.Round(currentRed), (int)Math.Round(currentGreen), (int)Math.Round(currentBlue));
        if (nextColor != currentColor) { currentColor = nextColor; BackColor = currentColor; }
        if (Math.Abs(Opacity - currentOpacity) >= 0.0005) Opacity = currentOpacity;
        Invalidate();
    }

    private void FollowTarget()
    {
        if (!NativeMethods.IsWindow(targetWindow))
        {
            Close();
            return;
        }
        Visible = !NativeMethods.IsIconic(targetWindow);
        if (!Visible || !NativeMethods.GetWindowRect(targetWindow, out var rect)) return;
        var next = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        if (Bounds != next) Bounds = next;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!ShowReferencePoint) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        float centerX = ClientSize.Width / 2f;
        float centerY = ClientSize.Height / 2f;
        using var shadow = new Pen(Color.Black, 5);
        using var pen = new Pen(ReferenceColor, 3);
        e.Graphics.DrawEllipse(shadow, centerX - ReferenceSize, centerY - ReferenceSize, ReferenceSize * 2, ReferenceSize * 2);
        e.Graphics.DrawEllipse(pen, centerX - ReferenceSize, centerY - ReferenceSize, ReferenceSize * 2, ReferenceSize * 2);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            followTimer.Dispose();
            transitionTimer.Dispose();
            transitionClock.Stop();
        }
        base.Dispose(disposing);
    }
}
