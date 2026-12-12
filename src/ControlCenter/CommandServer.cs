using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;
using ControlCenterCli;

namespace ControlCenter;

internal sealed class CommandServer(MainForm form, SynchronizationContext ui)
{
    internal void Start(CancellationToken cancellationToken) =>
        _ = Task.Run(() => ListenAsync(cancellationToken), cancellationToken);

    private async Task ListenAsync(CancellationToken cancellationToken)
    {
        string name = ControlCenterCommandProtocol.PipeName(Environment.ProcessId);
        while (!cancellationToken.IsCancellationRequested)
        {
            NamedPipeServerStream? listener = null;
            try
            {
                listener = new NamedPipeServerStream(name, PipeDirection.InOut,
                    NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
                    ControlCenterCommandProtocol.LocalAsync);
                await listener.WaitForConnectionAsync(cancellationToken);
                _ = ServeAsync(listener, cancellationToken);
                listener = null; // The connection now owns the stream.
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (IOException error)
            {
                Trace.TraceWarning("Control Center command listener: {0}", error.Message);
                try { await Task.Delay(200, cancellationToken); }
                catch (OperationCanceledException) { return; }
            }
            finally
            {
                listener?.Dispose();
            }
        }
    }

    private async Task ServeAsync(NamedPipeServerStream connection, CancellationToken cancellationToken)
    {
        await using var pipe = connection;
        try
        {
            string[] args = await ControlCenterCommandProtocol.ReadAsync<string[]>(pipe, cancellationToken);
            CommandResponse response = args.Length == 0 || args.Any(string.IsNullOrEmpty)
                ? new CommandResponse(false, "Pass a command and its arguments. Run --help for syntax.")
                : await ExecuteOnUiAsync(args, cancellationToken);
            await ControlCenterCommandProtocol.WriteAsync(pipe, response, cancellationToken);
            if (response.Success && args[0] == "close-control-center" && !cancellationToken.IsCancellationRequested)
                ui.Post(_ => { if (!form.IsDisposed) form.Close(); }, null);
        }
        catch (JsonException error)
        {
            try
            {
                await ControlCenterCommandProtocol.WriteAsync(pipe, new CommandResponse(false, error.Message), cancellationToken);
            }
            catch (Exception writeError) when (writeError is IOException or OperationCanceledException) { }
        }
        catch (Exception error) when (error is IOException or OperationCanceledException or InvalidOperationException)
        {
            // A client can disconnect while the GUI continues a long-running analysis.
        }
    }

    private async Task<CommandResponse> ExecuteOnUiAsync(string[] args, CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource<CommandResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        ui.Post(async _ =>
        {
            if (cancellationToken.IsCancellationRequested) return;
            try
            {
                string message = await form.ExecuteCommandAsync(args);
                completion.TrySetResult(new CommandResponse(true, message));
            }
            catch (Exception error)
            {
                completion.TrySetResult(new CommandResponse(false, error.Message));
            }
        }, null);
        return await completion.Task.WaitAsync(cancellationToken);
    }
}
