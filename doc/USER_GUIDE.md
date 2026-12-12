# 사용 가이드

[문서 목차](README.md) · [한국어 README](README.ko.md)

## 1. 앱 실행

Windows에서 **.NET 8 x64 SDK**를 설치한 뒤 저장소 루트에서 실행합니다.

```powershell
.\src\Run-ControlCenter.cmd
```

영상의 수평 FOV 값까지 보고서에 담으려면 **64비트 Python 3.10 이상**으로 [로컬 FOV 분류기](../src/fov-classifier/README.md#설치)를 설치한 뒤 앱을 재시작합니다. MP4 파일이 Git LFS 포인터로 남아 있으면 저장소에서 `git lfs pull`을 실행합니다.

## 2. 게임 없이 데모 녹화

![데모 창 열기, 녹화와 자동맞춤을 보여 주는 단계별 GIF](media/quick-start.gif)

| 순서 | 화면에서 할 일 |
| --- | --- |
| 데모 열기 | **데이터 → FOV 데모 · 105° → 테스트 프로그램 열기**를 누릅니다. |
| 대상 선택 | 상단 **대상 창**에서 **FOV Demo - 105°**를 고릅니다. 목록에 없다면 새로고침 버튼을 누릅니다. |
| 녹화 | **녹화 → 녹화 시작**을 누르고 MP4 저장 위치를 정합니다. 약 20초 뒤 **녹화 정지**를 누릅니다. |
| 분석 확인 | 완료 화면에서 위험도 타임라인과 FOV 추정값을 확인합니다. 자동 저장된 보고서를 쓰거나 **데이터 → 최근 분석 결과 JSON 저장**으로 내보냅니다. |
| 자동맞춤 | **자동맞춤**에서 보고서를 선택하고 **선택한 결과 적용**을 누릅니다. 여러 파일은 **분석 JSON 여러 개 추가**로 넣을 수 있습니다. |

검증 예시에서는 정답이 105°인 데모를 분석해 **105° / 넓음**을 얻었고, 신뢰도 기준을 통과한 보고서를 적용하자 **FOV 확대값이 50에서 54로** 바뀌었습니다. 녹화 구간과 위험도에 따라 결과는 달라질 수 있습니다. [적용 조건](AUTO_FIT_OPTIONS.md)

## 3. 보정값 확인

**통합보정**에서 **화면 보정**, **마우스 보정**, **FOV** 섹션을 열어 값을 확인합니다. 적용 결과를 실제 창에서 보려면 필요한 보정을 켜거나 상단 **전체 켜기**를 사용합니다.

![통합보정 섹션과 화면·마우스 제어 예시](media/corrections.gif)

### 실제 플레이에서 보정 전후 비교

왼쪽은 보정 전, 오른쪽은 보정 후입니다. 발표 슬라이드에 개별 삽입할 수 있도록 16:9 GIF 세 개로 구성했습니다. 각 GIF 안에서 양쪽은 같은 속도로 재생됩니다.

| 비교 | 재생 속도 | 발표용 파일 |
| --- | --- | --- |
| 색상 보정 | 0.7배 | [색상 전후 GIF](media/color-before-after.gif) |
| 마우스 보정 | 0.85배 | [마우스 전후 GIF](media/mouse-before-after.gif) |
| FOV 보정 | 0.75배 | [FOV 전후 GIF](media/fov-before-after.gif) |

![같은 장소에서 하늘과 잔디의 색상 보정을 전후로 비교](media/color-before-after.gif)

다른 환경으로 설정을 옮길 때는 **자동맞춤 → 보정 설정 HEX**에서 복사하거나 **데이터 → 현재 설정 JSON 저장**으로 내보냅니다. [화면](guides/CALM_FILTER.md) · [마우스](guides/MOUSE_SMOOTHER.md) · [FOV](guides/FOV_CORRECTION.md)

## 4. Plus에서 변경 제안 받기

**Plus**는 메시지와 현재 보정 설정을 OpenAI에 보냅니다. **제안 적용**을 누르면 화면에서 검토한 변경이 실행됩니다. 다음 명령은 키를 화면에 표시하지 않고 현재 PowerShell 세션에서 실행한 앱에 전달합니다.

```powershell
$env:OPENAI_API_KEY = Read-Host 'OpenAI API key' -MaskInput
.\src\Run-ControlCenter.cmd
```

예를 들어 `FOV 확대값 50이 무슨 뜻이야?`로 설명을 요청하거나, `마우스 감도를 90%로 바꿔줘`로 변경을 제안받을 수 있습니다. [Plus 기능과 전송 범위](guides/CONTROL_CENTER.md#plus)
