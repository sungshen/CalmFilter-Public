using System.Diagnostics;
using System.Text.Json;
using MotionSickness.Common;
using ScreenRecorderLib;

namespace WindowRecorder;

public sealed class MainForm : UserControl
{
    private const int HotkeyStart = 1;
    private const int HotkeyPause = 2;
    private const int HotkeyStop = 3;

    private readonly ComboBox windowList = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Button refreshButton = new() { Text = "창 목록 새로고침", AutoSize = true };
    private readonly CheckBox cursorCheck = new() { Text = "마우스 커서 포함", Checked = true, AutoSize = true };
    private readonly Button startButton = new() { Text = "녹화 시작 (F8)", AutoSize = true };
    private readonly Button pauseButton = new() { Text = "일시정지 (F9)", AutoSize = true, Enabled = false };
    private readonly Button stopButton = new() { Text = "■ 정지 (F10)", AutoSize = true, Enabled = false };
    private readonly Button analyzeButton = new() { Text = "기존 MP4 분석", AutoSize = true };
    private readonly Label statusLabel = new() { Text = "대기 중", AutoSize = true };
    private readonly Label fileLabel = new() { Text = "저장 위치: 녹화 시작 시 선택", AutoEllipsis = true, AutoSize = false };
    private readonly VideoAnalysisCache analysisCache = new(VideoAnalysisCache.DefaultDirectory, VideoAnalysisFile.DefaultDirectory);

    private Recorder? recorder;
    private InputEventMonitor? inputMonitor;
    private IReadOnlyList<double>? pendingInputEvents;
    private IReadOnlyList<(double Time, double Speed)>? pendingMouseSpeeds;
    private string pendingMouseSpeedUnit = "px/s";
    private bool paused;
    private bool stopping;
    private bool analyzing;
    private bool showRecordingDialogs = true;
    private CancellationTokenSource? analysisCancellation;
    private string? outputPath;
    private VideoAnalysis? lastAnalysis;
    private AnalysisForm? analysisWindow;
    public bool IntegratedMode { get; set; }
    public bool IsRecording => recorder is not null;
    public bool IsPaused => paused;
    public bool IsStopping => stopping;
    public bool IsAnalyzing => analyzing;
    public bool IsComparingStabilization { get; private set; }
    public string RecordingStatus => statusLabel.Text.StartsWith("분석 완료 · 최고 위험도 ", StringComparison.Ordinal)
        ? "분석 완료"
        : statusLabel.Text;
    public string? OutputPath => outputPath;
    public VideoAnalysis? LatestAnalysis => lastAnalysis;
    private IWin32Window DialogOwner => FindForm() is Form host ? host : this;

    public MainForm()
    {
        BackColor = Color.White;
        Font = new Font("Segoe UI", 10F);

        var title = new Label
        {
            Text = "녹화할 창을 선택하세요",
            Font = new Font(Font, FontStyle.Bold),
            AutoSize = true
        };
        windowList.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        fileLabel.Dock = DockStyle.Fill;

        var windowRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true };
        windowRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        windowRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        windowRow.Controls.Add(windowList, 0, 0);
        windowRow.Controls.Add(refreshButton, 1, 0);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
        buttons.Controls.Add(startButton);
        buttons.Controls.Add(pauseButton);
        buttons.Controls.Add(stopButton);
        buttons.Controls.Add(analyzeButton);

        var statusRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        statusRow.Controls.Add(new Label { Text = "상태:", AutoSize = true, Font = new Font(Font, FontStyle.Bold) });
        statusRow.Controls.Add(statusLabel);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
            RowCount = 6,
            ColumnCount = 1
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(title);
        layout.Controls.Add(windowRow);
        layout.Controls.Add(cursorCheck);
        layout.Controls.Add(buttons);
        layout.Controls.Add(statusRow);
        layout.Controls.Add(fileLabel);
        Controls.Add(layout);

        refreshButton.Click += (_, _) => RefreshWindows();
        startButton.Click += (_, _) => StartRecording();
        pauseButton.Click += (_, _) => TogglePause();
        stopButton.Click += (_, _) => StopRecording();
        analyzeButton.Click += async (_, _) => await AnalyzeVideoFromDialogAsync();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (IntegratedMode) return;
        bool ok = NativeMethods.RegisterHotKey(Handle, HotkeyStart, NativeMethods.ModNoRepeat, (uint)Keys.F8)
            & NativeMethods.RegisterHotKey(Handle, HotkeyPause, NativeMethods.ModNoRepeat, (uint)Keys.F9)
            & NativeMethods.RegisterHotKey(Handle, HotkeyStop, NativeMethods.ModNoRepeat, (uint)Keys.F10);
        if (!ok)
            BeginInvoke(() => MessageBox.Show(this, "F8, F9 또는 F10을 다른 프로그램이 사용 중입니다. 버튼은 계속 사용할 수 있습니다.", "단축키 등록 실패", MessageBoxButtons.OK, MessageBoxIcon.Warning));
        BeginInvoke(RefreshWindows);
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        if (!IntegratedMode)
        {
            NativeMethods.UnregisterHotKey(Handle, HotkeyStart);
            NativeMethods.UnregisterHotKey(Handle, HotkeyPause);
            NativeMethods.UnregisterHotKey(Handle, HotkeyStop);
        }
        base.OnHandleDestroyed(e);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == NativeMethods.WmHotkey)
        {
            switch (m.WParam.ToInt32())
            {
                case HotkeyStart: StartRecording(); break;
                case HotkeyPause: TogglePause(); break;
                case HotkeyStop: StopRecording(); break;
            }
        }
        base.WndProc(ref m);
    }

    private void RefreshWindows()
    {
        IntPtr previous = (windowList.SelectedItem as WindowChoice)?.Handle ?? IntPtr.Zero;
        IntPtr hostHandle = FindForm()?.Handle ?? Handle;
        var items = WindowCatalog.EnumerateTitledWindows(excludedHandle: hostHandle);
        WindowChoiceList.Replace(windowList, items, previous);
    }

    public IReadOnlyList<(IntPtr Handle, string Title)> GetWindowChoices() =>
        windowList.Items.Cast<WindowChoice>().Select(item => (item.Handle, item.Title)).ToArray();

    public void RefreshWindowChoices() => RefreshWindows();

    public void UseSharedWindow(IntPtr handle, string title)
    {
        WindowChoiceList.ReplaceWithSingle(windowList, handle, title);
        windowList.Enabled = false;
        refreshButton.Enabled = false;
    }

    public bool IncludeCursor { get => cursorCheck.Checked; set => cursorCheck.Checked = value; }
    public bool CaptureVisibleRegion { get; set; }
    public void StartSelectedRecording() => StartRecording();

    public void StartSelectedRecording(string path, bool overwrite)
    {
        if (recorder is not null || stopping || analyzing)
            throw new InvalidOperationException("Finish the current recording or analysis first.");
        if (windowList.SelectedItem is not WindowChoice selected || !NativeMethods.IsWindow(selected.Handle))
            throw new InvalidOperationException("Select an available target window first.");
        if (!string.Equals(Path.GetExtension(path), ".mp4", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The recording output path must end in .mp4.");
        string fullPath = Path.GetFullPath(path);
        if (File.Exists(fullPath) && !overwrite)
            throw new IOException("The recording file exists. Pass --overwrite true to replace it.");
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        BeginRecording(selected, fullPath, showDialogs: false);
    }

    public void ToggleRecordingPause() => TogglePause();
    public void StopActiveRecording() => StopRecording();
    public bool CancelAnalysis()
    {
        if (analysisCancellation is not { IsCancellationRequested: false } operation) return false;
        operation.Cancel();
        return true;
    }

    public async Task<VideoAnalysis> AnalyzeVideoFileAsync(string path)
    {
        if (recorder is not null || analyzing)
            throw new InvalidOperationException("Finish the current recording or analysis first.");
        return (await AnalyzeVideoAsync(path, showResult: false))!;
    }

    public async Task<VideoAnalysis> OpenAnalysisFileAsync(string path)
    {
        var analysis = await Task.Run(() => VideoAnalysisFile.Load(path));
        lastAnalysis = analysis;
        return analysis;
    }

    public void ShowLatestAnalysisWindow(IWin32Window owner)
    {
        if (lastAnalysis is not { } analysis) throw new InvalidOperationException("No analysis is available.");
        analysisWindow?.Close();
        analysisWindow = new AnalysisForm(analysis);
        analysisWindow.Show(owner);
    }

    // The integrated host forwards raw input on the WinForms message thread.
    public void RecordRelativeMouseMove(int deltaX, int deltaY) => inputMonitor?.RecordRelativeMouseMove(deltaX, deltaY);
    public void AnalyzeExistingVideo() => _ = AnalyzeVideoFromDialogAsync();

    public async Task<VideoStabilizationComparison> CompareStabilizationAsync(string path,
        Action<OpenCvSharp.Mat, TimeSpan, double, OpenCvSharp.Mat?> stabilize,
        IProgress<int> progress, CancellationToken cancellationToken)
    {
        if (IsRecording || IsAnalyzing)
            throw new InvalidOperationException("녹화나 분석이 끝난 뒤 비교해 주세요.");

        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        analysisCancellation = cancellation;
        analyzing = true;
        IsComparingStabilization = true;
        analyzeButton.Enabled = startButton.Enabled = false;
        statusLabel.Text = "안정화 전후 비교 중…";
        try
        {
            var result = await Task.Run(() =>
            {
                var inputs = LoadAnalysisInputs(path);
                return VideoAnalyzer.CompareStabilization(path, inputs.Events, inputs.MouseSpeeds,
                    progress, cancellation.Token, inputs.MouseSpeedUnit, stabilize);
            }, cancellation.Token);
            if (!IsDisposed) statusLabel.Text = "안정화 전후 비교 완료";
            return result;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            if (!IsDisposed) statusLabel.Text = "안정화 전후 비교 취소";
            throw;
        }
        catch
        {
            if (!IsDisposed) statusLabel.Text = "안정화 전후 비교 실패";
            throw;
        }
        finally
        {
            analysisCancellation = null;
            analyzing = false;
            IsComparingStabilization = false;
            if (!IsDisposed)
            {
                analyzeButton.Enabled = true;
                startButton.Enabled = recorder is null;
            }
        }
    }

    private void StartRecording()
    {
        if (recorder is not null || stopping || analyzing) return;
        if (windowList.SelectedItem is not WindowChoice selected || !NativeMethods.IsWindow(selected.Handle))
        {
            MessageBox.Show(this, "녹화할 창을 선택해 주세요. 창이 닫혔다면 목록을 새로고침하세요.", "창 선택", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var dialog = new SaveFileDialog
        {
            Filter = "MP4 동영상 (*.mp4)|*.mp4",
            DefaultExt = "mp4",
            AddExtension = true,
            FileName = $"녹화_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.mp4",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(DialogOwner) != DialogResult.OK) return;

        try { BeginRecording(selected, dialog.FileName); }
        catch (Exception error)
        {
            MessageBox.Show(DialogOwner, error.Message, "녹화 시작 실패", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void BeginRecording(WindowChoice selected, string path, bool showDialogs = true)
    {
        RecordingSourceBase source;
        ScreenRect? crop = null;
        if (CaptureVisibleRegion)
        {
            var origin = new NativeMethods.WindowPoint();
            Screen screen = Screen.FromHandle(selected.Handle);
            if (!NativeMethods.GetClientRect(selected.Handle, out var client) ||
                !NativeMethods.ClientToScreen(selected.Handle, ref origin) ||
                client.Right < 2 || client.Bottom < 2 ||
                !screen.Bounds.Contains(new Rectangle(origin.X, origin.Y, client.Right, client.Bottom)))
            {
                throw new InvalidOperationException("대상 창의 내용 전체를 한 화면 안에 배치한 뒤 다시 시도하세요.");
            }
            crop = new ScreenRect(origin.X - screen.Bounds.Left, origin.Y - screen.Bounds.Top, client.Right, client.Bottom);
            source = new DisplayRecordingSource(screen.DeviceName)
            {
                IsCursorCaptureEnabled = cursorCheck.Checked,
                IsBorderRequired = true
            };
        }
        else
        {
            source = new WindowRecordingSource(selected.Handle)
            {
                IsCursorCaptureEnabled = cursorCheck.Checked,
                IsBorderRequired = true
            };
        }

        outputPath = path;
        showRecordingDialogs = showDialogs;
        var options = new RecorderOptions
        {
            SourceOptions = new SourceOptions
            {
                RecordingSources = [source]
            },
            OutputOptions = new OutputOptions { RecorderMode = RecorderMode.Video, SourceRect = crop },
            VideoEncoderOptions = new VideoEncoderOptions
            {
                Framerate = 30,
                Encoder = new H264VideoEncoder
                {
                    BitrateMode = H264BitrateControlMode.Quality,
                    EncoderProfile = H264Profile.Main
                }
            },
            AudioOptions = new AudioOptions { IsAudioEnabled = false }
        };

        recorder = Recorder.CreateRecorder(options);
        recorder.OnRecordingComplete += Recorder_OnRecordingComplete;
        recorder.OnRecordingFailed += Recorder_OnRecordingFailed;
        pendingInputEvents = null;
        pendingMouseSpeeds = null;
        pendingMouseSpeedUnit = "px/s";
        try
        {
            inputMonitor = new InputEventMonitor(selected.Handle, externalRawInput: IntegratedMode);
            inputMonitor.Start();
        }
        catch
        {
            inputMonitor?.Dispose();
            inputMonitor = null;
        }
        try
        {
            recorder.Record(outputPath);
            paused = false;
            SetRecordingUi("● 녹화 중");
        }
        catch
        {
            CleanupRecorder();
            statusLabel.Text = "녹화 실패";
            throw;
        }
    }

    private void TogglePause()
    {
        if (recorder is null || stopping) return;
        if (paused)
        {
            recorder.Resume();
            inputMonitor?.Resume();
            paused = false;
            pauseButton.Text = "일시정지 (F9)";
            statusLabel.Text = "● 녹화 중";
        }
        else
        {
            recorder.Pause();
            inputMonitor?.Pause();
            paused = true;
            pauseButton.Text = "계속 녹화 (F9)";
            statusLabel.Text = "Ⅱ 일시정지";
        }
    }

    private void StopRecording()
    {
        if (recorder is null || stopping) return;
        stopping = true;
        stopButton.Enabled = false;
        pauseButton.Enabled = false;
        statusLabel.Text = "MP4 저장 중…";
        StopInputMonitoring();
        recorder.Stop();
    }

    private void Recorder_OnRecordingComplete(object? sender, RecordingCompleteEventArgs e)
    {
        if (IsDisposed) return;
        BeginInvoke(() =>
        {
            StopInputMonitoring();
            IReadOnlyList<double>? inputEvents = pendingInputEvents;
            IReadOnlyList<(double Time, double Speed)>? mouseSpeeds = pendingMouseSpeeds;
            bool sidecarsSaved = true;
            try { RecordingSidecars.WriteInputEvents(e.FilePath, inputEvents ?? Array.Empty<double>()); }
            catch { sidecarsSaved = false; }
            try { RecordingSidecars.WriteMouseSpeeds(e.FilePath, mouseSpeeds ?? Array.Empty<(double, double)>(), pendingMouseSpeedUnit); }
            catch { sidecarsSaved = false; }
            CleanupRecorder();
            statusLabel.Text = "저장 완료 · 분석 준비 중…";
            fileLabel.Text = $"저장 위치: {e.FilePath}";
            var fallbackInputs = sidecarsSaved ? null : new AnalysisInputs(inputEvents, mouseSpeeds, pendingMouseSpeedUnit, CanCache: false);
            _ = AnalyzeRecordedVideoAsync(e.FilePath, fallbackInputs, showRecordingDialogs);
        });
    }

    private async Task AnalyzeRecordedVideoAsync(string path, AnalysisInputs? fallbackInputs, bool showResult)
    {
        try { await AnalyzeVideoAsync(path, fallbackInputs: fallbackInputs, showResult: showResult); }
        catch (OperationCanceledException) { }
        catch (Exception exception) { System.Diagnostics.Trace.TraceWarning(exception.Message); }
    }

    private void Recorder_OnRecordingFailed(object? sender, RecordingFailedEventArgs e)
    {
        if (IsDisposed) return;
        BeginInvoke(() =>
        {
            StopInputMonitoring();
            CleanupRecorder();
            statusLabel.Text = "녹화 실패";
            if (showRecordingDialogs)
                MessageBox.Show(this, $"녹화 중 오류가 발생했습니다.\n\n{e.Error}", "녹화 실패", MessageBoxButtons.OK, MessageBoxIcon.Error);
        });
    }

    private void SetRecordingUi(string status)
    {
        startButton.Enabled = false;
        refreshButton.Enabled = false;
        windowList.Enabled = false;
        cursorCheck.Enabled = false;
        analyzeButton.Enabled = false;
        pauseButton.Enabled = true;
        stopButton.Enabled = true;
        statusLabel.Text = status;
        fileLabel.Text = $"저장 위치: {outputPath}";
    }

    private void CleanupRecorder()
    {
        inputMonitor?.Dispose();
        inputMonitor = null;
        recorder?.Dispose();
        recorder = null;
        paused = false;
        stopping = false;
        startButton.Enabled = true;
        refreshButton.Enabled = true;
        windowList.Enabled = true;
        cursorCheck.Enabled = true;
        analyzeButton.Enabled = true;
        pauseButton.Enabled = false;
        pauseButton.Text = "일시정지 (F9)";
        stopButton.Enabled = false;
    }

    public async Task AnalyzeVideoFromDialogAsync(IWin32Window? owner = null)
    {
        owner ??= DialogOwner;
        if (recorder is not null || analyzing)
        {
            MessageBox.Show(owner, "현재 작업을 마친 뒤 영상을 분석해 주세요.", "영상 분석", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var dialog = new OpenFileDialog
        {
            Filter = "MP4 동영상 (*.mp4)|*.mp4|모든 동영상|*.mp4;*.avi;*.mov;*.mkv",
            CheckFileExists = true,
            Multiselect = false,
            RestoreDirectory = true,
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)
        };
        if (dialog.ShowDialog(owner) == DialogResult.OK)
            await AnalyzeVideoAsync(dialog.FileName, owner);
    }

    public async Task SaveLatestAnalysisAsync(IWin32Window? owner = null)
    {
        owner ??= DialogOwner;
        if (lastAnalysis is not VideoAnalysis analysis)
        {
            MessageBox.Show(owner, "저장할 결과가 없습니다. 먼저 영상을 분석해 주세요.", "영상 분석 결과", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            Directory.CreateDirectory(VideoAnalysisFile.DefaultDirectory);
            using var dialog = new SaveFileDialog
            {
                Filter = VideoAnalysisFile.DialogFilter,
                DefaultExt = "json",
                AddExtension = true,
                OverwritePrompt = true,
                RestoreDirectory = true,
                FileName = Path.GetFileNameWithoutExtension(analysis.FilePath) + ".analysis.json",
                InitialDirectory = VideoAnalysisFile.DefaultDirectory
            };
            if (dialog.ShowDialog(owner) != DialogResult.OK) return;
            string path = dialog.FileName;
            await Task.Run(() => VideoAnalysisFile.Save(path, analysis));
            if (!IsDisposed)
                MessageBox.Show(owner, $"영상 분석 결과를 저장했습니다.\n\n{path}", "결과 저장 완료", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception error)
        {
            MessageBox.Show(owner, $"영상 분석 결과를 저장하지 못했습니다.\n\n{error.Message}", "결과 저장 실패", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    public async Task OpenSavedAnalysisAsync(IWin32Window? owner = null)
    {
        owner ??= DialogOwner;
        try
        {
            Directory.CreateDirectory(VideoAnalysisFile.DefaultDirectory);
            using var dialog = new OpenFileDialog
            {
                Filter = VideoAnalysisFile.DialogFilter,
                CheckFileExists = true,
                RestoreDirectory = true,
                InitialDirectory = VideoAnalysisFile.DefaultDirectory
            };
            if (dialog.ShowDialog(owner) != DialogResult.OK) return;
            string path = dialog.FileName;
            VideoAnalysis analysis = await Task.Run(() => VideoAnalysisFile.Load(path));
            ShowAnalysis(analysis, owner);
        }
        catch (Exception error)
        {
            MessageBox.Show(owner, $"영상 분석 결과를 열지 못했습니다.\n\n{error.Message}", "결과 열기 실패", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task<VideoAnalysis?> AnalyzeVideoAsync(string path, IWin32Window? owner = null,
        AnalysisInputs? fallbackInputs = null, bool showResult = true)
    {
        owner ??= DialogOwner;
        using var cancellation = new CancellationTokenSource();
        analysisCancellation = cancellation;
        analyzing = true;
        analyzeButton.Enabled = false;
        startButton.Enabled = false;
        statusLabel.Text = "저장된 분석 결과 확인 중…";
        var progress = new Progress<int>(percent => statusLabel.Text = $"영상 분석 중… {percent}%");
        try
        {
            string? fovError = null;
            var (analysis, cacheHit) = await Task.Run(() => analysisCache.GetOrAnalyzeAsync(path, async fullPath =>
            {
                AnalysisInputs inputs = fallbackInputs ?? LoadAnalysisInputs(fullPath);
                var (result, error) = await VideoAnalyzer.AnalyzeAsync(fullPath, inputs.Events, inputs.MouseSpeeds,
                    progress, cancellation.Token, mouseSpeedUnit: inputs.MouseSpeedUnit);
                fovError = error;
                return (result, inputs.CanCache && error is null);
            }, useCache: fallbackInputs is null));
            if (IsDisposed) return analysis;
            statusLabel.Text = cacheHit
                ? "저장된 분석 결과 불러옴"
                : $"분석 완료 · 최고 위험도 {analysis.PeakRisk:0}/100";
            if (fovError is not null)
                statusLabel.Text = $"분석 완료 · {fovError}";
            lastAnalysis = analysis;
            if (showResult) ShowAnalysis(analysis, owner);
            return analysis;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            if (!IsDisposed) statusLabel.Text = "분석 취소";
            if (!showResult) throw;
            return null;
        }
        catch (Exception ex)
        {
            if (!IsDisposed) statusLabel.Text = "분석 실패";
            if (!showResult) throw;
            if (!IsDisposed)
                MessageBox.Show(owner, $"영상을 분석하지 못했습니다.\n\n{ex.Message}", "분석 실패", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return null;
        }
        finally
        {
            analysisCancellation = null;
            analyzing = false;
            analyzeButton.Enabled = true;
            startButton.Enabled = recorder is null;
        }
    }

    private void ShowAnalysis(VideoAnalysis analysis, IWin32Window owner)
    {
        if (IsDisposed) return;
        lastAnalysis = analysis;
        using var resultForm = new AnalysisForm(analysis);
        resultForm.ShowDialog(owner);
    }

    private void StopInputMonitoring()
    {
        if (inputMonitor is null) return;
        pendingInputEvents = inputMonitor.Stop();
        pendingMouseSpeeds = inputMonitor.GetMouseSpeeds();
        pendingMouseSpeedUnit = inputMonitor.MouseSpeedUnit;
        inputMonitor.Dispose();
        inputMonitor = null;
    }

    private static AnalysisInputs LoadAnalysisInputs(string videoPath)
    {
        bool canCache = true;
        var events = ReadSidecar(RecordingSidecars.InputEventsPath(videoPath), RecordingSidecars.ReadInputEvents);
        var mouseSpeeds = ReadSidecar(RecordingSidecars.MouseSpeedPath(videoPath), RecordingSidecars.ReadMouseSpeedRecording);
        return new AnalysisInputs(events, mouseSpeeds?.Samples, mouseSpeeds?.Unit ?? "px/s", canCache);

        T? ReadSidecar<T>(string sidecar, Func<string, T?> read) where T : class
        {
            try { return read(sidecar); }
            catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException or JsonException)
            {
                return null;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                canCache = false;
                return null;
            }
        }
    }

    private sealed record AnalysisInputs(IReadOnlyList<double>? Events,
        IReadOnlyList<(double Time, double Speed)>? MouseSpeeds, string MouseSpeedUnit, bool CanCache);

    public bool ConfirmShutdown()
    {
        if (recorder is null)
        {
            analysisCancellation?.Cancel();
            return true;
        }
        var result = MessageBox.Show(DialogOwner, "녹화를 정지하고 프로그램을 종료할까요?", "녹화 중", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (result != DialogResult.Yes) return false;
        StopInputMonitoring();
        recorder.Stop();
        return true;
    }
}
