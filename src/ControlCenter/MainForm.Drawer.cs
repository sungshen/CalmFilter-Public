using System.Diagnostics;
using MotionSickness.Common;

namespace ControlCenter;

public sealed partial class MainForm
{
    private const int DockMargin = 14;
    private const double DockAnimationMilliseconds = 190;
    private Point? locationBeforeMinimize;
    private Point slideStart;
    private Point slideEnd;
    private long slideStarted;

    private void OpenTab(int index)
    {
        if (WindowState == FormWindowState.Minimized ||
            index < 0 || index >= pages.Length || (index < 2 && targetPicker.SelectedItem is not WindowChoice)) return;
        CloseQuickFilters(restoreFocus: false);
        if (dockAnimationTimer.Enabled)
        {
            dockAnimationTimer.Stop();
            RestorePreMinimizeLocation();
        }
        if (drawerOpen && selectedTab == index) { CollapseDrawer(); return; }
        FinishAccordionAnimation();
        selectedTab = index;
        drawerOpen = true;
        drawer.Visible = true;
        Opacity = 1.0;
        for (int i = 0; i < pages.Length; i++) pages[i].Visible = i == index;
        for (int i = 0; i < tabs.Length; i++)
        {
            tabs[i].BackColor = i == index ? Color.FromArgb(27, 83, 73) : Color.FromArgb(31, 49, 74);
            tabs[i].ForeColor = i == index ? Color.White : TextMain;
        }
        UpdateDrawerHeight();
        if (!drawerPopup.Visible) drawerPopup.Show(this);
        drawerPopup.BringToFront();
        if (index == 0) BeginIntegratedReveal();
        if (index == 2) RefreshAutoFitReports();
    }

    private void CollapseDrawer()
    {
        FinishAccordionAnimation();
        foreach (AccordionSection section in integratedSections)
        {
            section.IsExpanded = false;
            section.Body.Visible = false;
            section.Root.Height = AccordionHeaderHeight;
            UpdateAccordionHeader(section);
        }
        drawerOpen = false;
        drawer.Visible = false;
        drawerPopup.Hide();
        drawerPopup.ClientSize = new Size(1, 1);
        Opacity = 1.0;
        UpdateDrawerHeight();
    }

    private void ToggleExpanded()
    {
        large = !large;
        if (!drawerOpen)
        {
            OpenTab(targetPicker.SelectedItem is WindowChoice ? Math.Max(selectedTab, 0) : 3);
        }
        else
        {
            UpdateDrawerHeight();
        }
        RecordSettingsChange();
    }

    private int GetDrawerHeight()
    {
        if (large) return ExpandedHeight();
        return selectedTab == 0 ? 740 : 590;
    }

    private static int ExpandedHeight() => Math.Max(500, Screen.PrimaryScreen?.WorkingArea.Height - 30 ?? 760);

    private void UpdateDrawerHeight()
    {
        drawerPreferredHeight = GetDrawerHeight();
        PositionDrawerPopup();
    }

    private void PositionDrawerPopup()
    {
        var area = Screen.FromControl(this).WorkingArea;
        int maxWidth = Math.Max(1, area.Width - 16);
        int popupWidth = Math.Min(550, maxWidth);
        int spaceAbove = Math.Max(0, Top - area.Top - 8);
        int spaceBelow = Math.Max(0, area.Bottom - Bottom - 8);
        bool openAbove = spaceBelow < drawerPreferredHeight && spaceAbove > spaceBelow;
        int availableHeight = openAbove ? spaceAbove : spaceBelow;
        int popupHeight = Math.Min(drawerPreferredHeight, availableHeight);
        if (popupHeight <= 0) return;

        drawerPopup.ClientSize = new Size(popupWidth, popupHeight);
        int minX = area.Left + 8;
        int maxX = Math.Max(minX, area.Right - popupWidth - 8);
        int x = Math.Clamp(Left, minX, maxX);
        int y = openAbove ? Top - popupHeight : Bottom;
        y = Math.Clamp(y, area.Top + 8, area.Bottom - popupHeight - 8);
        drawerPopup.Location = new Point(x, y);
    }

    private void DockToTopRight()
    {
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = FitInWorkingArea(new Point(area.Right - Width - DockMargin, area.Top + DockMargin), area);
    }

    private void MinimizeToTaskbar()
    {
        if (WindowState == FormWindowState.Minimized || dockAnimationTimer.Enabled) return;
        CollapseDrawer();
        var area = Screen.FromControl(this).WorkingArea;
        locationBeforeMinimize = Location;
        slideStart = Location;
        slideEnd = FitInWorkingArea(new Point(Left, area.Bottom - Height - DockMargin), area);
        slideStarted = Stopwatch.GetTimestamp();
        if (slideStart == slideEnd) FinishDockSlide();
        else dockAnimationTimer.Start();
    }

    private Point FitInWorkingArea(Point location, Rectangle area)
    {
        int horizontalMargin = Math.Clamp((area.Width - Width) / 2, 0, DockMargin);
        int verticalMargin = Math.Clamp((area.Height - Height) / 2, 0, DockMargin);
        int left = area.Left + horizontalMargin;
        int top = area.Top + verticalMargin;
        int right = Math.Max(left, area.Right - Width - horizontalMargin);
        int bottom = Math.Max(top, area.Bottom - Height - verticalMargin);
        return new Point(Math.Clamp(location.X, left, right), Math.Clamp(location.Y, top, bottom));
    }

    private void AnimateDockSlide()
    {
        double progress = Stopwatch.GetElapsedTime(slideStarted).TotalMilliseconds / DockAnimationMilliseconds;
        if (progress >= 1)
        {
            FinishDockSlide();
            return;
        }

        double eased = progress * progress * (3 - 2 * progress);
        Location = new Point(
            slideStart.X + (int)Math.Round((slideEnd.X - slideStart.X) * eased),
            slideStart.Y + (int)Math.Round((slideEnd.Y - slideStart.Y) * eased));
    }

    private void FinishDockSlide()
    {
        dockAnimationTimer.Stop();
        if (WindowState == FormWindowState.Minimized) return;
        Location = slideEnd;
        WindowState = FormWindowState.Minimized;
    }

    private void RestorePreMinimizeLocation()
    {
        if (locationBeforeMinimize is not Point previous) return;
        locationBeforeMinimize = null;
        var area = Screen.FromRectangle(new Rectangle(previous, Size)).WorkingArea;
        Location = FitInWorkingArea(previous, area);
    }

    private void BeginDrag(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || sender is Button) return;
        dragging = true;
        dragStart = Cursor.Position;
        formStart = Location;
    }

    private void EndDrag()
    {
        if (!dragging) return;
        dragging = false;
        RecordSettingsChange();
    }

    private void ContinueDrag(object? sender, MouseEventArgs e)
    {
        if (!dragging) return;
        Point now = Cursor.Position;
        if (now == dragStart && Location == formStart) return;
        dockAnimationTimer.Stop();
        locationBeforeMinimize = null;
        Location = new Point(formStart.X + now.X - dragStart.X, formStart.Y + now.Y - dragStart.Y);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
    }
}
