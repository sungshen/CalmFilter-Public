# 데이터 저장과 개인정보

[사용 가이드](../USER_GUIDE.md) · [녹화와 분석](WINDOW_RECORDER.md)

## 어디에 저장되나요?

| 데이터 | 위치 |
| --- | --- |
| 녹화 MP4 | **녹화 시작** 때 선택한 경로 |
| 입력 시간·마우스 속도 JSON | 녹화 MP4 옆의 `.inputs.json`, `.mouse-speed.json` |
| 자동 저장된 분석 보고서 | `%LOCALAPPDATA%\MotionSicknessDetector\analysis\reports` |
| 분석 캐시 | `%LOCALAPPDATA%\MotionSicknessDetector\analysis\cache` |
| 현재 설정 JSON | `%LOCALAPPDATA%\MotionSicknessDetector\settings\current.json`에 **현재 설정 JSON 저장**으로 기록 |

**데이터 → 개인정보 데이터 폴더 열기**로 앱 데이터 디렉터리를 열 수 있습니다. 내보낸 파일이나 다른 위치에 녹화한 MP4는 해당 저장 위치에서 관리합니다.

## 어떤 데이터가 외부로 나가나요?

녹화, 영상 분석, FOV 추정, 자동맞춤은 로컬에서 처리됩니다. **Plus**에서 메시지를 보낼 때는 대화와 현재 보정 설정을 OpenAI에 전송합니다. Plus 요청에는 녹화 MP4나 분석 보고서 파일을 첨부하지 않습니다. [요청 payload](../../src/ControlCenter/OpenAiAssistant.cs)

`src/PrivacyStorage`의 동의·보존 API는 별도 코드입니다. 현재 통합 앱의 저장 동작은 위 표와 [분석 파일 코드](../../src/WindowRecorder/VideoAnalysisFile.cs)를 기준으로 확인할 수 있습니다.
