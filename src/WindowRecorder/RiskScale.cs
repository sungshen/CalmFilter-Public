namespace WindowRecorder;

internal static class RiskScale
{
    private const double LinearLimit = 0.5;
    private const double HighRangeCompression = 2;

    // Keep the low half linear. Above the knee, equal increases in measured
    // intensity contribute progressively less until the signal reaches its cap.
    internal static double FromRatio(double ratio)
    {
        if (ratio <= LinearLimit) return Math.Max(0, ratio);
        double excess = ratio - LinearLimit;
        return Math.Min(1, LinearLimit + Math.Log(1 + HighRangeCompression * excess) / HighRangeCompression);
    }
}
