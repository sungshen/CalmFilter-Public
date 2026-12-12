namespace WindowRecorder;

internal static class ColorStimulationMetrics
{
    internal static double PixelScore(int red, int green, int blue, double luminance)
    {
        int max = Math.Max(red, Math.Max(green, blue));
        int min = Math.Min(red, Math.Min(green, blue));
        double vividness = Math.Clamp((max - min - 24) / 231.0, 0, 1);
        double glare = Math.Clamp((luminance - 205) / 50, 0, 1);
        return Math.Max(vividness, glare);
    }

    internal static double CombineRisk(double risk, double colorScore) =>
        risk + (100 - risk) * 0.65 * RiskScale.FromRatio(colorScore / 100);
}
