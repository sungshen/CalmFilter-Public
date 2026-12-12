# 게임 영상 FOV 분류기

[사용 가이드](../../doc/USER_GUIDE.md) · [FOV 개발 안내](../../doc/FOV_HANDOFF.md)

고정된 카메라 위치에서 좌우로 회전하는 영상의 **수평 FOV(HFOV)**를 추정합니다. OpenCV로 특징점을 추적하고, 화면 곳곳의 이동이 같은 카메라 회전으로 설명되는지 검사합니다. 중앙 크롭 영상은 남은 영상 영역의 수평 FOV를 추정합니다. 화면 중심이 투영 중심이고 픽셀 종횡비가 1이라고 가정합니다.

## 설치

Control Center와 함께 사용하려면 64비트 Python 3.10 이상을 설치하고 저장소 루트에서 아래를 실행한 뒤 앱을 다시 시작합니다.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\src\fov-classifier\Install-FovClassifier.ps1
```

스크립트는 `%LOCALAPPDATA%\3dviewr\fov-python`에 CPU OpenCV와 NumPy를 설치합니다. 별도 Python 환경이 있다면 두 라이브러리를 설치한 `python.exe`의 전체 경로를 `FOV_CLASSIFIER_PYTHON`으로 지정할 수 있습니다. 사용자 설정 JSON 경로는 `FOV_CLASSIFIER_CONFIG`로 전달합니다.

## 단독 실행과 분석 결과

이 디렉터리에서 설치한 뒤 다음과 같이 실행합니다.

```sh
python -m pip install .
fov analyze video.mp4
python -m fov.plugin video.mp4
```

`fov analyze`는 **매우 좁음 / 좁음 / 보통 / 넓음 / 매우 넓음** 중 하나를 출력합니다. `--timings`로 디코딩·추적·적합 시간을 볼 수 있습니다. `python -m fov.plugin`은 각도와 모델 버전을 담은 JSON을 출력합니다. 유효한 회전이 부족하면 플러그인 결과는 `status: insufficient`입니다.

| JSON 필드 | 뜻 |
| --- | --- |
| `score` | 추정 수평 FOV, 도 단위 |
| `confidence` | 기하 적합 신뢰도 |
| `modelVersion` | 기본 기하 모델은 `shared-rotation-v1`, GP 보정이 채택되면 `shared-rotation-gp-v1` |
| `uncertaintyDegrees` | GP 보정이 채택됐을 때의 예측 표준편차 |

기본 등급 경계는 65°, 80°, 95°, 110°입니다. 각 경계값은 다음 등급에 포함합니다. `--config settings.json`에서 경계나 추적 마스크를 바꿀 수 있습니다. 마스크는 정규화한 `[left, top, right, bottom]` 사각형입니다. [기본 설정](fov/settings.json)

## 선택형 GP 잔차 보정

기본 기하 모델은 코드에 구현되어 있습니다. GP는 **정답 HFOV − 기하 추정 HFOV**를 학습해, 유효한 기하 추정값에 예측 잔차를 더합니다. 학습용 제자리 회전 영상에는 정답 수평 FOV를 기록합니다. 이동 영상은 판별 보류율을 평가할 때 사용할 수 있습니다.

```csv
game,video,hfov,kind
scene-a,clips/a-turn.mp4,92,stationary
scene-b,clips/b-turn.mp4,102,stationary
scene-c,clips/c-turn.mp4,112,stationary
scene-c,clips/c-walk.mp4,,movement
```

```sh
python -m fov.gp_workflow evaluate clips.csv
python -m fov.gp_workflow train clips.csv fov-model.npz
python -m fov.plugin new-clip.mp4 --gp-model fov-model.npz
```

평가할 때는 한 장면이나 게임을 통째로 제외하고 나머지에서 학습합니다. 각 반복에서 유효한 학습 클립이 두 개 이상 필요합니다. 합성 영상에 깜빡임, 진동, 상하 흔들림, 회전 속도 변화를 추가해 동일한 정답 FOV에서 생기는 추정 잔차를 학습할 수도 있습니다. 복합 노이즈 때문에 기하 추정이 보류되면 GP도 값을 반환하지 않습니다.

앱에 연결할 때는 실행 전에 **`FOV_CLASSIFIER_GP_MODEL`에 학습 파일의 전체 경로**를 지정합니다. 저장소 기본 실행은 기하 모델을 사용합니다. 보정량이 15°를 넘거나 예측 표준편차가 5°를 넘으면 기하 추정값을 유지합니다. [학습 및 적용 코드](fov/gp_workflow.py)

### 수평 3차 왜곡에만 보정하기

`--horizontal-warp`를 사용하면 CSV에 `condition` 열을 추가하고 수평 3차 왜곡을 넣은 학습 클립에 `cubic_warp`를 지정합니다. 학습에는 서로 다른 장면 두 개 이상, 장면별 제외 평가에는 세 개 이상이 필요합니다. 각 학습 장면의 중앙값 기준 과소 추정이 **1°를 넘어야** 합니다. 일반 회전이나 다른 노이즈는 대조군으로 평가할 수 있습니다.

```sh
python -m fov.gp_workflow evaluate clips.csv --horizontal-warp
python -m fov.gp_workflow train clips.csv horizontal-warp.npz --horizontal-warp
```

추론 시에는 정답이나 `condition`을 전달하지 않습니다. 추적점의 수평 왜곡을 되돌렸을 때 회전 모델 오차가 충분히 줄고, 추정 각도 변화가 GP 잔차와 맞으면 보정을 적용합니다.
