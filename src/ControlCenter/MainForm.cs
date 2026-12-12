using MotionSickness.Common;

namespace ControlCenter;

public sealed partial class MainForm : Form
{
    // Gulim is installed on Windows and keeps Korean glyphs crisp at pixel-style sizes.
    private const string UiFont = "Gulim";
    private static readonly Color MainPanelSurface = Color.FromArgb(16, 27, 45);
    private static readonly Color Card = Color.FromArgb(27, 41, 63);
    private static readonly Color TransparentSurface = Color.FromArgb(1, 2, 3);
    private static readonly Color TextMain = Color.FromArgb(223, 235, 249);
    private static readonly Color TextMuted = Color.FromArgb(159, 179, 204);
    private static readonly Color Accent = Color.FromArgb(79, 231, 194);
    private static readonly Font BodyFont = new(UiFont, 10.5F);
    private static readonly Font CardTitleFont = new(UiFont, 11.5F, FontStyle.Bold);

    private readonly TableLayoutPanel shell = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = Padding.Empty, Margin = Padding.Empty };
    private readonly ComboBox targetPicker = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, IntegralHeight = false, Font = new Font(UiFont, 10.5F) };
    private readonly Label targetMessage = new() { AutoSize = true, ForeColor = TextMuted, Font = new Font(UiFont, 9.5F) };
    private readonly Button refreshButton = new() { Text = "↻", Width = 34, Height = 32, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand };
    private readonly Button correctionToggle = new() { Text = "전체 켜기", Width = 146, Height = 32, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, Enabled = false, UseVisualStyleBackColor = false, AccessibleName = "모든 보정 켜기", TextAlign = ContentAlignment.MiddleCenter, Margin = Padding.Empty, Padding = Padding.Empty };
    private readonly Button[] tabs = new Button[5];
    private readonly Panel drawer = new() { Dock = DockStyle.Fill, BackColor = TransparentSurface, Visible = false, Margin = Padding.Empty };
    private readonly SettingsDrawer drawerPopup = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ShowInTaskbar = false, BackColor = TransparentSurface, TransparencyKey = TransparentSurface, TopMost = true };
    private readonly Panel[] pages = new Panel[5];
    private readonly FlowLayoutPanel correctionContent = CreatePageContent();
    private readonly List<AccordionSection> integratedSections = new();
    private readonly FovCorrection.FovView fov = new(useExternalMouseInput: true) { Dock = DockStyle.Fill };
    private readonly Panel recordingPage = new() { Dock = DockStyle.Fill, BackColor = Color.Transparent, Visible = false };
    private readonly Panel dataPage = new() { Dock = DockStyle.Fill, BackColor = Color.Transparent, Visible = false };
    private readonly Panel backendHost = new() { Visible = true, Size = new Size(1, 1), Location = new Point(-2, -2) };
    private readonly WindowRecorder.MainForm recorder = new() { IntegratedMode = true };
    private readonly CalmFilter.MainForm calm = new() { IntegratedMode = true };
    private readonly MouseSmootherWindows.MainForm mouse = new() { IntegratedMode = true };
    private readonly TrackBar brightnessStrength = new() { Minimum = 0, Maximum = 100, Value = 55, TickFrequency = 100, TickStyle = TickStyle.BottomRight, Width = 230, Height = 45, BackColor = Card };
    private readonly TrackBar colorStrength = new() { Minimum = 0, Maximum = 100, TickFrequency = 100, TickStyle = TickStyle.BottomRight, Width = 230, Height = 45, BackColor = Card };
    private readonly NumericUpDown darkThreshold = new() { Minimum = CorrectionSettings.MinBrightness, Maximum = CorrectionSettings.MaxBrightness, Value = 75, Width = 82, Font = BodyFont, BackColor = MainPanelSurface, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle, TextAlign = HorizontalAlignment.Center };
    private readonly Button colorModeButton = new() { Width = 240, Height = 30, FlatStyle = FlatStyle.Flat, Font = BodyFont, BackColor = Card, ForeColor = TextMain, Text = "자동 균형", TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 28, 0), Cursor = Cursors.Hand, UseVisualStyleBackColor = false };
    private readonly ContextMenuStrip colorModeMenu = new() { BackColor = Card, ForeColor = TextMain, Font = BodyFont, ShowImageMargin = false };
    private int colorModeIndex;
    private readonly CheckBox referencePoint = new() { Text = "중앙 기준점 표시", Checked = true, AutoSize = true, ForeColor = TextMain, BackColor = Color.Transparent, Font = BodyFont };
    private readonly Button colorFilterButton;
    private readonly TrackBar mouseSpeedSlider = new() { Minimum = CorrectionSettings.MinMouseSpeed, Maximum = CorrectionSettings.MaxMouseSpeed, Value = 5000, TickFrequency = 19950, TickStyle = TickStyle.BottomRight, Width = 230, Height = 45, BackColor = Card };
    private readonly TrackBar mouseSensitivitySlider = new() { Minimum = CorrectionSettings.MinMouseSensitivity, Maximum = CorrectionSettings.MaxMouseSensitivity, Value = 100, TickFrequency = 290, TickStyle = TickStyle.BottomRight, Width = 230, Height = 45, BackColor = Card };
    private readonly Label mouseSpeedValue = new() { AutoSize = true, ForeColor = Accent, Font = BodyFont };
    private readonly TrackBar mouseSmoothing = new() { Minimum = 0, Maximum = 100, Value = 0, TickFrequency = 100, TickStyle = TickStyle.BottomRight, Width = 230, Height = 45, BackColor = Card };
    private readonly Button mouseToggleButton;
    private readonly CheckBox cursorCapture = new() { Text = "마우스 커서 포함", Checked = true, AutoSize = true, ForeColor = TextMain, BackColor = Color.Transparent };
    private readonly CheckBox captureVisibleRegion = new() { Text = "보정이 보이는 화면 영역 녹화 (위치 고정)", AutoSize = true, ForeColor = TextMain, BackColor = Color.Transparent };
    private readonly Button recordStart = null!;
    private readonly Button recordPause = null!;
    private readonly Button recordStop = null!;
    private readonly Label recordStatus = new() { AutoSize = true, ForeColor = TextMuted };
    private readonly System.Windows.Forms.Timer stateTimer = new() { Interval = 400 };
    private readonly System.Windows.Forms.Timer drawerAnimationTimer = new() { Interval = 15 };
    private readonly System.Windows.Forms.Timer dockAnimationTimer = new() { Interval = 15 };
    private readonly Button dockButton = ChromeButton("−", "작업 표시줄로 최소화");
    private bool fillingTargets;
    private bool drawerOpen;
    private bool large;
    private int selectedTab = -1;
    private Point dragStart;
    private Point formStart;
    private bool dragging;
    private bool revealingSectionsSequentially;
    private int revealSectionIndex;
    private AccordionSection? accordionAnimationTarget;
    private int accordionAnimationTargetHeight;
    private int accordionAnimationStartHeight;
    private DateTime accordionAnimationStartedAt;
    private int drawerPreferredHeight = 650;

    private const int ControlBarHeight = 160;
    private const int AccordionHeaderHeight = 36;
    private const int AccordionAnimationDurationMs = 420;

    public MainForm()
    {
        Text = "Motion Sickness Detector";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = true;
        TopMost = true;
        TransparencyKey = TransparentSurface;
        Opacity = 1.0;
        Font = new Font(UiFont, 11F);
        BackColor = TransparentSurface;
        ClientSize = new Size(550, ControlBarHeight);
        MinimumSize = new Size(530, ControlBarHeight);
        MaximumSize = new Size(720, 1100);
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);

        ConfigureColorModePicker();
        colorFilterButton = AccentButton("화면 보정 켜기");
        colorFilterButton.AutoSize = false;
        colorFilterButton.Size = new Size(164, 36);
        mouseToggleButton = AccentButton("마우스 보정 켜기");
        mouseToggleButton.AutoSize = false;
        mouseToggleButton.Size = new Size(164, 36);
        recordStart = AccentButton("● 녹화 시작");
        recordPause = QuietButton("일시정지");
        recordStop = QuietButton("■ 녹화 정지");

        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        shell.BackColor = MainPanelSurface;
        Controls.Add(shell);

        shell.Controls.Add(BuildTitleBar(), 0, 0);
        shell.Controls.Add(BuildTargetPicker(), 0, 1);
        shell.Controls.Add(BuildTabs(), 0, 2);
        drawerPopup.Controls.Add(drawer);
        BuildDrawerPages();
        BuildIntegratedPage();
        BuildRecordingPage();
        BuildAutoFitPage();
        BuildDataPage();

        backendHost.Controls.Add(recorder);
        backendHost.Controls.Add(calm);
        backendHost.Controls.Add(mouse);
        Controls.Add(backendHost);
        backendHost.SendToBack();
        calm.RequireSharedWindow();
        mouse.RawMouseMoved += recorder.RecordRelativeMouseMove;
        mouse.RawMouseMoved += fov.RecordRelativeMouseMove;

        colorCorrection = new(() => calm.IsFilterEnabled, calm.SetFilterEnabled);
        mouseCorrection = new(() => mouse.IsActive, mouse.SetCorrectionActive);
        fovCorrection = new(() => fov.IsEnabled, fov.SetEnabled);
        BindEvents();
        BindSettingsHistory();
        InitializeDeveloperTools();
    }

    private void BindEvents()
    {
        refreshButton.Click += (_, _) => RefreshTargets();
        correctionToggle.Click += (_, _) => ToggleAllCorrections();
        targetPicker.SelectedIndexChanged += (_, _) =>
        {
            if (fillingTargets) return;
            OnTargetSelected();
            RecordSettingsChange();
        };
        colorModeButton.Click += (_, _) => colorModeMenu.Show(colorModeButton, new Point(0, colorModeButton.Height));
        brightnessStrength.ValueChanged += (_, _) => ApplyColorSettings();
        colorStrength.ValueChanged += (_, _) => ApplyColorSettings();
        darkThreshold.ValueChanged += (_, _) => ApplyColorSettings();
        referencePoint.CheckedChanged += (_, _) => ApplyColorSettings();
        colorFilterButton.Click += (_, _) =>
        {
            colorCorrection.SetEnabled(!colorCorrection.IsEnabled);
            UpdateFilterButton();
            RecordSettingsChange();
        };
        mouseSpeedSlider.ValueChanged += (_, _) =>
        {
            if (!applyingCorrectionSettings) mouse.SetMaximumSpeed(mouseSpeedSlider.Value);
        };
        mouseSensitivitySlider.ValueChanged += (_, _) =>
        {
            if (!applyingCorrectionSettings) mouse.SetSensitivity(mouseSensitivitySlider.Value);
        };
        mouseSmoothing.ValueChanged += (_, _) =>
        {
            if (!applyingCorrectionSettings) mouse.SetSmoothing(mouseSmoothing.Value);
        };
        mouseToggleButton.Click += (_, _) =>
        {
            mouseCorrection.SetEnabled(!mouseCorrection.IsEnabled);
            UpdateMouseButton();
            RecordSettingsChange();
        };
        UpdateFilterButton();
        UpdateMouseButton();
        drawerAnimationTimer.Tick += AnimateDrawerSections;
        dockAnimationTimer.Tick += (_, _) => AnimateDockSlide();
        quickFilterTimer.Tick += (_, _) => PollQuickFilters();
        Disposed += (_, _) =>
        {
            dockAnimationTimer.Dispose();
            quickFilterTimer.Dispose();
            quickFilterTrayIcon?.Dispose();
            CloseQuickFilters(restoreFocus: false);
        };
        recordStart.Click += (_, _) =>
        {
            recorder.IncludeCursor = cursorCapture.Checked;
            recorder.CaptureVisibleRegion = captureVisibleRegion.Checked;
            recorder.StartSelectedRecording();
        };
        recordPause.Click += (_, _) => recorder.ToggleRecordingPause();
        recordStop.Click += (_, _) => recorder.StopActiveRecording();
        stateTimer.Tick += (_, _) => RefreshStatus();
        stateTimer.Start();

        Shown += (_, _) =>
        {
            DockToTopRight();
            backendHost.CreateControl();
            recorder.CreateControl();
            calm.CreateControl();
            mouse.CreateControl();
            RefreshTargets();
            ApplyColorSettings();
            ApplyMouseSettings();
            currentSettings = CaptureSettingsSnapshot();
        };
        Activated += (_, _) =>
        {
            if (WindowState != FormWindowState.Minimized) TopMost = true;
        };
        LocationChanged += (_, _) =>
        {
            if (drawerPopup.Visible) PositionDrawerPopup();
        };
        Resize += (_, _) =>
        {
            if (WindowState == FormWindowState.Minimized)
            {
                drawerPopup.Hide();
                dockAnimationTimer.Stop();
                quickFilterChord.ResetProgress();
                quickFilterTimer.Start();
                SetQuickFilterTrayVisible(true);
                return;
            }
            if (quickFilterTimer.Enabled)
            {
                quickFilterTimer.Stop();
                SetQuickFilterTrayVisible(false);
                CloseQuickFilters(restoreFocus: false);
                RestorePreMinimizeLocation();
            }
            if (drawerOpen && !drawerPopup.Visible)
            {
                PositionDrawerPopup();
                drawerPopup.Show(this);
            }
        };
        FormClosing += (_, e) =>
        {
            if (!recorder.ConfirmShutdown()) { e.Cancel = true; return; }
            stateTimer.Stop();
            drawerAnimationTimer.Stop();
            dockAnimationTimer.Stop();
            quickFilterTimer.Stop();
            CloseQuickFilters(restoreFocus: false);
            drawerPopup.Close();
            SetAllCorrections(false);
        };
    }

    private void ConfigureColorModePicker()
    {
        var colorModes = CalmFilter.ColorFilterModes.Names;
        colorModeMenu.MinimumSize = new Size(colorModeButton.Width, 0);
        colorModeMenu.Renderer = new ColorModeMenuRenderer();
        colorModeMenu.Opening += (_, _) =>
        {
            colorModeMenu.Items.Clear();
            for (int i = 0; i < colorModes.Count; i++)
            {
                if (i == colorModeIndex) continue;
                int selectedIndex = i;
                var item = new ToolStripMenuItem(colorModes[i]) { BackColor = Card, ForeColor = TextMain, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 20, 0), AutoSize = false, Size = new Size(colorModeButton.Width, 34) };
                item.Click += (_, _) =>
                {
                    colorModeIndex = selectedIndex;
                    colorModeButton.Text = colorModes[selectedIndex];
                    ApplyColorSettings();
                    RecordSettingsChange();
                };
                colorModeMenu.Items.Add(item);
            }
        };
        colorModeButton.FlatAppearance.BorderSize = 1;
        colorModeButton.FlatAppearance.BorderColor = Color.FromArgb(66, 91, 119);
        colorModeButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(39, 59, 82);
        colorModeButton.Paint += (_, e) =>
        {
            int x = colorModeButton.ClientSize.Width - 16;
            int y = colorModeButton.ClientSize.Height / 2;
            using var pen = new Pen(Accent, 1.8F) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.DrawLines(pen, new Point[] { new(x - 4, y - 2), new(x, y + 2), new(x + 4, y - 2) });
        };
    }

    private void RefreshTargets()
    {
        IntPtr previous = (targetPicker.SelectedItem as WindowChoice)?.Handle ?? IntPtr.Zero;
        recorder.RefreshWindowChoices();
        var choices = recorder.GetWindowChoices();
        fillingTargets = true;
        try
        {
            WindowChoiceList.Replace(
                targetPicker,
                choices.Select(choice => new WindowChoice(choice.Handle, choice.Title)),
                previous,
                selectFirstWhenMissing: true);
        }
        finally
        {
            fillingTargets = false;
        }
        OnTargetSelected();
        RecordSettingsChange();
    }

    private void OnTargetSelected()
    {
        if (fillingTargets) return;
        fov.SetTarget((targetPicker.SelectedItem as WindowChoice)?.Handle ?? IntPtr.Zero);
        UpdateAutoFitTarget((targetPicker.SelectedItem as WindowChoice)?.Handle ?? IntPtr.Zero);
        if (targetPicker.SelectedItem is not WindowChoice selected)
        {
            recorder.UseSharedWindow(IntPtr.Zero, string.Empty);
            calm.ConfigureSharedWindow(IntPtr.Zero, string.Empty);
            mouse.UseSharedWindow(IntPtr.Zero, string.Empty);
            targetMessage.Text = "먼저 사용할 창을 선택하세요";
            SetFeatureTabsEnabled(false);
            correctionToggle.Enabled = false;
            SetAllCorrections(false);
            if (drawerOpen && selectedTab < 2) CollapseDrawer();
            return;
        }

        targetMessage.Text = "선택된 창  ·  " + (selected.Title.Length > 20 ? selected.Title[..20] + "…" : selected.Title);
        recorder.UseSharedWindow(selected.Handle, selected.Title);
        calm.ConfigureSharedWindow(selected.Handle, selected.Title);
        mouse.UseSharedWindow(selected.Handle, selected.Title);
        correctionToggle.Enabled = true;
        SetFeatureTabsEnabled(true);
        ApplyColorSettings();
        UpdateCorrectionToggle();
    }

    private void ToggleAllCorrections()
    {
        SetAllCorrections(!Corrections.Any(correction => correction.IsEnabled));
        RecordSettingsChange();
    }

    private void SetAllCorrections(bool enabled)
    {
        foreach (var correction in Corrections)
            correction.SetEnabled(enabled);
        UpdateFilterButton();
        UpdateMouseButton();
        UpdateCorrectionToggle();
    }

    private void UpdateCorrectionToggle()
    {
        bool anyEnabled = Corrections.Any(correction => correction.IsEnabled);
        bool hasTarget = targetPicker.SelectedItem is WindowChoice;
        correctionToggle.Enabled = hasTarget;
        correctionToggle.Text = anyEnabled ? "전체 끄기" : "전체 켜기";
        correctionToggle.AccessibleName = anyEnabled ? "모든 보정 끄기" : "모든 보정 켜기";
        correctionToggle.BackColor = !hasTarget
            ? Color.FromArgb(47, 55, 69)
            : anyEnabled ? Color.FromArgb(29, 76, 69) : Color.FromArgb(31, 49, 74);
        correctionToggle.ForeColor = Color.White;
    }

    private void SetFeatureTabsEnabled(bool enabled)
    {
        foreach (Button tab in tabs.Take(2))
        {
            // Keep the native button enabled so Windows does not replace its bright text with disabled gray.
            // OpenTab still ignores feature tabs until a target window has been selected.
            tab.Enabled = true;
            tab.UseVisualStyleBackColor = false;
            tab.BackColor = enabled ? Color.FromArgb(31, 49, 74) : Color.FromArgb(27, 42, 63);
            tab.ForeColor = enabled ? TextMain : Color.FromArgb(174, 193, 217);
            tab.Cursor = enabled ? Cursors.Hand : Cursors.Default;
        }
    }

    private void ApplyColorSettings()
    {
        if (applyingCorrectionSettings) return;
        calm.SetIntegratedOptions(brightnessStrength.Value, (int)darkThreshold.Value, colorModeIndex, referencePoint.Checked, colorStrength.Value);
    }

    private void UpdateFilterButton() =>
        UpdateCorrectionButton(colorFilterButton, colorCorrection.IsEnabled, "화면 보정 켜기", "화면 보정 끄기");

    private void UpdateMouseButton()
    {
        UpdateCorrectionButton(mouseToggleButton, mouseCorrection.IsEnabled, "마우스 보정 켜기", "마우스 보정 끄기");
        mouseSpeedValue.Text = mouse.OutputFailed
            ? "입력 전송 실패"
            : string.Empty;
    }

    private static void UpdateCorrectionButton(Button button, bool active, string enableText, string disableText)
    {
        button.Text = active ? disableText : enableText;
        button.BackColor = active ? Color.FromArgb(26, 82, 70) : MainPanelSurface;
        button.FlatAppearance.MouseOverBackColor = active ? Color.FromArgb(40, 116, 96) : Color.FromArgb(35, 48, 67);
    }

    private void RefreshStatus()
    {
        UpdateFilterButton();
        UpdateMouseButton();
        UpdateCorrectionToggle();
        recordStatus.Text = recorder.RecordingStatus;
        recordStart.Enabled = !recorder.IsRecording && !recorder.IsAnalyzing;
        recordPause.Enabled = recorder.IsRecording;
        recordStop.Enabled = recorder.IsRecording;
        recordPause.Text = recorder.IsPaused ? "계속" : "일시정지";
        cursorCapture.Enabled = captureVisibleRegion.Enabled = !recorder.IsRecording;
        recorder.IncludeCursor = cursorCapture.Checked;
    }

    private void OpenDataFolder(object? sender, EventArgs e)
    {
        RunSettingsAction("폴더 열기", () =>
        {
            Directory.CreateDirectory(DataDirectory);
            OpenFolder(DataDirectory);
        });
    }

    private void OpenVideoFolder(object? sender, EventArgs e)
    {
        RunSettingsAction("폴더 열기", () =>
        {
            if (FindTestVideosFolder() is { } path) OpenFolder(path);
            else MessageBox.Show(drawerPopup, "테스트 영상 폴더를 찾을 수 없습니다.", "폴더 열기", MessageBoxButtons.OK, MessageBoxIcon.Information);
        });
    }

    private static string? FindTestVideosFolder()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            string path = Path.Combine(directory.FullName, "test-videos");
            if (Directory.Exists(path)) return path;
        }
        return null;
    }

    private static void OpenFolder(string path)
    {
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path)
        {
            UseShellExecute = true, Verb = "open"
        });
    }
}
