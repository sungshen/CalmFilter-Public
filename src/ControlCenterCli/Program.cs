using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace ControlCenterCli;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        if (args is [] or ["--help"] or ["help"])
        {
            Console.WriteLine("Usage: ControlCenterCli [--control-center-process-id PID] COMMAND [OPTIONS]");
            Console.WriteLine(ControlCenterCommandHelp.Text);
            return 0;
        }

        using var canceled = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            canceled.Cancel();
        };
        try
        {
            int processId;
            if (args[0] == "--control-center-process-id")
            {
                if (args.Length < 3 || !int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out processId) ||
                    processId <= 0)
                    throw new ArgumentException("Use --control-center-process-id PID followed by a command.");
                args = args[2..];
            }
            else
            {
                processId = FindControlCenter();
            }

            ResolveRelativePaths(args);
            await using var pipe = new NamedPipeClientStream(".", ControlCenterCommandProtocol.PipeName(processId),
                PipeDirection.InOut, ControlCenterCommandProtocol.LocalAsync);
            await pipe.ConnectAsync(4000, canceled.Token);
            await ControlCenterCommandProtocol.WriteAsync(pipe, args, canceled.Token);
            CommandResponse response = await ControlCenterCommandProtocol.ReadAsync<CommandResponse>(pipe, canceled.Token);
            if (!string.IsNullOrEmpty(response.Message))
                (response.Success ? Console.Out : Console.Error).WriteLine(response.Message);
            return response.Success ? 0 : 1;
        }
        catch (OperationCanceledException) when (canceled.IsCancellationRequested)
        {
            return 130;
        }
        catch (TimeoutException)
        {
            Console.Error.WriteLine("Could not connect to Control Center. Launch it in the current Windows session and try again.");
            return 1;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or
                                      InvalidOperationException or System.ComponentModel.Win32Exception or JsonException)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }

    private static void ResolveRelativePaths(string[] args)
    {
        for (int i = 1; i + 1 < args.Length; i += 2)
        {
            if (args[i] is "--output-mp4" or "--video" or "--output-analysis-json" or "--analysis-json" or "--settings-json")
                args[i + 1] = Path.GetFullPath(args[i + 1]);
        }
    }

    private static int FindControlCenter()
    {
        using var current = Process.GetCurrentProcess();
        int session = current.SessionId;
        Process[] candidates = Process.GetProcessesByName("ControlCenter");
        try
        {
            int[] processIds = candidates.Where(process => InSession(process, session)).Select(process => process.Id)
                .Order().ToArray();
            return processIds.Length switch
            {
                0 => throw new InvalidOperationException("Control Center is not running in this Windows session."),
                1 => processIds[0],
                _ => throw new InvalidOperationException(
                    $"Multiple Control Center processes are running. Use --control-center-process-id with one of {string.Join(", ", processIds)}.")
            };
        }
        finally
        {
            foreach (var process in candidates) process.Dispose();
        }
    }

    private static bool InSession(Process process, int session)
    {
        try { return process.SessionId == session; }
        catch (InvalidOperationException) { return false; }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }
}
