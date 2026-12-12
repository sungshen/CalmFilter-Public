using FovCorrection;

namespace ControlCenter;

public sealed partial class MainForm
{
    private Control BuildStabilizationComparisonCard()
    {
        var card = NewCard(430, 108);
        var compare = AccentButton("안정화 전후 비교");
        compare.Location = new Point(16, 14);
        var cancel = QuietButton("취소");
        cancel.Location = new Point(193, 14);
        cancel.Visible = false;
        var progressBar = new ProgressBar
        {
            Location = new Point(16, 55), Size = new Size(396, 9), Visible = false,
            AccessibleName = "안정화 전후 비교 진행률"
        };
        var status = new Label
        {
            Location = new Point(16, 71), Size = new Size(396, 34), AutoEllipsis = true,
            ForeColor = TextMuted, BackColor = Color.Transparent,
            Text = "MP4 하나로 안정화 OFF와 ON을 비교합니다."
        };
        var table = new TableLayoutPanel
        {
            Location = new Point(16, 108), Size = new Size(398, 75),
            ColumnCount = 4, RowCount = 3, Visible = false, BackColor = Color.Transparent,
            AccessibleName = "안정화 전후 측정값"
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 164));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 78));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 78));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 3; i++) table.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        AddCell("지표", 0, 0);
        AddCell("OFF", 1, 0);
        AddCell("ON", 2, 0);
        AddCell("변화", 3, 0);
        AddCell("평균 위험도 (/100)", 0, 1);
        AddCell("흔들림 상위 5% 경계", 0, 2);
        Label[] risk = [AddCell("", 1, 1), AddCell("", 2, 1), AddCell("", 3, 1)];
        Label[] shake = [AddCell("", 1, 2), AddCell("", 2, 2), AddCell("", 3, 2)];

        CancellationTokenSource? active = null;
        string? lastPicked = null;
        cancel.Click += (_, _) =>
        {
            cancel.Enabled = false;
            active?.Cancel();
            status.Text = "비교를 취소하는 중…";
        };
        compare.Click += async (_, _) =>
        {
            if (active is not null) return;
            if (recorder.IsRecording || recorder.IsAnalyzing)
            {
                status.Text = "녹화나 분석이 끝난 뒤 비교해 주세요.";
                return;
            }
            string? suggested = lastPicked ?? recorder.OutputPath;
            using var dialog = new OpenFileDialog
            {
                Title = "안정화 전후를 비교할 MP4 선택",
                Filter = "MP4 동영상 (*.mp4)|*.mp4",
                CheckFileExists = true, RestoreDirectory = true,
                FileName = File.Exists(suggested) ? Path.GetFileName(suggested) : string.Empty,
                InitialDirectory = File.Exists(suggested) ? Path.GetDirectoryName(suggested)! :
                    Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)
            };
            if (dialog.ShowDialog(drawerPopup) != DialogResult.OK) return;

            lastPicked = dialog.FileName;
            using var cancellation = new CancellationTokenSource();
            active = cancellation;
            compare.Enabled = false;
            cancel.Visible = cancel.Enabled = progressBar.Visible = true;
            progressBar.Value = 0;
            status.Text = "안정화 전후 비교 중… 0%";
            card.Height = 108;
            table.Visible = false;
            var progress = new Progress<int>(percent =>
            {
                if (active != cancellation || cancellation.IsCancellationRequested || card.IsDisposed) return;
                progressBar.Value = percent;
                status.Text = $"안정화 전후 비교 중… {percent}%";
            });

            try
            {
                using var filter = new RecordingStabilizer();
                var result = await recorder.CompareStabilizationAsync(lastPicked, filter.ProcessFrame, progress, cancellation.Token);
                if (card.IsDisposed) return;
                SetRow(risk, result.Before.AverageRisk, result.After.AverageRisk);
                SetRow(shake, result.BeforeShakeP95, result.AfterShakeP95);
                status.Text = $"{Path.GetFileName(lastPicked)}\n{result.Before.Samples.Count:N0}개 샘플 · " +
                    (result.UsedMouseCounts ? "마우스 입력 기록 적용" : "화면 움직임으로 보정");
                table.Visible = true;
                card.Height = 191;
            }
            catch (OperationCanceledException)
            {
                if (!card.IsDisposed) status.Text = "비교를 취소했습니다.";
            }
            catch (Exception exception)
            {
                if (card.IsDisposed) return;
                status.Text = "비교를 완료하지 못했습니다.";
                MessageBox.Show(drawerPopup, exception.Message, "안정화 전후 비교", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                active = null;
                if (!card.IsDisposed)
                {
                    compare.Enabled = true;
                    cancel.Visible = progressBar.Visible = false;
                }
            }
        };

        card.Controls.AddRange([compare, cancel, progressBar, status, table]);
        return card;

        Label AddCell(string text, int column, int row)
        {
            var label = new Label
            {
                Text = text, Dock = DockStyle.Fill, Margin = Padding.Empty, AutoEllipsis = true,
                TextAlign = column == 0 ? ContentAlignment.MiddleLeft : ContentAlignment.MiddleRight,
                ForeColor = row == 0 ? TextMuted : TextMain
            };
            table.Controls.Add(label, column, row);
            return label;
        }

        static void SetRow(Label[] cells, double before, double after)
        {
            cells[0].Text = $"{before:0.0}";
            cells[1].Text = $"{after:0.0}";
            cells[2].Text = $"{after - before:+0.0;-0.0;0.0}";
        }
    }
}
