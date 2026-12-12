using System.Speech.Recognition;
using MotionSickness.Common;

namespace ControlCenter;

public sealed partial class MainForm
{
    private readonly List<OpenAiAssistant.Message> assistantHistory = new();
    private readonly TextBox assistantTranscript = new()
    {
        ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill,
        BackColor = MainPanelSurface, ForeColor = TextMain, Font = BodyFont,
        BorderStyle = BorderStyle.FixedSingle, AccessibleName = "Plus 대화 기록"
    };
    private readonly TextBox assistantInput = new()
    {
        Dock = DockStyle.Fill, Font = BodyFont, MaxLength = 2000, PlaceholderText = "메시지를 입력하세요",
        BackColor = MainPanelSurface, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle,
        AccessibleName = "Plus 메시지"
    };
    private readonly Label assistantStatus = new() { AutoSize = true, ForeColor = TextMuted, Dock = DockStyle.Fill, Font = BodyFont };
    private readonly Button assistantSend = AccentButton("보내기");
    private readonly Button assistantSpeak = QuietButton("말하기");
    private readonly Button assistantSaveProposal = QuietButton("JSON 저장");
    private readonly Button assistantApply = QuietButton("제안 적용");
    private CancellationTokenSource? assistantOperation;
    private (OpenAiAssistant.Reply Reply, string Settings, IntPtr Target)? assistantProposal;

    private Panel BuildAssistantPage()
    {
        var page = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Visible = false };
        var content = CreatePageContent();
        var card = NewCard(430, 442);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, BackColor = Color.Transparent };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label
        {
            Text = "메시지와 보정 설정을 OpenAI에 보냅니다. 제안은 확인 후 적용됩니다.",
            AutoSize = true, MaximumSize = new Size(400, 0), ForeColor = TextMuted,
            Font = BodyFont, Margin = new Padding(3, 2, 3, 8)
        }, 0, 0);
        layout.Controls.Add(assistantTranscript, 0, 1);
        layout.Controls.Add(assistantInput, 0, 2);
        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
        var clear = QuietButton("대화 지우기");
        actions.Controls.AddRange([assistantSend, assistantSpeak, assistantApply, assistantSaveProposal, clear]);
        layout.Controls.Add(actions, 0, 3);
        layout.Controls.Add(assistantStatus, 0, 4);
        card.Controls.Add(layout);
        content.Controls.Add(CreateAccordionSection("Plus 대화", card));
        page.Controls.Add(content);

        SetAssistantProposal(null);
        assistantSaveProposal.Click += (_, _) => SaveAssistantProposal();
        assistantSend.Click += async (_, _) => await SendAssistantMessageAsync();
        assistantSpeak.Click += async (_, _) => await DictateAssistantMessageAsync();
        assistantApply.Click += async (_, _) => await ApplyAssistantProposalAsync();
        assistantInput.KeyDown += async (_, eventArgs) =>
        {
            if (eventArgs.KeyCode != Keys.Enter) return;
            eventArgs.SuppressKeyPress = true;
            await SendAssistantMessageAsync();
        };
        clear.Click += (_, _) =>
        {
            assistantOperation?.Cancel();
            assistantHistory.Clear();
            assistantTranscript.Clear();
            SetAssistantProposal(null);
            assistantStatus.Text = "";
        };
        FormClosed += (_, _) => assistantOperation?.Cancel();
        return page;
    }

    private async Task SendAssistantMessageAsync()
    {
        string message = assistantInput.Text.Trim();
        if (message.Length == 0 || assistantOperation is not null) return;
        string settings = GetAssistantSettings();
        IntPtr target = GetAssistantTarget();
        SetAssistantProposal(null);
        using var operation = new CancellationTokenSource();
        assistantOperation = operation;
        SetAssistantBusy(true);
        assistantStatus.Text = "OpenAI 응답을 기다리는 중…";
        try
        {
            var turn = new OpenAiAssistant.Message("user", message);
            var reply = await OpenAiAssistant.SendAsync(assistantHistory.Append(turn), settings, operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            assistantInput.Clear();
            assistantHistory.Add(turn);
            assistantHistory.Add(new OpenAiAssistant.Message("assistant", Json(reply)));
            if (assistantHistory.Count > 12) assistantHistory.RemoveRange(0, 2);
            AppendAssistantText("나", message);
            AppendAssistantText("AI", reply.Message);
            if (reply.Command is not null)
            {
                SetAssistantProposal((reply, settings, target));
                AppendAssistantText("제안 명령 JSON", AssistantProposalJson(reply));
            }
            assistantStatus.Text = "";
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (Exception error)
        {
            if (!IsDisposed) assistantStatus.Text = error.Message;
        }
        finally
        {
            assistantOperation = null;
            if (!IsDisposed) SetAssistantBusy(false);
        }
    }

    private async Task DictateAssistantMessageAsync()
    {
        if (assistantOperation is not null) return;
        using var operation = new CancellationTokenSource();
        assistantOperation = operation;
        SetAssistantBusy(true);
        assistantStatus.Text = "듣는 중…";
        try
        {
            var recognizers = SpeechRecognitionEngine.InstalledRecognizers();
            var recognizer = recognizers.FirstOrDefault(item => item.Culture.TwoLetterISOLanguageName == "ko")
                ?? recognizers.FirstOrDefault(item => item.Culture.TwoLetterISOLanguageName == "en")
                ?? throw new InvalidOperationException("Windows에 한국어 또는 영어 음성 인식기를 설치하세요.");
            using var engine = new SpeechRecognitionEngine(recognizer);
            engine.LoadGrammar(new DictationGrammar());
            engine.SetInputToDefaultAudioDevice();
            engine.InitialSilenceTimeout = TimeSpan.FromSeconds(6);
            engine.BabbleTimeout = TimeSpan.FromSeconds(8);
            var completion = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            engine.RecognizeCompleted += (_, e) =>
            {
                if (e.Error is not null) completion.TrySetException(e.Error);
                else completion.TrySetResult(e.Cancelled ? null : e.Result?.Text);
            };
            engine.RecognizeAsync(RecognizeMode.Single);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(operation.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            using var cancel = timeout.Token.Register(engine.RecognizeAsyncCancel);
            string? recognized = await completion.Task;
            operation.Token.ThrowIfCancellationRequested();
            if (!string.IsNullOrWhiteSpace(recognized))
            {
                assistantInput.Text = recognized;
                assistantInput.Focus();
                assistantStatus.Text = "인식된 문장을 확인한 뒤 보내기를 누르세요.";
            }
            else assistantStatus.Text = "인식된 문장이 없습니다.";
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (Exception error)
        {
            if (!IsDisposed) assistantStatus.Text = error.Message;
        }
        finally
        {
            assistantOperation = null;
            if (!IsDisposed) SetAssistantBusy(false);
        }
    }

    private async Task ApplyAssistantProposalAsync()
    {
        if (assistantOperation is not null || assistantProposal is not { } pending) return;
        SetAssistantProposal(null);
        if (GetAssistantTarget() != pending.Target || GetAssistantSettings() != pending.Settings)
        {
            assistantStatus.Text = "대상 창 또는 보정 설정이 바뀌었습니다. 메시지를 다시 보내세요.";
            return;
        }
        var reply = pending.Reply;
        try
        {
            await ExecuteCommandAsync([reply.Command!, .. reply.Arguments]);
            AppendAssistantText("Control Center", "적용 완료 · " + FormatAssistantCommand(reply));
            assistantStatus.Text = "";
        }
        catch (Exception error)
        {
            assistantStatus.Text = error.Message;
        }
    }

    private void SaveAssistantProposal()
    {
        if (assistantOperation is not null || assistantProposal is not { } pending) return;
        using var dialog = new SaveFileDialog
        {
            Title = "AI 제안 명령 저장",
            Filter = "JSON 파일 (*.json)|*.json",
            DefaultExt = "json",
            FileName = "control-center-command.json",
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(drawerPopup) != DialogResult.OK) return;

        try
        {
            File.WriteAllText(dialog.FileName, AssistantProposalJson(pending.Reply) + Environment.NewLine);
            assistantStatus.Text = "제안 명령 JSON을 저장했습니다.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            assistantStatus.Text = $"JSON 파일을 저장할 수 없습니다. {error.Message}";
        }
    }

    private static string AssistantProposalJson(OpenAiAssistant.Reply reply) =>
        Json(new { reply.Command, reply.Arguments });

    private static string FormatAssistantCommand(OpenAiAssistant.Reply reply) =>
        string.Join(" ", new[] { reply.Command }.Concat(reply.Arguments));

    private string GetAssistantSettings() => Json(new
    {
        Settings = CaptureCorrectionSettings(),
        FovEffects = fov.CaptureOptions(),
        DisplayEnabled = colorCorrection.IsEnabled,
        MouseEnabled = mouseCorrection.IsEnabled,
        FovEnabled = fovCorrection.IsEnabled
    });

    private IntPtr GetAssistantTarget() => (targetPicker.SelectedItem as WindowChoice)?.Handle ?? IntPtr.Zero;

    private void AppendAssistantText(string author, string message) =>
        assistantTranscript.AppendText($"{author}  {message}{Environment.NewLine}{Environment.NewLine}");

    private void SetAssistantProposal((OpenAiAssistant.Reply, string, IntPtr)? proposal)
    {
        assistantProposal = proposal;
        assistantSaveProposal.Enabled = assistantApply.Enabled = proposal.HasValue && assistantOperation is null;
    }

    private void SetAssistantBusy(bool busy)
    {
        assistantSend.Enabled = assistantSpeak.Enabled = assistantInput.Enabled = !busy;
        assistantSaveProposal.Enabled = assistantApply.Enabled = !busy && assistantProposal.HasValue;
    }
}
