using System.Text.Json;
using MotionSickness.Common;

namespace CalmFilter;

public sealed class MainForm : UserControl
{
    private const int ToggleHotkeyId = 1;
    private readonly ComboBox windows = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly ComboBox colorMode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 210 };
    private readonly Button refreshButton = new() { Text = "창 새로고침", AutoSize = true };
    private readonly TrackBar strength = new() { Minimum = 0, Maximum = 100, Value = 55, TickFrequency = 10, Width = 280 };
    private readonly NumericUpDown darkThreshold = new() { Minimum = 0, Maximum = 255, Value = 75, Width = 80 };
    private readonly CheckBox referencePoint = new() { Text = "화면 중앙 고정 기준점 표시", Checked = true, AutoSize = true };
    private readonly Button toggleButton = new() { Text = "색상 필터 켜기 (F7)", AutoSize = true };
    private readonly Button saveButton = new() { Text = "설정 저장", AutoSize = true };
    private readonly Label sceneLabel = new() { Text = "화면 분석: 대기 중", AutoSize = true };
    private readonly Label correctionLabel = new() { Text = "현재 보정: 없음", AutoSize = true, Font = new Font("Segoe UI", 10F, FontStyle.Bold) };
    private readonly Panel colorPreview = new() { Width = 56, Height = 26, BackColor = Color.FromArgb(244, 224, 190), BorderStyle = BorderStyle.FixedSingle };
    private readonly Label statusLabel = new() { Text = "대기 중", AutoSize = true };
    private readonly System.Windows.Forms.Timer analysisTimer = new() { Interval = 300 };
    private OverlayForm? overlay;
    private double integratedColorReduction;
    private bool analysisBusy;
    private SceneColorInfo? smoothedScene;
    public bool IntegratedMode { get; set; }
    public bool IsFilterEnabled => overlay is not null;
    public string SceneStatus => sceneLabel.Text;
    public string CorrectionStatus => correctionLabel.Text;

    public MainForm()
    {
        BackColor = Color.White;
        Font = new Font("Segoe UI", 10F);

        colorMode.Items.AddRange(ColorFilterModes.Names.ToArray());
        colorMode.SelectedIndex = 0;
        BuildInterface();
        LoadSettings();
        RefreshWindows();

        refreshButton.Click += (_, _) => RefreshWindows();
        toggleButton.Click += (_, _) => ToggleOverlay();
        saveButton.Click += (_, _) => SaveSettings();
        analysisTimer.Tick += async (_, _) => await AnalyzeSceneAsync();
        analysisTimer.Start();
    }

    private void BuildInterface()
    {
        var heading = new Label { Text = "Calm Filter", Font = new Font(Font.FontFamily, 20, FontStyle.Bold), AutoSize = true };
        var subheading = new Label { Text = "대상 화면을 인식해 색상과 밝기를 천천히 보정합니다", ForeColor = Color.DimGray, AutoSize = true };
        var windowRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true };
        windowRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        windowRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        windowRow.Controls.Add(windows, 0, 0);
        windowRow.Controls.Add(refreshButton, 1, 0);

        var modeRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        modeRow.Controls.Add(new Label { Text = "색상 보정 모드", AutoSize = true, Margin = new Padding(0, 6, 12, 0) });
        modeRow.Controls.Add(colorMode);
        var strengthRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        strengthRow.Controls.Add(new Label { Text = "보정 강도", AutoSize = true, Margin = new Padding(0, 8, 20, 0) });
        strengthRow.Controls.Add(strength);
        var darkRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        darkRow.Controls.Add(new Label { Text = "어두운 장면 기준", AutoSize = true, Margin = new Padding(0, 6, 12, 0) });
        darkRow.Controls.Add(darkThreshold);
        darkRow.Controls.Add(new Label { Text = "밝기 이하", AutoSize = true, Margin = new Padding(5, 6, 0, 0) });
        var analysisRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        analysisRow.Controls.Add(colorPreview);
        analysisRow.Controls.Add(sceneLabel);
        analysisRow.Controls.Add(correctionLabel);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        buttons.Controls.Add(toggleButton);
        buttons.Controls.Add(saveButton);
        var notice = new Label
        {
            Text = "색상은 0.3초마다 분석하고 부드럽게 전환하므로 화면이 깜박이지 않습니다.\nF7로 즉시 끌 수 있으며, 창 모드 또는 테두리 없는 창 모드에서 사용하세요.",
            ForeColor = Color.FromArgb(80, 80, 90), AutoSize = true
        };

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(20), RowCount = 12, ColumnCount = 1 };
        for (int i = 0; i < 11; i++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(heading);
        layout.Controls.Add(subheading);
        layout.Controls.Add(new Label { Text = "분석할 게임 또는 영상 창", Font = new Font(Font, FontStyle.Bold), AutoSize = true, Margin = new Padding(0, 18, 0, 4) });
        layout.Controls.Add(windowRow);
        layout.Controls.Add(modeRow);
        layout.Controls.Add(strengthRow);
        layout.Controls.Add(darkRow);
        layout.Controls.Add(referencePoint);
        layout.Controls.Add(analysisRow);
        layout.Controls.Add(buttons);
        layout.Controls.Add(statusLabel);
        layout.Controls.Add(notice);
        Controls.Add(layout);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (!IntegratedMode && !NativeMethods.RegisterHotKey(Handle, ToggleHotkeyId, NativeMethods.ModNoRepeat, (uint)Keys.F7))
            BeginInvoke(() => statusLabel.Text = "F7 단축키를 다른 앱이 사용 중입니다. 화면 버튼을 사용하세요.");
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        if (!IntegratedMode) NativeMethods.UnregisterHotKey(Handle, ToggleHotkeyId);
        base.OnHandleDestroyed(e);
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == NativeMethods.WmHotkey && message.WParam.ToInt32() == ToggleHotkeyId) ToggleOverlay();
        base.WndProc(ref message);
    }

    private void RefreshWindows()
    {
        IntPtr previous = (windows.SelectedItem as WindowChoice)?.Handle ?? IntPtr.Zero;
        IntPtr hostHandle = FindForm()?.Handle ?? Handle;
        var items = WindowCatalog.EnumerateTitledWindows(excludedHandle: hostHandle);
        WindowChoiceList.Replace(windows, items, previous);
    }

    public void UseSharedWindow(IntPtr handle)
    {
        if (overlay is not null) ToggleOverlay();
        RefreshWindows();
        windows.SelectedItem = windows.Items.Cast<WindowChoice>().FirstOrDefault(item => item.Handle == handle);
        windows.Enabled = false;
        refreshButton.Enabled = false;
        analysisTimer.Start();
    }

    public void ConfigureSharedWindow(IntPtr handle, string title)
    {
        if (overlay is not null) ToggleOverlay();
        analysisTimer.Stop();
        WindowChoiceList.ReplaceWithSingle(windows, handle, title);
        windows.Enabled = false;
        refreshButton.Enabled = false;
        analysisTimer.Start();
    }

    public void SetIntegratedOptions(int amount, int darkSceneThreshold, int modeIndex, bool showReferencePoint, int colorReduction = 0)
    {
        strength.Value = Math.Clamp(amount, strength.Minimum, strength.Maximum);
        darkThreshold.Value = Math.Clamp(darkSceneThreshold, (int)darkThreshold.Minimum, (int)darkThreshold.Maximum);
        colorMode.SelectedIndex = Math.Clamp(modeIndex, 0, colorMode.Items.Count - 1);
        referencePoint.Checked = showReferencePoint;
        integratedColorReduction = Math.Clamp(colorReduction, 0, 100) * 0.85 / 100;
    }

    public void SetFilterEnabled(bool enabled)
    {
        if (enabled != IsFilterEnabled) ToggleOverlay();
    }

    public void RefreshWindowChoices() => RefreshWindows();

    public void RequireSharedWindow()
    {
        analysisTimer.Stop();
        windows.SelectedIndex = -1;
        windows.Enabled = false;
        refreshButton.Enabled = false;
    }

    private void ToggleOverlay()
    {
        if (overlay is not null)
        {
            overlay.Close();
            overlay = null;
            toggleButton.Text = "색상 필터 켜기 (F7)";
            statusLabel.Text = "색상 필터 꺼짐";
            windows.Enabled = true;
            return;
        }
        if (windows.SelectedItem is not WindowChoice selected || !NativeMethods.IsWindow(selected.Handle))
        {
            MessageBox.Show(this, "분석할 창을 선택하세요.", "창 선택", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var newOverlay = new OverlayForm(selected.Handle);
        overlay = newOverlay;
        newOverlay.FormClosed += (_, _) => BeginInvoke(() =>
        {
            if (!ReferenceEquals(overlay, newOverlay)) return;
            overlay = null;
            toggleButton.Text = "색상 필터 켜기 (F7)";
            statusLabel.Text = "대상 창이 닫혀 필터를 종료했습니다.";
            windows.Enabled = true;
        });
        newOverlay.ShowReferencePoint = referencePoint.Checked;
        newOverlay.Show();
        windows.Enabled = false;
        toggleButton.Text = "색상 필터 끄기 (F7)";
        statusLabel.Text = "화면 인식 색상 보정 작동 중";
    }

    private async Task AnalyzeSceneAsync()
    {
        if (analysisBusy || windows.SelectedItem is not WindowChoice selected || !NativeMethods.IsWindow(selected.Handle)) return;
        analysisBusy = true;
        try
        {
            SceneColorInfo scene = await Task.Run(() => ScreenColorAnalyzer.Analyze(selected.Handle));
            if (!scene.CaptureSucceeded)
            {
                sceneLabel.Text = "화면 분석: 이 창의 화면을 읽을 수 없음";
                return;
            }
            smoothedScene = Smooth(smoothedScene, scene);
            var filter = CalculateFilter(smoothedScene);
            string sceneType = ClassifyScene(smoothedScene);
            sceneLabel.Text = $"인식: {sceneType} · 밝기 {smoothedScene.Brightness:0} · " +
                              $"어두운 영역 {smoothedScene.ShadowRatio:P0} · 대표색 신뢰도 {smoothedScene.Confidence:P0}";
            correctionLabel.Text = $"현재 보정: {filter.Description}";
            colorPreview.BackColor = smoothedScene.DominantColor;
            if (overlay is not null)
            {
                overlay.ShowReferencePoint = referencePoint.Checked;
                overlay.SetFilter(filter.Color, filter.Opacity, integratedColorReduction);
            }
        }
        finally { analysisBusy = false; }
    }

    private (Color Color, double Opacity, string Description) CalculateFilter(SceneColorInfo scene)
    {
        double amount = strength.Value / 100.0;
        var mode = (ColorFilterMode)Math.Max(0, colorMode.SelectedIndex);
        double threshold = (double)darkThreshold.Value;
        double darkness = Math.Clamp((threshold - scene.Brightness) / Math.Max(20, threshold), 0, 1);
        if (mode == ColorFilterMode.FixedWarm) return (Color.FromArgb(255, 205, 145), 0.04 + amount * 0.15, "따뜻한 색상");
        if (mode == ColorFilterMode.ReduceBlueLight)
        {
            var blueFilter = (Color.FromArgb(255, 190, 115), 0.04 + amount * 0.18, "청색 감소");
            return IntegratedMode ? LiftDarkTint(blueFilter, amount, darkness) : blueFilter;
        }
        if (mode == ColorFilterMode.NeutralGray) return (Color.FromArgb(128, 128, 128), 0.02 + amount * 0.16, "중립 회색");
        if (mode == ColorFilterMode.ReduceGlare) return ReduceGlare(scene, amount);
        if (mode is ColorFilterMode.BalanceRed or ColorFilterMode.BalanceGreen or ColorFilterMode.BalanceMagenta)
            return LiftDarkTint(BalanceTint(mode, scene, amount), amount, darkness);

        bool dark = scene.Brightness < threshold || scene.ShadowRatio > 0.58;
        if (mode == ColorFilterMode.LiftShadows || dark)
            return (Color.FromArgb(255, 239, 210), 0.03 + amount * (0.07 + darkness * 0.11), dark ? "암부 밝기·색온도 보정" : "약한 암부 보정");
        ColorFilterMode tint = ColorFilterModes.Recommend(scene.Red, scene.Green, scene.Blue);
        if (scene.Saturation > 0.16 && tint is (ColorFilterMode.BalanceRed or ColorFilterMode.BalanceGreen or ColorFilterMode.BalanceMagenta))
            return BalanceTint(tint, scene, amount);
        if (scene.BlueBias > 12 && scene.Saturation > 0.16)
        {
            double blueAmount = Math.Clamp(scene.BlueBias / 45.0, 0, 1);
            return (Color.FromArgb(255, 194, 125), 0.025 + amount * (0.05 + blueAmount * 0.11), "차가운 화면 온도 보정");
        }
        if (scene.Brightness > 185 || scene.HighlightRatio > 0.32)
            return (Color.FromArgb(72, 58, 45), 0.02 + amount * 0.08, "밝은 화면 눈부심 완화");
        return (Color.FromArgb(246, 228, 198), 0.025 + amount * 0.04, "중립 유지");
    }

    private static (Color Color, double Opacity, string Description) ReduceGlare(SceneColorInfo scene, double amount)
    {
        double highlights = Math.Clamp(Math.Max((scene.Brightness - 145) / 100, scene.HighlightRatio), 0, 1);
        return (Color.Black, 0.02 + amount * (0.04 + highlights * 0.16), "눈부심 완화");
    }

    private static (Color Color, double Opacity, string Description) BalanceTint(ColorFilterMode mode, SceneColorInfo scene, double amount)
    {
        var (tint, channelBias) = mode switch
        {
            ColorFilterMode.BalanceRed => (Color.FromArgb(145, 217, 222), scene.Red - Math.Max(scene.Green, scene.Blue)),
            ColorFilterMode.BalanceGreen => (Color.FromArgb(224, 157, 212), scene.Green - Math.Max(scene.Red, scene.Blue)),
            _ => (Color.FromArgb(156, 221, 156), Math.Min(scene.Red, scene.Blue) - scene.Green)
        };
        double bias = Math.Clamp(channelBias / 70, 0, 1);
        return (tint, 0.02 + amount * (0.04 + 0.14 * bias), ColorFilterModes.Names[(int)mode]);
    }

    private static (Color Color, double Opacity, string Description) LiftDarkTint(
        (Color Color, double Opacity, string Description) filter, double amount, double darkness)
    {
        if (darkness <= 0) return filter;
        return (BlendColor(filter.Color, Color.White, darkness * 0.6),
            filter.Opacity + amount * darkness * 0.06, filter.Description);
    }

    private static string ClassifyScene(SceneColorInfo scene)
    {
        if (scene.ShadowRatio > 0.65 || scene.Brightness < 58) return "매우 어두운 장면";
        if (scene.HighlightRatio > 0.35 || scene.Brightness > 190) return "고휘도 장면";
        ColorFilterMode tint = ColorFilterModes.Recommend(scene.Red, scene.Green, scene.Blue);
        if (scene.Saturation > 0.18 && tint == ColorFilterMode.BalanceMagenta) return "보라색이 강한 장면";
        if (scene.Saturation > 0.18 && tint == ColorFilterMode.BalanceGreen) return "녹색이 강한 장면";
        if (scene.BlueBias > 18 && scene.Saturation > 0.18) return "차가운 청색 장면";
        if (scene.WarmBias > 18 && scene.Saturation > 0.18) return "따뜻한 적색 장면";
        if (scene.Saturation < 0.12) return "저채도/회색 장면";
        return "균형 잡힌 색상 장면";
    }

    private static SceneColorInfo Smooth(SceneColorInfo? previous, SceneColorInfo current)
    {
        if (previous is null) return current;
        const double rate = 0.18;
        return new SceneColorInfo(
            previous.Brightness + (current.Brightness - previous.Brightness) * rate,
            previous.Red + (current.Red - previous.Red) * rate,
            previous.Green + (current.Green - previous.Green) * rate,
            previous.Blue + (current.Blue - previous.Blue) * rate,
            previous.ShadowRatio + (current.ShadowRatio - previous.ShadowRatio) * rate,
            previous.HighlightRatio + (current.HighlightRatio - previous.HighlightRatio) * rate,
            previous.Saturation + (current.Saturation - previous.Saturation) * rate,
            BlendColor(previous.DominantColor, current.DominantColor, rate),
            previous.Confidence + (current.Confidence - previous.Confidence) * rate,
            true);
    }

    private static Color BlendColor(Color previous, Color current, double rate) => Color.FromArgb(
        (int)(previous.R + (current.R - previous.R) * rate),
        (int)(previous.G + (current.G - previous.G) * rate),
        (int)(previous.B + (current.B - previous.B) * rate));

    private string SettingsPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CalmFilter", "settings.json");

    private void SaveSettings()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        var settings = new CalmSettings(strength.Value, (int)darkThreshold.Value, referencePoint.Checked, colorMode.SelectedItem?.ToString() ?? "자동 균형", 10, "White");
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        statusLabel.Text = "색상 보정 설정을 이 컴퓨터에 저장했습니다.";
    }

    private void LoadSettings()
    {
        if (!File.Exists(SettingsPath)) return;
        try
        {
            CalmSettings? settings = JsonSerializer.Deserialize<CalmSettings>(File.ReadAllText(SettingsPath));
            if (settings is null) return;
            strength.Value = Math.Clamp(settings.FilterStrength, strength.Minimum, strength.Maximum);
            darkThreshold.Value = Math.Clamp(settings.DarkSceneThreshold, (int)darkThreshold.Minimum, (int)darkThreshold.Maximum);
            referencePoint.Checked = settings.ShowReferencePoint;
            int modeIndex = colorMode.Items.IndexOf(settings.ColorMode);
            if (modeIndex >= 0) colorMode.SelectedIndex = modeIndex;
        }
        catch { statusLabel.Text = "저장 설정을 읽지 못해 기본값을 사용합니다."; }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            analysisTimer.Dispose();
            overlay?.Dispose();
        }
        base.Dispose(disposing);
    }
}
