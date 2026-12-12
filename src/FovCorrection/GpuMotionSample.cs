using System.Numerics;
using OpenCvSharp;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Size = System.Drawing.Size;

namespace FovCorrection;

/// <summary>Reads back only the small analysis image, keeping full-size presentation on the GPU.</summary>
internal sealed class GpuMotionSample : IDisposable
{
    private readonly ID3D11Texture2D image = null!;
    private readonly ID3D11Texture2D readback = null!;
    private readonly FrameStabilizer tracker = null!;
    public ID3D11RenderTargetView Target { get; } = null!;
    public Size Size { get; }

    public GpuMotionSample(ID3D11Device device, Size viewport)
    {
        Size = FrameStabilizer.AnalysisSize(viewport.Width, viewport.Height);
        try
        {
            uint width = (uint)Size.Width;
            uint height = (uint)Size.Height;
            const Format format = Format.B8G8R8A8_UNorm;
            image = device.CreateTexture2D(new Texture2DDescription(format, width, height, 1, 1, BindFlags.RenderTarget));
            Target = device.CreateRenderTargetView(image);
            readback = device.CreateTexture2D(new Texture2DDescription(format, width, height, 1, 1, BindFlags.None,
                ResourceUsage.Staging, CpuAccessFlags.Read));
            tracker = new FrameStabilizer(Size.Width, Size.Height);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public Vector3 Analyze(ID3D11DeviceContext context, TimeSpan time, double mouseSpeed)
    {
        context.CopyResource(readback, image);
        context.Map(readback, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None, out var mapped).CheckError();
        try
        {
            using var bgra = Mat.FromPixelData(Size.Height, Size.Width, MatType.CV_8UC4, mapped.DataPointer, mapped.RowPitch);
            tracker.LoadFrame(bgra);
        }
        finally
        {
            context.Unmap(readback, 0);
        }
        return tracker.Analyze(time, mouseSpeed);
    }

    public void Reset() => tracker.Reset();

    public void Dispose()
    {
        tracker?.Dispose();
        readback?.Dispose();
        Target?.Dispose();
        image?.Dispose();
    }
}
