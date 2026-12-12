# 3D Viewer

**게임 창의 화면·마우스·시야각을 보정하고, 녹화 영상으로 설정을 맞추는 Windows 앱입니다.**

[English](../README.md) · [사용 가이드](USER_GUIDE.md) · [문서 목차](README.md)

![데이터 탭에서 105도 데모를 열고 녹화와 자동맞춤을 진행하는 예시](media/quick-start.gif)

## 처음 실행

Windows에 **.NET 8 x64 SDK**를 설치하고 저장소 루트에서 실행하세요. 첫 실행에서 NuGet 패키지를 복원합니다.

```powershell
.\src\Run-ControlCenter.cmd
```

영상에서 수평 FOV도 추정하려면 **64비트 Python 3.10 이상**을 준비하고, 분류기 설치 스크립트를 한 번 실행한 뒤 앱을 다시 시작하세요. [설치 및 분류 원리](../src/fov-classifier/README.md)

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\src\fov-classifier\Install-FovClassifier.ps1
```

## 게임 없이 따라 하기

1. **데이터 → 테스트 프로그램 열기**에서 **FOV Demo - 105°**를 실행합니다.
2. **대상 창**에서 데모를 선택하고 **녹화**에서 약 20초 녹화한 뒤 정지합니다.
3. 분석이 끝나면 **자동맞춤**에서 새 보고서를 선택하고 적용합니다. **통합보정**에서 바뀐 값을 확인합니다.

| 탭 | 주요 작업 |
| --- | --- |
| **통합보정** | 화면 밝기·색상, 마우스, FOV 보정 |
| **녹화** | 대상 창 MP4 녹화와 종료 후 자동 분석 |
| **자동맞춤** | 보고서 적용, HEX 설정 공유 |
| **데이터** | 기존 영상 분석, JSON 입출력, 105° 데모 실행 |
| **Plus** | 설정 질문, 변경 제안 검토 및 적용 |

[전체 사용법](USER_GUIDE.md) · [데이터 저장과 Plus 전송 범위](guides/PRIVACY_STORAGE.md)
