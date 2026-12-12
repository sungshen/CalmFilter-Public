using System.Globalization;
using System.Text.Json;
using CalmFilter;
using ControlCenterCli;
using FovCorrection;
using MotionSickness.Common;
using WindowRecorder;

namespace ControlCenter;

public sealed partial class MainForm
{
    private static readonly JsonSerializerOptions CommandJson = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private static readonly string[] PanelNames = ["corrections", "recording", "auto-fit", "data", "assistant"];
    private static readonly string[] CorrectionNames = ["display", "mouse", "fov"];

    internal async Task<string> ExecuteCommandAsync(string[] args)
    {
        if (args.Length == 0) return ControlCenterCommandHelp.Text;
        string command = args[0];
        var options = new CommandOptions(args);
        switch (command)
        {
            case "help":
                options.Allow();
                return ControlCenterCommandHelp.Text;
            case "status":
                options.Allow();
                return CaptureCommandStatus();
            case "list-target-windows":
                options.Allow();
                return FormatWindows(WindowCatalog.EnumerateTitledWindows(excludedHandle: Handle));
            case "refresh-target-windows":
                options.Allow();
                RefreshTargets();
                return FormatWindows(targetPicker.Items.Cast<WindowChoice>());
            case "select-target-window":
            {
                options.Allow("--window-handle");
                var target = ResolveCommandWindow(options.Require("--window-handle"));
                WindowChoice? existing = targetPicker.Items.Cast<WindowChoice>().FirstOrDefault(choice => choice.Handle == target.Handle);
                if (existing is null) targetPicker.Items.Add(target);
                targetPicker.SelectedItem = existing ?? target;
                return Json(new { WindowHandle = FormatWindowHandle(target.Handle), target.Title });
            }
            case "clear-target-window":
                options.Allow();
                targetPicker.SelectedIndex = -1;
                return "Target window cleared.";
            case "set-all-corrections":
            case "set-display-correction":
            case "set-mouse-correction":
            case "set-fov-correction":
            {
                options.Allow("--enabled");
                bool enabled = options.RequireBool("--enabled");
                if (enabled) RequireCommandTarget();
                if (command == "set-all-corrections")
                {
                    SetAllCorrections(enabled);
                    RecordSettingsChange();
                    if (Corrections.Any(correction => correction.IsEnabled != enabled))
                        throw new InvalidOperationException("Some corrections could not enter the requested state. Run status.");
                }
                else
                {
                    BuiltInCorrection correction = command switch
                    {
                        "set-display-correction" => colorCorrection,
                        "set-mouse-correction" => mouseCorrection,
                        _ => fovCorrection
                    };
                    correction.SetEnabled(enabled);
                    UpdateFilterButton();
                    UpdateMouseButton();
                    UpdateCorrectionToggle();
                    RecordSettingsChange();
                    if (correction.IsEnabled != enabled)
                        throw new InvalidOperationException("The correction could not enter the requested state. Check the target and effect settings.");
                }
                return CaptureCommandStatus();
            }
            case "list-color-modes":
                options.Allow();
                return Json(ColorFilterModes.Names.Select((name, index) => new { Index = index, Name = name }));
            case "configure-display-correction":
            {
                options.Allow("--brightness-strength", "--dark-threshold", "--color-mode", "--color-stimulation-reduction", "--show-reference-point");
                options.RequireAny();
                var settings = CaptureCorrectionSettings();
                ApplyCorrectionSettings(settings with
                {
                    BrightnessStrength = options.Int("--brightness-strength", 0, 100) ?? settings.BrightnessStrength,
                    DarkThreshold = options.Int("--dark-threshold", CorrectionSettings.MinBrightness, CorrectionSettings.MaxBrightness) ?? settings.DarkThreshold,
                    ColorModeIndex = options.Int("--color-mode", 0, ColorFilterModes.Names.Count - 1) ?? settings.ColorModeIndex,
                    ColorStrength = options.Int("--color-stimulation-reduction", 0, 100) ?? settings.ColorStrength,
                    ShowReferencePoint = options.Bool("--show-reference-point") ?? settings.ShowReferencePoint
                });
                return CaptureCommandStatus();
            }
            case "configure-mouse-correction":
            {
                options.Allow("--maximum-speed", "--sensitivity-percent", "--smoothing-percent");
                options.RequireAny();
                var settings = CaptureCorrectionSettings();
                ApplyCorrectionSettings(settings with
                {
                    MouseMaximumSpeed = options.Int("--maximum-speed", CorrectionSettings.MinMouseSpeed, CorrectionSettings.MaxMouseSpeed) ?? settings.MouseMaximumSpeed,
                    MouseSensitivity = options.Int("--sensitivity-percent", CorrectionSettings.MinMouseSensitivity, CorrectionSettings.MaxMouseSensitivity) ?? settings.MouseSensitivity,
                    MouseSmoothing = options.Int("--smoothing-percent", 0, 100) ?? settings.MouseSmoothing
                });
                return CaptureCommandStatus();
            }
            case "configure-fov-correction":
            {
                options.Allow("--zoom", "--warp-enabled", "--vignette-enabled", "--stabilization-enabled", "--warp-sharpness",
                    "--max-restriction-percent", "--full-effect-speed", "--base-vignette-percent", "--movement-keys-enabled");
                options.RequireAny();
                var fovOptions = fov.CaptureOptions();
                var updated = fovOptions with
                {
                    Warp = options.Bool("--warp-enabled") ?? fovOptions.Warp,
                    Vignette = options.Bool("--vignette-enabled") ?? fovOptions.Vignette,
                    Stabilization = options.Bool("--stabilization-enabled") ?? fovOptions.Stabilization,
                    Sharpness = options.Int("--warp-sharpness", 0, 100) ?? fovOptions.Sharpness,
                    MaxRestriction = options.Int("--max-restriction-percent", 0, 60) ?? fovOptions.MaxRestriction,
                    FullEffectSpeed = options.Int("--full-effect-speed", 300, 6000) ?? fovOptions.FullEffectSpeed,
                    BaseRestriction = options.Int("--base-vignette-percent", 0, 30) ?? fovOptions.BaseRestriction,
                    MovementKeys = options.Bool("--movement-keys-enabled") ?? fovOptions.MovementKeys
                };
                int zoom = options.Int("--zoom", 0, 100) ?? fov.Zoom;
                ConfigureFovFromCommand(updated, zoom);
                return CaptureCommandStatus();
            }
            case "configure-recording":
            {
                options.Allow("--include-cursor", "--capture-visible-region");
                options.RequireAny();
                if (recorder.IsRecording) throw new InvalidOperationException("Stop the current recording before changing recording options.");
                bool cursor = options.Bool("--include-cursor") ?? cursorCapture.Checked;
                bool region = options.Bool("--capture-visible-region") ?? captureVisibleRegion.Checked;
                applyingCorrectionSettings = true;
                try
                {
                    cursorCapture.Checked = cursor;
                    captureVisibleRegion.Checked = region;
                }
                finally
                {
                    applyingCorrectionSettings = false;
                    RecordSettingsChange();
                }
                return CaptureCommandStatus();
            }
            case "start-recording":
            {
                options.Allow("--output-mp4", "--overwrite");
                RequireCommandTarget();
                string path = options.RequirePath("--output-mp4");
                bool overwrite = options.Bool("--overwrite") ?? false;
                recorder.IncludeCursor = cursorCapture.Checked;
                recorder.CaptureVisibleRegion = captureVisibleRegion.Checked;
                recorder.StartSelectedRecording(path, overwrite);
                RefreshStatus();
                return CaptureCommandStatus();
            }
            case "pause-recording":
            case "resume-recording":
                options.Allow();
                if (!recorder.IsRecording || recorder.IsStopping)
                    throw new InvalidOperationException("No recording is available to pause or resume.");
                if (recorder.IsPaused != (command == "pause-recording")) recorder.ToggleRecordingPause();
                RefreshStatus();
                return CaptureCommandStatus();
            case "stop-recording":
                options.Allow();
                if (!recorder.IsRecording) throw new InvalidOperationException("There is no active recording.");
                recorder.StopActiveRecording();
                RefreshStatus();
                return CaptureCommandStatus();
            case "analyze-video":
            {
                options.Allow("--video", "--output-analysis-json");
                string output = options.PathOrDefault("--output-analysis-json", "");
                if (output.Length > 0) RequireJsonExtension(output);
                var analysis = await recorder.AnalyzeVideoFileAsync(options.RequirePath("--video"));
                if (output.Length > 0) await Task.Run(() => WriteAnalysis(output, analysis));
                return SummarizeAnalysis(analysis, output);
            }
            case "cancel-analysis":
                options.Allow();
                if (!recorder.CancelAnalysis()) throw new InvalidOperationException("No analysis is running.");
                return "Analysis cancellation requested.";
            case "open-analysis-report":
            {
                options.Allow("--analysis-json");
                var analysis = await recorder.OpenAnalysisFileAsync(options.RequirePath("--analysis-json"));
                recorder.ShowLatestAnalysisWindow(this);
                return SummarizeAnalysis(analysis);
            }
            case "show-latest-analysis":
            {
                options.Allow();
                var analysis = RequireLatestAnalysis();
                recorder.ShowLatestAnalysisWindow(this);
                return SummarizeAnalysis(analysis);
            }
            case "save-latest-analysis":
            {
                options.Allow("--output-analysis-json");
                string path = options.RequirePath("--output-analysis-json");
                RequireJsonExtension(path);
                var analysis = RequireLatestAnalysis();
                await Task.Run(() => WriteAnalysis(path, analysis));
                return SummarizeAnalysis(analysis, path);
            }
            case "list-saved-analysis-reports":
                options.Allow();
                return Json(GetSavedAnalysisReports().Select(report => new { report.Path, report.DisplayName }));
            case "compare-video-stabilization":
            {
                options.Allow("--video");
                using var filter = new RecordingStabilizer();
                var result = await recorder.CompareStabilizationAsync(options.RequirePath("--video"), filter.ProcessFrame,
                    new Progress<int>(), CancellationToken.None);
                return Json(new
                {
                    result.Before.FilePath,
                    Samples = result.Before.Samples.Count,
                    BeforeAverageRisk = result.Before.AverageRisk,
                    AfterAverageRisk = result.After.AverageRisk,
                    result.BeforeShakeP95,
                    result.AfterShakeP95,
                    result.UsedMouseCounts
                });
            }
            case "cancel-stabilization-comparison":
                options.Allow();
                if (!recorder.IsComparingStabilization || !recorder.CancelAnalysis())
                    throw new InvalidOperationException("No stabilization comparison is running.");
                return "Stabilization comparison cancellation requested.";
            case "open-latest-analysis-video":
            {
                options.Allow();
                string path = RequireLatestAnalysis().FilePath;
                if (!File.Exists(path)) throw new FileNotFoundException("The source video could not be found.", path);
                OpenFolder(path);
                return Json(new { Path = path });
            }
            case "apply-auto-fit":
            {
                options.Allow("--analysis-json");
                string[] paths = options.RequireMany("--analysis-json");
                await FitFromAnalysesAsync(paths, showErrors: false);
                return Json(new { ReportCount = autoFitAnalyses.Count, Message = autoFitStatus.Text, Settings = CaptureCorrectionSettings() });
            }
            case "list-auto-fit-reports":
                options.Allow();
                return Json(autoFitAnalyses.Select(entry => new { Path = entry.Key, entry.Value.Analysis.AverageRisk }));
            case "clear-auto-fit":
                options.Allow();
                ClearAutoFitReports();
                return "Auto-fit report history cleared.";
            case "save-correction-settings":
            {
                options.Allow("--settings-json");
                string path = options.PathOrDefault("--settings-json", SettingsPath);
                RequireJsonExtension(path);
                CorrectionSettings settings = CaptureCorrectionSettings();
                await Task.Run(() => settings.Save(path));
                return Json(new { Path = path, Settings = settings });
            }
            case "load-correction-settings":
            {
                options.Allow("--settings-json");
                string path = options.PathOrDefault("--settings-json", SettingsPath);
                ApplyCorrectionSettings(await Task.Run(() => CorrectionSettings.Load(path)));
                return CaptureCommandStatus();
            }
            case "export-correction-settings-hex":
                options.Allow();
                return CaptureCorrectionSettings().ExportHex();
            case "import-correction-settings-hex":
                options.Allow("--hex");
                ApplyCorrectionSettings(CorrectionSettings.ImportHex(options.Require("--hex")));
                return CaptureCommandStatus();
            case "undo-settings":
            case "redo-settings":
                options.Allow();
                if (command == "undo-settings") ReplaySettings(undoSettings, redoSettings);
                else ReplaySettings(redoSettings, undoSettings);
                return CaptureCommandStatus();
            case "open-panel":
            {
                options.Allow("--panel");
                int index = options.RequireChoice("--panel", PanelNames);
                RequireRestoredControlCenter();
                if (index < 2) RequireCommandTarget();
                if (!drawerOpen || selectedTab != index) OpenTab(index);
                return CaptureCommandStatus();
            }
            case "close-panel":
                options.Allow();
                if (drawerOpen) CollapseDrawer();
                return CaptureCommandStatus();
            case "set-panel-expanded":
                options.Allow("--expanded");
                RequireRestoredControlCenter();
                if (options.RequireBool("--expanded") != large) ToggleExpanded();
                return CaptureCommandStatus();
            case "set-correction-section-expanded":
            {
                options.Allow("--section", "--expanded");
                int index = options.RequireChoice("--section", CorrectionNames);
                bool expanded = options.RequireBool("--expanded");
                RequireRestoredControlCenter();
                RequireCommandTarget();
                if (!drawerOpen || selectedTab != 0) OpenTab(0);
                FinishCommandAccordionReveal();
                AccordionSection section = integratedSections[index];
                if (section.IsExpanded != expanded) ToggleAccordionSection(section);
                return CaptureCommandStatus();
            }
            case "move-control-center":
            {
                options.Allow("--left", "--top");
                var point = new Point(options.RequireInt("--left"), options.RequireInt("--top"));
                RequireRestoredControlCenter();
                Location = FitInWorkingArea(point, Screen.FromPoint(point).WorkingArea);
                RecordSettingsChange();
                return CaptureCommandStatus();
            }
            case "minimize-control-center":
                options.Allow();
                MinimizeToTaskbar();
                return "Control Center minimize requested.";
            case "restore-control-center":
                options.Allow();
                if (dockAnimationTimer.Enabled)
                {
                    dockAnimationTimer.Stop();
                    RestorePreMinimizeLocation();
                }
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                return CaptureCommandStatus();
            case "open-quick-filter-wheel":
            {
                options.Allow("--window-handle");
                if (WindowState != FormWindowState.Minimized)
                    throw new InvalidOperationException("Minimize Control Center before opening the quick-filter wheel.");
                WindowChoice? target = options.Optional("--window-handle") is { } requested
                    ? ResolveCommandWindow(requested) : targetPicker.SelectedItem as WindowChoice;
                if (target is null || !QuickFilterTargetPicker.IsAvailable(target.Handle))
                    throw new InvalidOperationException("Select an available target window or supply its --window-handle.");
                if (quickFilterWheel is null || quickFilterTarget?.Handle != target.Handle)
                {
                    CloseQuickFilters(restoreFocus: false);
                    OpenQuickFilters(QuickFilterNative.GetForegroundWindow(), target, Screen.FromHandle(target.Handle));
                }
                if (quickFilterWheel is { } wheel)
                {
                    wheel.Arm();
                    wheel.BringToFront();
                    QuickFilterNative.SetForegroundWindow(wheel.Handle);
                }
                return CaptureCommandStatus();
            }
            case "close-quick-filter-wheel":
                options.Allow();
                CloseQuickFilters(restoreFocus: true);
                return CaptureCommandStatus();
            case "toggle-quick-filter":
            {
                options.Allow("--filter");
                var service = (QuickFilterService)options.RequireChoice("--filter", CorrectionNames);
                if (quickFilterWheel is not { } wheel || quickFilterTarget is not { } choice ||
                    !QuickFilterTargetPicker.IsAvailable(choice.Handle))
                    throw new InvalidOperationException("Open the quick-filter wheel while a target window is available.");
                ToggleQuickFilter(wheel, service);
                return CaptureCommandStatus();
            }
            case "show-developer-graph":
            case "hide-developer-graph":
                options.Allow();
                if (command == "show-developer-graph") RequireRestoredControlCenter();
                if ((developerGraph is { IsDisposed: false, Visible: true }) != (command == "show-developer-graph"))
                    ToggleDeveloperGraph();
                return CaptureCommandStatus();
            case "open-local-data-folder":
                options.Allow();
                Directory.CreateDirectory(DataDirectory);
                OpenFolder(DataDirectory);
                return Json(new { Path = DataDirectory });
            case "open-test-videos-folder":
                options.Allow();
                var directory = FindTestVideosFolder() ?? throw new DirectoryNotFoundException("The test-videos folder could not be found.");
                OpenFolder(directory);
                return Json(new { Path = directory });
            case "show-emergency-curtain":
                options.Allow();
                OpenEmergencyCurtain();
                return CaptureCommandStatus();
            case "hide-emergency-curtain":
                options.Allow();
                CloseEmergencyCurtain();
                return CaptureCommandStatus();
            case "close-control-center":
                options.Allow();
                if (recorder.IsRecording || recorder.IsAnalyzing || fittingAnalyses)
                    throw new InvalidOperationException("Finish the current recording, analysis, or auto-fit before closing Control Center.");
                return "Control Center shutdown requested.";
            default:
                throw new ArgumentException($"Unknown command: {command}. Run --help for the command list.");
        }
    }

    private string CaptureCommandStatus()
    {
        var target = targetPicker.SelectedItem as WindowChoice;
        Point location = locationBeforeMinimize ?? Location;
        return Json(new
        {
            TargetWindow = target is null ? null : new { WindowHandle = FormatWindowHandle(target.Handle), target.Title },
            DisplayCorrection = colorCorrection.IsEnabled,
            MouseCorrection = mouseCorrection.IsEnabled,
            FovCorrection = fovCorrection.IsEnabled,
            Settings = CaptureCorrectionSettings(),
            FovEffects = fov.CaptureOptions(),
            Recording = new
            {
                recorder.IsRecording, recorder.IsPaused, recorder.IsStopping, recorder.IsAnalyzing, recorder.IsComparingStabilization,
                recorder.OutputPath, recorder.RecordingStatus, IncludeCursor = cursorCapture.Checked,
                CaptureVisibleRegion = captureVisibleRegion.Checked
            },
            ControlCenter = new
            {
                location.X, location.Y, Minimized = WindowState == FormWindowState.Minimized,
                Minimizing = dockAnimationTimer.Enabled,
                Panel = drawerOpen && selectedTab >= 0 ? PanelNames[selectedTab] : null,
                Expanded = large,
                EmergencyCurtainOpen = IsEmergencyCurtainOpen,
                QuickFilterWheelOpen = quickFilterWheel is not null,
                DeveloperGraphVisible = developerGraph is { IsDisposed: false, Visible: true }
            },
            AutoFitReportCount = autoFitAnalyses.Count,
            CanUndoSettings = undoSettings.Count > 0,
            CanRedoSettings = redoSettings.Count > 0
        });
    }

    private void ConfigureFovFromCommand(FovView.Options options, int zoom)
    {
        applyingCorrectionSettings = true;
        try
        {
            bool wasEnabled = fov.IsEnabled;
            fov.ApplyOptions(options);
            fov.Zoom = zoom;
            if (wasEnabled && (options.Warp || options.Vignette || options.Stabilization)) fov.SetEnabled(true);
        }
        finally
        {
            applyingCorrectionSettings = false;
            UpdateCorrectionToggle();
            RecordSettingsChange();
        }
    }

    private void RequireRestoredControlCenter()
    {
        if (WindowState == FormWindowState.Minimized || dockAnimationTimer.Enabled)
            throw new InvalidOperationException("Run restore-control-center first.");
    }

    private WindowChoice ResolveCommandWindow(string value)
    {
        if (!value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ||
            !long.TryParse(value.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long nativeHandle) ||
            nativeHandle == 0)
            throw new ArgumentException("--window-handle must be a hexadecimal window handle starting with 0x.");
        var handle = new IntPtr(nativeHandle);
        if (handle == Handle || WindowCatalog.GetTitledWindow(handle) is not { } target)
            throw new ArgumentException("The target is unavailable. Run list-target-windows for current handles.");
        return target;
    }

    private void RequireCommandTarget()
    {
        if (targetPicker.SelectedItem is not WindowChoice target || WindowCatalog.GetTitledWindow(target.Handle) is null)
            throw new InvalidOperationException("Select an available target window first.");
    }

    private VideoAnalysis RequireLatestAnalysis() =>
        recorder.LatestAnalysis ?? throw new InvalidOperationException("Analyze a video or open an analysis report first.");

    private void FinishCommandAccordionReveal()
    {
        if (!revealingSectionsSequentially) return;
        revealingSectionsSequentially = false;
        drawerAnimationTimer.Stop();
        foreach (AccordionSection section in integratedSections)
            SetAccordionSectionHeight(section, section.IsExpanded ? section.ExpandedHeight : AccordionHeaderHeight);
    }

    private static void RequireJsonExtension(string path)
    {
        if (!string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The output path must end in .json.");
    }

    private static void WriteAnalysis(string path, VideoAnalysis analysis)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        VideoAnalysisFile.Save(path, analysis);
    }

    private static string SummarizeAnalysis(VideoAnalysis analysis, string? output = null) => Json(new
    {
        analysis.FilePath, analysis.DurationSeconds, Samples = analysis.Samples.Count,
        analysis.AverageRisk, analysis.PeakRisk, analysis.Fov,
        OutputAnalysisJson = string.IsNullOrEmpty(output) ? null : output
    });

    private static string FormatWindows(IEnumerable<WindowChoice> choices) =>
        Json(choices.Select(choice => new { WindowHandle = FormatWindowHandle(choice.Handle), choice.Title }));

    private static string FormatWindowHandle(IntPtr handle) => $"0x{handle.ToInt64():X}";
    private static string Json<T>(T value) => JsonSerializer.Serialize(value, CommandJson);

    private sealed class CommandOptions
    {
        private readonly Dictionary<string, List<string>> values = new(StringComparer.Ordinal);

        internal CommandOptions(string[] args)
        {
            for (int i = 1; i < args.Length; i += 2)
            {
                string name = args[i];
                if (!name.StartsWith("--", StringComparison.Ordinal) || i + 1 >= args.Length)
                    throw new ArgumentException($"Expected an option followed by its value: {name}.");
                if (!values.TryGetValue(name, out var entries)) values.Add(name, entries = []);
                entries.Add(args[i + 1]);
            }
        }

        internal void Allow(params string[] names)
        {
            foreach (string name in values.Keys)
                if (!names.Contains(name, StringComparer.Ordinal))
                    throw new ArgumentException($"Unknown option for this command: {name}.");
        }

        internal void RequireAny()
        {
            if (values.Count == 0) throw new ArgumentException("Supply at least one configuration option.");
        }

        internal string? Optional(string name)
        {
            if (!values.TryGetValue(name, out var entries)) return null;
            if (entries.Count != 1) throw new ArgumentException($"Specify {name} once.");
            if (string.IsNullOrWhiteSpace(entries[0])) throw new ArgumentException($"Supply a value for {name}.");
            return entries[0];
        }

        internal string Require(string name) => Optional(name) ?? throw new ArgumentException($"Missing required option {name}.");
        internal string RequirePath(string name) => Path.GetFullPath(Require(name));
        internal string PathOrDefault(string name, string fallback) => Optional(name) is { } value ? Path.GetFullPath(value) : fallback;

        internal string[] RequireMany(string name)
        {
            if (!values.TryGetValue(name, out var entries) || entries.Any(string.IsNullOrWhiteSpace))
                throw new ArgumentException($"Supply at least one value for {name}.");
            return entries.ToArray();
        }

        internal bool? Bool(string name)
        {
            string? raw = Optional(name);
            if (raw is null) return null;
            if (bool.TryParse(raw, out bool value)) return value;
            throw new ArgumentException($"{name} must be true or false.");
        }

        internal bool RequireBool(string name) => Bool(name) ?? throw new ArgumentException($"Missing required option {name}.");

        internal int? Int(string name, int minimum, int maximum)
        {
            string? raw = Optional(name);
            if (raw is null) return null;
            if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) &&
                value >= minimum && value <= maximum) return value;
            throw new ArgumentException($"{name} must be an integer from {minimum} to {maximum}.");
        }

        internal int RequireInt(string name) =>
            Int(name, int.MinValue, int.MaxValue) ?? throw new ArgumentException($"Missing required option {name}.");

        internal int RequireChoice(string name, string[] choices)
        {
            int index = Array.IndexOf(choices, Require(name));
            if (index >= 0) return index;
            throw new ArgumentException($"{name} must be one of {string.Join(", ", choices)}.");
        }
    }
}
