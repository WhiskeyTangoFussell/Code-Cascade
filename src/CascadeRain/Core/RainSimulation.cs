using System.Runtime.InteropServices;

namespace CascadeRain;

/// One falling stream of glyphs within a column.
///
/// `Head` is the fractional row of the leading glyph and grows downward.
/// The characters always stay in the grid; the stream only decides which
/// cells are lit. Stepped mode lights whole rows `LitHead - Length + 1 ... LitHead`;
/// gliding mode uses the fractional `Head` so the light moves continuously.
public struct RainStream
{
    public double Head;
    public int Length;
    /// The lowest row that has received a fresh glyph. Stepped mode writes the
    /// row the head enters; gliding mode writes one row ahead so the cell the
    /// head is fading into already shows its new character.
    public int LitHead;
    /// Multiplier on the base fall speed.
    public double Speed;
    /// Random per-stream value hosts can use for variety (e.g. color choice).
    public ushort Variant;

    public readonly double Tail => Head - Length;
}

/// The terminal-style grid simulation: a glyph per cell, plus streams that
/// fall through the columns and decide which cells are lit.
///
/// It has no knowledge of fonts or drawing; glyphs are plain indices into
/// whatever glyph table the renderer owns. Steady-state steps allocate nothing.
public sealed class RainSimulation
{
    /// Fixed step for prewarming and snapshots. Live hosts step at their frame
    /// rate instead; motion is time-based, so the step only affects smoothness,
    /// not speed.
    public const double FixedStep = 1.0 / 30;

    public int Columns { get; }
    public int Rows { get; }
    public int GlyphCount { get; }
    public RainSettings Settings { get; set; }

    private readonly ushort[] cells;
    /// Each column's streams, oldest (lowest) first.
    private readonly List<RainStream>[] lanes;
    private readonly double[] cooldowns;
    private SplitMix64 rng;

    public RainSimulation(int columns, int rows, int glyphCount, RainSettings settings, ulong seed)
    {
        Columns = Math.Max(columns, 1);
        Rows = Math.Max(rows, 1);
        GlyphCount = Math.Max(glyphCount, 1);
        Settings = settings;
        rng = new SplitMix64(seed);

        cells = new ushort[Columns * Rows];
        for (var i = 0; i < cells.Length; i++) cells[i] = RandomGlyph();
        // Stagger the first wave so the columns don't all start at once.
        var stagger = Math.Max(settings.MeanSpawnInterval, 1.5);
        lanes = new List<RainStream>[Columns];
        cooldowns = new double[Columns];
        for (var c = 0; c < Columns; c++)
        {
            lanes[c] = new List<RainStream>(4);
            cooldowns[c] = rng.NextDouble() * stagger;
        }
    }

    public int Glyph(int column, int row) => cells[row * Columns + column];

    public ReadOnlySpan<RainStream> Streams(int column) => CollectionsMarshal.AsSpan(lanes[column]);

    /// Advances the simulation by `dt` seconds.
    public void Step(double dt)
    {
        var distance = Settings.RowsPerSecond * dt;
        for (var c = 0; c < Columns; c++) Advance(c, distance, dt);
        Mutate(dt);
    }

    /// Fast-forwards until the rain reaches a steady state, so hosts start
    /// with a full screen instead of an empty one filling from the top.
    /// Long enough for the first (staggered) wave's slowest possible stream to
    /// fall all the way through, tail included.
    public void Prewarm()
    {
        var stagger = Math.Max(Settings.MeanSpawnInterval, 1.5);
        var longestTrail = Rows * Settings.MeanTrailFraction * Settings.LengthFactorRange.Max;
        var seconds = Math.Min(stagger + (Rows + longestTrail) / Settings.RowsPerSecond, 120);
        for (var i = 0; i < (int)(seconds / FixedStep); i++) Step(FixedStep);
    }

    private void Advance(int c, double distance, double dt)
    {
        var lane = lanes[c];
        var gliding = Settings.GlidingMotion;
        foreach (ref var stream in CollectionsMarshal.AsSpan(lane))
        {
            stream.Head += distance * stream.Speed;
            var reached = (int)Math.Floor(stream.Head) + (gliding ? 1 : 0);
            for (var row = stream.LitHead + 1; row <= reached && row < Rows; row++)
            {
                cells[row * Columns + c] = RandomGlyph();
            }
            stream.LitHead = Math.Max(stream.LitHead, reached);
        }
        // Streams never overlap, so the oldest is always the lowest and leaves first.
        while (lane.Count > 0 && lane[0].Tail >= Rows) lane.RemoveAt(0);

        var topIsClear = lane.Count == 0 || lane[^1].Tail >= 1;
        if (!topIsClear) return;
        cooldowns[c] -= dt;
        if (cooldowns[c] > 0) return;

        var range = Settings.SpeedFactorRange;
        var speed = range.Min + rng.NextDouble() * (range.Max - range.Min);
        if (lane.Count > 0) speed = Math.Min(speed, MaxFollowSpeed(lane[^1]));
        lane.Add(new RainStream
        {
            // Gliding heads start one row up so the first cell fades in.
            Head = gliding ? -1 : 0,
            Length = RandomLength(),
            LitHead = -1,
            Speed = speed,
            Variant = (ushort)rng.Next(),
        });
        cooldowns[c] = RandomExponential(Settings.MeanSpawnInterval);
    }

    /// The fastest a new stream can go without reaching the tail of `ahead`
    /// before that tail leaves the screen. Faster followers are fine as long as
    /// the gap can't close in time. Assumes the new head starts at row 0;
    /// gliding heads start at −1, which only adds margin.
    private double MaxFollowSpeed(in RainStream ahead)
    {
        var remaining = Rows - ahead.Tail;     // rows until the tail exits
        if (remaining <= 0) return double.PositiveInfinity;
        var gap = ahead.Tail - 1;              // rows between new head and that tail
        return ahead.Speed * (1 + gap / remaining);
    }

    private void Mutate(double dt)
    {
        var expected = cells.Length * Settings.MutationsPerCellPerSecond * dt;
        var count = (int)expected;
        if (rng.NextDouble() < expected - count) count++;
        for (var i = 0; i < count; i++) cells[rng.NextInt(cells.Length)] = RandomGlyph();
    }

    private ushort RandomGlyph() => (ushort)rng.NextInt(GlyphCount);

    private int RandomLength()
    {
        var mean = Rows * Settings.MeanTrailFraction;
        var range = Settings.LengthFactorRange;
        return Math.Max(3, (int)(mean * (range.Min + rng.NextDouble() * (range.Max - range.Min))));
    }

    private double RandomExponential(double mean) => -mean * Math.Log(1 - rng.NextDouble());
}

/// Small, fast, seedable generator so snapshots are reproducible.
public struct SplitMix64(ulong seed)
{
    private ulong state = seed;

    public ulong Next()
    {
        state += 0x9E37_79B9_7F4A_7C15;
        var z = state;
        z = (z ^ (z >> 30)) * 0xBF58_476D_1CE4_E5B9;
        z = (z ^ (z >> 27)) * 0x94D0_49BB_1331_11EB;
        return z ^ (z >> 31);
    }

    /// Uniform in [0, 1).
    public double NextDouble() => (Next() >> 11) * (1.0 / (1UL << 53));

    /// Uniform in [0, n), via Lemire's multiply-shift.
    public int NextInt(int n) => (int)(((Next() >> 32) * (ulong)n) >> 32);
}
