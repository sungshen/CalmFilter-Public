using System.Numerics;
using OpenCvSharp;

namespace FovCorrection;

/// <summary>Tracks the outer scene and keeps only short deviations from the recent camera path.</summary>
internal sealed class FrameStabilizer : IDisposable
{
    internal const float CropInset = 0.018f;
    internal const double FastMouseSpeed = 4500;
    private const float MaxShift = 0.010f;
    private const float MaxRoll = 0.006f;

    private readonly Mat mask;
    private Mat previous = new();
    private Mat current = new();
    private TimeSpan? previousTime;
    private Vector3 velocity;
    private Vector3 residual;

    public FrameStabilizer(int width, int height)
    {
        mask = new Mat(height, width, MatType.CV_8UC1, Scalar.Black);
        // The center often contains a held object or reticle. Leave room for top and bottom HUDs.
        int band = width / 5;
        int sideMargin = width / 20;
        int top = height / 8;
        int bottom = height * 4 / 5;
        Cv2.Rectangle(mask, new Rect(sideMargin, top, band, bottom - top), Scalar.White, -1);
        Cv2.Rectangle(mask, new Rect(width - sideMargin - band, top, band, bottom - top), Scalar.White, -1);
    }

    internal static System.Drawing.Size AnalysisSize(int width, int height)
    {
        double scale = Math.Min(1, 320.0 / Math.Max(width, height));
        return new System.Drawing.Size(Math.Max(48, (int)Math.Round(width * scale)),
            Math.Max(48, (int)Math.Round(height * scale)));
    }

    public void LoadFrame(Mat frame) => Cv2.CvtColor(frame, current,
        frame.Channels() == 4 ? ColorConversionCodes.BGRA2GRAY : ColorConversionCodes.BGR2GRAY);

    /// <returns>Source sampling offset as fractions of the viewport width and height, then roll in radians.</returns>
    public Vector3 Analyze(TimeSpan frameTime, double mouseSpeed)
    {
        double dt = previousTime is { } time ? (frameTime - time).TotalSeconds : 0;
        Vector3 correction = Vector3.Zero;
        if (dt is >= 0.001 and <= 0.1 && TryMeasureBackground(out Vector3 movement))
            correction = UpdateCorrection(movement, dt, mouseSpeed);
        else
            ResetFilter();

        previousTime = frameTime;
        (previous, current) = (current, previous);
        return correction;
    }

    private Vector3 UpdateCorrection(Vector3 movement, double dt, double mouseSpeed)
    {
        var instant = movement / (float)dt;
        float visualSpeed = Math.Max(Math.Abs(instant.X), Math.Max(Math.Abs(instant.Y), 0.5f * Math.Abs(instant.Z)));
        float visualGain = 1 - Math.Clamp((visualSpeed - 0.28f) / (0.75f - 0.28f), 0, 1);
        float mouseGain = (float)(1 - Math.Clamp((mouseSpeed - 1800) / (FastMouseSpeed - 1800), 0, 1));
        float gain = Math.Min(visualGain, mouseGain);
        velocity = Vector3.Lerp(velocity, instant, (float)(1 - Math.Exp(-dt / 0.09)));
        if (gain == 0)
        {
            residual = Vector3.Zero;
            velocity = instant;
            return Vector3.Zero;
        }

        float aspect = (float)current.Height / current.Width;
        float rollLimit = MaxRoll * Math.Min(aspect, 1 / aspect);
        var limit = new Vector3(MaxShift, MaxShift, rollLimit);
        residual = Vector3.Clamp((residual + movement - velocity * (float)dt) * (float)Math.Exp(-dt / 0.14),
            -limit, limit);
        // Reduce corrections while turning without accumulating a large offset to release afterwards.
        return residual * (0.7f * gain);
    }

    // As in the recorder's motion analysis, track corners with LK and fit a partial affine
    // transform with RANSAC. Here the fit must also agree across both sides of the view.
    private bool TryMeasureBackground(out Vector3 movement)
    {
        movement = default;
        var points = Cv2.GoodFeaturesToTrack(previous, 100, 0.01, 6, mask, 3, false, 0.04);
        if (points is not { Length: >= 14 }) return false;

        Point2f[] next = [];
        Cv2.CalcOpticalFlowPyrLK(previous, current, points, ref next, out byte[] status, out float[] errors,
            new OpenCvSharp.Size(19, 19), 2, new TermCriteria(CriteriaTypes.Count | CriteriaTypes.Eps, 16, 0.02));
        var from = new List<Point2f>(points.Length);
        var to = new List<Point2f>(points.Length);
        for (int i = 0; i < points.Length; i++)
        {
            if (status[i] == 0 || errors[i] > 24 || next[i].X < 0 || next[i].X >= current.Width ||
                next[i].Y < 0 || next[i].Y >= current.Height) continue;
            from.Add(points[i]);
            to.Add(next[i]);
        }
        if (from.Count < 14) return false;

        using var fromInput = InputArray.Create(from.ToArray());
        using var toInput = InputArray.Create(to.ToArray());
        using var inliers = new Mat();
        using var transform = Cv2.EstimateAffinePartial2D(fromInput, toInput, inliers,
            RobustEstimationAlgorithms.RANSAC, 1.5, 300, 0.98, 8);
        if (transform is null || transform.Empty()) return false;

        float centerX = (current.Width - 1) * 0.5f;
        float centerY = (current.Height - 1) * 0.5f;
        int left = 0;
        int right = 0;
        float top = current.Height;
        float bottom = 0;
        for (int i = 0; i < from.Count; i++)
        {
            if (inliers.At<byte>(i, 0) == 0) continue;
            if (from[i].X < centerX) left++;
            else right++;
            top = Math.Min(top, from[i].Y);
            bottom = Math.Max(bottom, from[i].Y);
        }
        if (left < 5 || right < 5 || left + right < from.Count * 0.65 || bottom - top < current.Height * 0.22)
            return false;

        double a = transform.At<double>(0, 0);
        double b = transform.At<double>(1, 0);
        if (Math.Abs(Math.Sqrt(a * a + b * b) - 1) > 0.04) return false;
        double dx = (a - 1) * centerX - b * centerY + transform.At<double>(0, 2);
        double dy = b * centerX + (a - 1) * centerY + transform.At<double>(1, 2);
        movement = new Vector3((float)(dx / current.Width), (float)(dy / current.Height), (float)Math.Atan2(b, a));
        return float.IsFinite(movement.X) && float.IsFinite(movement.Y) && float.IsFinite(movement.Z);
    }

    public void Reset()
    {
        previousTime = null;
        ResetFilter();
    }

    private void ResetFilter()
    {
        velocity = Vector3.Zero;
        residual = Vector3.Zero;
    }

    public void Dispose()
    {
        previous.Dispose();
        current.Dispose();
        mask.Dispose();
    }
}
