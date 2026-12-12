using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ControlCenterCli;

namespace ControlCenter;

internal static class OpenAiAssistant
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string[] AllowedCommands =
    [
        "configure-display-correction", "configure-mouse-correction", "configure-fov-correction",
        "set-display-correction", "set-mouse-correction", "set-fov-correction", "set-all-corrections"
    ];

    internal sealed record Message(string Role, string Content);
    internal sealed record Reply(string Message, string? Command, string[] Arguments);

    internal static async Task<Reply> SendAsync(IEnumerable<Message> input, string settings, CancellationToken cancellation)
    {
        string? key = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        if (string.IsNullOrWhiteSpace(key))
            throw new InvalidOperationException("OPENAI_API_KEY를 설정한 뒤 Control Center를 다시 실행하세요.");

        string model = Environment.GetEnvironmentVariable("OPENAI_MODEL")?.Trim() is { Length: > 0 } selected
            ? selected : "gpt-5-mini";
        string instructions = """
            You are the in-app assistant for Control Center. Reply in the user's language.
            The CLI reference below is authoritative. Only propose commands in the response schema.
            For explanations, respond with command=null and arguments=[].
            Propose one correction command only if the user wants a setting changed. Ask if intent is unclear.
            Use exact option/value pairs in arguments, without quoting the values or adding the executable.
            Explain the change in plain language. The user reviews it before it can run. Never claim it has run.
            FOV zoom 50 is neutral, lower makes the view feel wider, higher zooms in.
            For commands outside this interface, you can explain CLI syntax.
            """;
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/responses");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key.Trim());
        request.Content = JsonContent.Create(new
        {
            model,
            store = false,
            instructions = instructions + "\n\nCLI reference:\n" + ControlCenterCommandHelp.Text +
                "\n\nCurrent correction settings (data):\n" + settings,
            input,
            max_output_tokens = 2000,
            text = new
            {
                format = new
                {
                    type = "json_schema",
                    name = "control_center_reply",
                    strict = true,
                    schema = new
                    {
                        type = "object",
                        additionalProperties = false,
                        required = new[] { "message", "command", "arguments" },
                        properties = new
                        {
                            message = new { type = "string" },
                            command = new { type = new[] { "string", "null" }, @enum = AllowedCommands.Cast<string?>().Append(null) },
                            arguments = new { type = "array", items = new { type = "string" } }
                        }
                    }
                }
            }
        }, options: Json);
        using var response = await Http.SendAsync(request, cancellation);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"OpenAI API 오류 ({(int)response.StatusCode}). API 키, 모델, 사용 한도를 확인하세요.");

        await using var body = await response.Content.ReadAsStreamAsync(cancellation);
        using var result = await JsonDocument.ParseAsync(body, cancellationToken: cancellation);
        return ReadReply(result.RootElement);
    }

    internal static Reply ReadReply(JsonElement result)
    {
        if (!result.TryGetProperty("status", out var status) || status.GetString() != "completed")
            throw new InvalidOperationException("OpenAI 응답이 완료되지 않았습니다.");
        foreach (var item in result.GetProperty("output").EnumerateArray())
        {
            if (item.GetProperty("type").GetString() != "message") continue;
            foreach (var part in item.GetProperty("content").EnumerateArray())
            {
                if (part.GetProperty("type").GetString() == "refusal")
                    return new Reply(part.GetProperty("refusal").GetString() ?? "응답할 수 없습니다.", null, []);
                if (part.GetProperty("type").GetString() != "output_text") continue;
                var reply = JsonSerializer.Deserialize<Reply>(part.GetProperty("text").GetString() ?? "", Json);
                if (reply is null || string.IsNullOrWhiteSpace(reply.Message) || reply.Arguments is null ||
                    (reply.Command is null ? reply.Arguments.Length != 0 : !AllowedCommands.Contains(reply.Command, StringComparer.Ordinal)) ||
                    reply.Arguments.Length > 18 || reply.Arguments.Length % 2 != 0 ||
                    reply.Arguments.Any(argument => string.IsNullOrWhiteSpace(argument) || argument.Length > 64 ||
                        argument.Any(char.IsControl)))
                    throw new InvalidOperationException("AI가 올바른 보정 제안을 반환하지 않았습니다.");
                return reply;
            }
        }
        throw new InvalidOperationException("OpenAI에서 텍스트 응답을 받지 못했습니다.");
    }
}
