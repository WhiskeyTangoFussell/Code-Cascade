namespace CascadeRain;

/// A plain RGB triple in the 0...1 range (sRGB).
public readonly record struct Rgb(float R, float G, float B)
{
    public static readonly Rgb White = new(1, 1, 1);

    public static Rgb Hex(uint hex) =>
        new(((hex >> 16) & 0xFF) / 255f, ((hex >> 8) & 0xFF) / 255f, (hex & 0xFF) / 255f);

    public Rgb Mixed(Rgb other, float t) => new(R + (other.R - R) * t, G + (other.G - G) * t, B + (other.B - B) * t);

    public Rgb Scaled(float k) => new(R * k, G * k, B * k);

    /// Packed for DXGI_FORMAT_R8G8B8A8_UNORM, premultiplied by `alpha`.
    public uint ToRgba8(float alpha = 1)
    {
        static uint Byte(float v) => (uint)MathF.Round(Math.Clamp(v, 0, 1) * 255);
        return Byte(R * alpha) | Byte(G * alpha) << 8 | Byte(B * alpha) << 16 | Byte(alpha) << 24;
    }

    /// Fully saturated color for a hue in 0...1.
    public static Rgb Hue(float h)
    {
        var h6 = (h - MathF.Floor(h)) * 6;
        var x = 1 - MathF.Abs(h6 % 2 - 1);
        return (int)h6 switch
        {
            0 => new(1, x, 0),
            1 => new(x, 1, 0),
            2 => new(0, 1, x),
            3 => new(0, x, 1),
            4 => new(x, 0, 1),
            _ => new(1, 0, x),
        };
    }
}

/// How a palette entry assigns colors to streams.
public abstract record ColorScheme
{
    /// Every stream uses the same color.
    public sealed record Solid(Rgb Color) : ColorScheme;
    /// The full spectrum of hues, animated like a keyboard's lighting.
    public sealed record Rainbow(RainbowEffect Effect) : ColorScheme;
    /// Hue families, each ordered light → medium → dark. Every stream blends
    /// across all of them.
    public sealed record Families(Rgb[][] Colors) : ColorScheme
    {
        /// Bilinear sample of the family grid: `hue` 0...1 runs from the first
        /// family to the last, `shade` 0...1 runs from light to dark within one.
        public Rgb Sample(float hue, float shade)
        {
            static Rgb Lerp(ReadOnlySpan<Rgb> colors, float t)
            {
                if (colors.Length == 1) return colors[0];
                var position = Math.Clamp(t, 0, 1) * (colors.Length - 1);
                var i = Math.Min((int)position, colors.Length - 2);
                return colors[i].Mixed(colors[i + 1], position - i);
            }
            Span<Rgb> shades = stackalloc Rgb[Colors.Length];
            for (var i = 0; i < Colors.Length; i++) shades[i] = Lerp(Colors[i], shade);
            return Lerp(shades, hue);
        }
    }
}

public enum RainbowEffect
{
    /// The spectrum spans the columns and drifts across them.
    Wave,
    /// The whole screen is one hue, moving through the spectrum.
    Cycle,
    /// The whole screen fades out and back in, with a new hue each time.
    Breathing,
    /// Each stream has a hue of its own and twinkles on its own rhythm.
    Starlight,
}

/// The rain color palette, in menu order: monitors, editor themes, spectrums,
/// dark. Raw values are persisted, so don't rename cases.
public enum RainTheme
{
    Phosphor, Amber,
    Catppuccin, Dracula, Everforest, Gruvbox, Monokai, Nord, RosePine, Synthwave, TokyoNight,
    SpectrumLight, SpectrumVivid, SpectrumWave, SpectrumCycle, SpectrumBreathing, SpectrumStarlight,
    Redline, Midnight, Blackout,
}

public static class RainThemes
{
    /// The persisted name: the case name in camelCase.
    public static string RawValue(this RainTheme color) => RawValues.Of(color);

    public static RainTheme? Parse(string? raw) => RawValues.Parse<RainTheme>(raw);

    public static string DisplayName(this RainTheme color) => color switch
    {
        RainTheme.RosePine => "Rosé Pine",
        RainTheme.SpectrumLight => "Spectrum (Light)",
        RainTheme.SpectrumVivid => "Spectrum (Vivid)",
        RainTheme.SpectrumWave => "Spectrum (Wave)",
        RainTheme.SpectrumCycle => "Spectrum (Cycle)",
        RainTheme.SpectrumBreathing => "Spectrum (Breathing)",
        RainTheme.SpectrumStarlight => "Spectrum (Starlight)",
        RainTheme.TokyoNight => "Tokyo Night",
        _ => color.ToString(),
    };

    /// Color of the leading glyph. Midnight and Blackout dim it so the heads
    /// don't stand out from their barely visible trails.
    public static Rgb HeadColor(this RainTheme color) => color switch
    {
        RainTheme.Midnight => Rgb.Hex(0x4A4A5E),
        RainTheme.Blackout => Rgb.Hex(0x404040),
        _ => Rgb.White,
    };

    public static ColorScheme Scheme(this RainTheme color) => color switch
    {
        RainTheme.Amber => new ColorScheme.Solid(Rgb.Hex(0xFF8A00)),
        RainTheme.TokyoNight => new ColorScheme.Families(TokyoNightNeon),
        RainTheme.Dracula => Accents(0xFF79C6, 0xBD93F9, 0x8BE9FD, 0x50FA7B),               // pink, purple, cyan, green
        RainTheme.Catppuccin => Accents(0xFAB387, 0xF5C2E7, 0xCBA6F7, 0x89B4FA, 0x94E2D5),  // Mocha: peach, pink, mauve, blue, teal
        RainTheme.Gruvbox => new ColorScheme.Families(GruvboxColors),
        RainTheme.Nord => Accents(0x8FBCBB, 0x88C0D0, 0x81A1C1, 0x5E81AC, 0xB48EAD),        // the four frosts, aurora purple
        RainTheme.Synthwave => Accents(0xFEDE5D, 0xF97E72, 0xFF7EDB, 0x36F9F6),           // yellow, coral, pink, cyan
        RainTheme.RosePine => Accents(0xF6C177, 0xEB6F92, 0xEBBCBA, 0xC4A7E7, 0x9CCFD8, 0x31748F),  // gold, love, rose, iris, foam, pine
        RainTheme.Monokai => Accents(0xFD971F, 0xF92672, 0xAE81FF, 0x66D9EF, 0xA6E22E),     // orange, pink, purple, cyan, green
        RainTheme.Everforest => Accents(0xE67E80, 0xDBBC7F, 0xA7C080, 0x83C092, 0x7FBBB3),  // coral, sand, green, aqua, blue
        RainTheme.SpectrumLight => new ColorScheme.Families(PastelRainbow),
        RainTheme.SpectrumVivid => new ColorScheme.Families(VividRainbow),
        RainTheme.Redline => new ColorScheme.Families(RedlineColors),
        RainTheme.Midnight => new ColorScheme.Families(MidnightColors),
        RainTheme.Blackout => new ColorScheme.Families(BlackoutColors),
        RainTheme.SpectrumWave => new ColorScheme.Rainbow(RainbowEffect.Wave),
        RainTheme.SpectrumCycle => new ColorScheme.Rainbow(RainbowEffect.Cycle),
        RainTheme.SpectrumBreathing => new ColorScheme.Rainbow(RainbowEffect.Breathing),
        RainTheme.SpectrumStarlight => new ColorScheme.Rainbow(RainbowEffect.Starlight),
        _ => new ColorScheme.Solid(new(0.00f, 1.00f, 0.25f)),
    };

    /// A theme from an editor theme's accent colors, in the order streams blend
    /// through them: a light tint of each, the accent itself, then a deeper shade.
    private static ColorScheme.Families Accents(params uint[] accents) => new(accents.Select(hex =>
    {
        var accent = Rgb.Hex(hex);
        return new[] { accent.Mixed(Rgb.White, 0.3f), accent, accent.Scaled(0.65f) };
    }).ToArray());

    /// Gruvbox defines its own light/medium/dark (bright, neutral and faded).
    private static readonly Rgb[][] GruvboxColors =
    [
        [Rgb.Hex(0xFB4934), Rgb.Hex(0xCC241D), Rgb.Hex(0x9D0006)],   // red
        [Rgb.Hex(0xFE8019), Rgb.Hex(0xD65D0E), Rgb.Hex(0xAF3A03)],   // orange
        [Rgb.Hex(0xFABD2F), Rgb.Hex(0xD79921), Rgb.Hex(0xB57614)],   // yellow
        [Rgb.Hex(0xB8BB26), Rgb.Hex(0x98971A), Rgb.Hex(0x79740E)],   // green
        [Rgb.Hex(0x8EC07C), Rgb.Hex(0x689D6A), Rgb.Hex(0x427B58)],   // aqua
    ];

    /// Hues of both Spectrum themes: red → orange → yellow → green →
    /// cyan → blue → violet → magenta.
    private static readonly int[] SpectrumDegrees = [0, 30, 55, 120, 185, 220, 270, 315];

    /// The full rainbow softened toward pastel by mixing in white. Each family
    /// is light/medium/dark like the Tokyo Night set.
    private static readonly Rgb[][] PastelRainbow = SpectrumDegrees.Select(degrees =>
    {
        var hue = Rgb.Hue(degrees / 360f);
        return new[] { hue.Mixed(Rgb.White, 0.6f), hue.Mixed(Rgb.White, 0.4f), hue.Mixed(Rgb.White, 0.25f).Scaled(0.75f) };
    }).ToArray();

    /// The same hues at full saturation: a light tint, the pure hue, then a deeper shade.
    private static readonly Rgb[][] VividRainbow = SpectrumDegrees.Select(degrees =>
    {
        var hue = Rgb.Hue(degrees / 360f);
        return new[] { hue.Mixed(Rgb.White, 0.2f), hue, hue.Scaled(0.7f) };
    }).ToArray();

    /// Neon pink, purple and blue in light/medium/dark shades, built around
    /// the Tokyo Night editor theme's accent colors (#f7768e, #bb9af7, #7aa2f7).
    private static readonly Rgb[][] TokyoNightNeon =
    [
        [Rgb.Hex(0xFF9ED8), Rgb.Hex(0xFF4FAE), Rgb.Hex(0xC2187A)],   // pink
        [Rgb.Hex(0xCDA8FF), Rgb.Hex(0xA25CFF), Rgb.Hex(0x6C2BD9)],   // purple
        [Rgb.Hex(0x8CD5FF), Rgb.Hex(0x4D8DFF), Rgb.Hex(0x2A52D6)],   // blue
    ];

    /// Pink-red and a deeper red, with
    /// mid greys and whites, each light/medium/dark.
    private static readonly Rgb[][] RedlineColors =
    [
        [Rgb.Hex(0xFFA8B6), Rgb.Hex(0xFF7088), Rgb.Hex(0xE04862)],   // pink-red
        [Rgb.Hex(0xD8262E), Rgb.Hex(0xAA1520), Rgb.Hex(0x7A0C14)],   // dark red
        [Rgb.Hex(0xC8C8C8), Rgb.Hex(0xA6A6A6), Rgb.Hex(0x868686)],   // grey
        [Rgb.Hex(0xFFFFFF), Rgb.Hex(0xF0F0F0), Rgb.Hex(0xDCDCDC)],   // white
    ];

    /// Barely visible dark grey, navy, indigo and violet, each light/medium/dark.
    private static readonly Rgb[][] MidnightColors =
    [
        [Rgb.Hex(0x3A3A3A), Rgb.Hex(0x2C2C2C), Rgb.Hex(0x1F1F1F)],   // grey
        [Rgb.Hex(0x1C2A4A), Rgb.Hex(0x142038), Rgb.Hex(0x0D1628)],   // blue
        [Rgb.Hex(0x22205A), Rgb.Hex(0x191744), Rgb.Hex(0x100F2E)],   // indigo
        [Rgb.Hex(0x2E1C4A), Rgb.Hex(0x221438), Rgb.Hex(0x170D28)],   // violet
    ];

    /// Near-black and dark grey, each light/medium/dark, all just above the
    /// black background.
    private static readonly Rgb[][] BlackoutColors =
    [
        [Rgb.Hex(0x1A1A1A), Rgb.Hex(0x141414), Rgb.Hex(0x0E0E0E)],   // black
        [Rgb.Hex(0x262626), Rgb.Hex(0x1F1F1F), Rgb.Hex(0x181818)],   // charcoal
        [Rgb.Hex(0x333333), Rgb.Hex(0x2A2A2A), Rgb.Hex(0x212121)],   // dark grey
    ];
}

/// Persisted enum names are the case names in camelCase (`tokyoNight`,
/// `phosphor`).
internal static class RawValues
{
    public static string Of<T>(T value) where T : struct, Enum
    {
        var name = value.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    public static T? Parse<T>(string? raw) where T : struct, Enum =>
        Enum.TryParse<T>(raw, ignoreCase: true, out var value) && Enum.IsDefined(value) ? value : null;
}
