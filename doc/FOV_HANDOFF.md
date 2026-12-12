# FOV 개발 안내

[문서 목차](README.md) · [FOV 사용자 가이드](guides/FOV_CORRECTION.md) · [실험 기록](FOV_EXPERIMENT_REPORT.md)

## 코드를 찾으려면

| 확인할 부분 | 코드 |
| --- | --- |
| 슬라이더, 중립값, 효과 옵션 | [FovView.cs](../src/FovCorrection/FovView.cs) |
| 캡처 및 오버레이 수명, GPU에서 CPU로 전환 | [FovEngine.cs](../src/FovCorrection/FovEngine.cs) |
| D3D11 캡처 프레임과 HLSL 워프 | [GpuWarp.cs](../src/FovCorrection/GpuWarp.cs) |
| CPU 캡처·리샘플링 | [FovWarp.cs](../src/FovCorrection/FovWarp.cs) |
| C#에서 Python 플러그인으로 프레임 전달 | [FovClassifierPlugin.cs](../src/WindowRecorder/FovClassifierPlugin.cs) |
| 기하 추정과 GP 잔차 보정 | [rotation.py](../src/fov-classifier/fov/rotation.py) · [gp_workflow.py](../src/fov-classifier/fov/gp_workflow.py) |
| FOV 결과를 확대 설정으로 반영 | [CorrectionAutoFit.cs](../src/ControlCenter/CorrectionAutoFit.cs) |

## 동작 확인

1. [분류기를 설치](../src/fov-classifier/README.md#설치)하고 Control Center의 105° 데모를 열어 녹화합니다.
2. 분석 JSON에 `analysis.fov.score`, `confidence`, `modelVersion`이 있는지 확인합니다.
3. 보고서를 자동맞춤에 적용합니다. 신뢰도 0.55 이상인 FOV와 유효한 위험도가 있을 때 현재 확대 설정에 반영될 수 있습니다.
4. GP 실행을 확인할 때는 학습 파일을 지정한 프로세스에서 같은 작업을 하고 모델 버전과 불확실성을 확인합니다.

| 모델 버전 | 의미 |
| --- | --- |
| `shared-rotation-v1` | 기본 기하 추정값 사용 |
| `shared-rotation-gp-v1` | 기하 추정값에 GP 잔차 보정이 채택됨 |

GPU 워프가 활성화됐다는 사실은 영상 FOV 분류가 GPU에서 실행된다는 뜻과 별개입니다. 분류기는 별도 Python 프로세스에서 CPU OpenCV와 NumPy를 사용합니다.
