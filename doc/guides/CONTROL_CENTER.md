# Control Center

[사용 가이드](../USER_GUIDE.md) · [문서 목차](../README.md)

상단에서 **대상 창**을 선택하고 필요한 탭을 엽니다. 탭 안의 제목을 누르면 각 섹션을 펼치거나 접을 수 있습니다. 대상 창이 목록에 없을 때는 새로고침 버튼을 사용합니다.

| 탭 | 하는 일 |
| --- | --- |
| **통합보정** | 화면, 마우스, FOV 설정을 조정하고 보정을 켭니다. |
| **녹화** | 녹화를 시작·일시정지·종료합니다. 종료하면 분석이 시작됩니다. |
| **자동맞춤** | 저장된 분석 결과를 적용하거나 설정 HEX를 가져오고 내보냅니다. |
| **데이터** | 기존 영상 분석, JSON 입출력, 흔들림 비교, 105° 데모 실행을 합니다. |
| **Plus** | 설정을 질문하고 현재 창에 적용할 변경 제안을 검토합니다. |

## 빠른 보정과 암막

상단 **전체 켜기**는 선택한 창의 보정을 한 번에 켭니다. 개별 조정은 통합보정 탭에서 합니다. 빠른 필터 메뉴에서는 대상 창을 고르고 보정 기능을 토글할 수 있습니다. 제목줄의 **Curtain**은 대상 모니터를 어둡게 가리고, **Esc** 또는 **Restore screen**으로 복원합니다. 대상 앱과 진행 중인 작업은 계속 실행됩니다.

## Plus

![Plus 화면의 메시지 입력과 제안 적용 컨트롤](../media/plus.png)

**Plus**를 사용하려면 `OPENAI_API_KEY`를 설정한 PowerShell에서 앱을 다시 실행합니다. [키 설정 방법](../USER_GUIDE.md#4-plus에서-변경-제안-받기)

- **보내기** 또는 **Enter**로 메시지를 보냅니다. **말하기**는 Windows 음성 인식을 사용합니다.
- 설정 제안을 받으면 대화에 표시된 내용을 확인하고 **제안 적용**을 누릅니다. **JSON 저장**으로 제안 내용을 보관할 수 있습니다.
- 예시 질문은 `FOV 확대값 50이 무슨 뜻이야?`입니다. 예시 변경 요청은 `마우스 감도를 90%로 바꿔줘`입니다.

메시지와 현재 보정 설정이 OpenAI에 전송됩니다. 환경변수 `OPENAI_MODEL`을 지정하지 않으면 앱은 `gpt-5-mini`를 요청합니다. [앱의 요청 코드](../../src/ControlCenter/OpenAiAssistant.cs)

## CLI

Control Center를 실행한 상태에서 별도 PowerShell에서 CLI를 사용합니다. 앱이 여러 개 열려 있으면 `--control-center-process-id`로 대상을 선택합니다.

```powershell
dotnet run --project .\src\ControlCenterCli -- --help
dotnet run --project .\src\ControlCenterCli -- status
dotnet run --project .\src\ControlCenterCli -- list-target-windows
dotnet run --project .\src\ControlCenterCli -- open-panel --panel assistant
```

`assistant`는 화면의 **Plus** 탭을 여는 CLI 식별자입니다. 녹화, 분석, 보정, 자동맞춤 명령은 [CLI 도움말 원본](../../src/Shared/ControlCenterCommandHelp.cs)에 정리되어 있습니다.
