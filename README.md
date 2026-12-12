# 3D Viewer

**Windows Control Center for game-window corrections and motion analysis.**

[한국어](doc/README.ko.md) · [User guide](doc/USER_GUIDE.md) · [Architecture](doc/ARCHITECTURE.md)

![3D Viewer walkthrough showing the demo window, recording controls, and applying an analysis report](doc/media/quick-start.gif)

[See color, mouse, and FOV corrections side by side](doc/USER_GUIDE.md#실제-플레이에서-보정-전후-비교)

## Run on Windows

Install the **.NET 8 x64 SDK**, then launch Control Center from the repository root. The first build restores NuGet packages.

```powershell
.\src\Run-ControlCenter.cmd
```

For **horizontal FOV estimation from video**, install the local classifier dependencies with 64-bit Python 3.10 or newer. Restart Control Center after installation. [Classifier setup](src/fov-classifier/README.md)

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\src\fov-classifier\Install-FovClassifier.ps1
```

## Try it without a game

1. Open **Data (데이터) → Open test program (테스트 프로그램 열기)**.
2. Select **FOV Demo - 105°** as the target, then open **Recording (녹화)** and start recording. Let the pattern turn for about 20 seconds, then stop.
3. When analysis finishes, open **Auto-fit (자동맞춤)**, select the report, and apply it. Inspect the updated values under **Corrections (통합보정)**.

## Find the right control

| Tab | What it does |
| --- | --- |
| **Corrections** | Tune display, mouse, and FOV effects for the selected window. |
| **Recording** | Capture the target as MP4 and analyze it after recording. |
| **Auto-fit** | Apply analysis reports and import or export correction settings as HEX. |
| **Data** | Analyze an existing video, manage JSON files, or start the 105° demo. |
| **Plus** | Ask about settings or review a proposed change before applying it. Requires an OpenAI API key. |

Recording and analysis run locally. Using **Plus** sends the conversation and current correction settings to OpenAI. [Data and privacy](doc/guides/PRIVACY_STORAGE.md)

[Documentation index](doc/README.md) · [CSE406 report](doc/report/Calm_Filter_CSE406.pdf)
