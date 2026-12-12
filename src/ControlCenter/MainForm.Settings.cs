using System.Security.Cryptography;
using System.Text.Json;
using WindowRecorder;

namespace ControlCenter;

public sealed partial class MainForm
{
    private static readonly string DataDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MotionSicknessDetector");
    private static readonly string SettingsDirectory = Path.Combine(DataDirectory, "settings");
    private static readonly string SettingsPath = Path.Combine(SettingsDirectory, "current.json");
    private const string NoAnalysisReports = "데이터 탭에서 영상을 분석하거나 분석 결과를 저장하세요.";

    private readonly ComboBox autoFitReportPicker = new()
    {
        Location = new Point(16, 14), Width = 398, DropDownStyle = ComboBoxStyle.DropDownList,
        AccessibleName = "저장된 분석 결과", Font = BodyFont, FlatStyle = FlatStyle.Flat,
        BackColor = MainPanelSurface, ForeColor = TextMain
    };

    private readonly Label autoFitSummary = new()
    {
        Location = new Point(16, 98), Size = new Size(398, 99), ForeColor = TextMain,
        BackColor = Color.Transparent, Font = BodyFont
    };
    private readonly Label autoFitStatus = new()
    {
        Location = new Point(16, 200), Size = new Size(398, 49), ForeColor = TextMuted,
        BackColor = Color.Transparent, Font = BodyFont
    };
    private readonly TextBox settingsHex = new()
    {
        Location = new Point(16, 14), Size = new Size(398, 88), Multiline = true,
        ScrollBars = ScrollBars.Vertical, MaxLength = 8192, BackColor = MainPanelSurface, ForeColor = TextMain,
        AccessibleName = "보정 설정 HEX", Font = BodyFont, BorderStyle = BorderStyle.FixedSingle
    };
    private Dictionary<string, AutoFitAnalysis> autoFitAnalyses = new(StringComparer.OrdinalIgnoreCase);
    private bool fittingAnalyses;
    private bool applyingCorrectionSettings;
    private IntPtr autoFitTargetWindow;
    private int autoFitTargetRevision;

    private void BuildAutoFitPage()
    {
        var content = CreatePageContent();

        var fitCard = NewCard(430, 302);
        var loadAnalysis = AccentButton("선택한 결과 적용");
        loadAnalysis.Location = new Point(16, 49);
        loadAnalysis.Enabled = false;
        autoFitReportPicker.DropDown += (_, _) => RefreshAutoFitReports();
        autoFitReportPicker.SelectedIndexChanged += (_, _) =>
            loadAnalysis.Enabled = autoFitReportPicker.Enabled && autoFitReportPicker.SelectedItem is AnalysisReport;
        loadAnalysis.Click += async (_, _) =>
        {
            if (autoFitReportPicker.SelectedItem is not AnalysisReport report) return;
            loadAnalysis.Enabled = false;
            autoFitReportPicker.Enabled = false;
            try { await FitFromAnalysisAsync(report); }
            finally
            {
                if (!IsDisposed)
                {
                    autoFitReportPicker.Enabled = true;
                    loadAnalysis.Enabled = autoFitReportPicker.SelectedItem is AnalysisReport;
                }
            }
        };
        var addReports = QuietButton("분석 JSON 여러 개 추가");
        addReports.Location = new Point(16, 252);
        var clearReports = QuietButton("누적 초기화");
        clearReports.Location = new Point(252, 252);
        addReports.Click += async (_, _) =>
        {
            using var dialog = new OpenFileDialog
            {
                Filter = VideoAnalysisFile.DialogFilter, Multiselect = true,
                InitialDirectory = VideoAnalysisFile.DefaultDirectory,
                Title = "누적할 분석 결과 선택"
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            addReports.Enabled = clearReports.Enabled = loadAnalysis.Enabled = autoFitReportPicker.Enabled = false;
            try { await FitFromAnalysesAsync(dialog.FileNames); }
            finally
            {
                if (!IsDisposed)
                {
                    addReports.Enabled = clearReports.Enabled = autoFitReportPicker.Enabled = true;
                    loadAnalysis.Enabled = autoFitReportPicker.SelectedItem is AnalysisReport;
                }
            }
        };
        clearReports.Click += (_, _) =>
        {
            ClearAutoFitReports();
        };
        fitCard.Controls.AddRange([addReports, clearReports]);
        fitCard.Controls.AddRange([autoFitReportPicker, loadAnalysis, autoFitSummary, autoFitStatus]);

        var hexCard = NewCard(430, 186);
        var hexStatus = new Label
        {
            Location = new Point(16, 151), Size = new Size(398, 28), ForeColor = TextMuted,
            BackColor = Color.Transparent, Font = BodyFont
        };
        var importHex = QuietButton("HEX 가져오기");
        importHex.Location = new Point(16, 109);
        importHex.Click += (_, _) => RunSettingsAction("HEX 가져오기", () =>
        {
            ApplyCorrectionSettings(CorrectionSettings.ImportHex(settingsHex.Text));
            hexStatus.Text = "HEX 보정 설정을 적용했습니다.";
        });
        var exportHex = QuietButton("HEX 내보내기");
        exportHex.Location = new Point(173, 109);
        exportHex.Click += (_, _) =>
        {
            settingsHex.Text = CaptureCorrectionSettings().ExportHex();
            settingsHex.Focus();
            settingsHex.SelectAll();
            hexStatus.Text = "선택된 HEX를 복사해 공유할 수 있습니다.";
        };
        hexCard.Controls.AddRange([settingsHex, importHex, exportHex, hexStatus]);

        content.Controls.AddRange([
            CreateAccordionSection("영상 분석 기반 자동맞춤", fitCard),
            CreateAccordionSection("보정 설정 HEX", hexCard)
        ]);
        pages[2].Controls.Add(content);
    }

    private void RefreshAutoFitReports()
    {
        if (!autoFitReportPicker.Enabled) return;
        try
        {
            string? previous = (autoFitReportPicker.SelectedItem as AnalysisReport)?.Path;
            var reports = GetSavedAnalysisReports();

            if (autoFitReportPicker.Items.Cast<AnalysisReport>().SequenceEqual(reports))
            {
                if (reports.Length == 0) autoFitStatus.Text = NoAnalysisReports;
                return;
            }

            autoFitReportPicker.BeginUpdate();
            try
            {
                autoFitReportPicker.Items.Clear();
                autoFitReportPicker.Items.AddRange(reports);
                int previousIndex = Array.FindIndex(reports, report => report.Path == previous);
                autoFitReportPicker.SelectedIndex = reports.Length == 0 ? -1 : Math.Max(0, previousIndex);
            }
            finally { autoFitReportPicker.EndUpdate(); }
            if (reports.Length == 0) autoFitStatus.Text = NoAnalysisReports;
            else if (autoFitStatus.Text == NoAnalysisReports) autoFitStatus.Text = string.Empty;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            autoFitStatus.Text = "분석 결과 폴더를 읽지 못했습니다.";
        }
    }

    private static AnalysisReport[] GetSavedAnalysisReports()
    {
        Directory.CreateDirectory(VideoAnalysisFile.DefaultDirectory);
        return new DirectoryInfo(VideoAnalysisFile.DefaultDirectory).EnumerateFiles("*.json")
            .Concat(new DirectoryInfo(VideoAnalysisFile.StorageDirectory).EnumerateFiles("*.json"))
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .ThenBy(file => file.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(file => new AnalysisReport(file.FullName, file.DirectoryName == VideoAnalysisFile.DefaultDirectory
                ? file.Name : $"{file.Name} · 이전 폴더"))
            .ToArray();
    }

    private void ClearAutoFitReports()
    {
        autoFitTargetRevision++;
        autoFitAnalyses = new(StringComparer.OrdinalIgnoreCase);
        autoFitSummary.Text = string.Empty;
        autoFitStatus.Text = "누적 분석 목록을 초기화했습니다.";
        RecordSettingsChange();
    }

    private Task FitFromAnalysisAsync(AnalysisReport report) => FitFromAnalysesAsync([report.Path]);

    private async Task FitFromAnalysesAsync(IEnumerable<string> paths, bool showErrors = true)
    {
        if (fittingAnalyses)
        {
            if (showErrors) return;
            throw new InvalidOperationException("Auto-fit is already running.");
        }
        fittingAnalyses = true;
        int targetRevision = autoFitTargetRevision;
        try
        {
            autoFitStatus.Text = "분석 결과를 읽는 중입니다.";
            string[] selectedPaths = paths.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var loaded = await Task.Run(() => selectedPaths.ToDictionary(
                path => path, AutoFitAnalysis.Load, StringComparer.OrdinalIgnoreCase));
            if (IsDisposed || targetRevision != autoFitTargetRevision)
            {
                if (showErrors) return;
                throw new OperationCanceledException("The active auto-fit target changed.");
            }

            var combined = new Dictionary<string, AutoFitAnalysis>(autoFitAnalyses, StringComparer.OrdinalIgnoreCase);
            foreach (var entry in loaded) combined[entry.Key] = entry.Value;

            var unique = combined.GroupBy(entry => entry.Value.ContentHash)
                .Select(group => group.MaxBy(entry =>
                {
                    VideoAnalysis analysis = entry.Value.Analysis;
                    double confidence = CorrectionAutoFit.ReliableFovConfidence(analysis);
                    bool selectedFov = confidence > 0 && loaded.ContainsKey(entry.Key);
                    bool hasVideoFov = confidence > 0 && analysis.Fov.ModelVersion is FovPrediction.VideoModelVersion or FovPrediction.GpModelVersion;
                    return (selectedFov, hasVideoFov, confidence);
                }))
                .ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.OrdinalIgnoreCase);
            var analyses = unique.Values.Select(entry => entry.Analysis).ToArray();
            var alreadyApplied = autoFitAnalyses.Values.Select(entry => entry.ContentHash).ToHashSet();
            var added = unique.Values.Where(entry => !alreadyApplied.Contains(entry.ContentHash))
                .Select(entry => entry.Analysis).Where(analysis => analysis.Samples.Count > 0).ToArray();
            if (added.Length == 0)
            {
                autoFitStatus.Text = "새로 누적할 분석 샘플이 없습니다.";
                return;
            }
            var fit = await Task.Run(() => CorrectionAutoFit.Calculate(analyses));
            if (IsDisposed || targetRevision != autoFitTargetRevision)
            {
                if (showErrors) return;
                throw new OperationCanceledException("The active auto-fit target changed.");
            }
            if (!fit.HasSettings)
            {
                autoFitStatus.Text = "이 파일에 자동맞춤에 사용할 샘플이 없습니다.";
                return;
            }
            CorrectionSettings applied = fit.Accumulate(CaptureCorrectionSettings(), added);
            autoFitAnalyses = unique;
            ApplyCorrectionSettings(applied);
            UpdateAutoFitSummary(applied);
            double meanRisk = added.Average(report => report.AverageRisk);
            autoFitStatus.Text = $"새 결과 {added.Length}개 · 평균 위험도 {meanRisk:0.#}/100 (기준 50)";
        }
        catch (Exception exception)
        {
            if (IsDisposed || targetRevision != autoFitTargetRevision)
            {
                if (showErrors) return;
                throw;
            }
            autoFitStatus.Text = "분석 결과를 적용하지 못했습니다.";
            if (!showErrors) throw;
            ShowSettingsError("자동맞춤", exception);
        }
        finally
        {
            fittingAnalyses = false;
        }
    }

    private void UpdateAutoFitSummary(CorrectionSettings settings)
    {
        autoFitSummary.Text = autoFitAnalyses.Count == 0 ? string.Empty :
            $"누적 분석 {autoFitAnalyses.Count}개\n" +
            $"밝기 강도 {settings.BrightnessStrength}% · 색상 자극 완화 {settings.ColorStrength}%\n" +
            $"마우스 감도 {settings.MouseSensitivity}% · 상한 {settings.MouseMaximumSpeed:N0}\n" +
            $"FOV 시야 크기 {settings.FovZoom}";
    }

    private CorrectionSettings CaptureCorrectionSettings() => new()
    {
        BrightnessStrength = brightnessStrength.Value,
        DarkThreshold = (int)darkThreshold.Value,
        ColorModeIndex = colorModeIndex,
        ColorStrength = colorStrength.Value,
        ShowReferencePoint = referencePoint.Checked,
        MouseMaximumSpeed = mouseSpeedSlider.Value,
        MouseSensitivity = mouseSensitivitySlider.Value,
        MouseSmoothing = mouseSmoothing.Value,
        FovZoom = fov.Zoom
    };

    private void ApplyCorrectionSettings(CorrectionSettings settings)
    {
        applyingCorrectionSettings = true;
        try
        {
            brightnessStrength.Value = settings.BrightnessStrength;
            darkThreshold.Value = settings.DarkThreshold;
            colorModeIndex = settings.ColorModeIndex;
            colorStrength.Value = settings.ColorStrength;
            colorModeButton.Text = CalmFilter.ColorFilterModes.Names[colorModeIndex];
            referencePoint.Checked = settings.ShowReferencePoint;
            mouseSpeedSlider.Value = settings.MouseMaximumSpeed;
            mouseSensitivitySlider.Value = settings.MouseSensitivity;
            mouseSmoothing.Value = settings.MouseSmoothing;
            if (settings.FovZoom is int zoom)
                fov.Zoom = zoom;
        }
        finally
        {
            applyingCorrectionSettings = false;
        }
        ApplyColorSettings();
        ApplyMouseSettings();
        RecordSettingsChange();
    }

    private void ApplyMouseSettings()
    {
        mouse.SetMaximumSpeed(mouseSpeedSlider.Value);
        mouse.SetSensitivity(mouseSensitivitySlider.Value);
        mouse.SetSmoothing(mouseSmoothing.Value);
    }

    private void UpdateAutoFitTarget(IntPtr target)
    {
        if (target == autoFitTargetWindow) return;
        autoFitTargetWindow = target;
        autoFitTargetRevision++;
        autoFitAnalyses = new(StringComparer.OrdinalIgnoreCase);
        autoFitSummary.Text = string.Empty;
        autoFitStatus.Text = string.Empty;
    }

    private sealed record AnalysisReport(string Path, string DisplayName)
    {
        public override string ToString() => DisplayName;
    }

    private sealed record AutoFitAnalysis(VideoAnalysis Analysis, string ContentHash)
    {
        public static AutoFitAnalysis Load(string path)
        {
            VideoAnalysis analysis = VideoAnalysisFile.Load(path);
            // Exported copies and refreshed FOV labels can contain the same recorded measurements.
            byte[] content = JsonSerializer.SerializeToUtf8Bytes(new
            {
                analysis.FilePath,
                analysis.DurationSeconds,
                analysis.MouseSpeedUnit,
                analysis.Samples
            });
            return new AutoFitAnalysis(analysis, Convert.ToHexString(SHA256.HashData(content)));
        }
    }

    private void SaveCurrentSettings() => RunSettingsAction("현재 보정 설정 저장", () =>
    {
        CaptureCorrectionSettings().Save(SettingsPath);
        MessageBox.Show(drawerPopup, $"현재 보정 설정을 저장했습니다.\n{SettingsPath}",
            "보정 설정 저장", MessageBoxButtons.OK, MessageBoxIcon.Information);
    });

    private void LoadCurrentSettings() => RunSettingsAction("보정 설정 불러오기", () =>
    {
        string path = SettingsPath;
        if (!File.Exists(path))
        {
            Directory.CreateDirectory(SettingsDirectory);
            using var dialog = new OpenFileDialog
            {
                Title = "보정 설정 불러오기", Filter = "보정 설정 (*.json)|*.json",
                InitialDirectory = SettingsDirectory, RestoreDirectory = true
            };
            if (dialog.ShowDialog(drawerPopup) != DialogResult.OK) return;
            path = dialog.FileName;
        }
        ApplyCorrectionSettings(CorrectionSettings.Load(path));
        MessageBox.Show(drawerPopup, $"보정 설정을 적용했습니다.\n{path}",
            "보정 설정 불러오기", MessageBoxButtons.OK, MessageBoxIcon.Information);
    });

    private void RunSettingsAction(string title, Action action)
    {
        try { action(); }
        catch (Exception exception) { ShowSettingsError(title, exception); }
    }

    private void ShowSettingsError(string title, Exception exception) =>
        MessageBox.Show(drawerPopup.Visible ? drawerPopup : this, exception.GetBaseException().Message,
            title, MessageBoxButtons.OK, MessageBoxIcon.Error);
}
