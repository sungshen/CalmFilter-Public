using System.Diagnostics;
using MotionSickness.Common;

namespace ControlCenter;

public sealed partial class MainForm
{
    private EmergencyCurtain? emergencyCurtain;

    private bool IsEmergencyCurtainOpen => emergencyCurtain is { IsDisposed: false };

    private void OpenEmergencyCurtain()
    {
        if (emergencyCurtain is { IsDisposed: false } existing)
        {
            existing.FadeIn();
            existing.Activate();
            return;
        }

        var target = targetPicker.SelectedItem as WindowChoice;
        Screen screen = target is not null && QuickFilterTargetPicker.IsAvailable(target.Handle)
            ? Screen.FromHandle(target.Handle)
            : Screen.FromRectangle(new Rectangle(locationBeforeMinimize ?? Location, Size));
        CloseQuickFilters(restoreFocus: false);

        var curtain = new EmergencyCurtain(screen.Bounds);
        emergencyCurtain = curtain;
        curtain.FormClosed += (_, _) => emergencyCurtain = null;
        // An unowned curtain remains visible when invoked while Control Center is minimized.
        curtain.Show();
        curtain.FadeIn();
        curtain.Activate();
    }

    private void CloseEmergencyCurtain() => emergencyCurtain?.FadeOut();

    private sealed class EmergencyCurtain : Form
    {
        private static readonly TimeSpan FadeInDuration = TimeSpan.FromSeconds(1.8);
        private static readonly TimeSpan FadeOutDuration = TimeSpan.FromSeconds(1.2);
        private readonly System.Windows.Forms.Timer fadeTimer = new() { Interval = 16 };
        private readonly Button restoreButton;
        private long fadeStarted;
        private TimeSpan fadeDuration;
        private double fadeFrom;
        private double fadeTo;
        private bool fadeClosing;

        public EmergencyCurtain(Rectangle bounds)
        {
            Text = "Emergency Screen Curtain";
            AccessibleName = Text;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            Bounds = bounds;
            BackColor = Color.Black;
            ForeColor = Color.FromArgb(218, 218, 218);
            Opacity = 0;
            Font = SystemFonts.MessageBoxFont;

            var content = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                BackColor = Color.Black
            };
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            content.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            content.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            var heading = new Label
            {
                Text = "Emergency screen curtain",
                Anchor = AnchorStyles.None,
                AutoSize = true,
                Font = new Font(Font.FontFamily, 18, FontStyle.Bold)
            };
            var description = new Label
            {
                Text = "Press Esc or select Restore screen when you are ready.",
                Anchor = AnchorStyles.None,
                AutoSize = true,
                Margin = new Padding(8, 8, 8, 16)
            };
            restoreButton = new Button
            {
                Text = "Restore screen",
                Anchor = AnchorStyles.None,
                AutoSize = true,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(22, 22, 22),
                Padding = new Padding(16, 4, 16, 4),
                UseVisualStyleBackColor = false
            };
            restoreButton.FlatAppearance.BorderColor = Color.FromArgb(80, 80, 80);
            restoreButton.Click += (_, _) => FadeOut();
            content.Controls.Add(heading, 0, 1);
            content.Controls.Add(description, 0, 2);
            content.Controls.Add(restoreButton, 0, 3);
            Controls.Add(content);
            CancelButton = restoreButton;
            restoreButton.DialogResult = DialogResult.None;
            ActiveControl = restoreButton;
            fadeTimer.Tick += AdvanceFade;
        }

        public void FadeIn() => BeginFade(1, FadeInDuration);

        public void FadeOut() => BeginFade(0, FadeOutDuration);

        private void BeginFade(double opacity, TimeSpan duration)
        {
            if (fadeTimer.Enabled && fadeTo == opacity) return;
            fadeFrom = Opacity;
            fadeTo = opacity;
            fadeDuration = duration * Math.Abs(fadeTo - fadeFrom);
            if (fadeDuration == TimeSpan.Zero)
            {
                FinishFade();
                return;
            }
            fadeStarted = Stopwatch.GetTimestamp();
            fadeTimer.Start();
        }

        private void AdvanceFade(object? sender, EventArgs e)
        {
            double progress = Stopwatch.GetElapsedTime(fadeStarted) / fadeDuration;
            if (progress >= 1)
            {
                FinishFade();
                return;
            }

            double eased = progress * progress * (3 - 2 * progress);
            Opacity = fadeFrom + (fadeTo - fadeFrom) * eased;
        }

        private void FinishFade()
        {
            fadeTimer.Stop();
            Opacity = fadeTo;
            if (fadeTo != 0) return;
            fadeClosing = true;
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (fadeClosing || e.CloseReason != CloseReason.UserClosing) return;
            e.Cancel = true;
            BeginInvoke((Action)FadeOut);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) fadeTimer.Dispose();
            base.Dispose(disposing);
        }
    }
}
