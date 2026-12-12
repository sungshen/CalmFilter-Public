using System.Drawing.Drawing2D;

namespace ControlCenter;

internal enum QuickFilterService { Display, Mouse, Fov }

internal sealed class QuickFilterWheel : Form
{
    private static readonly Color Outer = Color.FromArgb(16, 27, 45);
    private readonly WheelButton[] services;
    private readonly WheelButton close;
    private readonly Font labelFont;
    private readonly Font stateFont;
    private bool ready;
    private string? targetTitle;
    private QuickFilterService? warningService;
    private string? warningText;

    public event Action<QuickFilterService>? FilterRequested;
    public event Action? DismissRequested;

    public QuickFilterWheel(Rectangle area, int dpi)
    {
        int diameter = Math.Max(1, Math.Min((int)Math.Round(396 * dpi / 96.0), Math.Min(area.Width, area.Height) - 24));
        Text = "빠른 필터";
        AccessibleName = Text;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        DoubleBuffered = true;
        BackColor = Outer;
        ClientSize = new Size(diameter, diameter);
        Location = new Point(area.Left + (area.Width - diameter) / 2, area.Top + (area.Height - diameter) / 2);
        labelFont = new Font("Gulim", Math.Clamp(14f * diameter * 96 / (396 * dpi), 8, 14), FontStyle.Bold);
        stateFont = new Font("Gulim", Math.Clamp(9.5f * diameter * 96 / (396 * dpi), 7, 9.5f));

        using var circle = new GraphicsPath();
        circle.AddEllipse(new RectangleF(0, 0, diameter, diameter));
        Region = new Region(circle);

        float center = diameter * 0.5f;
        float outer = diameter * 0.478f;
        float inner = diameter * 0.209f;
        float labelRadius = diameter * 0.333f;
        string[] names = ["화면 보정", "마우스 보정", "FOV 보정"];
        services = new WheelButton[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            float angle = -90 + i * 120;
            double radians = angle * Math.PI / 180;
            var labelCenter = new PointF(center + labelRadius * (float)Math.Cos(radians),
                center + labelRadius * (float)Math.Sin(radians));
            using var wedge = CreateWedge(center, inner, outer, angle - 57, 114);
            var service = (QuickFilterService)i;
            var button = new WheelButton(names[i], wedge, labelCenter, labelFont, stateFont, isCenter: false);
            button.Click += (_, _) => FilterRequested?.Invoke(service);
            services[i] = button;
            Controls.Add(button);
        }

        using var hub = new GraphicsPath();
        float hubRadius = diameter * 0.181f;
        hub.AddEllipse(CircleBounds(center, hubRadius));
        close = new WheelButton("닫기", hub, new PointF(center, center), labelFont, stateFont, isCenter: true);
        close.SetState(false, "버튼을 떼세요");
        close.Click += (_, _) => DismissRequested?.Invoke();
        Controls.Add(close);
    }

    // Leave the button-up events with the originating window before requesting focus.
    protected override bool ShowWithoutActivation => true;

    public bool Arm()
    {
        if (ready) return false;
        ready = true;
        close.Enabled = true;
        close.SetState(false, targetTitle ?? "대상 창 없음");
        foreach (var button in services) button.Enabled = targetTitle is not null;
        return true;
    }

    public void SetStates(string? title, bool displayOn, bool mouseOn, bool fovOn)
    {
        targetTitle = title;
        if (ready) close.SetState(false, targetTitle ?? "대상 창 없음");
        SetService(QuickFilterService.Display, displayOn);
        SetService(QuickFilterService.Mouse, mouseOn);
        SetService(QuickFilterService.Fov, fovOn);
    }

    private void SetService(QuickFilterService service, bool active)
    {
        WheelButton button = services[(int)service];
        bool hasTarget = targetTitle is not null;
        button.Enabled = ready && hasTarget;
        if (active && warningService == service) warningService = null;
        string status = !hasTarget ? "대상 창 필요" : active ? "켜짐" :
            warningService == service ? warningText! : "꺼짐";
        button.SetState(hasTarget && active, status);
    }

    public void ShowUnavailable(QuickFilterService service, string message)
    {
        warningService = service;
        warningText = message;
        SetService(service, active: false);
    }

    protected override bool ProcessCmdKey(ref Message message, Keys keys)
    {
        if (keys == Keys.Escape)
        {
            DismissRequested?.Invoke();
            return true;
        }
        return base.ProcessCmdKey(ref message, keys);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var outline = new Pen(Color.FromArgb(77, 112, 141), 1.5f);
        e.Graphics.DrawEllipse(outline, 2, 2, ClientSize.Width - 4, ClientSize.Height - 4);
    }

    private static GraphicsPath CreateWedge(float center, float inner, float outer, float start, float sweep)
    {
        var path = new GraphicsPath();
        path.AddArc(CircleBounds(center, outer), start, sweep);
        path.AddArc(CircleBounds(center, inner), start + sweep, -sweep);
        path.CloseFigure();
        return path;
    }

    private static RectangleF CircleBounds(float center, float radius) =>
        new(center - radius, center - radius, radius * 2, radius * 2);

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            labelFont.Dispose();
            stateFont.Dispose();
        }
    }

    private sealed class WheelButton : Button
    {
        private readonly GraphicsPath path;
        private readonly PointF labelCenter;
        private readonly Font statusFont;
        private readonly bool isCenter;
        private bool active;
        private bool hovered;
        private string status = "";

        public WheelButton(string name, GraphicsPath shape, PointF textCenter,
            Font labelFont, Font statusFont, bool isCenter)
        {
            Text = AccessibleName = name;
            Font = labelFont;
            this.statusFont = statusFont;
            this.isCenter = isCenter;
            Cursor = Cursors.Hand;
            FlatStyle = FlatStyle.Flat;
            Enabled = false;
            RectangleF shapeBounds = shape.GetBounds();
            Bounds = Rectangle.FromLTRB((int)Math.Floor(shapeBounds.Left), (int)Math.Floor(shapeBounds.Top),
                (int)Math.Ceiling(shapeBounds.Right), (int)Math.Ceiling(shapeBounds.Bottom));
            labelCenter = new PointF(textCenter.X - Left, textCenter.Y - Top);
            path = (GraphicsPath)shape.Clone();
            using var transform = new Matrix();
            transform.Translate(-Left, -Top);
            path.Transform(transform);
            Region = new Region(path);
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        public void SetState(bool on, string description)
        {
            if (active == on && status == description) return;
            active = on;
            status = description;
            AccessibleDescription = description;
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovered = false;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            bool highlighted = Enabled && (hovered || Focused);
            Color fillColor = isCenter ? Color.FromArgb(27, 41, 63) :
                active ? Color.FromArgb(21, 78, 71) : Color.FromArgb(31, 49, 74);
            Color borderColor = highlighted || active ? Color.FromArgb(79, 231, 194) :
                Color.FromArgb(63, 90, 119);
            using var fill = new SolidBrush(fillColor);
            using var stroke = new Pen(borderColor, highlighted ? 3 : 2);
            e.Graphics.FillPath(fill, path);
            e.Graphics.DrawPath(stroke, path);

            Color textColor = Enabled ? Color.FromArgb(235, 246, 255) : Color.FromArgb(177, 195, 215);
            var midpoint = Point.Round(labelCenter);
            int labelOffset = status.Length == 0 ? 0 : -Font.Height / 3;
            DrawCentered(e.Graphics, Text, Font, textColor, midpoint.X, midpoint.Y + labelOffset);
            if (status.Length > 0 && isCenter)
            {
                int width = (int)(Width * 0.79);
                var titleBounds = new Rectangle(midpoint.X - width / 2, midpoint.Y + Font.Height / 3,
                    width, statusFont.Height + 3);
                TextRenderer.DrawText(e.Graphics, status, statusFont, titleBounds, Color.FromArgb(182, 203, 225),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            }
            else if (status.Length > 0)
                DrawCentered(e.Graphics, status, statusFont,
                    active ? Color.FromArgb(142, 250, 221) : Color.FromArgb(182, 203, 225),
                    midpoint.X, midpoint.Y + Font.Height * 2 / 3);
        }

        private static void DrawCentered(Graphics graphics, string text, Font font, Color color, int x, int y)
        {
            var size = TextRenderer.MeasureText(graphics, text, font, Size.Empty, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(graphics, text, font, new Point(x - size.Width / 2, y - size.Height / 2),
                color, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) path.Dispose();
            base.Dispose(disposing);
        }
    }
}
