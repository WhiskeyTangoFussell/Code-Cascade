using Windows.Win32.Graphics.Direct3D;
using Windows.Win32.Graphics.Direct3D11;

namespace CascadeRain.Rendering;

/// Draws a `RainSimulation` with two instanced draw calls per frame: one quad
/// per glow halo, then one quad per lit cell. The CPU's only job is writing
/// 12 bytes per quad straight into a mapped GPU buffer; nothing is allocated
/// per frame.
internal sealed unsafe class RainRenderer : IDisposable
{
    /// Trail brightness steps; palette level `Levels` is the head.
    private const int Levels = 10;
    /// Hue bins used by rainbow mode and blended spectra.
    private const int RainbowBins = 24;
    /// Finer, since the whole screen changes at once and coarse steps would show.
    private const int FineRainbowBins = 360;
    /// Hue turns per second: once around the spectrum every 25 s.
    private const double HueRate = 0.04;
    /// Seconds from dark to dark, and the hue turn from one breath to the next:
    /// the golden angle, so neighboring breaths always contrast.
    private const double BreathSeconds = 6;
    private const double BreathHueStep = 0.381966;
    private const int SpectrumBins = 24;
    /// Exponent on glyph coverage. Below 1 it thickens antialiased edges so
    /// light-on-dark glyphs keep their weight: DirectWrite coverage is linear,
    /// but blending happens in sRGB.
    private const float CoverageGamma = 0.75f;

    private struct GlyphInstance
    {
        public uint Cell;    // column | row << 16
        public uint Glyph;   // atlas tile | mirror flag
        public uint Color;   // premultiplied RGBA8
    }

    private struct GlowInstance
    {
        public float X, Y;   // center, pixels
        public uint Color;   // straight RGBA8
    }

    /// How a stream's cells pick their color bin.
    private enum Coloring { Single, Wave, Cycle, Breathing, Starlight, Spectrum }

    private readonly GpuDevice gpu;
    private readonly GlyphAtlas atlas;
    private readonly RainSettings settings;
    private readonly Coloring coloring;
    private readonly int colorBins;
    private readonly uint[] palette;      // [colorBin * (Levels + 1) + level], premultiplied
    private readonly uint[] glowColors;   // [colorBin]

    private ID3D11Buffer* glyphBuffer;
    private ID3D11Buffer* glowBuffer;
    private int glyphCapacity;
    private int glowCapacity;

    public RainRenderer(GpuDevice gpu, GlyphAtlas atlas, RainSettings settings)
    {
        this.gpu = gpu;
        this.atlas = atlas;
        this.settings = settings;

        // `bases` holds each bin's representative color (also used for its glow).
        Rgb[] bases;
        Rgb[][] shades;
        var head = settings.Color.HeadColor();
        switch (settings.Color.Scheme())
        {
            case ColorScheme.Solid solid:
                coloring = Coloring.Single;
                bases = [solid.Color];
                shades = [Shades(solid.Color, head)];
                break;
            case ColorScheme.Rainbow rainbow:
                coloring = rainbow.Effect switch
                {
                    RainbowEffect.Cycle => Coloring.Cycle,
                    RainbowEffect.Breathing => Coloring.Breathing,
                    RainbowEffect.Starlight => Coloring.Starlight,
                    _ => Coloring.Wave,
                };
                var bins = coloring == Coloring.Wave ? RainbowBins : FineRainbowBins;
                bases = Enumerable.Range(0, bins).Select(i => Rgb.Hue((float)i / bins)).ToArray();
                shades = bases.Select(b => Shades(b, head)).ToArray();
                break;
            case ColorScheme.Families families:
                coloring = Coloring.Spectrum;
                var hues = Enumerable.Range(0, SpectrumBins).Select(i => (float)i / (SpectrumBins - 1)).ToArray();
                bases = hues.Select(h => families.Sample(h, 0.5f)).ToArray();
                shades = hues.Select(h => SpectrumShades(families, h, head)).ToArray();
                break;
            default:
                throw new InvalidOperationException();
        }
        colorBins = shades.Length;
        palette = shades.SelectMany(s => s).Select(c => c.ToRgba8()).ToArray();
        glowColors = bases.Select(b => b.ToRgba8()).ToArray();
    }

    /// Only whole cells fit, so no glyph is ever clipped at a screen edge; the
    /// leftover space is split evenly as margins (see `Draw`).
    public (int Columns, int Rows) GridSize(int width, int height) =>
        (Math.Max(1, width / atlas.CellWidth), Math.Max(1, height / atlas.CellHeight));

    public void Draw(RainSimulation simulation, RenderSurface target, double time)
    {
        var streams = 0;
        for (var c = 0; c < simulation.Columns; c++) streams += simulation.Streams(c).Length;
        // Every cell lit at most once, plus each gliding head's two crossfade copies.
        EnsureCapacity(ref glyphBuffer, ref glyphCapacity, simulation.Columns * simulation.Rows + 2 * streams);
        var glows = settings.Glow ? streams : 0;
        if (glows > 0) EnsureCapacity(ref glowBuffer, ref glowCapacity, glows);

        // Center the grid on whole pixels: column 0's left edge, row 0's top edge.
        var originX = (target.Width - simulation.Columns * atlas.CellWidth) / 2;
        var originY = (target.Height - simulation.Rows * atlas.CellHeight) / 2;

        var glyphCount = WriteGlyphs(simulation, time);
        if (glows > 0) glows = WriteGlows(simulation, time, originX, originY);
        WriteConstants(target, originX, originY);

        var context = gpu.Context;
        var view = target.View;
        context->OMSetRenderTargets(1, &view, null);
        var viewport = new D3D11_VIEWPORT { Width = target.Width, Height = target.Height, MaxDepth = 1 };
        context->RSSetViewports(1, &viewport);
        var black = stackalloc float[] { 0, 0, 0, 1 };
        context->ClearRenderTargetView(view, black);

        context->IASetPrimitiveTopology(D3D_PRIMITIVE_TOPOLOGY.D3D_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
        context->OMSetBlendState(gpu.PremultipliedBlend, (float*)null, 0xFFFFFFFF);
        var constants = gpu.FrameConstants;
        context->VSSetConstantBuffers(0, 1, &constants);
        context->PSSetConstantBuffers(0, 1, &constants);
        var sampler = gpu.PointSampler;
        context->PSSetSamplers(0, 1, &sampler);
        var atlasView = atlas.View;
        context->PSSetShaderResources(0, 1, &atlasView);

        // Halos go down first so no glyph is ever covered by one.
        if (glows > 0) DrawInstances(glowBuffer, gpu.GlowLayout, gpu.GlowVS, gpu.GlowPS, glows);
        if (glyphCount > 0) DrawInstances(glyphBuffer, gpu.GlyphLayout, gpu.GlyphVS, gpu.GlyphPS, glyphCount);
    }

    private void DrawInstances(ID3D11Buffer* buffer, ID3D11InputLayout* layout, ID3D11VertexShader* vs, ID3D11PixelShader* ps, int count)
    {
        var context = gpu.Context;
        uint stride = 12, offset = 0;
        context->IASetVertexBuffers(0, 1, &buffer, &stride, &offset);
        context->IASetInputLayout(layout);
        context->VSSetShader(vs, null, 0);
        context->PSSetShader(ps, null, 0);
        context->DrawInstanced(4, (uint)count, 0, 0);
    }

    // MARK: - Instances

    private int WriteGlyphs(RainSimulation simulation, double time)
    {
        var output = (GlyphInstance*)Map(glyphBuffer);
        var count = 0;
        var rows = simulation.Rows;

        for (var c = 0; c < simulation.Columns; c++)
        {
            foreach (ref readonly var stream in simulation.Streams(c))
            {
                var brightness = Brightness(stream, time);
                if (settings.GlidingMotion)
                {
                    // Characters stay in their cells; only the light moves. Trail
                    // brightness follows the fractional head, and the head itself
                    // crossfades from the cell it's leaving into the next one.
                    var head = stream.Head;
                    var headRow = (int)Math.Floor(head);
                    var progress = (float)(head - headRow);
                    var lowest = Math.Min(headRow, rows - 1);
                    var highest = Math.Max(0, headRow - stream.Length + 1);
                    if (headRow >= 0)
                    {
                        for (var row = highest; row <= lowest; row++)
                        {
                            var distance = head - row;
                            Emit(row, TrailLevel(distance, stream.Length), ColorBin(c, simulation.Columns, stream, (int)distance, time), brightness);
                        }
                    }
                    var headBin = ColorBin(c, simulation.Columns, stream, 0, time);
                    Emit(headRow, Levels, headBin, (1 - progress) * brightness);
                    Emit(headRow + 1, Levels, headBin, progress * brightness);
                }
                else
                {
                    var head = stream.LitHead;
                    var lowest = Math.Min(head, rows - 1);
                    var highest = Math.Max(0, head - stream.Length + 1);
                    if (head < 0) continue;
                    for (var row = highest; row <= lowest; row++)
                    {
                        var distance = head - row;
                        Emit(row, Level(distance, stream.Length), ColorBin(c, simulation.Columns, stream, distance, time), brightness);
                    }
                }
            }

            void Emit(int row, int level, int bin, float alpha)
            {
                if ((uint)row >= (uint)rows || alpha <= 0.01f) return;
                var color = palette[bin * (Levels + 1) + level];
                output[count++] = new GlyphInstance
                {
                    Cell = (uint)c | (uint)row << 16,
                    Glyph = atlas.Glyphs[simulation.Glyph(c, row)],
                    Color = alpha >= 1 ? color : Fade(color, alpha),
                };
            }
        }

        gpu.Context->Unmap((ID3D11Resource*)glyphBuffer, 0);
        return count;
    }

    private int WriteGlows(RainSimulation simulation, double time, int originX, int originY)
    {
        var output = (GlowInstance*)Map(glowBuffer);
        var count = 0;
        for (var c = 0; c < simulation.Columns; c++)
        {
            var centerX = originX + (c + 0.5f) * atlas.CellWidth;
            foreach (ref readonly var stream in simulation.Streams(c))
            {
                double headRow;
                if (settings.GlidingMotion)
                {
                    // The crossfading head's center of mass is exactly `Head`
                    // ((1 − p)·cell h + p·cell h+1), so the halo glides with it.
                    if (stream.Head <= -1 || stream.Head >= simulation.Rows) continue;
                    headRow = stream.Head;
                }
                else
                {
                    if ((uint)stream.LitHead >= (uint)simulation.Rows) continue;
                    headRow = stream.LitHead;
                }
                output[count++] = new GlowInstance
                {
                    X = centerX,
                    Y = originY + (float)(headRow + 0.5) * atlas.CellHeight,
                    Color = Fade(glowColors[ColorBin(c, simulation.Columns, stream, 0, time)], Brightness(stream, time)),
                };
            }
        }
        gpu.Context->Unmap((ID3D11Resource*)glowBuffer, 0);
        return count;
    }

    private void WriteConstants(RenderSurface target, int originX, int originY)
    {
        var constants = (FrameConstants*)Map(gpu.FrameConstants);
        *constants = new FrameConstants
        {
            ViewportScaleX = 2f / target.Width,
            ViewportScaleY = -2f / target.Height,
            GridOriginX = originX,
            GridOriginY = originY,
            CellWidth = atlas.CellWidth,
            CellHeight = atlas.CellHeight,
            TileU = (float)atlas.CellWidth / atlas.TextureWidth,
            TileV = (float)atlas.CellHeight / atlas.TextureHeight,
            GlowWidth = atlas.CellWidth * 1.6f,
            GlowHeight = atlas.CellHeight * 1.6f,
            AtlasColumns = (uint)atlas.Columns,
            CoverageGamma = CoverageGamma,
        };
        gpu.Context->Unmap((ID3D11Resource*)gpu.FrameConstants, 0);
    }

    private void* Map(ID3D11Buffer* buffer)
    {
        D3D11_MAPPED_SUBRESOURCE mapped;
        gpu.Context->Map((ID3D11Resource*)buffer, 0, D3D11_MAP.D3D11_MAP_WRITE_DISCARD, 0, &mapped);
        return mapped.pData;
    }

    /// Grows (never shrinks) a dynamic instance buffer to hold `needed` quads.
    private void EnsureCapacity(ref ID3D11Buffer* buffer, ref int capacity, int needed)
    {
        if (needed <= capacity) return;
        Com.Release(ref buffer);
        capacity = Math.Max(needed, capacity * 3 / 2);
        var desc = new D3D11_BUFFER_DESC
        {
            ByteWidth = (uint)(capacity * 12),
            Usage = D3D11_USAGE.D3D11_USAGE_DYNAMIC,
            BindFlags = D3D11_BIND_FLAG.D3D11_BIND_VERTEX_BUFFER,
            CPUAccessFlags = D3D11_CPU_ACCESS_FLAG.D3D11_CPU_ACCESS_WRITE,
        };
        fixed (ID3D11Buffer** pointer = &buffer) gpu.Device->CreateBuffer(&desc, null, pointer);
    }

    // MARK: - Colors

    /// Trail palette level for a (possibly fractional) distance behind the head.
    private static int TrailLevel(double distance, int length)
    {
        var brightness = 1 - distance / length;
        return Math.Clamp((int)Math.Ceiling(brightness * Levels) - 1, 0, Levels - 1);
    }

    /// Stepped mode: the head cell gets the head color, the rest the trail.
    private static int Level(int distance, int length) =>
        distance == 0 ? Levels : TrailLevel(distance, length);

    private int ColorBin(int column, int columns, in RainStream stream, int distance, double time)
    {
        switch (coloring)
        {
            case Coloring.Wave:
                return HueBin((double)column / columns + time * HueRate);
            case Coloring.Cycle:
                return HueBin(time * HueRate);
            case Coloring.Breathing:
                return HueBin(Math.Floor(time / BreathSeconds) * BreathHueStep);
            case Coloring.Starlight:
                return stream.Variant % colorBins;
            case Coloring.Spectrum:
                // Each stream sweeps the whole spectrum head → tail, starting at a
                // random point and direction and bouncing off the ends, so
                // neighboring streams show different slices of it.
                var start = (stream.Variant & 0xFF) / 255.0;
                var direction = (stream.Variant & 0x100) == 0 ? 1.0 : -1.0;
                var t = start + direction * distance / Math.Max(stream.Length - 1, 1);
                var wrapped = t - 2 * Math.Floor(t / 2);                   // 0..<2
                var position = wrapped <= 1 ? wrapped : 2 - wrapped;     // ping-pong 0...1
                return (int)Math.Round(position * (colorBins - 1));
            default:
                return 0;
        }
    }

    private int HueBin(double turns) => (int)((turns - Math.Floor(turns)) * colorBins) % colorBins;

    /// How brightly a stream shines, head and glow included; 1 but for the
    /// effects that pulse.
    private float Brightness(in RainStream stream, double time)
    {
        switch (coloring)
        {
            case Coloring.Breathing:
                // Dark exactly when the hue changes, so the change never shows.
                var breath = Math.Sin(Math.PI * time / BreathSeconds);
                return (float)(breath * breath);
            case Coloring.Starlight:
                // A twinkle every 2–4 s, never quite going out.
                var seconds = 2 + (stream.Variant >> 8) / 255.0 * 2;
                var phase = (stream.Variant & 0xFF) / 255.0;
                return (float)(0.6 + 0.4 * Math.Cos(2 * Math.PI * (time / seconds + phase)));
            default:
                return 1;
        }
    }

    /// Scales a premultiplied RGBA8 color (alpha included) by `alpha`.
    private static uint Fade(uint color, float alpha)
    {
        var a = (uint)(alpha * 256);
        return ((color & 0x00FF00FF) * a >> 8 & 0x00FF00FF) | ((color >> 8 & 0x00FF00FF) * a & 0xFF00FF00);
    }

    /// Trail shades for one point of a blended spectrum: light near the head,
    /// the family's dark shade toward the tail, plus a gentler brightness fade
    /// since the dark shades already carry most of the depth.
    private static Rgb[] SpectrumShades(ColorScheme.Families families, float hue, Rgb head) =>
    [
        .. Enumerable.Range(0, Levels).Select(level =>
        {
            var t = (level + 1f) / Levels;
            return families.Sample(hue, 1 - t).Scaled(0.35f + 0.65f * t);
        }),
        head,
    ];

    /// Trail shades from dim to bright, followed by the head color.
    private static Rgb[] Shades(Rgb color, Rgb head) =>
    [
        .. Enumerable.Range(0, Levels).Select(level =>
        {
            var t = (level + 1f) / Levels;
            var rgb = color.Scaled(0.15f + 0.85f * t);
            return t > 0.85f ? rgb.Mixed(Rgb.White, 0.2f) : rgb;   // hot zone just behind the head
        }),
        head,
    ];

    public void Dispose()
    {
        Com.Release(ref glyphBuffer);
        Com.Release(ref glowBuffer);
    }
}
