using System.Diagnostics;
using MotionSickness.Common;

namespace FovCorrection;

/// <summary>
/// Measures physical mouse movement and movement keys. The integrated app shares
/// its existing Raw Input registration with the recorder and mouse smoother.
/// </summary>
internal sealed class MotionSensor : IDisposable
{
    // W, A, S, D and the arrow keys.
    private static readonly int[] MovementKeys = [0x57, 0x41, 0x53, 0x44, 0x25, 0x26, 0x27, 0x28];

    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly RawMouseInputListener? listener;
    private double pendingDistance;
    private double lastSampleTime;

    /// <summary>Smoothed physical mouse speed in counts per second.</summary>
    public double MouseSpeed { get; private set; }

    public MotionSensor(bool useExternalMouseInput)
    {
        if (!useExternalMouseInput)
            listener = new RawMouseInputListener(RecordRelativeMouseMove);
    }

    public void RecordRelativeMouseMove(int dx, int dy) =>
        pendingDistance += Math.Sqrt((double)dx * dx + (double)dy * dy);

    /// <summary>Folds the movement collected since the last call into <see cref="MouseSpeed"/>.</summary>
    public void Sample()
    {
        double now = clock.Elapsed.TotalSeconds;
        double elapsed = Math.Max(0.001, now - lastSampleTime);
        lastSampleTime = now;
        double instant = pendingDistance / elapsed;
        pendingDistance = 0;
        double response = 1 - Math.Exp(-elapsed / 0.08);
        MouseSpeed += (Math.Min(20000, instant) - MouseSpeed) * response;
    }

    public static bool IsMovementKeyDown() => MovementKeys.Any(key => (NativeMethods.GetAsyncKeyState(key) & 0x8000) != 0);

    public void Reset()
    {
        pendingDistance = 0;
        MouseSpeed = 0;
        lastSampleTime = clock.Elapsed.TotalSeconds;
    }

    public void Dispose() => listener?.Dispose();
}
