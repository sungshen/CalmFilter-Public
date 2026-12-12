namespace ControlCenter;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (args is [FovDemoForm.LaunchArgument])
        {
            FovDemoForm.Run();
            return;
        }

        using var closeCommands = new CancellationTokenSource();
        using var form = new MainForm();
        form.Shown += (_, _) =>
        {
            var ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            new CommandServer(form, ui).Start(closeCommands.Token);
        };
        try { Application.Run(form); }
        finally { closeCommands.Cancel(); }
    }
}
