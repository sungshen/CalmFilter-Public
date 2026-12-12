namespace FovCorrection;

/// <summary>Settings card shown inside the Control Center's FOV section.</summary>
public sealed class FovView : UserControl
{
    // Same palette and font as the Control Center so the module blends in.
    public const int NeutralZoom = 50;

    public static int ZoomFromLegacyStrength(int strength) => NeutralZoom + (Math.Clamp(strength, 0, 100) + 1) / 2;

    private const string UiFont = "Gulim";
    private static readonly Color Card = Color.FromArgb(27, 41, 63);
    private static readonly Color Surface = Color.FromArgb(16, 27, 45);
    private static readonly Color TextMain = Color.FromArgb(223, 235, 249);
    private static readonly Color Accent = Color.FromArgb(79, 231, 194);
    private static readonly Font BodyFont = new(UiFont, 10.5F);
    private static readonly Font SmallFont = new(UiFont, 9.5F);
    private static readonly Font TitleFont = new(UiFont, 11.5F, FontStyle.Bold);

    private readonly FovEngine engine;
    private readonly FovSettings settings = FovSettings.Load();
    private IntPtr target;
    private readonly System.Windows.Forms.Timer refreshTimer = new() { Interval = 100 };

    private readonly TrackBar maxRestriction = NewSlider(0, 60);
    private readonly TrackBar fullEffectSpeed = NewSlider(300, 6000);
    private readonly TrackBar baseRestriction = NewSlider(0, 30);
    private readonly TrackBar zoom = NewSlider(0, 100);
    private readonly TrackBar warpSharpness = NewSlider(0, 100);
    private readonly Label sharpnessValue = ValueLabel();
    private readonly Label warpValue = ValueLabel();
    private readonly CheckBox useWarp = EffectCheckBox("시야 크기 보정", 2);
    private readonly CheckBox useVignette = EffectCheckBox("동적 비네트", 102);
    private readonly CheckBox useStabilizationDemo = EffectCheckBox("실시간 흔들림 안정화 (데모)", 268);
    private readonly Label maxValue = ValueLabel();
    private readonly Label speedValue = ValueLabel();
    private readonly Label baseValue = ValueLabel();
    private readonly CheckBox movementKeys = new() { Text = "이동 키(WASD·방향키) 반영", AutoSize = true, ForeColor = TextMain, BackColor = Color.Transparent, Font = BodyFont };
    private readonly Label errorStatus = new() { AutoSize = true, MaximumSize = new Size(390, 0), ForeColor = Color.FromArgb(255, 145, 125), Font = SmallFont, BackColor = Color.Transparent, Location = new Point(4, 344) };
    private readonly Button toggleButton = new() { Width = 164, Height = 36, FlatStyle = FlatStyle.Flat, ForeColor = Color.White, Font = new Font(UiFont, 10F, FontStyle.Bold), Cursor = Cursors.Hand, UseVisualStyleBackColor = false };

    public FovView() : this(false) { }

    public FovView(bool useExternalMouseInput)
    {
        engine = new FovEngine(settings, useExternalMouseInput);
        BackColor = Card;
        AutoScroll = true;
        Font = BodyFont;

        maxRestriction.Value = Math.Clamp(settings.MaxRestrictionPercent, maxRestriction.Minimum, maxRestriction.Maximum);
        fullEffectSpeed.Value = Math.Clamp(settings.FullEffectSpeed, fullEffectSpeed.Minimum, fullEffectSpeed.Maximum);
        baseRestriction.Value = Math.Clamp(settings.BaseRestrictionPercent, baseRestriction.Minimum, baseRestriction.Maximum);
        zoom.Value = Math.Clamp(settings.Zoom, zoom.Minimum, zoom.Maximum);
        warpSharpness.Value = Math.Clamp(settings.WarpSharpness, warpSharpness.Minimum, warpSharpness.Maximum);
        movementKeys.Checked = settings.ReactToMovementKeys;
        toggleButton.FlatAppearance.BorderSize = 0;

        useWarp.Checked = settings.UseWarp;
        useVignette.Checked = settings.UseVignette;
        Controls.AddRange([useWarp, useVignette, useStabilizationDemo]);
        useStabilizationDemo.AccessibleDescription = "화면 전체의 짧은 흔들림을 약하게 보정합니다. 빠른 회전에서는 보정이 줄어듭니다.";
        AddSliderRow("시야 크기", zoom, warpValue, 30);
        AddSliderRow("선명도", warpSharpness, sharpnessValue, 66);
        AddSliderRow("최대 시야 축소", maxRestriction, maxValue, 130);
        AddSliderRow("최대 효과 속도", fullEffectSpeed, speedValue, 166);
        AddSliderRow("기본 비네트", baseRestriction, baseValue, 202);
        movementKeys.Location = new Point(4, 240);
        Controls.Add(movementKeys);
        toggleButton.Location = new Point(4, 300);
        Controls.AddRange([toggleButton, errorStatus]);

        useWarp.CheckedChanged += (_, _) => UpdateEffects();
        useVignette.CheckedChanged += (_, _) => UpdateEffects();
        useStabilizationDemo.CheckedChanged += (_, _) => UpdateEffects();
        UpdateEffectControls();
        warpSharpness.ValueChanged += (_, _) => { settings.WarpSharpness = warpSharpness.Value; SettingsChanged(warpSharpness); };
        zoom.ValueChanged += (_, _) => { settings.Zoom = zoom.Value; SettingsChanged(zoom); };
        maxRestriction.ValueChanged += (_, _) => { settings.MaxRestrictionPercent = maxRestriction.Value; SettingsChanged(maxRestriction); };
        fullEffectSpeed.ValueChanged += (_, _) => { settings.FullEffectSpeed = fullEffectSpeed.Value; SettingsChanged(fullEffectSpeed); };
        baseRestriction.ValueChanged += (_, _) => { settings.BaseRestrictionPercent = baseRestriction.Value; SettingsChanged(baseRestriction); };
        movementKeys.CheckedChanged += (_, _) => { settings.ReactToMovementKeys = movementKeys.Checked; SettingsChanged(); };
        toggleButton.Click += (_, _) =>
        {
            SetEnabled(!IsEnabled);
            OptionsChanged?.Invoke(toggleButton, EventArgs.Empty);
        };
        refreshTimer.Tick += (_, _) => RefreshState();
        refreshTimer.Start();

        UpdateValueLabels();
        RefreshState();
    }

    public bool IsEnabled => engine.IsEnabled;

    public void RecordRelativeMouseMove(int dx, int dy) => engine.RecordRelativeMouseMove(dx, dy);

    public event EventHandler? OptionsChanged;

    public sealed record Options(bool Warp, bool Vignette, bool Stabilization, int Sharpness,
        int MaxRestriction, int FullEffectSpeed, int BaseRestriction, bool MovementKeys);

    public Options CaptureOptions() => new(useWarp.Checked, useVignette.Checked, useStabilizationDemo.Checked,
        warpSharpness.Value, maxRestriction.Value, fullEffectSpeed.Value, baseRestriction.Value, movementKeys.Checked);

    public void ApplyOptions(Options options)
    {
        useWarp.Checked = options.Warp;
        useVignette.Checked = options.Vignette;
        useStabilizationDemo.Checked = options.Stabilization;
        warpSharpness.Value = options.Sharpness;
        maxRestriction.Value = options.MaxRestriction;
        fullEffectSpeed.Value = options.FullEffectSpeed;
        baseRestriction.Value = options.BaseRestriction;
        movementKeys.Checked = options.MovementKeys;
    }

    public int Zoom
    {
        get => zoom.Value;
        set => zoom.Value = value;
    }

    public void SetEnabled(bool enabled)
    {
        engine.SetEnabled(enabled);
        RefreshState();
    }

    public void SetTarget(IntPtr handle)
    {
        target = handle;
        engine.SetTarget(handle);
        RefreshState();
    }

    private void SettingsChanged(Control? source = null)
    {
        UpdateValueLabels();
        settings.Save();
        OptionsChanged?.Invoke(source ?? this, EventArgs.Empty);
    }

    private void UpdateValueLabels()
    {
        maxValue.Text = $"{maxRestriction.Value}%";
        speedValue.Text = $"{fullEffectSpeed.Value} counts/s";
        baseValue.Text = $"{baseRestriction.Value}%";
        sharpnessValue.Text = $"{warpSharpness.Value}%";
        warpValue.Text = $"{zoom.Value} · {FovWarp.CenterMagnification(zoom.Value):0.00}×";
    }

    private void RefreshState()
    {
        bool on = engine.IsEnabled;
        toggleButton.Enabled = target != IntPtr.Zero && (useWarp.Checked || useVignette.Checked || useStabilizationDemo.Checked);
        toggleButton.Text = on ? "FOV 보정 끄기" : "FOV 보정 켜기";
        toggleButton.BackColor = on ? Color.FromArgb(26, 82, 70) : Surface;
        toggleButton.FlatAppearance.MouseOverBackColor = on ? Color.FromArgb(40, 116, 96) : Color.FromArgb(35, 48, 67);
        errorStatus.Text = engine.LastError ?? string.Empty;
        errorStatus.Visible = engine.LastError is not null;
    }

    private void UpdateEffects()
    {
        bool wasEnabled = engine.IsEnabled;
        engine.SetEnabled(false);
        settings.UseWarp = useWarp.Checked;
        settings.UseVignette = useVignette.Checked;
        settings.UseStabilizationDemo = useStabilizationDemo.Checked;
        UpdateEffectControls();
        if (wasEnabled) engine.SetEnabled(true);
        SettingsChanged();
        RefreshState();
    }

    private void UpdateEffectControls()
    {
        zoom.Enabled = useWarp.Checked;
        warpSharpness.Enabled = useWarp.Checked;
        maxRestriction.Enabled = useVignette.Checked;
        fullEffectSpeed.Enabled = useVignette.Checked;
        baseRestriction.Enabled = useVignette.Checked;
        movementKeys.Enabled = useVignette.Checked;
    }

    private static CheckBox EffectCheckBox(string text, int top) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = Accent,
        Font = TitleFont,
        BackColor = Color.Transparent,
        Location = new Point(4, top)
    };

    private void AddSliderRow(string label, TrackBar slider, Label value, int top)
    {
        var caption = new Label { Text = label, AutoSize = true, ForeColor = TextMain, Font = BodyFont, Location = new Point(4, top + 6), BackColor = Color.Transparent };
        Controls.Add(caption);
        slider.Location = new Point(118, top);
        Controls.Add(slider);
        value.Location = new Point(320, top + 6);
        Controls.Add(value);
    }

    private static TrackBar NewSlider(int min, int max) => new()
    {
        Minimum = min,
        Maximum = max,
        TickStyle = TickStyle.None,
        Width = 196,
        Height = 30,
        AutoSize = false,
        BackColor = Card,
        SmallChange = Math.Max(1, (max - min) / 60),
        LargeChange = Math.Max(1, (max - min) / 10)
    };

    private static Label ValueLabel() => new() { AutoSize = true, ForeColor = Accent, Font = BodyFont, BackColor = Color.Transparent };

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            refreshTimer.Dispose();
            engine.Dispose();
        }
        base.Dispose(disposing);
    }
}
