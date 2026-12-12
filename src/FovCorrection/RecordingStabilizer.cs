using System.Numerics;
using OpenCvSharp;

namespace FovCorrection;

/// <summary>Replays the live demo's motion estimator and sampling transform on decoded video.</summary>
public sealed class RecordingStabilizer : IDisposable
{
    private readonly Mat scaled = new();
    private readonly Mat affine = new(2, 3, MatType.CV_64FC1);
    private FrameStabilizer? tracker;
    private OpenCvSharp.Size sourceSize;
    private OpenCvSharp.Size analysisSize;

    /// <summary>Observe every frame and render the corrected frame when the analyzer needs a sample.</summary>
    public void ProcessFrame(Mat source, TimeSpan timestamp, double mouseSpeed, Mat? destination)
    {
        var size = source.Size();
        if (size != sourceSize)
        {
            var trackingSize = FrameStabilizer.AnalysisSize(size.Width, size.Height);
            sourceSize = size;
            analysisSize = new OpenCvSharp.Size(trackingSize.Width, trackingSize.Height);
            tracker?.Dispose();
            tracker = new FrameStabilizer(analysisSize.Width, analysisSize.Height);
        }

        Vector3 correction = Vector3.Zero;
        if (mouseSpeed >= FrameStabilizer.FastMouseSpeed)
            tracker!.Reset();
        else
        {
            Cv2.Resize(source, scaled, analysisSize, interpolation: InterpolationFlags.Linear);
            tracker!.LoadFrame(scaled);
            correction = tracker.Analyze(timestamp, mouseSpeed);
        }
        if (destination is null) return;

        // Match the shader's centered crop, roll, and source-sampling offset.
        double scale = 1 - 2 * FrameStabilizer.CropInset;
        double a = Math.Cos(correction.Z) * scale;
        double b = Math.Sin(correction.Z) * scale;
        double cx = (size.Width - 1) * 0.5;
        double cy = (size.Height - 1) * 0.5;
        affine.Set(0, 0, a);
        affine.Set(0, 1, -b);
        affine.Set(0, 2, (1 - a) * cx + b * cy + correction.X * (size.Width - 1));
        affine.Set(1, 0, b);
        affine.Set(1, 1, a);
        affine.Set(1, 2, (1 - a) * cy - b * cx + correction.Y * (size.Height - 1));
        Cv2.WarpAffine(source, destination, affine, size,
            InterpolationFlags.Linear | InterpolationFlags.WarpInverseMap, BorderTypes.Replicate);
    }

    public void Dispose()
    {
        tracker?.Dispose();
        scaled.Dispose();
        affine.Dispose();
    }
}
