using System.Globalization;
using Microsoft.Win32;

namespace CascadeRain;

/// How much streams differ from each other. Names are persisted, so don't rename cases.
public enum Variance { Low, Medium, High }

/// The user's six options, the choices each one offers, and the mapping to the
/// physical quantities the simulation and renderer use.
public sealed record RainSettings
{
    public RainTheme Color { get; set; } = RainTheme.Phosphor;
    public GlyphStyle GlyphStyle { get; set; } = GlyphStyle.Alphanumeric;
    public int FontSize { get; set; } = 16;            // DIPs, one of `FontSizes`
    public int Speed { get; set; } = 4;                // one of `Speeds`
    public int Density { get; set; } = 4;              // one of `Densities`
    public Variance Variance { get; set; } = Variance.Medium;

    /// Not an option and never saved: hosts set it from `PowerSource`.
    public bool OnBattery { get; set; }

    /// The steps Settings offers, slowest/smallest/sparsest first. It labels
    /// them 1, 2, 3, …; other saved values round to the nearest one.
    public static readonly int[] FontSizes = [12, 14, 16, 18, 20];
    public static readonly int[] Speeds = [1, 2, 3, 4];
    public static readonly int[] Densities = [2, 3, 4, 5];

    public readonly record struct Range(double Min, double Max);

    // MARK: Set by the power source

    /// Plugged in, 60 fps with gliding heads and a glow around them. On battery,
    /// to save power, 30 fps with heads that step a whole row at a time and no glow.
    public int FrameRate => OnBattery ? 30 : 60;
    public bool GlidingMotion => !OnBattery;
    public bool Glow => !OnBattery;

    /// Seconds between frames. Motion is time-based, so this only affects
    /// smoothness (and CPU/GPU use), not speed.
    public double FrameInterval => 1.0 / FrameRate;

    // MARK: Derived simulation values

    /// How many rows per second a stream's head travels at speed factor 1,
    /// on an exponential 1–10 scale: 1 → 3, 4 ≈ 7, 10 → 40.
    public double RowsPerSecond => 3 * Math.Pow(40.0 / 3, (Speed - 1) / 9.0);

    /// Mean seconds a column waits before launching its next stream.
    /// The wait only starts once the previous stream has cleared the top row,
    /// so this sets the size of the dark gaps between streams.
    /// Exponential 1–10 scale: density 1 ≈ 8 s, density 10 ≈ 0.15 s.
    public double MeanSpawnInterval => 8 * Math.Pow(0.15 / 8, (Density - 1) / 9.0);

    /// Mean trail length as a fraction of the screen height: 21%, 28% or 35%.
    public double MeanTrailFraction => 0.08 + (ByVariance(3, 4, 5) - 1) / 9 * 0.6;

    /// Range a stream's length multiplier is drawn from: ±0, 100 or 200%.
    /// The low end stays above zero so there are never empty streams.
    public Range LengthFactorRange
    {
        get
        {
            var v = ByVariance(0, 1, 2);
            return new(Math.Max(1 - v, 0.15), 1 + v);
        }
    }

    /// Range a stream's speed multiplier is drawn from: up to +0, 300 or 600%.
    /// The base speed is the floor, so variance only ever adds speed.
    public Range SpeedFactorRange => new(1, 1 + ByVariance(0, 3, 6));

    /// How often per second any single cell swaps to a new glyph.
    public double MutationsPerCellPerSecond => ByVariance(3, 5, 7) * 0.05;

    private double ByVariance(double low, double medium, double high) => Variance switch
    {
        Variance.Low => low,
        Variance.High => high,
        _ => medium,
    };

    // MARK: Persistence

    /// Never rename the values.
    private const string KeyPath = @"Software\WhiskeyTangoFussell\Code-Cascade";

    /// Reads settings, falling back to defaults for missing or invalid values.
    public static RainSettings Load(string keyPath = KeyPath)
    {
        var settings = new RainSettings();
        using var key = Registry.CurrentUser.OpenSubKey(keyPath);
        if (key is null) return settings;

        int Step(string name, int fallback, int[] steps) =>
            key.GetValue(name) is string s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
                && double.IsFinite(v)
                ? steps.MinBy(step => Math.Abs(step - v)) : fallback;

        settings.Color = RainThemes.Parse(key.GetValue("color") as string) ?? settings.Color;
        settings.GlyphStyle = GlyphStyles.Parse(key.GetValue("glyphStyle") as string) ?? settings.GlyphStyle;
        settings.FontSize = Step("fontSize", settings.FontSize, FontSizes);
        settings.Speed = Step("speed", settings.Speed, Speeds);
        settings.Density = Step("density", settings.Density, Densities);
        settings.Variance = RawValues.Parse<Variance>(key.GetValue("variance") as string) ?? settings.Variance;
        return settings;
    }

    public void Save(string keyPath = KeyPath)
    {
        using var key = Registry.CurrentUser.CreateSubKey(keyPath);
        void Number(string name, int value) => key.SetValue(name, value.ToString(CultureInfo.InvariantCulture));

        key.SetValue("color", Color.RawValue());
        key.SetValue("glyphStyle", GlyphStyle.RawValue());
        Number("fontSize", FontSize);
        Number("speed", Speed);
        Number("density", Density);
        key.SetValue("variance", RawValues.Of(Variance));
    }
}
