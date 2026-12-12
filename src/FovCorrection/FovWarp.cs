using System.Buffers;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace FovCorrection;

internal static class FovWarp
{
    public static double CenterMagnification(int zoom) => 1 / (1 - WarpAmount(zoom - FovView.NeutralZoom));

    // Keep the inverse mapping monotonic out to the edges (negative amounts must exceed -0.5).
    internal static float WarpAmount(int strength) => strength * (strength < 0 ? 0.009f : 0.011f);

    public static Bitmap? Capture(IntPtr target, Size size, int strength, int sharpness)
    {
        using var original = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppRgb);
        using (var graphics = Graphics.FromImage(original))
        {
            IntPtr dc = graphics.GetHdc();
            try
            {
                if (!NativeMethods.PrintWindow(target, dc, NativeMethods.PrintClientFullContent)) return null;
            }
            finally
            {
                graphics.ReleaseHdc(dc);
            }
        }

        // Keep Full HD at native size and cap the per-frame work for larger windows.
        double scale = Math.Min(1, 1920.0 / Math.Max(size.Width, size.Height));
        var outputSize = new Size(Math.Max(2, (int)(size.Width * scale)), Math.Max(2, (int)(size.Height * scale)));
        var output = new Bitmap(outputSize.Width, outputSize.Height, PixelFormat.Format32bppRgb);
        try
        {
            if (Resample(original, output, strength))
            {
                if (sharpness > 0) Sharpen(output, sharpness);
                return output;
            }
        }
        catch
        {
            output.Dispose();
            throw;
        }
        output.Dispose();
        return null;
    }

    private readonly record struct Sample(int Index, int Next, int Weight);

    private static Sample[] BuildAxis(int inputLength, int outputLength, double strength)
    {
        var samples = new Sample[outputLength];
        for (int i = 0; i < outputLength; i++)
        {
            double x = 2.0 * i / (outputLength - 1) - 1;
            // Inverse mapping. Smaller source steps at the center enlarge it, and ±1 keep the edges fixed.
            double source = (x * (1 - strength + strength * x * x) + 1) * (inputLength - 1) / 2;
            int index = (int)source;
            samples[i] = new Sample(index, Math.Min(index + 1, inputLength - 1), (int)((source - index) * 256));
        }
        return samples;
    }

    private static unsafe bool Resample(Bitmap original, Bitmap output, int strength)
    {
        double amount = WarpAmount(strength);
        var columns = BuildAxis(original.Width, output.Width, amount);
        var rows = BuildAxis(original.Height, output.Height, amount);
        const PixelFormat format = PixelFormat.Format32bppRgb;
        var input = original.LockBits(new Rectangle(Point.Empty, original.Size), ImageLockMode.ReadOnly, format);
        try
        {
            // Some accelerated windows report a successful capture but return a black frame.
            bool hasColor = false;
            for (int y = 0; y < original.Height && !hasColor; y++)
            {
                var row = (uint*)((byte*)input.Scan0 + y * input.Stride);
                for (int x = 0; x < original.Width; x++)
                {
                    if ((row[x] & 0x00ffffff) == 0) continue;
                    hasColor = true;
                    break;
                }
            }
            if (!hasColor) return false;

            var result = output.LockBits(new Rectangle(Point.Empty, output.Size), ImageLockMode.WriteOnly, format);
            try
            {
                int workers = (long)output.Width * output.Height >= 1_000_000
                    ? Math.Clamp(Environment.ProcessorCount / 2, 1, 4)
                    : 1;
                if (workers == 1)
                    ResampleRows(0);
                else
                    Parallel.For(0, workers, new ParallelOptions { MaxDegreeOfParallelism = workers }, ResampleRows);

                void ResampleRows(int band)
                {
                    int firstRow = band * rows.Length / workers;
                    int endRow = (band + 1) * rows.Length / workers;
                    for (int y = firstRow; y < endRow; y++)
                    {
                        var row = rows[y];
                        uint* upper = (uint*)((byte*)input.Scan0 + row.Index * input.Stride);
                        uint* lower = (uint*)((byte*)input.Scan0 + row.Next * input.Stride);
                        uint* destination = (uint*)((byte*)result.Scan0 + y * result.Stride);
                        foreach (var column in columns)
                        {
                            uint top = BlendPixels(upper[column.Index], upper[column.Next], (uint)column.Weight);
                            uint bottom = BlendPixels(lower[column.Index], lower[column.Next], (uint)column.Weight);
                            *destination++ = BlendPixels(top, bottom, (uint)row.Weight) | 0xff000000;
                        }
                    }
                }
            }
            finally
            {
                output.UnlockBits(result);
            }
            return true;
        }
        finally
        {
            original.UnlockBits(input);
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static uint BlendPixels(uint first, uint second, uint weight)
    {
        // The empty byte between channels holds the fractional part during multiplication.
        const uint channels = 0x00ff00ff;
        const uint rounding = 0x00800080;
        uint inverse = 256 - weight;
        uint blueRed = ((first & channels) * inverse + (second & channels) * weight + rounding) >> 8;
        uint green = (((first >> 8) & 0xff) * inverse + ((second >> 8) & 0xff) * weight + 128) & 0xff00;
        return (blueRed & channels) | green;
    }

    private static unsafe void Sharpen(Bitmap output, int strength)
    {
        int width = output.Width;
        int height = output.Height;
        if (width < 3 || height < 3) return;

        // Preserve three original luma rows while writing sharpened pixels in place.
        var luma = ArrayPool<int>.Shared.Rent(width * 3);
        try
        {
            var data = output.LockBits(new Rectangle(Point.Empty, output.Size), ImageLockMode.ReadWrite, PixelFormat.Format32bppRgb);
            try
            {
                ReadLuma((uint*)data.Scan0, luma.AsSpan(0, width));
                ReadLuma((uint*)((byte*)data.Scan0 + data.Stride), luma.AsSpan(width, width));
                for (int y = 1; y < height - 1; y++)
                {
                    var above = luma.AsSpan((y - 1) % 3 * width, width);
                    var center = luma.AsSpan(y % 3 * width, width);
                    var below = luma.AsSpan((y + 1) % 3 * width, width);
                    byte* row = (byte*)data.Scan0 + y * data.Stride;
                    ReadLuma((uint*)(row + data.Stride), below);
                    for (int x = 1; x < width - 1; x++)
                    {
                        int detail = center[x] * 4 - (above[x] + below[x] + center[x - 1] + center[x + 1]);
                        int adjustment = Math.Clamp(detail * strength / 400, -32, 32);
                        if (adjustment == 0) continue;
                        byte* pixel = row + x * 4;
                        for (int channel = 0; channel < 3; channel++)
                            pixel[channel] = (byte)Math.Clamp(pixel[channel] + adjustment, 0, 255);
                    }
                }
            }
            finally
            {
                output.UnlockBits(data);
            }
        }
        finally
        {
            ArrayPool<int>.Shared.Return(luma);
        }
    }

    private static unsafe void ReadLuma(uint* pixels, Span<int> luma)
    {
        for (int x = 0; x < luma.Length; x++)
        {
            uint pixel = pixels[x];
            luma[x] = (int)((29 * (pixel & 255) + 150 * ((pixel >> 8) & 255) + 77 * ((pixel >> 16) & 255)) >> 8);
        }
    }
}
