using System.Runtime.InteropServices;
using System.Text;
using MotionSickness.Common;

namespace ControlCenter;

internal static class QuickFilterTargetPicker
{
    private const uint Root = 2;
    private const uint RootOwner = 3;
    private const uint NextWindow = 2;
    private const int ExtendedStyle = -20;
    private const int TransparentStyle = 0x20;

    public static WindowChoice? FromPoint(Point point)
    {
        IntPtr hit = GetAncestor(WindowFromPoint(new NativePoint { X = point.X, Y = point.Y }), Root);
        // Skip our own click-through correction overlays when Windows reports one above the game.
        while (IsOwnTransparentWindow(hit))
        {
            do hit = GetWindow(hit, NextWindow);
            while (hit != IntPtr.Zero && (!IsAvailable(hit) || !ContainsPoint(hit, point)));
        }
        return FromHandle(hit);
    }

    public static WindowChoice? FromHandle(IntPtr handle)
    {
        IntPtr root = GetAncestor(handle, Root);
        if (!IsAvailable(root) || IsShellSurface(root)) return null;
        if (WindowCatalog.GetTitledWindow(root, excludeCurrentProcess: true) is { } window) return window;

        // A context menu or untitled owned popup can cover the window when the chord is pressed.
        IntPtr owner = GetAncestor(root, RootOwner);
        return owner != root && IsAvailable(owner) && !IsShellSurface(owner)
            ? WindowCatalog.GetTitledWindow(owner, excludeCurrentProcess: true)
            : null;
    }

    public static bool IsAvailable(IntPtr handle) =>
        handle != IntPtr.Zero && IsWindowVisible(handle) && !IsIconic(handle);

    private static bool ContainsPoint(IntPtr handle, Point point) =>
        GetWindowRect(handle, out var bounds) && point.X >= bounds.Left && point.X < bounds.Right &&
        point.Y >= bounds.Top && point.Y < bounds.Bottom;

    private static bool IsOwnTransparentWindow(IntPtr handle)
    {
        if (handle == IntPtr.Zero || (GetWindowLong(handle, ExtendedStyle) & TransparentStyle) == 0) return false;
        GetWindowThreadProcessId(handle, out uint processId);
        return processId == (uint)Environment.ProcessId;
    }

    private static bool IsShellSurface(IntPtr handle)
    {
        var name = new StringBuilder(96);
        GetClassName(handle, name, name.Capacity);
        return name.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(NativePoint point);

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr window, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr window, uint command);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr window, out NativeRect bounds);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr window);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr window, int index);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, StringBuilder className, int capacity);
}
