using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace WindowRecorder;

internal static class AnalysisTheme
{
    internal const string FontName = "Gulim";
    internal const double CautionRisk = 40;
    internal const double HighRisk = 55;

    internal static readonly Color Surface = Color.FromArgb(16, 27, 45);
    internal static readonly Color Card = Color.FromArgb(27, 41, 63);
    internal static readonly Color Inset = Color.FromArgb(20, 32, 51);
    internal static readonly Color Border = Color.FromArgb(45, 65, 91);
    internal static readonly Color Text = Color.FromArgb(223, 235, 249);
    internal static readonly Color Muted = Color.FromArgb(159, 179, 204);
    internal static readonly Color Accent = Color.FromArgb(79, 231, 194);
    internal static readonly Color AccentDark = Color.FromArgb(26, 82, 70);
    internal static readonly Color Warning = Color.FromArgb(242, 190, 79);
    internal static readonly Color Danger = Color.FromArgb(255, 96, 116);
    internal static readonly Color Grid = Color.FromArgb(42, 58, 78);
}

internal sealed class AnalysisForm : Form
{
    private readonly ToolTip analysisToolTip = new();

    public AnalysisForm(VideoAnalysis analysis)
    {
        Text = "MOTION SICKNESS · 3D 멀미 위험 분석";
        ClientSize = new Size(1060, 740);
        MinimumSize = new Size(820, 640);
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font(AnalysisTheme.FontName, 10F);
        BackColor = AnalysisTheme.Surface;
        ForeColor = AnalysisTheme.Text;

        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = AnalysisTheme.Surface,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(18, 14, 18, 12),
            Margin = Padding.Empty
        };
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 188));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 58));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 42));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        content.Controls.Add(BuildSummaryCard(analysis), 0, 0);
        content.Controls.Add(BuildTimelineCard(analysis), 0, 1);
        content.Controls.Add(BuildSegmentsCard(analysis), 0, 2);
        content.Controls.Add(BuildActions(analysis), 0, 3);
        Controls.Add(content);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            int enabled = 1;
            DwmSetWindowAttribute(Handle, 20, ref enabled, sizeof(int));
        }
        catch
        {
            // Older Windows versions can ignore the dark title-bar preference.
        }
    }

    private Control BuildSummaryCard(VideoAnalysis analysis)
    {
        var card = NewCard(new Padding(14, 10, 14, 10));
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = 1,
            RowCount = 3,
            Margin = Padding.Empty
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        var heading = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Color.Transparent, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 132));
        heading.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var headingText = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Margin = Padding.Empty };
        var mark = new Label
        {
            Text = "M",
            AutoSize = false,
            Location = new Point(0, 2),
            Size = new Size(26, 40),
            BackColor = AnalysisTheme.Accent,
            ForeColor = Color.FromArgb(13, 25, 39),
            Font = new Font(AnalysisTheme.FontName, 12F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleCenter
        };
        var headingLabel = new Label
        {
            Text = "3D 멀미 위험 분석",
            AutoSize = false,
            Location = new Point(38, 0),
            Height = 24,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            ForeColor = AnalysisTheme.Accent,
            Font = new Font(AnalysisTheme.FontName, 12.5F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };
        var fileLabel = new Label
        {
            Text = Path.GetFileName(analysis.FilePath),
            AutoSize = false,
            Location = new Point(38, 24),
            Height = 18,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            ForeColor = AnalysisTheme.Muted,
            Font = new Font(AnalysisTheme.FontName, 9F),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        };
        headingText.Controls.AddRange([mark, headingLabel, fileLabel]);
        headingText.Resize += (_, _) =>
        {
            headingLabel.Width = Math.Max(1, headingText.ClientSize.Width - headingLabel.Left);
            fileLabel.Width = Math.Max(1, headingText.ClientSize.Width - fileLabel.Left);
        };

        Color stateColor = RiskColor(analysis.PeakRisk);
        string stateText = analysis.PeakRisk >= AnalysisTheme.HighRisk ? "높은 위험" : analysis.PeakRisk >= AnalysisTheme.CautionRisk ? "주의 필요" : "낮은 위험";
        var stateBadge = new Label
        {
            Text = stateText,
            AutoSize = false,
            Dock = DockStyle.Fill,
            BackColor = analysis.PeakRisk >= AnalysisTheme.HighRisk
                ? Color.FromArgb(72, 43, 57)
                : analysis.PeakRisk >= AnalysisTheme.CautionRisk
                    ? Color.FromArgb(72, 61, 39)
                    : Color.FromArgb(32, 71, 65),
            ForeColor = stateColor,
            Font = new Font(AnalysisTheme.FontName, 10F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleCenter,
            Margin = new Padding(6, 5, 0, 5)
        };
        heading.Controls.Add(headingText, 0, 0);
        heading.Controls.Add(stateBadge, 1, 0);

        var metrics = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Color.Transparent, ColumnCount = 4, RowCount = 1, Margin = Padding.Empty };
        for (int i = 0; i < metrics.ColumnCount; i++) metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        metrics.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        metrics.Controls.Add(Metric("평균 위험도", $"{analysis.AverageRisk:0} / 100", RiskColor(analysis.AverageRisk)), 0, 0);
        metrics.Controls.Add(Metric("최고 위험도", $"{analysis.PeakRisk:0} / 100", RiskColor(analysis.PeakRisk)), 1, 0);
        metrics.Controls.Add(Metric("평균 입력 지연", analysis.EstimatedInputLag.HasValue ? $"{analysis.EstimatedInputLag:0} ms" : "자료 없음", AnalysisTheme.Text), 2, 0);
        metrics.Controls.Add(Metric("최대 화면 랙", analysis.PeakScreenLag.HasValue ? $"{analysis.PeakScreenLag:0} ms" : "감지 안 됨", AnalysisTheme.Text), 3, 0);

        string statsDescription = "Rec. 601 luma. 프레임 중앙 90%를 96px 너비로 축소해 계산하고, 가장 어두운/밝은 픽셀 각 5%를 제외한 평균입니다.";
        var stats = new Label
        {
            Dock = DockStyle.Fill,
            AutoEllipsis = true,
            ForeColor = AnalysisTheme.Muted,
            Font = new Font(AnalysisTheme.FontName, 8.8F),
            TextAlign = ContentAlignment.MiddleLeft,
            AccessibleDescription = statsDescription,
            Text = $"밝기 평균/분산 {analysis.AverageBrightness:0.0} / {analysis.BrightnessVariance:0.0}   ·   " +
                   $"B {analysis.AverageBlue:0.0}/{analysis.BlueVariance:0.0}  G {analysis.AverageGreen:0.0}/{analysis.GreenVariance:0.0}  R {analysis.AverageRed:0.0}/{analysis.RedVariance:0.0}\n" +
                   (analysis.MouseSpeedSampleCount > 0
                       ? $"마우스 평균 {analysis.AverageMouseSpeed:0.0} {analysis.MouseSpeedUnit} · 분산 {analysis.MouseSpeedVariance:0.0} ({analysis.MouseSpeedUnit})² (n={analysis.MouseSpeedSampleCount})"
                       : "마우스 기록 없음")
        };
        analysisToolTip.SetToolTip(stats, statsDescription);

        layout.Controls.Add(heading, 0, 0);
        layout.Controls.Add(metrics, 0, 1);
        layout.Controls.Add(stats, 0, 2);
        card.Controls.Add(layout);
        return card;
    }

    private Control BuildTimelineCard(VideoAnalysis analysis)
    {
        var card = NewCard(new Padding(14, 9, 14, 9));
        card.Margin = new Padding(0, 6, 0, 4);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Color.Transparent, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 31));

        var header = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Color.Transparent, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        header.Controls.Add(SectionTitle("위험도 타임라인"), 0, 0);
        header.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Text = "낮음 < 40   ·   주의 40–54   ·   높음 ≥ 55",
            ForeColor = AnalysisTheme.Muted,
            Font = new Font(AnalysisTheme.FontName, 9F),
            TextAlign = ContentAlignment.MiddleRight
        }, 1, 0);

        var timeline = new RiskTimeline
        {
            Analysis = analysis,
            Dock = DockStyle.Fill,
            MinimumSize = new Size(300, 140),
            Margin = new Padding(0, 2, 0, 2),
            AccessibleName = "3D 멀미 위험도 타임라인",
            AccessibleDescription = "그래프를 클릭하거나 방향키를 누르면 해당 시점의 위험도와 지연 수치를 표시합니다."
        };
        var selectedTime = new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = AnalysisTheme.Accent,
            Font = new Font(AnalysisTheme.FontName, 9.5F, FontStyle.Bold),
            Text = "그래프를 클릭하면 해당 시간의 세부 수치를 확인할 수 있습니다.",
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        };
        timeline.SampleSelected += sample =>
        {
            string inputLag = sample.InputLagMilliseconds.HasValue ? $"  ·  인풋렉 {sample.InputLagMilliseconds:0}ms" : "";
            string screenLag = sample.ScreenLagMilliseconds.HasValue ? $"  ·  화면 랙 {sample.ScreenLagMilliseconds:0}ms" : "";
            selectedTime.Text = $"{FormatPreciseTime(sample.TimeSeconds)}  ·  위험도 {sample.Risk:0}/100  ·  이동 {sample.Movement:0}  ·  회전 {sample.Rotation:0}  ·  흔들림 {sample.Shake:0}" +
                (sample.ColorStimulation is double color ? $"  ·  색상 자극 {color:0}/100" : "") + inputLag + screenLag;
        };

        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(timeline, 0, 1);
        layout.Controls.Add(selectedTime, 0, 2);
        card.Controls.Add(layout);
        return card;
    }

    private Control BuildSegmentsCard(VideoAnalysis analysis)
    {
        var card = NewCard(new Padding(14, 8, 14, 10));
        card.Margin = new Padding(0, 4, 0, 2);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Color.Transparent, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(SectionTitle("주의가 필요한 구간"), 0, 0);

        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            MultiSelect = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor = AnalysisTheme.Inset,
            BorderStyle = BorderStyle.None,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            GridColor = Color.FromArgb(35, 52, 75),
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single,
            ColumnHeadersHeight = 34,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            RowHeadersVisible = false,
            EnableHeadersVisualStyles = false,
            Font = new Font(AnalysisTheme.FontName, 9.5F),
            Margin = Padding.Empty
        };
        grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Color.FromArgb(31, 49, 74),
            ForeColor = AnalysisTheme.Text,
            Font = new Font(AnalysisTheme.FontName, 9F, FontStyle.Bold),
            Alignment = DataGridViewContentAlignment.MiddleLeft,
            Padding = new Padding(6, 0, 6, 0),
            SelectionBackColor = Color.FromArgb(31, 49, 74),
            SelectionForeColor = AnalysisTheme.Text
        };
        grid.DefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = AnalysisTheme.Inset,
            ForeColor = AnalysisTheme.Text,
            SelectionBackColor = AnalysisTheme.AccentDark,
            SelectionForeColor = Color.White,
            Padding = new Padding(6, 0, 6, 0),
            NullValue = "-"
        };
        grid.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle { BackColor = Color.FromArgb(23, 36, 56) };
        grid.RowTemplate.Height = 31;
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "time", HeaderText = "위험 구간", FillWeight = 23 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "risk", HeaderText = "최고 위험도", FillWeight = 17 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cause", HeaderText = "주요 원인", FillWeight = 60 });
        foreach (RiskSegment segment in analysis.RiskSegments)
        {
            AnalysisSample[] segmentSamples = analysis.Samples.Where(x => x.TimeSeconds >= segment.StartSeconds && x.TimeSeconds <= segment.EndSeconds).ToArray();
            int rowIndex = grid.Rows.Add(
                $"{FormatTime(segment.StartSeconds)} ~ {FormatTime(segment.EndSeconds)}",
                $"{segment.PeakRisk:0}/100",
                GetCauses(segmentSamples));
            grid.Rows[rowIndex].Cells[1].Style.ForeColor = RiskColor(segment.PeakRisk);
        }
        if (analysis.RiskSegments.Count == 0)
            grid.Rows.Add("뚜렷한 고위험 구간 없음", "-", "안정적인 화면 흐름");

        layout.Controls.Add(grid, 0, 1);
        card.Controls.Add(layout);
        return card;
    }

    private Control BuildActions(VideoAnalysis analysis)
    {
        var openButton = ActionButton("영상 파일 열기", primary: false);
        openButton.Enabled = IsVideoPath(analysis.FilePath);
        openButton.Click += (_, _) => OpenVideo(this, analysis.FilePath);

        var actionLayout = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Color.Transparent, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        actionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        actionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actionLayout.Controls.Add(new Label
        {
            Text = "그래프를 클릭하거나 ← → 키로 시간대를 이동할 수 있습니다.",
            Dock = DockStyle.Fill,
            ForeColor = AnalysisTheme.Muted,
            Font = new Font(AnalysisTheme.FontName, 9F),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        }, 0, 0);
        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 8, 0, 0),
            Margin = Padding.Empty
        };
        buttons.Controls.Add(openButton);
        actionLayout.Controls.Add(buttons, 1, 0);
        return actionLayout;
    }

    private static bool IsVideoPath(string? path) => path is not null && Path.IsPathFullyQualified(path) &&
        Path.GetExtension(path).ToLowerInvariant() is ".mp4" or ".avi" or ".mov" or ".mkv";

    private static void OpenVideo(IWin32Window owner, string path)
    {
        if (!IsVideoPath(path)) return;
        if (!File.Exists(path))
        {
            MessageBox.Show(owner, "영상 파일을 찾지 못했습니다.", "영상 파일 없음", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        try { using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception error) { MessageBox.Show(owner, $"영상 파일을 열지 못했습니다.\n\n{error.Message}", "파일 열기 실패", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private static AnalysisCard NewCard(Padding padding) => new()
    {
        Dock = DockStyle.Fill,
        BackColor = AnalysisTheme.Card,
        BorderColor = AnalysisTheme.Border,
        Padding = padding,
        Margin = new Padding(0, 2, 0, 4)
    };

    private static Control Metric(string label, string value, Color valueColor)
    {
        var panel = new Panel { Dock = DockStyle.Fill, BackColor = AnalysisTheme.Inset, Margin = new Padding(3, 2, 3, 2), Padding = new Padding(10, 2, 10, 2) };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Color.Transparent, RowCount = 2, ColumnCount = 1, Margin = Padding.Empty };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(new Label
        {
            Text = label,
            AutoSize = false,
            Dock = DockStyle.Fill,
            ForeColor = AnalysisTheme.Muted,
            Font = new Font(AnalysisTheme.FontName, 8.7F),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        }, 0, 0);
        layout.Controls.Add(new Label
        {
            Text = value,
            AutoSize = false,
            Dock = DockStyle.Fill,
            ForeColor = valueColor,
            Font = new Font(AnalysisTheme.FontName, 12.5F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        }, 0, 1);
        panel.Controls.Add(layout);
        return panel;
    }

    private static Label SectionTitle(string text) => new()
    {
        Text = text,
        Dock = DockStyle.Fill,
        ForeColor = AnalysisTheme.Accent,
        Font = new Font(AnalysisTheme.FontName, 10.8F, FontStyle.Bold),
        TextAlign = ContentAlignment.MiddleLeft
    };

    private static Button ActionButton(string text, bool primary)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            Height = 36,
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? AnalysisTheme.AccentDark : Color.FromArgb(31, 49, 74),
            ForeColor = AnalysisTheme.Text,
            Font = new Font(AnalysisTheme.FontName, 9.7F, primary ? FontStyle.Bold : FontStyle.Regular),
            Cursor = Cursors.Hand,
            Padding = new Padding(12, 0, 12, 0),
            Margin = new Padding(6, 0, 0, 0),
            UseVisualStyleBackColor = false
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(40, 116, 96) : Color.FromArgb(42, 67, 98);
        return button;
    }

    private static Color RiskColor(double risk) => risk >= AnalysisTheme.HighRisk ? AnalysisTheme.Danger : risk >= AnalysisTheme.CautionRisk ? AnalysisTheme.Warning : AnalysisTheme.Accent;

    private static string GetCauses(IReadOnlyList<AnalysisSample> samples)
    {
        if (samples.Count == 0) return "복합적인 화면 변화";
        var causes = new[]
        {
            ("빠른 화면 이동", samples.Average(x => x.Movement) / 25),
            ("카메라 회전", samples.Average(x => x.Rotation) / 55),
            ("화면 흔들림", samples.Average(x => x.Shake) / 80),
            ("고채도·눈부심", samples.Average(x => x.ColorStimulation.GetValueOrDefault()) / 100),
            ("밝기 급변", samples.Average(x => x.BrightnessChange) / 55),
            ("높은 인풋렉", samples.Where(x => x.InputLagMilliseconds.HasValue).Select(x => x.InputLagMilliseconds!.Value / 250).DefaultIfEmpty(0).Average()),
            ("화면 멈춤/프레임 랙", samples.Where(x => x.ScreenLagMilliseconds.HasValue).Select(x => x.ScreenLagMilliseconds!.Value / 500).DefaultIfEmpty(0).Average()),
            ("반복 급변/누적 자극", samples.Average(x => x.RepeatedMotionScore) / 100)
        };
        return string.Join(", ", causes.OrderByDescending(x => x.Item2).Take(2).Where(x => x.Item2 > 0.2).Select(x => x.Item1).DefaultIfEmpty("복합적인 화면 변화"));
    }

    internal static string FormatTime(double seconds) => TimeSpan.FromSeconds(Math.Max(0, seconds)).ToString(seconds >= 3600 ? @"hh\:mm\:ss" : @"mm\:ss");
    internal static string FormatPreciseTime(double seconds) => TimeSpan.FromSeconds(Math.Max(0, seconds)).ToString(seconds >= 3600 ? @"hh\:mm\:ss\.ff" : @"mm\:ss\.ff");

    protected override void Dispose(bool disposing)
    {
        if (disposing) analysisToolTip.Dispose();
        base.Dispose(disposing);
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int valueSize);
}

internal sealed class AnalysisCard : Panel
{
    public Color BorderColor { get; init; } = AnalysisTheme.Border;

    public AnalysisCard()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(BorderColor);
        e.Graphics.DrawRectangle(pen, 0, 0, Math.Max(0, Width - 1), Math.Max(0, Height - 1));
    }
}

internal sealed class RiskTimeline : Control
{
    private int selectedIndex = -1;

    public event Action<AnalysisSample>? SampleSelected;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public VideoAnalysis? Analysis { get; init; }

    public RiskTimeline()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = AnalysisTheme.Inset;
        ForeColor = AnalysisTheme.Text;
        Font = new Font(AnalysisTheme.FontName, 8.5F);
        Cursor = Cursors.Hand;
        TabStop = true;
        AccessibleRole = AccessibleRole.Chart;
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Analysis is null || Analysis.Samples.Count == 0) return;
        if (e.KeyCode == Keys.Left)
        {
            SelectSample(selectedIndex < 0 ? 0 : selectedIndex - 1);
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Right)
        {
            SelectSample(selectedIndex < 0 ? 0 : selectedIndex + 1);
            e.Handled = true;
        }
        else if (e.KeyCode is Keys.Enter or Keys.Space)
        {
            SelectSample(selectedIndex < 0 ? 0 : selectedIndex);
            e.Handled = true;
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        Focus();
        if (Analysis is null || Analysis.Samples.Count == 0) return;
        Rectangle plot = GetPlotRectangle();
        if (!plot.Contains(e.Location)) return;
        double clickedTime = Math.Clamp((e.X - plot.Left) / (double)plot.Width, 0, 1) * Analysis.DurationSeconds;
        SelectSample(FindNearestSample(clickedTime));
    }

    private int FindNearestSample(double time)
    {
        if (Analysis is null || Analysis.Samples.Count == 0) return -1;
        int low = 0;
        int high = Analysis.Samples.Count - 1;
        while (low < high)
        {
            int middle = low + (high - low) / 2;
            if (Analysis.Samples[middle].TimeSeconds < time) low = middle + 1;
            else high = middle;
        }
        if (low > 0 && Math.Abs(Analysis.Samples[low - 1].TimeSeconds - time) <= Math.Abs(Analysis.Samples[low].TimeSeconds - time))
            return low - 1;
        return low;
    }

    private void SelectSample(int index)
    {
        if (Analysis is null || Analysis.Samples.Count == 0) return;
        selectedIndex = Math.Clamp(index, 0, Analysis.Samples.Count - 1);
        SampleSelected?.Invoke(Analysis.Samples[selectedIndex]);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle plot = GetPlotRectangle();

        using (var framePen = new Pen(AnalysisTheme.Border))
            e.Graphics.DrawRectangle(framePen, 0, 0, Math.Max(0, Width - 1), Math.Max(0, Height - 1));

        if (Analysis is null || Analysis.Samples.Count == 0)
        {
            TextRenderer.DrawText(e.Graphics, "분석 표본이 없습니다.", Font, ClientRectangle, AnalysisTheme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        float RiskY(double risk) => plot.Bottom - (float)(risk / 100 * plot.Height);
        float highY = RiskY(AnalysisTheme.HighRisk);
        float cautionY = RiskY(AnalysisTheme.CautionRisk);
        using (var highBand = new SolidBrush(Color.FromArgb(18, AnalysisTheme.Danger)))
        using (var cautionBand = new SolidBrush(Color.FromArgb(14, AnalysisTheme.Warning)))
        using (var safeBand = new SolidBrush(Color.FromArgb(9, AnalysisTheme.Accent)))
        {
            e.Graphics.FillRectangle(highBand, plot.Left, plot.Top, plot.Width, highY - plot.Top);
            e.Graphics.FillRectangle(cautionBand, plot.Left, highY, plot.Width, cautionY - highY);
            e.Graphics.FillRectangle(safeBand, plot.Left, cautionY, plot.Width, plot.Bottom - cautionY);
        }

        using var gridPen = new Pen(AnalysisTheme.Grid);
        using var thresholdPen = new Pen(Color.FromArgb(120, AnalysisTheme.Warning)) { DashStyle = DashStyle.Dash };
        using var axisPen = new Pen(Color.FromArgb(84, 107, 136));
        for (int risk = 0; risk <= 100; risk += 25)
        {
            float y = RiskY(risk);
            e.Graphics.DrawLine(gridPen, plot.Left, y, plot.Right, y);
            TextRenderer.DrawText(e.Graphics, risk.ToString(), Font, new Rectangle(3, (int)y - 9, plot.Left - 8, 18), AnalysisTheme.Muted,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }
        e.Graphics.DrawLine(thresholdPen, plot.Left, highY, plot.Right, highY);

        int tickCount = Math.Clamp(plot.Width / 150, 3, 7);
        for (int i = 0; i <= tickCount; i++)
        {
            double time = Analysis.DurationSeconds * i / tickCount;
            float x = plot.Left + plot.Width * i / (float)tickCount;
            e.Graphics.DrawLine(gridPen, x, plot.Top, x, plot.Bottom);
            string tick = AnalysisForm.FormatTime(time);
            Size tickSize = TextRenderer.MeasureText(tick, Font);
            int textX = (int)Math.Clamp(x - tickSize.Width / 2f, plot.Left, plot.Right - tickSize.Width);
            TextRenderer.DrawText(e.Graphics, tick, Font, new Point(textX, plot.Bottom + 6), AnalysisTheme.Muted);
        }

        IReadOnlyList<AnalysisSample> displaySamples = GetDisplaySamples(plot.Width);
        PointF[] points = displaySamples.Select(sample => new PointF(
            plot.Left + (float)(sample.TimeSeconds / Math.Max(0.1, Analysis.DurationSeconds) * plot.Width),
            RiskY(sample.Risk))).ToArray();
        using var safePen = new Pen(AnalysisTheme.Accent, 2.5F) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var warningPen = new Pen(AnalysisTheme.Warning, 2.8F) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var dangerPen = new Pen(AnalysisTheme.Danger, 3F) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        for (int i = 1; i < points.Length; i++)
        {
            double risk = Math.Max(displaySamples[i - 1].Risk, displaySamples[i].Risk);
            e.Graphics.DrawLine(risk >= AnalysisTheme.HighRisk ? dangerPen : risk >= AnalysisTheme.CautionRisk ? warningPen : safePen, points[i - 1], points[i]);
        }
        if (points.Length == 1)
        {
            using var pointBrush = new SolidBrush(RiskColor(displaySamples[0].Risk));
            e.Graphics.FillEllipse(pointBrush, points[0].X - 3, points[0].Y - 3, 6, 6);
        }

        e.Graphics.DrawRectangle(axisPen, plot);
        if (selectedIndex >= 0 && selectedIndex < Analysis.Samples.Count)
            DrawSelection(e.Graphics, plot, Analysis.Samples[selectedIndex], RiskY(Analysis.Samples[selectedIndex].Risk));
    }

    private IReadOnlyList<AnalysisSample> GetDisplaySamples(int pixelWidth)
    {
        if (Analysis is null || Analysis.Samples.Count <= Math.Max(2, pixelWidth * 2))
            return Analysis?.Samples ?? Array.Empty<AnalysisSample>();

        int bucketCount = Math.Max(1, pixelWidth);
        var result = new List<AnalysisSample>(bucketCount * 2);
        for (int bucket = 0; bucket < bucketCount; bucket++)
        {
            int start = bucket * Analysis.Samples.Count / bucketCount;
            int end = Math.Max(start + 1, (bucket + 1) * Analysis.Samples.Count / bucketCount);
            AnalysisSample minimum = Analysis.Samples[start];
            AnalysisSample maximum = minimum;
            for (int i = start + 1; i < end; i++)
            {
                AnalysisSample sample = Analysis.Samples[i];
                if (sample.Risk < minimum.Risk) minimum = sample;
                if (sample.Risk > maximum.Risk) maximum = sample;
            }
            if (minimum.TimeSeconds <= maximum.TimeSeconds)
            {
                result.Add(minimum);
                if (!ReferenceEquals(minimum, maximum)) result.Add(maximum);
            }
            else
            {
                result.Add(maximum);
                result.Add(minimum);
            }
        }
        return result;
    }

    private void DrawSelection(Graphics graphics, Rectangle plot, AnalysisSample sample, float y)
    {
        float x = plot.Left + (float)(sample.TimeSeconds / Math.Max(0.1, Analysis!.DurationSeconds) * plot.Width);
        using var markerPen = new Pen(AnalysisTheme.Accent, 1.8F) { DashStyle = DashStyle.Dash };
        using var markerBrush = new SolidBrush(AnalysisTheme.Accent);
        graphics.DrawLine(markerPen, x, plot.Top, x, plot.Bottom);
        graphics.FillEllipse(markerBrush, x - 5, y - 5, 10, 10);

        string label = $"{AnalysisForm.FormatPreciseTime(sample.TimeSeconds)}   위험도 {sample.Risk:0}";
        SizeF labelSize = graphics.MeasureString(label, Font);
        float boxX = Math.Clamp(x - labelSize.Width / 2 - 7, plot.Left, plot.Right - labelSize.Width - 14);
        float boxY = Math.Max(plot.Top + 2, y - labelSize.Height - 18);
        var box = new RectangleF(boxX, boxY, labelSize.Width + 14, labelSize.Height + 8);
        using var boxBrush = new SolidBrush(Color.FromArgb(245, AnalysisTheme.Card));
        using var boxPen = new Pen(AnalysisTheme.Accent);
        graphics.FillRectangle(boxBrush, box);
        graphics.DrawRectangle(boxPen, box.X, box.Y, box.Width, box.Height);
        graphics.DrawString(label, Font, Brushes.White, box.X + 7, box.Y + 4);
    }

    private static Color RiskColor(double risk) => risk >= AnalysisTheme.HighRisk ? AnalysisTheme.Danger : risk >= AnalysisTheme.CautionRisk ? AnalysisTheme.Warning : AnalysisTheme.Accent;

    private Rectangle GetPlotRectangle()
    {
        float scale = DeviceDpi / 96F;
        int left = (int)Math.Ceiling(50 * scale);
        int top = (int)Math.Ceiling(18 * scale);
        int right = (int)Math.Ceiling(18 * scale);
        int bottom = (int)Math.Ceiling(42 * scale);
        return new Rectangle(left, top, Math.Max(1, Width - left - right), Math.Max(1, Height - top - bottom));
    }
}
