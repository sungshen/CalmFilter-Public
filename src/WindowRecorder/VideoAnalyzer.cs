using OpenCvSharp;
using MotionSickness.Common;

namespace WindowRecorder;

internal static class VideoAnalyzer
{
    private const double SamplesPerSecond = 10.0;
    private const double FovSamplesPerSecond = 10.0;
    private const int FovMaxHeight = 480;

    public static async Task<(VideoAnalysis Analysis, string? FovError)> AnalyzeAsync(
        string path, IReadOnlyList<double>? inputEvents = null,
        IReadOnlyList<(double Time, double Speed)>? mouseSpeeds = null, IProgress<int>? progress = null,
        CancellationToken cancellationToken = default, string mouseSpeedUnit = "px/s")
    {
        using var fov = FovClassifierPlugin.Start(cancellationToken);
        var analysis = await Task.Run(
            () => Analyze(path, inputEvents, mouseSpeeds, progress, cancellationToken, mouseSpeedUnit, fov).Before,
            cancellationToken).ConfigureAwait(false);
        var (prediction, error) = await fov.CompleteAsync().ConfigureAwait(false);
        progress?.Report(100);
        return (prediction is null ? analysis : analysis with { Fov = prediction }, error);
    }

    internal static VideoStabilizationComparison CompareStabilization(string path, IReadOnlyList<double>? inputEvents,
        IReadOnlyList<(double Time, double Speed)>? mouseSpeeds, IProgress<int>? progress,
        CancellationToken cancellationToken, string mouseSpeedUnit,
        Action<Mat, TimeSpan, double, Mat?> stabilize)
    {
        var (before, after) = Analyze(path, inputEvents, mouseSpeeds, progress, cancellationToken,
            mouseSpeedUnit, fov: null, stabilize);
        if (before.Samples.Count == 0 || after is null)
            throw new InvalidDataException("비교할 프레임이 부족합니다. 더 긴 영상을 선택해 주세요.");
        return new VideoStabilizationComparison(before, after, mouseSpeedUnit == "counts/s" && mouseSpeeds is { Count: > 0 });
    }

    private static (VideoAnalysis Before, VideoAnalysis? After) Analyze(string path, IReadOnlyList<double>? inputEvents,
        IReadOnlyList<(double Time, double Speed)>? mouseSpeeds, IProgress<int>? progress,
        CancellationToken cancellationToken, string mouseSpeedUnit, FovClassifierPlugin? fov,
        Action<Mat, TimeSpan, double, Mat?>? stabilize = null)
    {
        using var capture = new VideoCapture(path);
        if (!capture.IsOpened()) throw new InvalidOperationException("MP4 파일을 열 수 없습니다.");

        double fps = capture.Fps;
        if (!double.IsFinite(fps) || fps <= 0) fps = 30;
        long frameCount = capture.FrameCount;
        double duration = frameCount > 0 ? frameCount / fps : 0;
        int frameStep = Math.Max(1, (int)Math.Round(fps / SamplesPerSecond));
        double sampleDelta = frameStep / fps;

        using var before = new RiskPass();
        using var after = stabilize is null ? null : new RiskPass();
        var orderedSpeeds = mouseSpeeds?.OrderBy(sample => sample.Time).DistinctBy(sample => sample.Time).ToArray();
        int speedIndex = 0;
        int filterSpeedIndex = 0;
        int lastPercent = -1;
        using var frame = new Mat();
        using var corrected = stabilize is null ? null : new Mat();
        using var fovColor = new Mat();
        using var fovGray = new Mat();
        double previousTimestamp = -1;
        double timestampOrigin = -1;
        double nextFovTime = 0;
        long index = 0;

        // Decode once. Materialize a frame only if at least one analysis will use it.
        while (capture.Grab())
        {
            cancellationToken.ThrowIfCancellationRequested();
            long frameIndex = index++;
            bool riskSample = frameIndex % frameStep == 0;
            bool fovSample = false;
            double timestamp = 0;
            bool fovReady = fov?.CanAcceptFrames == true;
            if (fovReady || stabilize is not null)
            {
                timestamp = capture.PosMsec / 1000;
                if (!double.IsFinite(timestamp) || timestamp <= previousTimestamp || timestamp < 0)
                    timestamp = Math.Max(frameIndex / fps, previousTimestamp + 1 / fps);
                previousTimestamp = timestamp;
                if (timestampOrigin < 0) timestampOrigin = timestamp;
                fovSample = fovReady && timestamp + 1e-6 >= nextFovTime;
                if (fovSample)
                    nextFovTime = timestampOrigin + (Math.Floor((timestamp - timestampOrigin + 1e-6) * FovSamplesPerSecond) + 1) / FovSamplesPerSecond;
            }

            if (!riskSample && !fovSample && stabilize is null) continue;
            if (!capture.Retrieve(frame) || frame.Empty()) break;

            if (stabilize is not null)
            {
                double elapsed = timestamp - timestampOrigin;
                double filterMouseSpeed = mouseSpeedUnit == "counts/s"
                    ? FindRecordedSpeed(orderedSpeeds, elapsed, ref filterSpeedIndex) ?? 0
                    : 0;
                stabilize(frame, TimeSpan.FromSeconds(elapsed), filterMouseSpeed, riskSample ? corrected : null);
            }

            Mat? riskGray = null;
            if (riskSample)
            {
                double time = frameIndex / fps;
                double? mouseSpeed = FindRecordedSpeed(orderedSpeeds, time, ref speedIndex);
                riskGray = before.AddFrame(frame, time, sampleDelta, mouseSpeed);
                if (after is not null) after.AddFrame(corrected!, time, sampleDelta, mouseSpeed);
            }
            if (fovSample)
                SendFovFrame(fov!, timestamp, frame, riskGray, fovColor, fovGray);

            if (frameCount > 0)
            {
                int percent = (int)Math.Clamp(index * 100 / frameCount, 0, 99);
                if (percent != lastPercent)
                {
                    lastPercent = percent;
                    progress?.Report(percent);
                }
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var original = before.Finish(path, duration, sampleDelta, inputEvents, mouseSpeedUnit);
        var stabilized = after?.Finish(path, duration, sampleDelta, inputEvents, mouseSpeedUnit);
        if (stabilize is not null) progress?.Report(100);
        return (original, stabilized);
    }

    private sealed class RiskPass : IDisposable
    {
        private readonly List<AnalysisSample> samples = new();
        private readonly Mat resized = new();
        private readonly Mat difference = new();
        private Mat gray = new();
        private Mat previousGray = new();
        private double previousBrightness;
        private double previousVx;
        private double previousVy;

        public Mat AddFrame(Mat frame, double time, double sampleDelta, double? mouseSpeed)
        {
            double scale = Math.Min(1.0, 480.0 / frame.Width);
            Cv2.Resize(frame, resized, new OpenCvSharp.Size(), scale, scale, InterpolationFlags.Area);
            Cv2.CvtColor(resized, gray, ColorConversionCodes.BGR2GRAY);
            var (brightness, colorStimulation) = MeasureAppearance(frame);
            if (!previousGray.Empty())
            {
                Scalar bgr = Cv2.Mean(resized);
                Cv2.Absdiff(previousGray, gray, difference);
                double visualDifference = Cv2.Mean(difference).Val0;
                var motion = MeasureMotion(previousGray, gray);
                double diagonal = Math.Sqrt(gray.Width * gray.Width + gray.Height * gray.Height);
                double movement = 100.0 * Math.Sqrt(motion.Vx * motion.Vx + motion.Vy * motion.Vy) / diagonal / sampleDelta;
                double rotation = Math.Abs(motion.RotationDegrees) / sampleDelta;
                double acceleration = Math.Sqrt(Math.Pow(motion.Vx - previousVx, 2) + Math.Pow(motion.Vy - previousVy, 2));
                double shake = 100.0 * acceleration / diagonal / (sampleDelta * sampleDelta);
                double brightnessChange = Math.Abs(brightness - previousBrightness) / sampleDelta;

                double movementScore = RiskScale.FromRatio(movement / 25.0);
                double rotationScore = RiskScale.FromRatio(rotation / 55.0);
                double shakeScore = RiskScale.FromRatio(shake / 80.0);
                double brightnessScore = RiskScale.FromRatio(brightnessChange / 55.0);
                double risk = 100.0 * Clamp01(
                    movementScore * 0.36 +
                    rotationScore * 0.32 +
                    shakeScore * 0.22 +
                    brightnessScore * 0.10);

                samples.Add(new AnalysisSample(time, risk, movement, rotation, shake, brightnessChange, visualDifference,
                    brightness, bgr.Val0, bgr.Val1, bgr.Val2, mouseSpeed, ColorStimulation: colorStimulation));
                previousVx = motion.Vx;
                previousVy = motion.Vy;
            }

            (gray, previousGray) = (previousGray, gray);
            previousBrightness = brightness;
            return previousGray;
        }

        public VideoAnalysis Finish(string path, double duration, double sampleDelta,
            IReadOnlyList<double>? inputEvents, string mouseSpeedUnit)
        {
            ApplyScreenLagRisk(samples, sampleDelta);
            ApplyInputLagRisk(samples, inputEvents);
            ApplyTemporalExposureRisk(samples);
            for (int i = 0; i < samples.Count; i++)
            {
                var sample = samples[i];
                samples[i] = sample with
                {
                    Risk = ColorStimulationMetrics.CombineRisk(sample.Risk, sample.ColorStimulation.GetValueOrDefault())
                };
            }
            return new VideoAnalysis(path, duration, samples, FindRiskSegments(samples, duration))
            {
                MouseSpeedUnit = mouseSpeedUnit
            };
        }

        public void Dispose()
        {
            gray.Dispose();
            previousGray.Dispose();
            resized.Dispose();
            difference.Dispose();
        }
    }

    private static void SendFovFrame(FovClassifierPlugin fov, double timestamp, Mat frame,
        Mat? riskGray, Mat resized, Mat gray)
    {
        double scale = Math.Min(1, Math.Min((double)FovMaxHeight / frame.Height,
            FovMaxHeight * 16.0 / (9 * frame.Width)));
        int width = Math.Max(1, (int)Math.Round(frame.Width * scale));
        int height = Math.Max(1, (int)Math.Round(frame.Height * scale));
        if (riskGray is not null && riskGray.Width == width && riskGray.Height == height)
        {
            fov.AddFrame(timestamp, riskGray);
            return;
        }

        Mat color = frame;
        if (frame.Width != width || frame.Height != height)
        {
            Cv2.Resize(frame, resized, new OpenCvSharp.Size(width, height), 0, 0, InterpolationFlags.Area);
            color = resized;
        }
        Cv2.CvtColor(color, gray, ColorConversionCodes.BGR2GRAY);
        fov.AddFrame(timestamp, gray);
    }

    private static double? FindRecordedSpeed((double Time, double Speed)[]? speeds, double time, ref int index)
    {
        if (speeds is not { Length: > 0 }) return null;
        while (index + 1 < speeds.Length && Math.Abs(speeds[index + 1].Time - time) < Math.Abs(speeds[index].Time - time))
            index++;
        // A speed sample describes a short input bucket. Keep a two-bucket tolerance for capture timing.
        return Math.Abs(speeds[index].Time - time) <= 2 * InputEventMonitor.MouseSampleSeconds ? speeds[index].Speed : null;
    }

    private static (double Brightness, double ColorStimulation) MeasureAppearance(Mat bgrFrame)
    {
        int sampleHeight = Math.Clamp(96 * bgrFrame.Height / bgrFrame.Width, 54, 96);
        using var sample = new Mat();
        Cv2.Resize(bgrFrame, sample, new OpenCvSharp.Size(96, sampleHeight), 0, 0, InterpolationFlags.Linear);
        int width = sample.Width;
        int height = sample.Height;
        int marginX = width / 20;
        int marginY = height / 20;
        var luminances = new List<double>((width - marginX * 2) * (height - marginY * 2));
        double stimulation = 0;
        for (int y = marginY; y < height - marginY; y++)
        for (int x = marginX; x < width - marginX; x++)
        {
            Vec3b pixel = sample.At<Vec3b>(y, x);
            double luma = BrightnessMetrics.Luminance(pixel.Item2, pixel.Item1, pixel.Item0);
            luminances.Add(luma);
            stimulation += ColorStimulationMetrics.PixelScore(pixel.Item2, pixel.Item1, pixel.Item0, luma);
        }
        return (BrightnessMetrics.TrimmedMean(luminances), 100 * stimulation / luminances.Count);
    }

    private static (double Vx, double Vy, double RotationDegrees) MeasureMotion(Mat previous, Mat current)
    {
        Point2f[] points = Cv2.GoodFeaturesToTrack(previous, 250, 0.01, 8, null!, 3, false, 0.04);
        if (points.Length < 8) return default;

        Point2f[] nextPoints = Array.Empty<Point2f>();
        Cv2.CalcOpticalFlowPyrLK(
            previous, current, points,
            ref nextPoints, out byte[] status, out float[] errors,
            new OpenCvSharp.Size(21, 21), 3,
            new TermCriteria(CriteriaTypes.Count | CriteriaTypes.Eps, 30, 0.01),
            OpticalFlowFlags.None, 0.0001);
        var from = new List<Point2f>();
        var to = new List<Point2f>();
        for (int i = 0; i < status.Length; i++)
        {
            if (status[i] == 0) continue;
            if (Math.Abs(nextPoints[i].X - points[i].X) > current.Width * 0.3) continue;
            if (Math.Abs(nextPoints[i].Y - points[i].Y) > current.Height * 0.3) continue;
            from.Add(points[i]);
            to.Add(nextPoints[i]);
        }
        if (from.Count < 6) return default;

        using var fromInput = InputArray.Create(from.ToArray());
        using var toInput = InputArray.Create(to.ToArray());
        using var transform = Cv2.EstimateAffinePartial2D(fromInput, toInput, null, RobustEstimationAlgorithms.RANSAC);
        if (transform is null || transform.Empty()) return (MedianDelta(from, to, true), MedianDelta(from, to, false), 0);
        double vx = transform.At<double>(0, 2);
        double vy = transform.At<double>(1, 2);
        double rotation = Math.Atan2(transform.At<double>(1, 0), transform.At<double>(0, 0)) * 180.0 / Math.PI;
        return (vx, vy, rotation);
    }

    private static double MedianDelta(List<Point2f> from, List<Point2f> to, bool xAxis)
    {
        var values = from.Select((point, i) => xAxis ? to[i].X - point.X : to[i].Y - point.Y).OrderBy(x => x).ToArray();
        return values[values.Length / 2];
    }

    private static IReadOnlyList<RiskSegment> FindRiskSegments(IReadOnlyList<AnalysisSample> samples, double duration)
    {
        var result = new List<RiskSegment>();
        int start = -1;
        double peak = 0;
        for (int i = 0; i <= samples.Count; i++)
        {
            bool risky = i < samples.Count && samples[i].Risk >= 55;
            if (risky)
            {
                if (start < 0) start = i;
                peak = Math.Max(peak, samples[i].Risk);
            }
            else if (start >= 0)
            {
                double from = samples[start].TimeSeconds;
                double to = i < samples.Count ? samples[Math.Max(start, i - 1)].TimeSeconds : duration;
                if (to - from >= 0.35) result.Add(new RiskSegment(from, to, peak));
                start = -1;
                peak = 0;
            }
        }
        return result;
    }

    private static void ApplyInputLagRisk(List<AnalysisSample> samples, IReadOnlyList<double>? inputEvents)
    {
        if (inputEvents is null || inputEvents.Count == 0 || samples.Count == 0) return;
        foreach (double inputTime in inputEvents)
        {
            int responseIndex = samples.FindIndex(x =>
                x.TimeSeconds >= inputTime && x.TimeSeconds <= inputTime + 0.8 &&
                (x.Movement >= 3 || x.Rotation >= 4 || x.Shake >= 8));
            if (responseIndex < 0) continue; // 화면 반응과 연결할 수 없는 입력은 제외

            double lagMs = Math.Max(0, (samples[responseIndex].TimeSeconds - inputTime) * 1000);
            if (lagMs > 800) continue;
            AnalysisSample sample = samples[responseIndex];
            double currentLag = sample.InputLagMilliseconds.GetValueOrDefault();
            if (lagMs <= currentLag && sample.InputLagMilliseconds.HasValue) continue;
            // Several inputs can resolve to one analysis sample. Charge only the strongest response.
            double addedRisk = 30 * (InputLagScore(lagMs) - InputLagScore(currentLag));
            samples[responseIndex] = sample with
            {
                Risk = Math.Min(100, sample.Risk + addedRisk),
                InputLagMilliseconds = lagMs
            };
        }
    }

    private static double InputLagScore(double milliseconds) =>
        RiskScale.FromRatio((milliseconds - 50) / 200.0);

    private static void ApplyScreenLagRisk(List<AnalysisSample> samples, double sampleDelta)
    {
        int index = 0;
        while (index < samples.Count)
        {
            if (!IsFrozen(samples[index]))
            {
                index++;
                continue;
            }

            int start = index;
            while (index < samples.Count && IsFrozen(samples[index])) index++;
            int end = index - 1;
            double lagMs = (end - start + 1) * sampleDelta * 1000;
            bool movingBefore = start > 0 && IsMoving(samples[start - 1]);
            bool movingAfter = index < samples.Count && IsMoving(samples[index]);

            // 정적인 메뉴/장면은 제외하고, 움직임 중 프레임이 멈춘 경우만 화면 랙으로 판정한다.
            if (lagMs < 180 || (!movingBefore && !movingAfter)) continue;
            double lagScore = RiskScale.FromRatio((lagMs - 150) / 500.0);
            for (int i = start; i <= end; i++)
            {
                AnalysisSample sample = samples[i];
                samples[i] = sample with
                {
                    Risk = Math.Clamp(sample.Risk + lagScore * 35, 0, 100),
                    ScreenLagMilliseconds = lagMs
                };
            }
        }
    }

    private static bool IsFrozen(AnalysisSample sample) =>
        sample.VisualDifference < 0.45 && sample.Movement < 0.35 && sample.Rotation < 0.5;

    private static bool IsMoving(AnalysisSample sample) =>
        sample.VisualDifference >= 1.5 || sample.Movement >= 2.0 || sample.Rotation >= 3.0;

    private static void ApplyTemporalExposureRisk(List<AnalysisSample> samples)
    {
        if (samples.Count < 3) return;
        double[] originalRisk = samples.Select(x => x.Risk).ToArray();

        for (int i = 0; i < samples.Count; i++)
        {
            double now = samples[i].TimeSeconds;
            int start = i;
            while (start > 0 && now - samples[start - 1].TimeSeconds <= 2.0) start--;

            int activeCount = 0;
            int peakCount = 0;
            double weightedPeak = originalRisk[i];
            double riskSum = 0;
            for (int j = start; j <= i; j++)
            {
                AnalysisSample candidate = samples[j];
                bool active = originalRisk[j] >= 28 || candidate.Movement >= 4 ||
                              candidate.Rotation >= 6 || candidate.Shake >= 15;
                if (active) activeCount++;
                riskSum += originalRisk[j];

                double age = now - candidate.TimeSeconds;
                weightedPeak = Math.Max(weightedPeak, originalRisk[j] * Math.Max(0.55, 1.0 - age * 0.22));
                bool localPeak = originalRisk[j] >= 28 &&
                                 (j == start || originalRisk[j] >= originalRisk[j - 1]) &&
                                 (j == i || originalRisk[j] > originalRisk[j + 1]);
                if (localPeak) peakCount++;
            }

            int count = i - start + 1;
            double activeRatio = activeCount / (double)count;
            double average = riskSum / count;
            double repetitionScore = 100 * RiskScale.FromRatio((peakCount - 1) * 0.18 + activeRatio * 0.55);
            if (peakCount < 2 && activeRatio < 0.45) repetitionScore = 0;

            double accumulated = Math.Max(
                originalRisk[i],
                Math.Max(weightedPeak * 0.88, average + repetitionScore * 0.38));
            samples[i] = samples[i] with
            {
                Risk = Math.Clamp(accumulated, 0, 100),
                RepeatedMotionScore = repetitionScore
            };
        }
    }

    private static double Clamp01(double value) => Math.Clamp(value, 0, 1);
}
