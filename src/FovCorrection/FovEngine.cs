using System.Diagnostics;
using System.Runtime.InteropServices;
using SharpGen.Runtime;

namespace FovCorrection;

/// <summary>
/// Drives FOV corrections and presents their overlays on the UI thread.
/// </summary>
internal sealed class FovEngine : IDisposable
{
    // Narrow quickly when motion starts and open slowly afterwards, which reads as calmer than the reverse.
    private const double AttackSeconds = 0.12;
    private const double ReleaseSeconds = 0.55;
    private const double MovementKeyWeight = 0.4;

    private readonly System.Windows.Forms.Timer timer = new() { Interval = 16 };
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly FovSettings settings;
    private readonly bool useExternalMouseInput;
    private MotionSensor? sensor;
    private VignetteOverlay? overlay;
    private WarpOverlay? warpOverlay;
    private GpuWarp? gpuWarp;
    private bool gpuUnavailable;
    private TimeSpan lastGpuFrame;
    private Task<Bitmap?>? pendingFrame;
    private (int Generation, Size Size, int Strength, int Sharpness) pendingRequest;
    private int generation;
    private TimeSpan captureStarted;
    private IntPtr target;
    private double lastTick;
    private string? vignetteError;
    private string? warpError;

    public FovEngine(FovSettings settings, bool useExternalMouseInput)
    {
        this.settings = settings;
        this.useExternalMouseInput = useExternalMouseInput;
        timer.Tick += (_, _) => Tick();
    }

    public bool IsEnabled { get; private set; }

    /// <summary>Current share of the view covered, 0–1.</summary>
    private double restriction;

    public string? LastError => vignetteError ?? warpError;

    public void SetTarget(IntPtr handle)
    {
        if (target == handle) return;
        target = handle;
        generation++;
        gpuWarp?.Dispose();
        gpuWarp = null;
        if (gpuUnavailable && warpOverlay is not null)
        {
            warpOverlay.Dispose();
            warpOverlay = new WarpOverlay(useComposition: true);
        }
        gpuUnavailable = false;
        ResetVignetteMotion();
        overlay?.Conceal();
        warpOverlay?.Hide();
        if (IsEnabled && !NativeMethods.IsWindow(target)) SetEnabled(false);
    }

    public void SetEnabled(bool enabled)
    {
        if (enabled == IsEnabled) return;
        if (enabled)
        {
            if (!settings.UseWarp && !settings.UseVignette && !settings.UseStabilizationDemo) return;
            vignetteError = null;
            warpError = null;
            if (target == IntPtr.Zero || !NativeMethods.IsWindow(target))
            {
                vignetteError = "대상 창을 찾을 수 없습니다.";
                return;
            }
            if (settings.UseWarp || settings.UseStabilizationDemo)
                warpOverlay = new WarpOverlay(useComposition: true);
            if (settings.UseVignette || settings.UseStabilizationDemo)
            {
                try
                {
                    sensor = new MotionSensor(useExternalMouseInput);
                }
                catch (InvalidOperationException exception)
                {
                    if (settings.UseVignette) vignetteError = exception.Message;
                    if (warpOverlay is null) return;
                }
            }
            if (settings.UseVignette && sensor is not null)
                overlay = new VignetteOverlay();
            lastTick = clock.Elapsed.TotalSeconds;
            IsEnabled = true;
            timer.Start();
        }
        else
        {
            IsEnabled = false;
            timer.Stop();
            sensor?.Dispose();
            sensor = null;
            overlay?.Close();
            overlay?.Dispose();
            overlay = null;
            gpuWarp?.Dispose();
            gpuWarp = null;
            gpuUnavailable = false;
            warpOverlay?.Dispose();
            warpOverlay = null;
            restriction = 0;
            vignetteError = null;
            warpError = null;
            generation++;
        }
    }

    public void RecordRelativeMouseMove(int dx, int dy) => sensor?.RecordRelativeMouseMove(dx, dy);

    private void Tick()
    {
        if (!NativeMethods.IsWindow(target))
        {
            SetEnabled(false);
            return;
        }
        bool targetActive = IsTargetActive() && !NativeMethods.IsIconic(target);
        if (targetActive) sensor?.Sample();
        else ResetVignetteMotion();
        if (warpOverlay is not null)
            TickWarp(warpOverlay);
        TickVignette(targetActive);
    }

    private void TickVignette(bool targetActive)
    {
        if (sensor is null || overlay is null) return;

        if (!targetActive)
        {
            overlay.Conceal();
            return;
        }

        double now = clock.Elapsed.TotalSeconds;
        double elapsed = Math.Clamp(now - lastTick, 0.001, 0.1);
        lastTick = now;

        double motion = Math.Clamp(sensor.MouseSpeed / Math.Max(1, settings.FullEffectSpeed), 0, 1);
        if (settings.ReactToMovementKeys && MotionSensor.IsMovementKeyDown())
            motion = Math.Min(1, motion + MovementKeyWeight);
        double baseLevel = settings.BaseRestrictionPercent / 100.0;
        double maxLevel = Math.Max(baseLevel, settings.MaxRestrictionPercent / 100.0);
        double goal = baseLevel + (maxLevel - baseLevel) * EaseInOut(motion);
        double tau = goal > restriction ? AttackSeconds : ReleaseSeconds;
        restriction += (goal - restriction) * (1 - Math.Exp(-elapsed / tau));

        if (restriction <= 0.004)
        {
            overlay.Conceal();
            return;
        }
        if (!NativeMethods.GetWindowRect(target, out var rect)) return;
        var bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        // Paint first, then show: a layered window shown before its first UpdateLayeredWindow stays empty.
        if (overlay.Render(bounds, restriction))
        {
            if (!overlay.Visible) overlay.Show();
            vignetteError = null;
        }
        else
        {
            overlay.Conceal();
            vignetteError = "비네트를 그리지 못했습니다.";
        }
    }

    private void ResetVignetteMotion()
    {
        sensor?.Reset();
        restriction = 0;
        lastTick = clock.Elapsed.TotalSeconds;
    }

    private void TickWarp(WarpOverlay view)
    {
        int strength = settings.UseWarp ? Math.Clamp(settings.Zoom, 0, 100) - FovView.NeutralZoom : 0;
        int sharpness = strength != 0 ? Math.Clamp(settings.WarpSharpness, 0, 100) : 0;
        bool stabilize = settings.UseStabilizationDemo;
        var origin = new NativeMethods.NativePoint();
        if ((strength == 0 && !stabilize) || !IsTargetActive() ||
            NativeMethods.IsIconic(target) || !NativeMethods.GetClientRect(target, out var rect) ||
            !NativeMethods.ClientToScreen(target, ref origin) || rect.Right < 2 || rect.Bottom < 2)
        {
            view.Hide();
            gpuWarp?.Dispose();
            gpuWarp = null;
            if (strength == 0 && !stabilize) warpError = null;
            return;
        }

        var bounds = new Rectangle(origin.X, origin.Y, rect.Right, rect.Bottom);
        if (!gpuUnavailable)
        {
            try
            {
                if (gpuWarp is null)
                {
                    gpuWarp = new GpuWarp(target, view.Handle, bounds.Size, stabilize, () => RequestGpuFrame(view));
                    lastGpuFrame = clock.Elapsed;
                }
                if (gpuWarp.Render(target, bounds, strength, sharpness, sensor?.MouseSpeed ?? 0))
                {
                    if (strength == 0 && gpuWarp.StabilizationFailed)
                    {
                        view.Hide();
                        gpuWarp.Dispose();
                        gpuWarp = null;
                        gpuUnavailable = true;
                        warpError = "실시간 안정화 데모를 시작할 수 없습니다.";
                        return;
                    }
                    view.ShowOver(bounds, target);
                    lastGpuFrame = clock.Elapsed;
                }
                else
                {
                    view.Hide();
                    if (clock.Elapsed - lastGpuFrame > TimeSpan.FromSeconds(2))
                        throw new InvalidOperationException("No frame arrived from Windows Graphics Capture.");
                }
                warpError = gpuWarp.StabilizationFailed ? "실시간 안정화 데모를 시작할 수 없습니다." : null;
                return;
            }
            catch (Exception exception) when (exception is ExternalException or SharpGenException or
                NotSupportedException or InvalidOperationException or ArgumentException or DllNotFoundException)
            {
                Debug.WriteLine(exception);
                gpuWarp?.Dispose();
                gpuWarp = null;
                gpuUnavailable = true;
                view.Dispose();
                warpOverlay = view = new WarpOverlay();
            }
        }
        if (strength == 0)
        {
            view.Hide();
            warpError ??= "실시간 안정화 데모에는 GPU 창 캡처가 필요합니다.";
            return;
        }
        TickCpuWarp(view, bounds, strength, sharpness);
    }

    private void RequestGpuFrame(WarpOverlay view)
    {
        try
        {
            if (view.IsHandleCreated)
                view.BeginInvoke(() =>
                {
                    if (warpOverlay == view && gpuWarp is not null) TickWarp(view);
                });
        }
        catch (InvalidOperationException)
        {
            // The overlay handle can disappear while a capture callback is being queued.
        }
    }

    private void TickCpuWarp(WarpOverlay view, Rectangle bounds, int strength, int sharpness)
    {
        var request = (generation, bounds.Size, strength, sharpness);
        if (pendingFrame is { IsCompleted: false })
        {
            if (clock.Elapsed - captureStarted > TimeSpan.FromMilliseconds(500))
            {
                view.Hide();
                warpError = "대상 화면의 캡처 응답이 지연되고 있습니다.";
            }
            else if (pendingRequest.Size != bounds.Size)
                view.Hide();
            return;
        }
        if (pendingFrame is not null)
        {
            Bitmap? frame = pendingFrame.GetAwaiter().GetResult();
            if (pendingRequest != request)
                frame?.Dispose();
            else if (frame is not null)
            {
                view.Present(frame, bounds, target);
                warpError = settings.UseStabilizationDemo
                    ? "GPU 캡처를 사용할 수 없어 시야 크기만 CPU로 보정합니다."
                    : "GPU 캡처를 사용할 수 없어 CPU 보정을 사용 중입니다.";
            }
            else
            {
                view.Hide();
                warpError = "대상 화면을 캡처할 수 없습니다.";
            }
        }

        IntPtr handle = target;
        pendingRequest = request;
        captureStarted = clock.Elapsed;
        pendingFrame = Task.Run(() =>
        {
            try { return FovWarp.Capture(handle, bounds.Size, strength, sharpness); }
            catch (Exception exception) when (exception is ExternalException or ArgumentException)
            {
                return null;
            }
        });
    }

    /// <summary>The vignette shows only while the target (or this app, for previewing settings) is in front.</summary>
    private bool IsTargetActive()
    {
        IntPtr foreground = NativeMethods.GetForegroundWindow();
        if (foreground == target) return true;
        NativeMethods.GetWindowThreadProcessId(foreground, out uint processId);
        return processId == (uint)Environment.ProcessId;
    }

    private static double EaseInOut(double x) => x * x * (3 - 2 * x);

    public void Dispose()
    {
        SetEnabled(false);
        timer.Dispose();
        if (pendingFrame is not null)
            _ = pendingFrame.ContinueWith(static task =>
            {
                if (task.IsCompletedSuccessfully) task.Result?.Dispose();
                else _ = task.Exception;
            }, TaskScheduler.Default);
    }
}
