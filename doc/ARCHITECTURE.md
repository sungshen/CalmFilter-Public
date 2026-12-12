# 아키텍처

[문서 목차](README.md) · [사용 가이드](USER_GUIDE.md) · [CSE406 보고서](report/Calm_Filter_CSE406.pdf)

## Windows 앱 구성

`ControlCenter`는 .NET 8 x64 WinForms 호스트입니다. 대상 창의 HWND를 공유하고 보정·녹화 컨트롤을 연결합니다. CLI는 이름 있는 파이프로 호스트에 명령을 보냅니다.

| 프로젝트 | 역할 |
| --- | --- |
| [ControlCenter](../src/ControlCenter) | 탭·접이식 UI, 대상 창, 자동맞춤, Plus, 보고서·설정 입출력 |
| [CalmFilter](../src/CalmFilter) | 화면 밝기·색상 분석과 보정 오버레이 |
| [MouseSmootherWindows](../src/MouseSmootherWindows) | Raw Input 기반 마우스 감도·속도 상한·스무딩 |
| [FovCorrection](../src/FovCorrection) | 화면 좌표 워프, 동적 비네트, 안정화 데모 |
| [WindowRecorder](../src/WindowRecorder) | 창 녹화, 입력 기록, OpenCV 영상 분석, 캐시 |
| [fov-classifier](../src/fov-classifier) | 영상 특징점 기반 HFOV 추정, 선택형 GP 잔차 보정 |
| [ControlCenterCli](../src/ControlCenterCli) | 실행 중인 Control Center 제어 |

### 실시간 보정

대상 창은 Win32로 열거합니다. 화면 보정은 대상 창의 밝기와 색상 지표를 읽고 오버레이에 반영합니다. 마우스는 Win32 Raw Input을 처리하고 구분 가능한 `SendInput` 이벤트로 보정량을 적용합니다. FOV는 Windows Graphics Capture로 프레임을 받아 Direct3D 11 픽셀 셰이더로 워프합니다. 하드웨어 경로가 실패하면 CPU에서 캡처하고 픽셀을 재샘플링합니다. [창 열거](../src/Shared/WindowCatalog.cs) · [마우스 엔진](../src/MouseSmootherWindows/MouseSmootherEngine.cs) · [FOV 엔진](../src/FovCorrection/FovEngine.cs)

## 녹화에서 자동맞춤까지

```mermaid
flowchart LR
    Source["대상 창 또는 기존 MP4"] --> Video["영상 디코딩"]
    Sidecars["입력·마우스 JSON"] --> Risk["위험도 계산"]
    Video --> Risk
    Video --> Fov["로컬 수평 FOV 추정"]
    Risk --> Report["분석 JSON"]
    Fov --> Report
    Report --> Fit["자동맞춤"]
    Fit --> Settings["보정 설정"]
```

- **녹화**는 ScreenRecorderLib로 MP4를 만들고 입력 시간과 마우스 속도 표본을 보조 JSON에 저장합니다.
- **위험도 분석**은 OpenCvSharp로 프레임을 읽고 밝기·색상·움직임·흔들림 등을 계산합니다. 입력 데이터가 있으면 시간축에 맞춰 연결합니다.
- **FOV 추정**은 디코딩 중 건네받은 프레임을 Python 프로세스에서 처리합니다. 기본 모델은 카메라 회전을 기하학적으로 맞추며, GP 파일을 지정한 경우 잔차 보정을 시도합니다.
- **캐시**는 영상·보조 파일·분석 버전과 Python/설정/GP 모델 파일 정보를 사용합니다. 유효한 기존 보고서를 찾으면 재사용합니다.
- **자동맞춤**은 같은 분석을 중복 집계하지 않고 보고서 통계를 사용해 현재 보정값을 조정합니다. 유효한 FOV가 있는 경우에만 FOV 조정에 반영합니다.

[영상 분석](../src/WindowRecorder/VideoAnalyzer.cs) · [Python 연결](../src/WindowRecorder/FovClassifierPlugin.cs) · [캐시](../src/WindowRecorder/VideoAnalysisCache.cs) · [자동맞춤 계산](../src/ControlCenter/CorrectionAutoFit.cs)

## 데모와 네트워크 경로

**데이터 → 테스트 프로그램 열기**는 앱의 데모 실행 모드에서 105° 테스트 영상을 별도 창으로 재생합니다. **Plus**는 OpenAI API에 메시지와 보정 설정을 보내고, 제안 명령을 사용자 확인 후 허용된 범위에서 실행합니다. [데모 실행점](../src/ControlCenter/Program.cs) · [Plus 요청](../src/ControlCenter/OpenAiAssistant.cs) · [데이터 위치](guides/PRIVACY_STORAGE.md)
