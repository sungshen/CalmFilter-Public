using System.Diagnostics;
using System.Runtime.InteropServices;
using MotionSickness.Common;

namespace ControlCenter;

public sealed partial class MainForm
{
    private readonly System.Windows.Forms.Timer quickFilterTimer = new() { Interval = 35 };
    private readonly MouseChordHold quickFilterChord = new();
    private NotifyIcon? quickFilterTrayIcon;
    private QuickFilterWheel? quickFilterWheel;
    private WindowChoice? quickFilterTarget;
    private IntPtr quickFilterReturnWindow;
    private bool quickFilterHadFocus;

    private void PollQuickFilters()
    {
        bool left = QuickFilterNative.GetAsyncKeyState((int)Keys.LButton) < 0;
        bool right = QuickFilterNative.GetAsyncKeyState((int)Keys.RButton) < 0;
        ProcessQuickFilterInput(QuickFilterNative.GetForegroundWindow(), left, right, Stopwatch.GetTimestamp(), Cursor.Position);
    }

    private void ProcessQuickFilterInput(IntPtr foreground, bool left, bool right, long timestamp, Point pointer)
    {
        if (quickFilterWheel is { } wheel)
        {
            if (foreground == wheel.Handle) quickFilterHadFocus = true;
            if (quickFilterHadFocus && foreground != IntPtr.Zero &&
                foreground != wheel.Handle && foreground != quickFilterReturnWindow)
                CloseQuickFilters(restoreFocus: false);
            else
            {
                if (!left && !right && wheel.Arm() && foreground == quickFilterReturnWindow)
                    QuickFilterNative.SetForegroundWindow(wheel.Handle);
                if (quickFilterWheel == wheel) RefreshQuickFilterStates(wheel);
            }
            quickFilterChord.Sample(IntPtr.Zero, left, right, timestamp);
            return;
        }

        bool canOpen = WindowState == FormWindowState.Minimized && Enabled;
        if (quickFilterChord.Sample(canOpen ? foreground : IntPtr.Zero, left, right, timestamp))
            OpenQuickFilters(foreground, QuickFilterTargetPicker.FromPoint(pointer), Screen.FromPoint(pointer));
    }

    private void SetQuickFilterTrayVisible(bool visible)
    {
        if (visible && quickFilterTrayIcon is null)
        {
            quickFilterTrayIcon = new NotifyIcon
            {
                Icon = SystemIcons.Application,
                Text = "Motion Sickness · 빠른 필터 열기"
            };
            quickFilterTrayIcon.MouseClick += (_, e) =>
            {
                if (e.Button == MouseButtons.Left) OpenQuickFiltersFromTray();
            };
        }
        if (quickFilterTrayIcon is not null) quickFilterTrayIcon.Visible = visible;
    }

    private void OpenQuickFiltersFromTray()
    {
        if (WindowState != FormWindowState.Minimized || !Enabled) return;
        if (quickFilterWheel is null)
        {
            IntPtr foreground = QuickFilterNative.GetForegroundWindow();
            WindowChoice? target = QuickFilterTargetPicker.FromHandle(foreground) ??
                QuickFilterTargetPicker.FromHandle((targetPicker.SelectedItem as WindowChoice)?.Handle ?? IntPtr.Zero);
            OpenQuickFilters(foreground, target, Screen.FromPoint(Cursor.Position));
        }
        if (quickFilterWheel is not { } wheel) return;
        wheel.Arm();
        wheel.BringToFront();
        QuickFilterNative.SetForegroundWindow(wheel.Handle);
    }

    private void OpenQuickFilters(IntPtr foreground, WindowChoice? target, Screen screen)
    {
        var wheel = new QuickFilterWheel(screen.WorkingArea, DeviceDpi);
        quickFilterWheel = wheel;
        quickFilterTarget = target;
        quickFilterReturnWindow = foreground;
        quickFilterHadFocus = false;
        wheel.FilterRequested += service => ToggleQuickFilter(wheel, service);
        wheel.DismissRequested += () => CloseQuickFilters(restoreFocus: true);
        wheel.FormClosed += (_, _) =>
        {
            if (quickFilterWheel != wheel) return;
            quickFilterWheel = null;
            quickFilterTarget = null;
            quickFilterReturnWindow = IntPtr.Zero;
        };
        RefreshQuickFilterStates(wheel);
        // An owned window would be hidden with the minimized control center.
        wheel.Show();
    }

    private void ToggleQuickFilter(QuickFilterWheel wheel, QuickFilterService service)
    {
        if (quickFilterWheel != wheel || quickFilterTarget is not { } target ||
            !QuickFilterTargetPicker.IsAvailable(target.Handle)) return;
        if ((targetPicker.SelectedItem as WindowChoice)?.Handle != target.Handle)
        {
            SetAllCorrections(false);
            WindowChoice? choice = targetPicker.Items.Cast<WindowChoice>()
                .FirstOrDefault(item => item.Handle == target.Handle);
            if (choice is null)
            {
                choice = target;
                targetPicker.Items.Add(choice);
            }
            fillingTargets = true;
            try
            {
                targetPicker.SelectedItem = choice;
            }
            finally
            {
                fillingTargets = false;
            }
            OnTargetSelected();
        }
        BuiltInCorrection correction = service switch
        {
            QuickFilterService.Display => colorCorrection,
            QuickFilterService.Mouse => mouseCorrection,
            _ => fovCorrection
        };
        bool enable = !correction.IsEnabled;
        correction.SetEnabled(enable);
        UpdateFilterButton();
        UpdateMouseButton();
        UpdateCorrectionToggle();
        RecordSettingsChange();
        if (quickFilterWheel != wheel) return;
        RefreshQuickFilterStates(wheel);
        if (enable && !correction.IsEnabled)
            wheel.ShowUnavailable(service, service == QuickFilterService.Fov ? "FOV 효과 확인" : "켜기 실패");
        wheel.BringToFront();
    }

    private void RefreshQuickFilterStates(QuickFilterWheel wheel)
    {
        WindowChoice? target = quickFilterTarget;
        bool available = target is not null && QuickFilterTargetPicker.IsAvailable(target.Handle);
        bool current = available && target!.Handle == (targetPicker.SelectedItem as WindowChoice)?.Handle;
        wheel.SetStates(available ? target!.Title : null, current && colorCorrection.IsEnabled,
            current && mouseCorrection.IsEnabled, current && fovCorrection.IsEnabled);
    }

    private void CloseQuickFilters(bool restoreFocus)
    {
        if (quickFilterWheel is not { } wheel) return;
        quickFilterWheel = null;
        quickFilterTarget = null;
        if (restoreFocus && QuickFilterNative.GetForegroundWindow() == wheel.Handle &&
            QuickFilterNative.IsWindow(quickFilterReturnWindow))
            QuickFilterNative.SetForegroundWindow(quickFilterReturnWindow);
        quickFilterReturnWindow = IntPtr.Zero;
        wheel.Close();
    }

    private static class QuickFilterNative
    {
        [DllImport("user32.dll")]
        internal static extern short GetAsyncKeyState(int key);

        [DllImport("user32.dll")]
        internal static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsWindow(IntPtr window);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetForegroundWindow(IntPtr window);
    }
}
