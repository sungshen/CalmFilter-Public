using System.Diagnostics;

namespace ControlCenter;

internal sealed class MouseChordHold
{
    private static readonly TimeSpan HoldDuration = TimeSpan.FromSeconds(3);
    private IntPtr window;
    private long? started;
    private bool waitForRelease;

    public bool Sample(IntPtr eligibleWindow, bool leftDown, bool rightDown, long timestamp)
    {
        if (!leftDown && !rightDown) waitForRelease = false;
        if (eligibleWindow != window)
        {
            window = eligibleWindow;
            started = null;
        }
        if (window == IntPtr.Zero || !leftDown || !rightDown || waitForRelease)
        {
            started = null;
            return false;
        }

        started ??= timestamp;
        if (Stopwatch.GetElapsedTime(started.Value, timestamp) < HoldDuration) return false;
        waitForRelease = true;
        started = null;
        return true;
    }

    public void ResetProgress() => started = null;
}
