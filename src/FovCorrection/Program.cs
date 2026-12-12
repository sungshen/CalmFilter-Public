using MotionSickness.Common;

namespace FovCorrection;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        using var window = new Form
        {
            Text = "FOV 보정",
            ClientSize = new Size(460, 430),
            StartPosition = FormStartPosition.CenterScreen
        };
        var targets = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
        var view = new FovView { Dock = DockStyle.Fill };
        void RefreshTargets()
        {
            var previous = (targets.SelectedItem as WindowChoice)?.Handle ?? IntPtr.Zero;
            WindowChoiceList.Replace(targets, WindowCatalog.EnumerateTitledWindows(excludeCurrentProcess: true), previous, selectFirstWhenMissing: true);
        }

        targets.DropDown += (_, _) => RefreshTargets();
        targets.SelectedIndexChanged += (_, _) =>
            view.SetTarget((targets.SelectedItem as WindowChoice)?.Handle ?? IntPtr.Zero);
        window.Controls.Add(view);
        window.Controls.Add(targets);
        window.Shown += (_, _) => RefreshTargets();
        Application.Run(window);
    }
}
