using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D;
using Windows.Win32.Graphics.Direct3D11;
using Windows.Win32.Graphics.DirectWrite;
using Windows.Win32.Graphics.Dxgi;
using Windows.Win32.Graphics.Dxgi.Common;

namespace CascadeRain.Rendering;

/// The process-wide Direct3D 11 device, DirectWrite factory, font and the
/// pipeline state every surface shares. One per process, however many displays.
public sealed unsafe class GpuDevice : IDisposable
{
    internal ID3D11Device* Device;
    internal ID3D11DeviceContext* Context;
    internal IDXGIFactory2* DxgiFactory;
    internal IDWriteFactory5* DWrite;
    /// Caskaydia Cove Nerd Font Mono Bold, which draws every character it has.
    internal IDWriteFontFace3* Font;
    private IDWriteInMemoryFontFileLoader* fontLoader;

    internal ID3D11VertexShader* GlyphVS;
    internal ID3D11PixelShader* GlyphPS;
    internal ID3D11VertexShader* GlowVS;
    internal ID3D11PixelShader* GlowPS;
    internal ID3D11InputLayout* GlyphLayout;
    internal ID3D11InputLayout* GlowLayout;
    internal ID3D11BlendState* PremultipliedBlend;
    internal ID3D11SamplerState* PointSampler;
    internal ID3D11Buffer* FrameConstants;

    public GpuDevice()
    {
        // Hardware first; WARP keeps the saver working on machines without a
        // usable GPU driver (e.g. Remote Desktop or a basic display adapter).
        if (!TryCreateDevice(D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_HARDWARE))
        {
            TryCreateDevice(D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_WARP);
        }
        if (Device is null) throw new InvalidOperationException("Direct3D 11 is unavailable.");

        var dxgiDevice = Com.Query<IDXGIDevice1>(Device);
        // One queued frame keeps latency and swap chain memory to a minimum.
        dxgiDevice->SetMaximumFrameLatency(1);
        IDXGIAdapter* adapter;
        dxgiDevice->GetAdapter(&adapter);
        fixed (IDXGIFactory2** factory = &DxgiFactory)
        {
            adapter->GetParent(Com.IID<IDXGIFactory2>(), (void**)factory);
        }
        Com.Release(ref adapter);
        Com.Release(ref dxgiDevice);

        fixed (IDWriteFactory5** factory = &DWrite)
        {
            PInvoke.DWriteCreateFactory(DWRITE_FACTORY_TYPE.DWRITE_FACTORY_TYPE_SHARED, Com.IID<IDWriteFactory5>(), (void**)factory)
                .ThrowOnFailure();
        }

        LoadFont();
        CreatePipeline();
    }

    /// Opens the embedded font from memory; nothing is installed or written to disk.
    private void LoadFont()
    {
        fixed (IDWriteInMemoryFontFileLoader** loader = &fontLoader) DWrite->CreateInMemoryFontFileLoader(loader);
        DWrite->RegisterFontFileLoader((IDWriteFontFileLoader*)fontLoader);

        var data = Resource("Rain.ttf");
        IDWriteFontFile* file = null;
        IDWriteFontFaceReference* reference = null;
        try
        {
            // With no owner object, DirectWrite keeps its own copy of the data.
            fixed (byte* bytes = data)
            {
                fontLoader->CreateInMemoryFontFileReference((IDWriteFactory*)DWrite, bytes, (uint)data.Length, null, &file);
            }
            DWrite->CreateFontFaceReference(file, 0, DWRITE_FONT_SIMULATIONS.DWRITE_FONT_SIMULATIONS_NONE, &reference);
            fixed (IDWriteFontFace3** face = &Font) reference->CreateFontFace(face);
        }
        finally
        {
            Com.Release(ref reference);
            Com.Release(ref file);
        }
    }

    private bool TryCreateDevice(D3D_DRIVER_TYPE driver)
    {
        ReadOnlySpan<D3D_FEATURE_LEVEL> levels =
        [
            D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_11_1, D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_11_0,
            D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_10_1, D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_10_0,
        ];
        fixed (D3D_FEATURE_LEVEL* levelPointer = levels)
        fixed (ID3D11Device** device = &Device)
        fixed (ID3D11DeviceContext** context = &Context)
        {
            var flags = D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_SINGLETHREADED;
            return PInvoke.D3D11CreateDevice(null, driver, HMODULE.Null, flags, levelPointer, (uint)levels.Length,
                PInvoke.D3D11_SDK_VERSION, device, null, context).Succeeded;
        }
    }

    private void CreatePipeline()
    {
        var glyphVS = Resource("GlyphVS.cso");
        var glowVS = Resource("GlowVS.cso");
        fixed (byte* code = glyphVS)
        fixed (ID3D11VertexShader** shader = &GlyphVS)
        {
            Device->CreateVertexShader(code, (nuint)glyphVS.Length, null, shader);
        }
        fixed (byte* code = glowVS)
        fixed (ID3D11VertexShader** shader = &GlowVS)
        {
            Device->CreateVertexShader(code, (nuint)glowVS.Length, null, shader);
        }
        GlyphPS = CreatePixelShader("GlyphPS");
        GlowPS = CreatePixelShader("GlowPS");

        // Both instance formats are 12 bytes; see RainRenderer.
        fixed (byte* cell = "CELL"u8, glyph = "GLYPH"u8, color = "COLOR"u8, center = "CENTER"u8)
        {
            var glyphElements = stackalloc D3D11_INPUT_ELEMENT_DESC[]
            {
                Element(cell, DXGI_FORMAT.DXGI_FORMAT_R32_UINT, 0),
                Element(glyph, DXGI_FORMAT.DXGI_FORMAT_R32_UINT, 4),
                Element(color, DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM, 8),
            };
            var glowElements = stackalloc D3D11_INPUT_ELEMENT_DESC[]
            {
                Element(center, DXGI_FORMAT.DXGI_FORMAT_R32G32_FLOAT, 0),
                Element(color, DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM, 8),
            };
            fixed (byte* code = glyphVS)
            fixed (ID3D11InputLayout** layout = &GlyphLayout)
            {
                Device->CreateInputLayout(glyphElements, 3, code, (nuint)glyphVS.Length, layout);
            }
            fixed (byte* code = glowVS)
            fixed (ID3D11InputLayout** layout = &GlowLayout)
            {
                Device->CreateInputLayout(glowElements, 2, code, (nuint)glowVS.Length, layout);
            }
        }

        var blend = new D3D11_BLEND_DESC();
        blend.RenderTarget._0 = new D3D11_RENDER_TARGET_BLEND_DESC
        {
            BlendEnable = true,
            SrcBlend = D3D11_BLEND.D3D11_BLEND_ONE,
            DestBlend = D3D11_BLEND.D3D11_BLEND_INV_SRC_ALPHA,
            BlendOp = D3D11_BLEND_OP.D3D11_BLEND_OP_ADD,
            SrcBlendAlpha = D3D11_BLEND.D3D11_BLEND_ONE,
            DestBlendAlpha = D3D11_BLEND.D3D11_BLEND_INV_SRC_ALPHA,
            BlendOpAlpha = D3D11_BLEND_OP.D3D11_BLEND_OP_ADD,
            RenderTargetWriteMask = 0x0F,   // D3D11_COLOR_WRITE_ENABLE_ALL
        };
        fixed (ID3D11BlendState** state = &PremultipliedBlend) Device->CreateBlendState(&blend, state);

        // Tiles are exactly cell-sized and cells sit on whole pixels, so point
        // sampling reproduces the rasterized glyphs 1:1.
        var sampler = new D3D11_SAMPLER_DESC
        {
            Filter = D3D11_FILTER.D3D11_FILTER_MIN_MAG_MIP_POINT,
            AddressU = D3D11_TEXTURE_ADDRESS_MODE.D3D11_TEXTURE_ADDRESS_CLAMP,
            AddressV = D3D11_TEXTURE_ADDRESS_MODE.D3D11_TEXTURE_ADDRESS_CLAMP,
            AddressW = D3D11_TEXTURE_ADDRESS_MODE.D3D11_TEXTURE_ADDRESS_CLAMP,
            MaxLOD = float.MaxValue,
        };
        fixed (ID3D11SamplerState** state = &PointSampler) Device->CreateSamplerState(&sampler, state);

        var constants = new D3D11_BUFFER_DESC
        {
            ByteWidth = (uint)sizeof(FrameConstants),
            Usage = D3D11_USAGE.D3D11_USAGE_DYNAMIC,
            BindFlags = D3D11_BIND_FLAG.D3D11_BIND_CONSTANT_BUFFER,
            CPUAccessFlags = D3D11_CPU_ACCESS_FLAG.D3D11_CPU_ACCESS_WRITE,
        };
        fixed (ID3D11Buffer** buffer = &FrameConstants) Device->CreateBuffer(&constants, null, buffer);
    }

    private static D3D11_INPUT_ELEMENT_DESC Element(byte* semantic, DXGI_FORMAT format, uint offset) => new()
    {
        SemanticName = new PCSTR(semantic),
        Format = format,
        AlignedByteOffset = offset,
        InputSlotClass = D3D11_INPUT_CLASSIFICATION.D3D11_INPUT_PER_INSTANCE_DATA,
        InstanceDataStepRate = 1,
    };

    private ID3D11PixelShader* CreatePixelShader(string name)
    {
        var bytecode = Resource($"{name}.cso");
        ID3D11PixelShader* shader;
        fixed (byte* code = bytecode) Device->CreatePixelShader(code, (nuint)bytecode.Length, null, &shader);
        return shader;
    }

    /// The embedded font, or bytecode compiled from Rain.hlsl at build time.
    private static byte[] Resource(string name)
    {
        using var stream = typeof(GpuDevice).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Missing resource {name}.");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    public void Dispose()
    {
        Com.Release(ref FrameConstants);
        Com.Release(ref PointSampler);
        Com.Release(ref PremultipliedBlend);
        Com.Release(ref GlowLayout);
        Com.Release(ref GlyphLayout);
        Com.Release(ref GlowPS);
        Com.Release(ref GlowVS);
        Com.Release(ref GlyphPS);
        Com.Release(ref GlyphVS);
        Com.Release(ref Font);
        if (fontLoader is not null) DWrite->UnregisterFontFileLoader((IDWriteFontFileLoader*)fontLoader);
        Com.Release(ref fontLoader);
        Com.Release(ref DWrite);
        Com.Release(ref DxgiFactory);
        if (Context is not null) Context->ClearState();
        Com.Release(ref Context);
        Com.Release(ref Device);
    }
}

/// Mirrors the `Frame` cbuffer in Rain.hlsl (48 bytes, 16-byte aligned).
internal struct FrameConstants
{
    public float ViewportScaleX, ViewportScaleY;
    public float GridOriginX, GridOriginY;
    public float CellWidth, CellHeight;
    public float TileU, TileV;
    public float GlowWidth, GlowHeight;
    public uint AtlasColumns;
    public float CoverageGamma;
}
