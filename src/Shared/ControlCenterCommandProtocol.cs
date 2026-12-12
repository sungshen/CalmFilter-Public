using System.IO.Pipes;
using System.Text.Json;

namespace ControlCenterCli;

internal static class ControlCenterCommandProtocol
{
    internal const PipeOptions LocalAsync = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;

    internal static string PipeName(int processId) => $"3dviwer.ControlCenter.v1.{processId}";

    internal static async Task WriteAsync<T>(PipeStream stream, T value, CancellationToken cancellationToken)
    {
        using var writer = new StreamWriter(stream, leaveOpen: true);
        await writer.WriteLineAsync(JsonSerializer.Serialize(value).AsMemory(), cancellationToken);
        await writer.FlushAsync(cancellationToken);
    }

    internal static async Task<T> ReadAsync<T>(PipeStream stream, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(stream, leaveOpen: true);
        string? line = await reader.ReadLineAsync(cancellationToken);
        return line is null
            ? throw new IOException("The command connection closed.")
            : JsonSerializer.Deserialize<T>(line) ?? throw new IOException("The command message was empty.");
    }
}

internal sealed record CommandResponse(bool Success, string Message);
