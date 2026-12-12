namespace ControlCenter;

public sealed partial class MainForm
{
    private Control BuildTitleBar()
    {
        var bar = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Margin = Padding.Empty };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 8, RowCount = 1, Padding = new Padding(12, 0, 7, 0), BackColor = Color.Transparent };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 27));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34));
        var mark = new Label { Text = "M", Dock = DockStyle.Fill, ForeColor = Color.FromArgb(13, 25, 39), BackColor = Accent, Font = new Font(UiFont, 13F, FontStyle.Bold), TextAlign = ContentAlignment.MiddleCenter, Margin = new Padding(0, 8, 0, 8) };
        var title = new Label { Text = "MOTION SICKNESS", Dock = DockStyle.Fill, ForeColor = TextMain, Font = new Font(UiFont, 10F, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(10, 0, 0, 0), Cursor = Cursors.SizeAll };
        var curtain = ChromeButton("Curtain", "Emergency screen curtain");
        curtain.Font = BodyFont;
        curtain.BackColor = Color.FromArgb(94, 49, 55);
        curtain.FlatAppearance.MouseOverBackColor = Color.FromArgb(130, 61, 66);
        curtain.Click += (_, _) => OpenEmergencyCurtain();
        Disposed += (_, _) => emergencyCurtain?.Dispose();
        var expand = ChromeButton("□", "패널 크기 전환");
        var close = ChromeButton("×", "종료");
        close.FlatAppearance.MouseOverBackColor = Color.FromArgb(169, 56, 69);
        layout.Controls.Add(mark, 0, 0);
        layout.Controls.Add(title, 1, 0);
        layout.Controls.Add(curtain, 2, 0);
        layout.Controls.Add(undoButton, 3, 0);
        layout.Controls.Add(redoButton, 4, 0);
        layout.Controls.Add(dockButton, 5, 0);
        layout.Controls.Add(expand, 6, 0);
        layout.Controls.Add(close, 7, 0);
        bar.Controls.Add(layout);
        foreach (Control control in new Control[] { bar, layout, mark, title })
        {
            control.MouseDown += BeginDrag;
            control.MouseMove += ContinueDrag;
            control.MouseUp += (_, _) => EndDrag();
            control.MouseCaptureChanged += (_, _) =>
            {
                if (!control.Capture) EndDrag();
            };
        }
        dockButton.Click += (_, _) => MinimizeToTaskbar();
        expand.Click += (_, _) => ToggleExpanded();
        close.Click += (_, _) => Close();
        return bar;
    }

    private Control BuildTargetPicker()
    {
        var card = new GlassPanel { Dock = DockStyle.Fill, Padding = new Padding(11, 5, 9, 5), Margin = new Padding(7, 2, 7, 2), BackColor = Card };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 2, BackColor = Color.Transparent };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 74));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 38));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        targetMessage.Text = "먼저 사용할 창을 선택하세요";
        targetPicker.BackColor = Color.FromArgb(244, 247, 252);
        targetPicker.ForeColor = Color.FromArgb(30, 42, 63);
        refreshButton.FlatAppearance.BorderSize = 0;
        refreshButton.BackColor = Color.FromArgb(35, 54, 79);
        refreshButton.ForeColor = TextMain;
        correctionToggle.FlatAppearance.BorderSize = 0;
        correctionToggle.BackColor = Color.FromArgb(29, 76, 69);
        correctionToggle.ForeColor = Color.White;
        correctionToggle.Font = new Font(UiFont, 10.5F, FontStyle.Bold);
        correctionToggle.FlatAppearance.MouseOverBackColor = Color.FromArgb(38, 105, 91);
        layout.Controls.Add(targetMessage, 0, 0);
        layout.SetColumnSpan(targetMessage, 4);
        layout.Controls.Add(new Label { Text = "대상 창", Dock = DockStyle.Fill, ForeColor = TextMain, Font = new Font(UiFont, 10F, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft }, 0, 1);
        layout.Controls.Add(targetPicker, 1, 1);
        layout.Controls.Add(refreshButton, 2, 1);
        layout.Controls.Add(correctionToggle, 3, 1);
        card.Controls.Add(layout);
        return card;
    }

    private Control BuildTabs()
    {
        var row = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = tabs.Length, RowCount = 1, Padding = new Padding(7, 4, 7, 4), BackColor = Color.Transparent };
        string[] labels = ["통합보정", "녹화", "자동맞춤", "데이터", "Plus"];
        for (int i = 0; i < labels.Length; i++)
        {
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / tabs.Length));
            int index = i;
            var button = new Button { Text = labels[i], Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(31, 49, 74), ForeColor = TextMain, Font = new Font(UiFont, 10F, FontStyle.Bold), Margin = new Padding(2, 1, 2, 1), Enabled = true, Cursor = Cursors.Hand };
            button.UseVisualStyleBackColor = false;
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(42, 67, 98);
            button.Click += (_, _) => OpenTab(index);
            tabs[i] = button;
            row.Controls.Add(button, i, 0);
        }
        return row;
    }

    private void BuildDrawerPages()
    {
        pages[0] = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Visible = false };
        pages[1] = recordingPage;
        pages[2] = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Visible = false };
        pages[3] = dataPage;
        pages[4] = BuildAssistantPage();
        foreach (var page in pages) drawer.Controls.Add(page);
    }

    private void BuildIntegratedPage()
    {
        var brightnessCard = NewCard(430, 280);
        brightnessCard.Controls.Add(CardTitle("밝기 · 색상"));
        AddRow(brightnessCard, "밝기 보정 강도", brightnessStrength, 42);
        AddRow(brightnessCard, "색상 자극 완화", colorStrength, 94);
        AddRow(brightnessCard, "색상 모드", colorModeButton, 147);
        brightnessCard.Controls.Add(new Label { Text = "밝기 판정 기준", AutoSize = true, ForeColor = TextMain, Font = BodyFont, Location = new Point(16, 194), BackColor = Color.Transparent });
        darkThreshold.Location = new Point(153, 189);
        brightnessCard.Controls.Add(darkThreshold);
        referencePoint.Location = new Point(250, 191);
        brightnessCard.Controls.Add(referencePoint);
        brightnessCard.Controls.Add(colorFilterButton);
        colorFilterButton.Location = new Point(16, 227);

        var mouseCard = NewCard(430, 261);
        mouseCard.Controls.Add(CardTitle("마우스 절대 속도 제한"));
        mouseSpeedSlider.Dock = DockStyle.None;
        mouseSpeedSlider.Anchor = AnchorStyles.Left | AnchorStyles.Top;
        mouseSpeedSlider.Margin = Padding.Empty;
        AddRow(mouseCard, "절대 속도 상한", mouseSpeedSlider, 42);
        mouseSensitivitySlider.Dock = DockStyle.None;
        mouseSensitivitySlider.Anchor = AnchorStyles.Left | AnchorStyles.Top;
        mouseSensitivitySlider.Margin = Padding.Empty;
        AddRow(mouseCard, "절대 감도", mouseSensitivitySlider, 98);
        mouseSmoothing.Dock = DockStyle.None;
        mouseSmoothing.Anchor = AnchorStyles.Left | AnchorStyles.Top;
        mouseSmoothing.Width = brightnessStrength.Width;
        mouseSmoothing.Height = brightnessStrength.Height;
        mouseSmoothing.Margin = Padding.Empty;
        AddRow(mouseCard, "부드러움", mouseSmoothing, 154);
        mouseSpeedValue.Text = string.Empty;
        mouseSpeedValue.ForeColor = Color.OrangeRed;
        mouseSpeedValue.Location = new Point(174, 220);
        mouseCard.Controls.Add(mouseSpeedValue);
        mouseToggleButton.Location = new Point(16, 209);
        mouseCard.Controls.Add(mouseToggleButton);

        var fovCard = NewCard(430, 402);
        fovCard.Controls.Add(fov);

        correctionContent.Controls.Add(CreateAccordionSection("화면 보정", brightnessCard, integrated: true));
        correctionContent.Controls.Add(CreateAccordionSection("마우스 보정", mouseCard, integrated: true));
        correctionContent.Controls.Add(CreateAccordionSection("FOV", fovCard, integrated: true));
        pages[0].Controls.Add(correctionContent);
    }

    private void BuildRecordingPage()
    {
        var content = CreatePageContent();
        var card = NewCard(430, 162);
        cursorCapture.Location = new Point(16, 15);
        captureVisibleRegion.Location = new Point(16, 43);
        card.Controls.AddRange([cursorCapture, captureVisibleRegion]);
        recordStart.Location = new Point(16, 77);
        recordPause.Location = new Point(150, 77);
        recordStop.Location = new Point(270, 77);
        recordPause.Enabled = false;
        recordStop.Enabled = false;
        card.Controls.AddRange([recordStart, recordPause, recordStop]);
        recordStatus.Location = new Point(16, 128);
        recordStatus.Text = "대기 중";
        card.Controls.Add(recordStatus);
        content.Controls.Add(CreateAccordionSection("현재 창 녹화", card));
        recordingPage.Controls.Add(content);
    }

    private void BuildDataPage()
    {
        var content = CreatePageContent();
        var analysisCard = NewCard(430, 109);
        var analyze = AccentButton("기존 영상 분석");
        analyze.Location = new Point(16, 14);
        analyze.Click += async (_, _) => await recorder.AnalyzeVideoFromDialogAsync(drawerPopup);
        var openAnalysis = QuietButton("분석 결과 JSON 열기");
        openAnalysis.Location = new Point(194, 14);
        openAnalysis.Click += async (_, _) => await recorder.OpenSavedAnalysisAsync(drawerPopup);
        var saveAnalysis = QuietButton("최근 분석 결과 JSON 저장");
        saveAnalysis.Location = new Point(16, 58);
        saveAnalysis.Click += async (_, _) => await recorder.SaveLatestAnalysisAsync(drawerPopup);
        analysisCard.Controls.AddRange([analyze, openAnalysis, saveAnalysis]);

        var settingsCard = NewCard(430, 66);
        var saveSettings = QuietButton("현재 설정 JSON 저장");
        saveSettings.Location = new Point(16, 14);
        saveSettings.Click += (_, _) => SaveCurrentSettings();
        var loadSettings = QuietButton("설정 JSON 불러오기");
        loadSettings.Location = new Point(206, 14);
        loadSettings.Click += (_, _) => LoadCurrentSettings();
        settingsCard.Controls.AddRange([saveSettings, loadSettings]);

        var foldersCard = NewCard(430, 66);
        var dataFolder = QuietButton("개인정보 데이터 폴더 열기");
        dataFolder.Location = new Point(16, 14);
        dataFolder.Click += OpenDataFolder;
        var videoFolder = QuietButton("테스트 영상 폴더 열기");
        videoFolder.Location = new Point(226, 14);
        videoFolder.Click += OpenVideoFolder;
        foldersCard.Controls.AddRange([dataFolder, videoFolder]);

        var demoCard = NewCard(430, 66);
        var demo = AccentButton("테스트 프로그램 열기");
        demo.Location = new Point(16, 14);
        demo.Click += (_, _) => RunSettingsAction("테스트 프로그램 열기", () =>
        {
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                Path.Combine(AppContext.BaseDirectory, "ControlCenter.exe"), FovDemoForm.LaunchArgument));
        });
        demoCard.Controls.Add(demo);

        content.Controls.AddRange([
            CreateAccordionSection("영상 분석", analysisCard),
            CreateAccordionSection("FOV 데모 · 105°", demoCard),
            CreateAccordionSection("영상 흔들림 비교", BuildStabilizationComparisonCard()),
            CreateAccordionSection("보정 설정", settingsCard),
            CreateAccordionSection("로컬 폴더", foldersCard)
        ]);
        dataPage.Controls.Add(content);
    }

    private static Button ChromeButton(string text, string accessibleName)
    {
        var button = new Button { Text = text, AccessibleName = accessibleName, Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(26, 40, 61), ForeColor = TextMain, Font = new Font(UiFont, 13F), Margin = new Padding(1, 6, 1, 6), Cursor = Cursors.Hand };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(42, 67, 98);
        return button;
    }

    private static Button AccentButton(string text)
    {
        var button = new Button { Text = text, AutoSize = true, Height = 36, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(26, 82, 70), ForeColor = Color.White, Font = new Font(UiFont, 10.2F, FontStyle.Bold), Cursor = Cursors.Hand, Padding = new Padding(12, 0, 12, 0) };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(40, 116, 96);
        return button;
    }

    private static Button QuietButton(string text)
    {
        var button = new Button { Text = text, AutoSize = true, Height = 36, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(31, 49, 74), ForeColor = TextMain, Font = new Font(UiFont, 10F), Cursor = Cursors.Hand, Padding = new Padding(10, 0, 10, 0) };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(42, 67, 98);
        return button;
    }

    private static GlassPanel NewCard(int width, int height) => new() { Width = width, Height = height, BackColor = Card, Padding = new Padding(12), Margin = new Padding(2, 5, 2, 8), Font = BodyFont };

    private static Label CardTitle(string text) => new() { Text = text, AutoSize = true, ForeColor = Accent, Font = CardTitleFont, Location = new Point(14, 12), BackColor = Color.Transparent };

    private static FlowLayoutPanel CreatePageContent() => new()
    {
        Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
        AutoScroll = true, BackColor = Color.Transparent, Padding = new Padding(11, 4, 11, 4)
    };

    private static void AddRow(Control card, string label, Control control, int top)
    {
        card.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = TextMain, Font = BodyFont, Location = new Point(16, top + 5), BackColor = Color.Transparent });
        control.Location = new Point(153, top);
        card.Controls.Add(control);
    }

    private sealed class ColorModeMenuRenderer : ToolStripProfessionalRenderer
    {
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            Rectangle textBounds = e.Item.ContentRectangle;
            textBounds.X = e.TextRectangle.X;
            textBounds.Width = e.TextRectangle.Width;
            TextRenderer.DrawText(
                e.Graphics,
                e.Text,
                e.TextFont,
                textBounds,
                e.TextColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }
}
