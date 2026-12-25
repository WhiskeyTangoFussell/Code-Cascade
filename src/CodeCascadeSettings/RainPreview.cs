using System.Diagnostics;
using System.Runtime.InteropServices;
using CascadeRain;
using CascadeRain.Rendering;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace CodeCascade.SettingsApp;

/// Runs the real renderer inside a SwapChainPanel, at the panel's native
/// resolution, with glyphs at 75% so the small preview shows more rain.
internal sealed unsafe class RainPreview : IDisposable
{
    private const float FontScale = 0.75f;
    private const int PowerCheckSeconds = 2;

    private readonly SwapChainPanel panel;
    private readonly GpuDevice gpu = new();
    private readonly RainScene scene;
    private readonly SwapChainSurface surface;
    private long lastFrame = Stopwatch.GetTimestamp();
    private long lastPowerCheck = Stopwatch.GetTimestamp();

    public RainPreview(SwapChainPanel panel, RainSettings settings)
    {
        this.panel = panel;
        surface = SwapChainSurface.ForComposition(gpu, PixelWidth, PixelHeight);
        surface.SetInverseScale(panel.CompositionScaleX, panel.CompositionScaleY);
        AttachSwapChain();
        scene = new RainScene(gpu, settings with { OnBattery = PowerSource.OnBattery }, panel.CompositionScaleX * FontScale);

        panel.SizeChanged += OnResized;
        panel.CompositionScaleChanged += OnScaleChanged;
        // Rendering fires once per display refresh; frames are skipped to
        // run at the saver's frame rate.
        CompositionTarget.Rendering += OnRendering;
    }

    public void Apply(RainSettings settings) => scene.Apply(settings with { OnBattery = PowerSource.OnBattery });

    private int PixelWidth => (int)Math.Ceiling(panel.ActualWidth * panel.CompositionScaleX);
    private int PixelHeight => (int)Math.Ceiling(panel.ActualHeight * panel.CompositionScaleY);

    private void OnRendering(object? sender, object e)
    {
        var now = Stopwatch.GetTimestamp();
        var elapsed = (double)(now - lastFrame) / Stopwatch.Frequency;
        // A little slack so 60 fps on a 60 Hz display never drops a frame to jitter.
        if (elapsed < scene.Settings.FrameInterval * 0.9) return;
        lastFrame = now;
        if (now - lastPowerCheck >= PowerCheckSeconds * Stopwatch.Frequency)
        {
            lastPowerCheck = now;
            Apply(scene.Settings);
        }
        scene.Advance(Math.Min(elapsed, 0.1));
        scene.Draw(surface);
        surface.Present();
    }

    private void OnResized(object sender, Microsoft.UI.Xaml.SizeChangedEventArgs e) =>
        surface.Resize(PixelWidth, PixelHeight);

    private void OnScaleChanged(SwapChainPanel sender, object args)
    {
        surface.Resize(PixelWidth, PixelHeight);
        surface.SetInverseScale(panel.CompositionScaleX, panel.CompositionScaleY);
        scene.SetScale(panel.CompositionScaleX * FontScale);
    }

    /// Hands the swap chain to the panel through ISwapChainPanelNative,
    /// which has no projection in C#.
    private void AttachSwapChain()
    {
        var iid = new Guid("63AAD0B8-7C24-40FF-85A8-640D944CC325");
        var unknown = ((WinRT.IWinRTObject)panel).NativeObject.ThisPtr;
        Marshal.QueryInterface(unknown, in iid, out var native).ThrowIfFailed();
        try
        {
            // vtable slot 3, after IUnknown: SetSwapChain(IDXGISwapChain*)
            var setSwapChain = (delegate* unmanaged[Stdcall]<nint, nint, int>)(*(void***)native)[3];
            setSwapChain(native, surface.NativeSwapChain).ThrowIfFailed();
        }
        finally
        {
            Marshal.Release(native);
        }
    }

    public void Dispose()
    {
        CompositionTarget.Rendering -= OnRendering;
        panel.SizeChanged -= OnResized;
        panel.CompositionScaleChanged -= OnScaleChanged;
        scene.Dispose();
        surface.Dispose();
        gpu.Dispose();
    }
}

file static class HResultExtensions
{
    public static void ThrowIfFailed(this int hr) => Marshal.ThrowExceptionForHR(hr);
}
