using FovCorrection;
using MotionSickness.Common;

namespace ControlCenter;

public sealed partial class MainForm
{
    private sealed record SettingsSnapshot(CorrectionSettings Correction, FovView.Options Fov,
        IntPtr Target, bool DisplayEnabled, bool MouseEnabled, bool FovEnabled,
        bool IncludeCursor, bool CaptureVisibleRegion, bool LargePanel, Point Location,
        Dictionary<string, AutoFitAnalysis> FitAnalyses);

    private readonly Stack<SettingsSnapshot> undoSettings = new();
    private readonly Stack<SettingsSnapshot> redoSettings = new();
    private readonly Button undoButton = ChromeButton("↶", "설정 실행 취소 (Ctrl+Z)");
    private readonly Button redoButton = ChromeButton("↷", "설정 다시 실행 (Ctrl+Y)");
    private SettingsSnapshot? currentSettings;
    private Control? historySlider;
    private bool restoringSettings;

    private void BindSettingsHistory()
    {
        undoButton.Click += (_, _) => ReplaySettings(undoSettings, redoSettings);
        redoButton.Click += (_, _) => ReplaySettings(redoSettings, undoSettings);
        drawerPopup.HandleSettingsShortcut = HandleSettingsShortcut;
        foreach (TrackBar slider in new[] { brightnessStrength, colorStrength, mouseSpeedSlider, mouseSensitivitySlider, mouseSmoothing })
            slider.ValueChanged += (sender, _) => RecordSettingsChange(sender as Control);
        darkThreshold.ValueChanged += (_, _) => RecordSettingsChange();
        referencePoint.CheckedChanged += (_, _) => RecordSettingsChange();
        cursorCapture.CheckedChanged += (_, _) => RecordSettingsChange();
        captureVisibleRegion.CheckedChanged += (_, _) => RecordSettingsChange();
        fov.OptionsChanged += (sender, _) => RecordSettingsChange(sender as Control);
        UpdateHistoryButtons();
    }

    private SettingsSnapshot CaptureSettingsSnapshot() => new(CaptureCorrectionSettings(), fov.CaptureOptions(),
        (targetPicker.SelectedItem as WindowChoice)?.Handle ?? IntPtr.Zero,
        colorCorrection.IsEnabled, mouseCorrection.IsEnabled, fovCorrection.IsEnabled,
        cursorCapture.Checked, captureVisibleRegion.Checked, large, locationBeforeMinimize ?? Location, autoFitAnalyses);

    private void RecordSettingsChange(Control? source = null)
    {
        if (restoringSettings || applyingCorrectionSettings || currentSettings is not { } previous) return;
        var next = CaptureSettingsSnapshot();
        if (next == previous) return;

        var slider = source is TrackBar { Capture: true } ? source : null;
        if (slider is null || slider != historySlider)
        {
            EndHistorySlider();
            undoSettings.Push(previous);
            if (slider is not null)
            {
                historySlider = slider;
                slider.MouseCaptureChanged += HistorySliderCaptureChanged;
            }
        }

        currentSettings = next;
        redoSettings.Clear();
        UpdateHistoryButtons();
    }

    private void HistorySliderCaptureChanged(object? sender, EventArgs e) => EndHistorySlider();

    private void EndHistorySlider()
    {
        if (historySlider is null) return;
        historySlider.MouseCaptureChanged -= HistorySliderCaptureChanged;
        historySlider = null;
    }

    private void ReplaySettings(Stack<SettingsSnapshot> source, Stack<SettingsSnapshot> destination)
    {
        if (currentSettings is null || !source.TryPop(out var snapshot)) return;

        EndHistorySlider();
        destination.Push(currentSettings);
        restoringSettings = true;
        try
        {
            if (snapshot.Target != currentSettings.Target)
            {
                WindowChoice? target = targetPicker.Items.Cast<WindowChoice>()
                    .FirstOrDefault(choice => choice.Handle == snapshot.Target);
                if (target is not null && QuickFilterTargetPicker.IsAvailable(target.Handle))
                    targetPicker.SelectedItem = target;
                else if (snapshot.Target == IntPtr.Zero)
                    targetPicker.SelectedIndex = -1;
            }

            if ((targetPicker.SelectedItem as WindowChoice)?.Handle == snapshot.Target ||
                snapshot.Target == IntPtr.Zero && targetPicker.SelectedItem is null)
            {
                if (!ReferenceEquals(autoFitAnalyses, snapshot.FitAnalyses))
                    autoFitStatus.Text = string.Empty;
                autoFitAnalyses = snapshot.FitAnalyses;
            }
            ApplyCorrectionSettings(snapshot.Correction);
            UpdateAutoFitSummary(snapshot.Correction);
            fov.ApplyOptions(snapshot.Fov);
            if (targetPicker.SelectedItem is WindowChoice)
            {
                colorCorrection.SetEnabled(snapshot.DisplayEnabled);
                mouseCorrection.SetEnabled(snapshot.MouseEnabled);
                fovCorrection.SetEnabled(snapshot.FovEnabled);
            }
            cursorCapture.Checked = snapshot.IncludeCursor;
            captureVisibleRegion.Checked = snapshot.CaptureVisibleRegion;
            large = snapshot.LargePanel;
            if (dockAnimationTimer.Enabled)
            {
                dockAnimationTimer.Stop();
                locationBeforeMinimize = null;
            }
            Location = snapshot.Location;
            UpdateDrawerHeight();
            UpdateFilterButton();
            UpdateMouseButton();
            UpdateCorrectionToggle();
        }
        finally
        {
            restoringSettings = false;
            currentSettings = CaptureSettingsSnapshot();
            UpdateHistoryButtons();
        }
    }

    private void UpdateHistoryButtons()
    {
        undoButton.Enabled = undoSettings.Count > 0;
        redoButton.Enabled = redoSettings.Count > 0;
    }

    private bool HandleSettingsShortcut(Keys keys)
    {
        switch (keys)
        {
            case Keys.Control | Keys.Z:
                ReplaySettings(undoSettings, redoSettings);
                return true;
            case Keys.Control | Keys.Y:
            case Keys.Control | Keys.Shift | Keys.Z:
                ReplaySettings(redoSettings, undoSettings);
                return true;
            default:
                return false;
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) =>
        (ActiveControl is not TextBoxBase && HandleSettingsShortcut(keyData)) || base.ProcessCmdKey(ref msg, keyData);

    private sealed class SettingsDrawer : Form
    {
        internal Func<Keys, bool>? HandleSettingsShortcut { get; set; }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData) =>
            (ActiveControl is not TextBoxBase && HandleSettingsShortcut?.Invoke(keyData) == true) ||
            base.ProcessCmdKey(ref msg, keyData);
    }
}
