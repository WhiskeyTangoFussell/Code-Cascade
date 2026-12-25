using CascadeRain.Rendering;

namespace CascadeRain;

/// Owns a glyph atlas, renderer and simulation for one surface and keeps them
/// consistent as the settings, display scale or surface size change. Every
/// host (screen saver window, Settings preview, snapshot) drives the effect
/// through this one type.
public sealed class RainScene : IDisposable
{
    public RainSettings Settings { get; private set; }

    private GpuDevice gpu;
    private float scale;
    private readonly ulong? seed;
    private GlyphAtlas atlas;
    private RainRenderer renderer;
    private RainSimulation? simulation;
    private double elapsed;

    /// - scale: pixels per DIP times any shrink factor for small previews.
    /// - seed: fixed seed for reproducible output; null for a random one.
    public RainScene(GpuDevice gpu, RainSettings settings, float scale, ulong? seed = null)
    {
        this.gpu = gpu;
        this.scale = scale;
        this.seed = seed;
        Settings = settings;
        atlas = new GlyphAtlas(gpu, settings, scale);
        renderer = new RainRenderer(gpu, atlas, settings);
    }

    public void Apply(RainSettings newSettings)
    {
        if (newSettings == Settings) return;
        // Everything else, a change of power source included, applies to the
        // rain already on screen.
        var needsNewAtlas = newSettings.FontSize != Settings.FontSize
            || newSettings.GlyphStyle != Settings.GlyphStyle;
        Settings = newSettings;
        if (needsNewAtlas) ReplaceAtlas();
        ReplaceRenderer();
        if (needsNewAtlas)
        {
            simulation = null;
        }
        else if (simulation is not null)
        {
            simulation.Settings = newSettings;
        }
    }

    /// For DPI changes. The grid is rebuilt on the next draw if it no longer fits.
    public void SetScale(float newScale)
    {
        if (newScale == scale) return;
        scale = newScale;
        ReplaceAtlas();
        ReplaceRenderer();
    }

    /// Moves to a new device after the old one was lost, keeping the rain as it is.
    public void Recreate(GpuDevice newGpu)
    {
        gpu = newGpu;
        ReplaceAtlas();
        ReplaceRenderer();
    }

    public void Advance(double dt)
    {
        elapsed += dt;
        simulation?.Step(dt);
    }

    public void Draw(RenderSurface target) =>
        renderer.Draw(Simulation(target.Width, target.Height), target, elapsed);

    /// Returns the simulation for a surface size, rebuilding (and prewarming)
    /// it when the grid changed.
    public RainSimulation Simulation(int width, int height)
    {
        var (columns, rows) = renderer.GridSize(width, height);
        if (simulation is not null && simulation.Columns == columns && simulation.Rows == rows
            && simulation.GlyphCount == atlas.GlyphCount)
        {
            return simulation;
        }
        simulation = new RainSimulation(columns, rows, atlas.GlyphCount, Settings, seed ?? (ulong)Random.Shared.NextInt64());
        simulation.Prewarm();
        return simulation;
    }

    private void ReplaceAtlas()
    {
        var old = atlas;
        atlas = new GlyphAtlas(gpu, Settings, scale);
        old.Dispose();
    }

    private void ReplaceRenderer()
    {
        renderer.Dispose();
        renderer = new RainRenderer(gpu, atlas, Settings);
    }

    public void Dispose()
    {
        renderer.Dispose();
        atlas.Dispose();
    }
}
