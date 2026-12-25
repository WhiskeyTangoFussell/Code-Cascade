// Every lit cell and every glow halo is one instanced quad. Compiled at build
// time (see CascadeRain.csproj) for shader model 4.0, i.e. any D3D 10+ GPU.

cbuffer Frame : register(b0)
{
    float2 viewportScale;   // 2/width, -2/height: pixels → clip space
    float2 gridOrigin;      // top-left of cell (0, 0), in pixels
    float2 cellSize;        // pixels; also the atlas tile size
    float2 tileUV;          // one atlas tile, in texture coordinates
    float2 glowSize;        // halo quad, in pixels
    uint atlasColumns;      // tiles per atlas row
    float coverageGamma;    // thickens light-on-dark antialiasing
};

Texture2D<float> atlas : register(t0);
SamplerState pointSampler : register(s0);

float4 ToClip(float2 pixel)
{
    return float4(pixel * viewportScale + float2(-1, 1), 0, 1);
}

// --- Glyphs ----------------------------------------------------------------

struct GlyphInstance
{
    uint vertex : SV_VertexID;
    uint cell : CELL;       // column | row << 16
    uint glyph : GLYPH;     // atlas tile | 0x8000 when mirrored
    float4 color : COLOR;   // premultiplied
};

struct GlyphPixel
{
    float4 position : SV_Position;
    float2 uv : TEXCOORD;
    float4 color : COLOR;
};

GlyphPixel GlyphVS(GlyphInstance input)
{
    float2 corner = float2(input.vertex & 1, input.vertex >> 1);
    float2 cell = float2(input.cell & 0xFFFF, input.cell >> 16);
    uint tile = input.glyph & 0x7FFF;
    float2 tileOrigin = float2(tile % atlasColumns, tile / atlasColumns) * tileUV;
    // Mirrored glyphs sample their tile right to left; tiles are centered, so
    // the flipped glyph stays centered in its cell.
    float u = (input.glyph & 0x8000) ? 1 - corner.x : corner.x;

    GlyphPixel output;
    output.position = ToClip(gridOrigin + (cell + corner) * cellSize);
    output.uv = tileOrigin + float2(u, corner.y) * tileUV;
    output.color = input.color;
    return output;
}

float4 GlyphPS(GlyphPixel input) : SV_Target
{
    return input.color * pow(abs(atlas.Sample(pointSampler, input.uv)), coverageGamma);
}

// --- Glow ------------------------------------------------------------------

struct GlowInstance
{
    uint vertex : SV_VertexID;
    float2 center : CENTER;   // pixels
    float4 color : COLOR;     // straight (not premultiplied)
};

struct GlowPixel
{
    float4 position : SV_Position;
    float2 offset : TEXCOORD;   // -1...1 across the halo
    float4 color : COLOR;
};

GlowPixel GlowVS(GlowInstance input)
{
    float2 corner = float2(input.vertex & 1, input.vertex >> 1);
    GlowPixel output;
    output.position = ToClip(input.center + (corner - 0.5) * glowSize);
    output.offset = corner * 2 - 1;
    output.color = input.color;
    return output;
}

// A soft radial halo computed per pixel: 55% at the center, 18% at 45% of the
// radius, fading to nothing at the edge.
float4 GlowPS(GlowPixel input) : SV_Target
{
    float r = length(input.offset);
    float alpha = r < 0.45 ? lerp(0.55, 0.18, r / 0.45) : lerp(0.18, 0, saturate((r - 0.45) / 0.55));
    return float4(input.color.rgb * alpha, alpha);
}
