using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D11;
using Windows.Win32.Graphics.DirectWrite;
using Windows.Win32.Graphics.Dxgi.Common;

namespace CascadeRain.Rendering;

/// Resolves a glyph style's characters to font glyphs and rasterizes each
/// distinct glyph once, with DirectWrite, into a cell-sized tile of one GPU
/// texture. Every frame then just samples tiles.
///
/// Characters the bundled font lacks (e.g. katakana) come from one of Windows'
/// own. Mirrored characters reuse their normal tile; the shader samples it
/// right to left.
internal sealed unsafe class GlyphAtlas : IDisposable
{
    /// Cell size in pixels; also the tile size.
    public readonly int CellWidth;
    public readonly int CellHeight;
    /// Tiles per atlas row.
    public readonly int Columns;
    public readonly int TextureWidth;
    public readonly int TextureHeight;
    /// One per glyph index the simulation stores: atlas tile | 0x8000 when mirrored.
    public readonly uint[] Glyphs;
    public ID3D11ShaderResourceView* View;

    public int GlyphCount => Glyphs.Length;

    /// Horizontal pitch between columns, in glyph widths. A terminal would leave a
    /// blank column between streams; 1.5 keeps that airy look
    /// without wasting as much space.
    private const float ColumnPitch = 1.5f;

    /// Tried in order for characters the bundled font lacks. MS Gothic's
    /// half-width katakana were drawn for terminals, so they come first.
    private static readonly string[] FallbackFamilies = ["MS Gothic", "Yu Gothic", "Segoe UI", "Segoe UI Historic", "Segoe UI Symbol"];

    private readonly record struct Entry(int Face, ushort Glyph, float Advance, bool Mirrored);

    public GlyphAtlas(GpuDevice gpu, RainSettings settings, float scale)
    {
        var size = MathF.Max(settings.FontSize * scale, 3);
        IDWriteFontSet* set;
        gpu.DWrite->GetSystemFontSet(&set);
        var fontSet = set;   // local functions can't capture address-taken locals
        var primary = gpu.Font;
        var faces = new List<nint> { (nint)primary };   // IDWriteFontFace3*; [0] belongs to `gpu`
        try
        {
            var fallbacks = new int?[FallbackFamilies.Length];   // index into `faces`, or -1 if missing
            int Fallback(int i)
            {
                if (fallbacks[i] is { } known) return known;
                var face = BoldFace(fontSet, FallbackFamilies[i]);
                if (face is null) return (fallbacks[i] = -1).Value;
                faces.Add((nint)face);
                return (fallbacks[i] = faces.Count - 1).Value;
            }

            // Fallback glyphs much wider than the primary font's would widen
            // every column (the widest glyph sets the pitch), so they're skipped.
            var maxFallbackAdvance = (Lookup(primary, '0') is { } zero ? Advance(primary, zero, size) : size * 0.6f) * 1.25f;

            Entry? Resolve(char character, bool mirrored)
            {
                if (Lookup(primary, character) is { } glyph) return new(0, glyph, Advance(primary, glyph, size), mirrored);
                for (var i = 0; i < FallbackFamilies.Length; i++)
                {
                    var index = Fallback(i);
                    if (index < 0) continue;
                    var face = (IDWriteFontFace3*)faces[index];
                    if (Lookup(face, character) is not { } fallbackGlyph) continue;
                    var advance = Advance(face, fallbackGlyph, size);
                    if (advance <= maxFallbackAdvance) return new(index, fallbackGlyph, advance, mirrored);
                }
                return null;   // nothing can draw it well; better to leave it out
            }

            var entries = new List<Entry>();
            foreach (var c in settings.GlyphStyle.Characters()) if (Resolve(c, false) is { } entry) entries.Add(entry);
            foreach (var c in settings.GlyphStyle.MirroredCharacters()) if (Resolve(c, true) is { } entry) entries.Add(entry);
            if (entries.Count == 0) entries.Add(Resolve('0', false) ?? new(0, 0, size * 0.6f, false));

            float ascent = 0, descent = 0;
            foreach (var index in entries.Select(e => e.Face).Append(0).Distinct())
            {
                DWRITE_FONT_METRICS metrics;
                ((IDWriteFontFace3*)faces[index])->GetMetrics(&metrics);
                var unit = size / metrics.designUnitsPerEm;
                ascent = MathF.Max(ascent, metrics.ascent * unit);
                descent = MathF.Max(descent, metrics.descent * unit);
            }
            CellWidth = (int)MathF.Ceiling(entries.Max(e => e.Advance) * ColumnPitch);
            CellHeight = (int)MathF.Ceiling(ascent + descent);

            // One tile per distinct glyph, so mirrored copies share their original's.
            var tiles = new Dictionary<(int, ushort), int>();
            Glyphs = new uint[entries.Count];
            for (var i = 0; i < entries.Count; i++)
            {
                var key = (entries[i].Face, entries[i].Glyph);
                if (!tiles.TryGetValue(key, out var tile)) tiles[key] = tile = tiles.Count;
                Glyphs[i] = (uint)tile | (entries[i].Mirrored ? 0x8000u : 0);
            }

            // Roughly square, which keeps both dimensions far below the limit.
            Columns = Math.Clamp((int)MathF.Ceiling(MathF.Sqrt(tiles.Count * (float)CellHeight / CellWidth)), 1, tiles.Count);
            TextureWidth = Columns * CellWidth;
            TextureHeight = (tiles.Count + Columns - 1) / Columns * CellHeight;

            var pixels = new byte[TextureWidth * TextureHeight];
            var baseline = CellHeight - descent;
            foreach (var ((face, glyph), tile) in tiles)
            {
                var entry = entries.First(e => e.Face == face && e.Glyph == glyph);
                Rasterize((IDWriteFactory3*)gpu.DWrite, (IDWriteFontFace3*)faces[face], glyph, size, entry.Advance, baseline, tile, pixels);
            }
            View = CreateTexture(gpu, pixels);
        }
        finally
        {
            foreach (var face in faces.Skip(1))
            {
                var pointer = (IDWriteFontFace3*)face;
                Com.Release(ref pointer);
            }
            Com.Release(ref set);
        }
    }

    /// Draws one glyph centered horizontally in its tile, on the shared baseline.
    private void Rasterize(IDWriteFactory3* dwrite, IDWriteFontFace3* face, ushort glyph, float size,
                           float advance, float baseline, int tile, byte[] pixels)
    {
        var run = new DWRITE_GLYPH_RUN
        {
            fontFace = (IDWriteFontFace*)face,
            fontEmSize = size,
            glyphCount = 1,
            glyphIndices = &glyph,
            glyphAdvances = &advance,
        };
        IDWriteGlyphRunAnalysis* analysis = null;
        try
        {
            dwrite->CreateGlyphRunAnalysis(&run, null,
                DWRITE_RENDERING_MODE1.DWRITE_RENDERING_MODE1_NATURAL_SYMMETRIC,
                DWRITE_MEASURING_MODE.DWRITE_MEASURING_MODE_NATURAL,
                DWRITE_GRID_FIT_MODE.DWRITE_GRID_FIT_MODE_DEFAULT,
                DWRITE_TEXT_ANTIALIAS_MODE.DWRITE_TEXT_ANTIALIAS_MODE_GRAYSCALE,
                (CellWidth - advance) / 2, baseline, &analysis);
            RECT bounds;
            analysis->GetAlphaTextureBounds(DWRITE_TEXTURE_TYPE.DWRITE_TEXTURE_ALIASED_1x1, &bounds);
            int width = bounds.right - bounds.left, height = bounds.bottom - bounds.top;
            if (width <= 0 || height <= 0) return;   // blank glyph

            var coverage = new byte[width * height];
            fixed (byte* alpha = coverage)
            {
                analysis->CreateAlphaTexture(DWRITE_TEXTURE_TYPE.DWRITE_TEXTURE_ALIASED_1x1, &bounds, alpha, (uint)coverage.Length);
            }
            int tileX = tile % Columns * CellWidth, tileY = tile / Columns * CellHeight;
            for (var y = Math.Max(bounds.top, 0); y < Math.Min(bounds.bottom, CellHeight); y++)
            {
                for (var x = Math.Max(bounds.left, 0); x < Math.Min(bounds.right, CellWidth); x++)
                {
                    pixels[(tileY + y) * TextureWidth + tileX + x] = coverage[(y - bounds.top) * width + x - bounds.left];
                }
            }
        }
        finally
        {
            Com.Release(ref analysis);
        }
    }

    private ID3D11ShaderResourceView* CreateTexture(GpuDevice gpu, byte[] pixels)
    {
        var desc = new D3D11_TEXTURE2D_DESC
        {
            Width = (uint)TextureWidth,
            Height = (uint)TextureHeight,
            MipLevels = 1,
            ArraySize = 1,
            Format = DXGI_FORMAT.DXGI_FORMAT_R8_UNORM,
            SampleDesc = new DXGI_SAMPLE_DESC { Count = 1 },
            Usage = D3D11_USAGE.D3D11_USAGE_IMMUTABLE,
            BindFlags = D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE,
        };
        ID3D11Texture2D* texture = null;
        ID3D11ShaderResourceView* view;
        try
        {
            fixed (byte* data = pixels)
            {
                var initial = new D3D11_SUBRESOURCE_DATA { pSysMem = data, SysMemPitch = (uint)TextureWidth };
                gpu.Device->CreateTexture2D(&desc, &initial, &texture);
            }
            gpu.Device->CreateShaderResourceView((ID3D11Resource*)texture, null, &view);
        }
        finally
        {
            Com.Release(ref texture);   // the view keeps it alive
        }
        return view;
    }

    /// The face of `family` closest to bold, or null when it isn't installed.
    private static IDWriteFontFace3* BoldFace(IDWriteFontSet* set, string family)
    {
        IDWriteFontSet* matches = null;
        IDWriteFontFaceReference* reference = null;
        IDWriteFontFace3* face = null;
        try
        {
            fixed (char* name = family)
            {
                set->GetMatchingFonts(name, DWRITE_FONT_WEIGHT.DWRITE_FONT_WEIGHT_BOLD, DWRITE_FONT_STRETCH.DWRITE_FONT_STRETCH_NORMAL,
                    DWRITE_FONT_STYLE.DWRITE_FONT_STYLE_NORMAL, &matches);
            }
            if (matches->GetFontCount() == 0) return null;
            matches->GetFontFaceReference(0, &reference);
            reference->CreateFontFace(&face);
            return face;
        }
        catch (COMException)
        {
            return null;   // unreadable font file
        }
        finally
        {
            Com.Release(ref reference);
            Com.Release(ref matches);
        }
    }

    private static ushort? Lookup(IDWriteFontFace3* face, char character)
    {
        uint codePoint = character;
        ushort glyph;
        face->GetGlyphIndices(&codePoint, 1, &glyph);
        return glyph == 0 ? null : glyph;
    }

    private static float Advance(IDWriteFontFace3* face, ushort glyph, float size)
    {
        DWRITE_GLYPH_METRICS metrics;
        face->GetDesignGlyphMetrics(&glyph, 1, &metrics, false);
        DWRITE_FONT_METRICS fontMetrics;
        face->GetMetrics(&fontMetrics);
        return metrics.advanceWidth * size / fontMetrics.designUnitsPerEm;
    }

    public void Dispose() => Com.Release(ref View);
}
