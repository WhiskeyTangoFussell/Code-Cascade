using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D11;
using Windows.Win32.Graphics.Dxgi;
using Windows.Win32.Graphics.Dxgi.Common;

namespace CascadeRain.Rendering;

/// Something the rain can be drawn into, sized in pixels.
public abstract unsafe class RenderSurface : IDisposable
{
    public int Width { get; protected set; }
    public int Height { get; protected set; }
    internal ID3D11RenderTargetView* View;

    protected readonly GpuDevice Gpu;

    protected RenderSurface(GpuDevice gpu) => Gpu = gpu;

    private protected void CreateView(ID3D11Texture2D* texture)
    {
        fixed (ID3D11RenderTargetView** view = &View)
        {
            Gpu.Device->CreateRenderTargetView((ID3D11Resource*)texture, null, view);
        }
    }

    public virtual void Dispose() => Com.Release(ref View);
}

/// A flip-model swap chain, either bound to a window or, for XAML's
/// SwapChainPanel, created for composition.
public sealed unsafe class SwapChainSurface : RenderSurface
{
    private IDXGISwapChain1* swapChain;

    private SwapChainSurface(GpuDevice gpu, int width, int height) : base(gpu)
    {
        Width = Math.Max(width, 1);
        Height = Math.Max(height, 1);
    }

    public static SwapChainSurface ForWindow(GpuDevice gpu, nint hwnd, int width, int height)
    {
        var surface = new SwapChainSurface(gpu, width, height);
        var desc = surface.Description(DXGI_ALPHA_MODE.DXGI_ALPHA_MODE_IGNORE);
        fixed (IDXGISwapChain1** chain = &surface.swapChain)
        {
            gpu.DxgiFactory->CreateSwapChainForHwnd((Windows.Win32.System.Com.IUnknown*)gpu.Device, (HWND)hwnd, &desc, null, null, chain);
        }
        surface.CreateBackBufferView();
        return surface;
    }

    public static SwapChainSurface ForComposition(GpuDevice gpu, int width, int height)
    {
        var surface = new SwapChainSurface(gpu, width, height);
        var desc = surface.Description(DXGI_ALPHA_MODE.DXGI_ALPHA_MODE_PREMULTIPLIED);
        fixed (IDXGISwapChain1** chain = &surface.swapChain)
        {
            gpu.DxgiFactory->CreateSwapChainForComposition((Windows.Win32.System.Com.IUnknown*)gpu.Device, &desc, null, chain);
        }
        surface.CreateBackBufferView();
        return surface;
    }

    /// The IDXGISwapChain1 pointer, for handing to a SwapChainPanel.
    public nint NativeSwapChain => (nint)swapChain;

    public void Resize(int width, int height)
    {
        width = Math.Max(width, 1);
        height = Math.Max(height, 1);
        if (width == Width && height == Height) return;
        Width = width;
        Height = height;
        Gpu.Context->OMSetRenderTargets(0, null, null);
        Com.Release(ref View);
        swapChain->ResizeBuffers(0, (uint)width, (uint)height, DXGI_FORMAT.DXGI_FORMAT_UNKNOWN, 0);
        CreateBackBufferView();
    }

    /// For composition swap chains: maps physical pixels back to the panel's
    /// DIPs, so a buffer sized at the display scale lands 1:1 on screen.
    public void SetInverseScale(float scaleX, float scaleY)
    {
        var chain2 = Com.Query<IDXGISwapChain2>(swapChain);
        var matrix = new DXGI_MATRIX_3X2_F { _11 = 1 / scaleX, _22 = 1 / scaleY };
        chain2->SetMatrixTransform(&matrix);
        Com.Release(ref chain2);
    }

    /// Queues the frame for the next vertical blank. False when the GPU was
    /// reset or removed; the host must then rebuild on a new GpuDevice.
    public bool Present()
    {
        var result = swapChain->Present(1, 0);
        return result != HRESULT.DXGI_ERROR_DEVICE_REMOVED && result != HRESULT.DXGI_ERROR_DEVICE_RESET;
    }

    private DXGI_SWAP_CHAIN_DESC1 Description(DXGI_ALPHA_MODE alpha) => new()
    {
        Width = (uint)Width,
        Height = (uint)Height,
        Format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
        SampleDesc = new DXGI_SAMPLE_DESC { Count = 1 },
        BufferUsage = DXGI_USAGE.DXGI_USAGE_RENDER_TARGET_OUTPUT,
        BufferCount = 2,
        Scaling = DXGI_SCALING.DXGI_SCALING_STRETCH,
        SwapEffect = DXGI_SWAP_EFFECT.DXGI_SWAP_EFFECT_FLIP_DISCARD,
        AlphaMode = alpha,
    };

    private void CreateBackBufferView()
    {
        ID3D11Texture2D* buffer;
        swapChain->GetBuffer(0, Com.IID<ID3D11Texture2D>(), (void**)&buffer);
        CreateView(buffer);
        Com.Release(ref buffer);
    }

    public override void Dispose()
    {
        base.Dispose();
        Com.Release(ref swapChain);
    }
}

/// An offscreen target whose pixels can be read back, for snapshots.
public sealed unsafe class TextureSurface : RenderSurface
{
    private ID3D11Texture2D* texture;

    public TextureSurface(GpuDevice gpu, int width, int height) : base(gpu)
    {
        Width = width;
        Height = height;
        var desc = Description(D3D11_USAGE.D3D11_USAGE_DEFAULT, D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET, 0);
        fixed (ID3D11Texture2D** pointer = &texture) gpu.Device->CreateTexture2D(&desc, null, pointer);
        CreateView(texture);
    }

    /// The current contents as tightly packed BGRA rows.
    public byte[] ReadPixels()
    {
        var desc = Description(D3D11_USAGE.D3D11_USAGE_STAGING, 0, D3D11_CPU_ACCESS_FLAG.D3D11_CPU_ACCESS_READ);
        ID3D11Texture2D* staging;
        Gpu.Device->CreateTexture2D(&desc, null, &staging);
        try
        {
            Gpu.Context->CopyResource((ID3D11Resource*)staging, (ID3D11Resource*)texture);
            D3D11_MAPPED_SUBRESOURCE mapped;
            Gpu.Context->Map((ID3D11Resource*)staging, 0, D3D11_MAP.D3D11_MAP_READ, 0, &mapped);
            var pixels = new byte[Width * Height * 4];
            for (var y = 0; y < Height; y++)
            {
                new ReadOnlySpan<byte>((byte*)mapped.pData + y * mapped.RowPitch, Width * 4).CopyTo(pixels.AsSpan(y * Width * 4));
            }
            Gpu.Context->Unmap((ID3D11Resource*)staging, 0);
            return pixels;
        }
        finally
        {
            Com.Release(ref staging);
        }
    }

    private D3D11_TEXTURE2D_DESC Description(D3D11_USAGE usage, D3D11_BIND_FLAG bind, D3D11_CPU_ACCESS_FLAG cpu) => new()
    {
        Width = (uint)Width,
        Height = (uint)Height,
        MipLevels = 1,
        ArraySize = 1,
        Format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
        SampleDesc = new DXGI_SAMPLE_DESC { Count = 1 },
        Usage = usage,
        BindFlags = bind,
        CPUAccessFlags = cpu,
    };

    public override void Dispose()
    {
        base.Dispose();
        Com.Release(ref texture);
    }
}
