using System.Numerics;
using System.Diagnostics;
using System.Runtime.InteropServices;
using OpenCvSharp;
using SharpGen.Runtime;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DirectComposition;
using Vortice.DXGI;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;
using Size = System.Drawing.Size;

namespace FovCorrection;

internal sealed class GpuWarp : IDisposable
{
    private const Format PixelFormat = Format.B8G8R8A8_UNorm;
    private const DirectXPixelFormat CaptureFormat = DirectXPixelFormat.B8G8R8A8UIntNormalized;
    private const string Shader = """
        Texture2D image : register(t0);
        SamplerState linearClamp : register(s0);
        cbuffer Settings : register(b0)
        {
            float4 crop;
            float2 outputStep;
            float warp;
            float sharpness;
            float4 stabilize;
        };

        struct Vertex { float4 position : SV_Position; float2 uv : TEXCOORD; };

        Vertex VertexMain(uint id : SV_VertexID)
        {
            Vertex v;
            v.uv = float2((id << 1) & 2, id & 2);
            v.position = float4(v.uv * float2(2, -2) + float2(-1, 1), 0, 1);
            return v;
        }

        float3 SampleWarp(float2 uv)
        {
            float2 p = saturate(uv) * 2 - 1;
            p *= 1 - warp + warp * p * p;
            float2 sampleUv = p * 0.5 + 0.5;
            if (stabilize.w > 0)
            {
                float aspect = outputStep.x / outputStep.y;
                float2 scaled = p * float2(1, aspect) * (0.5 - stabilize.w);
                float s, c;
                sincos(stabilize.z, s, c);
                float2 rotated = float2(c * scaled.x - s * scaled.y, s * scaled.x + c * scaled.y);
                sampleUv = saturate(rotated / float2(1, aspect) + 0.5 + stabilize.xy);
            }
            return image.SampleLevel(linearClamp, crop.xy + sampleUv * crop.zw, 0).rgb;
        }

        float4 PixelMain(Vertex v) : SV_Target
        {
            float3 color = SampleWarp(v.uv);
            if (sharpness > 0)
            {
                float3 around = SampleWarp(v.uv + float2(outputStep.x, 0))
                    + SampleWarp(v.uv - float2(outputStep.x, 0))
                    + SampleWarp(v.uv + float2(0, outputStep.y))
                    + SampleWarp(v.uv - float2(0, outputStep.y));
                float detail = dot(color - 0.25 * around, float3(0.299, 0.587, 0.114));
                color = saturate(color + clamp(detail * sharpness, -0.125, 0.125));
            }
            return float4(color, 1);
        }
        """;

    private ID3D11Device device = null!;
    private ID3D11DeviceContext context = null!;
    private IDirect3DDevice winrtDevice = null!;
    private IDCompositionDevice composition = null!;
    private IDCompositionTarget compositionTarget = null!;
    private IDCompositionVisual visual = null!;
    private IDXGISwapChain1 swapChain = null!;
    private ID3D11RenderTargetView? renderTarget;
    private ID3D11VertexShader vertexShader = null!;
    private ID3D11PixelShader pixelShader = null!;
    private ID3D11SamplerState sampler = null!;
    private ID3D11Buffer constants = null!;
    private Direct3D11CaptureFramePool framePool = null!;
    private GraphicsCaptureSession session = null!;
    private SizeInt32 captureSize;
    private Size outputSize;
    private ID3D11Texture2D? image;
    private ID3D11ShaderResourceView? imageView;
    private bool hasImage;
    private bool needsPresent;
    private TimeSpan frameTime;
    private readonly bool useStabilization;
    private GpuMotionSample? motionSample;
    private Vector4 sampleCrop;
    private Vector3 correction;
    private int frameQueued;
    private int disposed;
    private int lastStrength = -1;
    private int lastSharpness = -1;
    private Rectangle lastBounds;
    private readonly Action requestRender;

    public bool StabilizationFailed { get; private set; }

    public GpuWarp(IntPtr target, IntPtr overlay, Size size, bool useStabilization, Action requestRender)
    {
        this.requestRender = requestRender;
        this.useStabilization = useStabilization;
        try
        {
            if (!GraphicsCaptureSession.IsSupported()) throw new NotSupportedException("Windows Graphics Capture is unavailable.");
            D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport,
                [FeatureLevel.Level_11_0, FeatureLevel.Level_10_1, FeatureLevel.Level_10_0], out device, out context).CheckError();
            using var dxgi = device.QueryInterface<IDXGIDevice>();
            winrtDevice = CaptureInterop.CreateDevice(dxgi.NativePointer);
            using var adapter = dxgi.GetAdapter();
            using var factory = adapter.GetParent<IDXGIFactory2>();
            swapChain = factory.CreateSwapChainForComposition(device, new SwapChainDescription1
            {
                Width = (uint)size.Width,
                Height = (uint)size.Height,
                Format = PixelFormat,
                BufferCount = 2,
                BufferUsage = Usage.RenderTargetOutput,
                SampleDescription = new SampleDescription(1, 0),
                Scaling = Scaling.Stretch,
                SwapEffect = SwapEffect.FlipSequential,
                AlphaMode = AlphaMode.Premultiplied
            });
            outputSize = size;
            composition = DComp.DCompositionCreateDevice<IDCompositionDevice>(dxgi);
            composition.CreateTargetForHwnd(overlay, true, out compositionTarget).CheckError();
            composition.CreateVisual(out visual).CheckError();
            visual.SetContent(swapChain).CheckError();
            compositionTarget.SetRoot(visual).CheckError();
            composition.Commit().CheckError();

            vertexShader = device.CreateVertexShader(CaptureInterop.Compile(Shader, "VertexMain", "vs_4_0"));
            pixelShader = device.CreatePixelShader(CaptureInterop.Compile(Shader, "PixelMain", "ps_4_0"));
            sampler = device.CreateSamplerState(SamplerDescription.LinearClamp);
            constants = device.CreateBuffer(48, BindFlags.ConstantBuffer);

            var item = CaptureInterop.CreateItem(target);
            captureSize = item.Size;
            framePool = Direct3D11CaptureFramePool.CreateFreeThreaded(winrtDevice, CaptureFormat, 2, captureSize);
            session = framePool.CreateCaptureSession(item);
            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041)) session.IsCursorCaptureEnabled = false;
            framePool.FrameArrived += OnFrameArrived;
            session.StartCapture();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private void OnFrameArrived(Direct3D11CaptureFramePool sender, object args)
    {
        if (Volatile.Read(ref disposed) == 0 && Interlocked.Exchange(ref frameQueued, 1) == 0)
            requestRender();
    }

    public bool Render(IntPtr target, Rectangle bounds, int strength, int sharpness, double mouseSpeed)
    {
        Interlocked.Exchange(ref frameQueued, 0);
        bool newFrame = ReadLatestFrame();
        needsPresent |= newFrame;
        if (!hasImage) return false;
        if (!needsPresent && bounds == lastBounds && strength == lastStrength && sharpness == lastSharpness) return true;
        if (bounds.Size != outputSize)
        {
            context.UnsetRenderTargets();
            renderTarget?.Dispose();
            renderTarget = null;
            swapChain.ResizeBuffers(2, (uint)bounds.Width, (uint)bounds.Height, PixelFormat, SwapChainFlags.None).CheckError();
            outputSize = bounds.Size;
            ResetMotionSample(release: true);
        }

        Rectangle captured = CaptureInterop.GetCaptureBounds(target);
        int x = Math.Clamp(bounds.Left - captured.Left, 0, captureSize.Width - 1);
        int y = Math.Clamp(bounds.Top - captured.Top, 0, captureSize.Height - 1);
        int width = Math.Clamp(bounds.Width, 1, captureSize.Width - x);
        int height = Math.Clamp(bounds.Height, 1, captureSize.Height - y);
        var parameters = new ShaderParameters(
            new Vector4((x + 0.5f) / captureSize.Width, (y + 0.5f) / captureSize.Height,
                (width - 1f) / captureSize.Width, (height - 1f) / captureSize.Height),
            new Vector2(1f / bounds.Width, 1f / bounds.Height),
            FovWarp.WarpAmount(strength), sharpness / 100f, Vector4.Zero);
        if (useStabilization && !StabilizationFailed)
            parameters = parameters with { Stabilization = Stabilize(parameters, newFrame, mouseSpeed) };

        if (renderTarget is null)
        {
            using var buffer = swapChain.GetBuffer<ID3D11Texture2D>(0);
            renderTarget = device.CreateRenderTargetView(buffer);
        }
        Draw(renderTarget, bounds.Size, parameters);
        var result = swapChain.Present(0, PresentFlags.DoNotWait);
        if (result == Vortice.DXGI.ResultCode.WasStillDrawing) return !lastBounds.IsEmpty;
        result.CheckError();
        needsPresent = false;
        lastBounds = bounds;
        lastStrength = strength;
        lastSharpness = sharpness;
        return true;
    }

    private Vector4 Stabilize(ShaderParameters parameters, bool newFrame, double mouseSpeed)
    {
        try
        {
            if (mouseSpeed >= FrameStabilizer.FastMouseSpeed)
                ResetMotionSample(release: false);
            else
            {
                if (sampleCrop != parameters.Crop)
                    ResetMotionSample(release: false);
                if (newFrame)
                {
                    motionSample ??= new GpuMotionSample(device, outputSize);
                    Draw(motionSample.Target, motionSample.Size, parameters with { Warp = 0, Sharpness = 0 });
                    correction = motionSample.Analyze(context, frameTime, mouseSpeed);
                    sampleCrop = parameters.Crop;
                }
            }
            return new Vector4(correction, FrameStabilizer.CropInset);
        }
        catch (Exception exception) when (exception is OpenCVException or ExternalException or
            SharpGenException or TypeInitializationException or DllNotFoundException or InvalidOperationException or ArgumentException)
        {
            Debug.WriteLine(exception);
            ResetMotionSample(release: true);
            StabilizationFailed = true;
            return Vector4.Zero;
        }
    }

    private void ResetMotionSample(bool release)
    {
        correction = Vector3.Zero;
        sampleCrop = Vector4.Zero;
        if (release)
        {
            motionSample?.Dispose();
            motionSample = null;
        }
        else motionSample?.Reset();
    }

    private void Draw(ID3D11RenderTargetView target, Size size, ShaderParameters parameters)
    {
        context.UpdateSubresource(parameters, constants);
        context.OMSetRenderTargets(target);
        context.RSSetViewport(0, 0, size.Width, size.Height);
        context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        context.VSSetShader(vertexShader);
        context.PSSetShader(pixelShader);
        context.PSSetSampler(0, sampler);
        context.PSSetConstantBuffer(0, constants);
        context.PSSetShaderResource(0, imageView!);
        context.Draw(3, 0);
        context.PSUnsetShaderResource(0);
        context.UnsetRenderTargets();
    }

    private bool ReadLatestFrame()
    {
        Direct3D11CaptureFrame? latest = null;
        SizeInt32? resized = null;
        try
        {
            for (int i = 0; i < 2 && framePool.TryGetNextFrame() is { } frame; i++)
            {
                latest?.Dispose();
                latest = frame;
            }
            if (latest is null) return false;
            var size = latest.ContentSize;
            if (size.Width <= 0 || size.Height <= 0) return false;
            if (size.Width != captureSize.Width || size.Height != captureSize.Height)
            {
                resized = size;
                return false;
            }

            using var texture = CaptureInterop.GetTexture(latest.Surface);
            if (image is null)
            {
                image = device.CreateTexture2D(new Texture2DDescription(PixelFormat,
                    (uint)captureSize.Width, (uint)captureSize.Height, 1, 1, BindFlags.ShaderResource));
                imageView = device.CreateShaderResourceView(image);
            }
            context.CopyResource(image, texture);
            frameTime = latest.SystemRelativeTime;
            hasImage = true;
            return true;
        }
        finally
        {
            latest?.Dispose();
            if (resized is { } size)
            {
                imageView?.Dispose();
                image?.Dispose();
                imageView = null;
                image = null;
                hasImage = false;
                ResetMotionSample(release: true);
                captureSize = size;
                framePool.Recreate(winrtDevice, CaptureFormat, 2, size);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct ShaderParameters(Vector4 Crop, Vector2 OutputStep, float Warp, float Sharpness, Vector4 Stabilization);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        if (framePool is not null) framePool.FrameArrived -= OnFrameArrived;
        session?.Dispose();
        framePool?.Dispose();
        winrtDevice?.Dispose();
        context?.ClearState();
        motionSample?.Dispose();
        renderTarget?.Dispose();
        imageView?.Dispose();
        image?.Dispose();
        constants?.Dispose();
        sampler?.Dispose();
        pixelShader?.Dispose();
        vertexShader?.Dispose();
        visual?.Dispose();
        compositionTarget?.Dispose();
        composition?.Dispose();
        swapChain?.Dispose();
        context?.Dispose();
        device?.Dispose();
    }
}
