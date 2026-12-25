using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CascadeRain;
using CascadeRain.Rendering;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.System.Threading;
using Windows.Win32.UI.WindowsAndMessaging;

namespace CodeCascade;

/// Hosts the rain in native windows: one per monitor for the real screen
/// saver, a child of the Screen Saver Settings thumbnail, or a plain window
/// for development. A high-resolution waitable timer paces the frames, and
/// between frames the thread sleeps in MsgWaitForMultipleObjectsEx.
internal static unsafe class Saver
{
    private enum Mode { FullScreen, Preview, Windowed }

    private sealed class View(RainScene scene, SwapChainSurface surface, float fontScale)
    {
        public readonly RainScene Scene = scene;
        public SwapChainSurface Surface = surface;
        /// Extra shrink on top of the display scale (the tiny thumbnail).
        public readonly float FontScale = fontScale;
    }

    private const string ClassName = "CodeCascade";
    /// Mouse travel, in pixels, that dismisses the saver; smaller jitter is ignored.
    private const int MouseTolerance = 10;
    private const int PowerCheckSeconds = 2;

    private static readonly Dictionary<HWND, View> views = [];
    private static readonly List<RECT> monitors = [];
    private static GpuDevice gpu = null!;
    private static RainSettings settings = null!;
    private static Mode mode;
    private static System.Drawing.Point startCursor;
    private static HWND previewParent;

    public static void RunFullScreen(RainSettings saved)
    {
        Start(saved, Mode.FullScreen);
        PInvoke.GetCursorPos(out startCursor);
        // Each monitor gets its own window, sized and scaled for that display.
        // A borderless window covering a whole monitor gets independent flip,
        // the same presentation path as exclusive full screen.
        PInvoke.EnumDisplayMonitors(HDC.Null, (RECT*)null, &CollectMonitor, 0);
        foreach (var rect in monitors)
        {
            Open(WINDOW_EX_STYLE.WS_EX_TOPMOST, WINDOW_STYLE.WS_POPUP | WINDOW_STYLE.WS_VISIBLE, rect, HWND.Null, 1);
        }
        PInvoke.SetForegroundWindow(views.Keys.First());
        PInvoke.ShowCursor(false);
        Loop();
    }

    public static void RunPreview(RainSettings saved, nint parent)
    {
        Start(saved, Mode.Preview);
        previewParent = (HWND)parent;
        PInvoke.GetClientRect(previewParent, out var rect);
        // The thumbnail is tiny; shrink glyphs so it looks like a miniature of the real thing.
        var fontScale = Math.Max((float)rect.right / PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXSCREEN), 0.25f);
        Open(0, WINDOW_STYLE.WS_CHILD | WINDOW_STYLE.WS_VISIBLE, rect, previewParent, fontScale);
        Loop();
    }

    public static void RunWindowed(RainSettings saved)
    {
        Start(saved, Mode.Windowed);
        var rect = new RECT { left = PInvoke.CW_USEDEFAULT, top = PInvoke.CW_USEDEFAULT, right = 0, bottom = 0 };
        var hwnd = Open(0, WINDOW_STYLE.WS_OVERLAPPEDWINDOW, rect, HWND.Null, 1);
        var scale = PInvoke.GetDpiForWindow(hwnd) / 96f;
        PInvoke.SetWindowPos(hwnd, HWND.Null, 0, 0, (int)(1280 * scale), (int)(800 * scale),
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER);
        ShowThemeName(hwnd);
        PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_SHOW);
        Loop();
    }

    private static void Start(RainSettings saved, Mode newMode)
    {
        settings = saved with { OnBattery = PowerSource.OnBattery };
        mode = newMode;
        gpu = new GpuDevice();
        fixed (char* name = ClassName)
        {
            var windowClass = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &WindowProc,
                hInstance = PInvoke.GetModuleHandle((PCWSTR)null),
                hCursor = PInvoke.LoadCursor(HINSTANCE.Null, PInvoke.IDC_ARROW),
                // Black until the first frame, so the screen never flashes white.
                hbrBackground = (HBRUSH)PInvoke.GetStockObject(GET_STOCK_OBJECT_FLAGS.BLACK_BRUSH).Value,
                lpszClassName = name,
            };
            PInvoke.RegisterClassEx(windowClass);
        }
    }

    private static HWND Open(WINDOW_EX_STYLE exStyle, WINDOW_STYLE style, RECT rect, HWND parent, float fontScale)
    {
        var hwnd = PInvoke.CreateWindowEx(exStyle, ClassName, "Code Cascade", style,
            rect.left, rect.top, rect.right - rect.left, rect.bottom - rect.top, parent, HMENU.Null, HINSTANCE.Null, null);
        if (hwnd.IsNull) throw new System.ComponentModel.Win32Exception();
        PInvoke.GetClientRect(hwnd, out var client);
        var scene = new RainScene(gpu, settings, PInvoke.GetDpiForWindow(hwnd) / 96f * fontScale);
        views[hwnd] = new View(scene, SwapChainSurface.ForWindow(gpu, hwnd, client.right, client.bottom), fontScale);
        return hwnd;
    }

    // MARK: - Frame loop

    private static void Loop()
    {
        // High resolution timers (Windows 10 1803+) fire within ~0.5 ms
        // instead of the default 15.6 ms scheduler tick.
        var access = (uint)SYNCHRONIZATION_ACCESS_RIGHTS.TIMER_ALL_ACCESS;
        var timer = PInvoke.CreateWaitableTimerEx(null, (PCWSTR)null, PInvoke.CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, access);
        if (timer.IsNull) timer = PInvoke.CreateWaitableTimerEx(null, (PCWSTR)null, 0, access);

        var last = Stopwatch.GetTimestamp();
        var next = last;
        var nextPowerCheck = last + PowerCheckSeconds * Stopwatch.Frequency;
        Schedule(timer, 0);
        while (views.Count > 0)
        {
            var woke = PInvoke.MsgWaitForMultipleObjectsEx(1, &timer, PInvoke.INFINITE,
                QUEUE_STATUS_FLAGS.QS_ALLINPUT, MSG_WAIT_FOR_MULTIPLE_OBJECTS_EX_FLAGS.MWMO_INPUTAVAILABLE);
            MSG message;
            while (PInvoke.PeekMessage(&message, HWND.Null, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_REMOVE))
            {
                PInvoke.TranslateMessage(&message);
                PInvoke.DispatchMessage(&message);
            }
            if (woke != WAIT_EVENT.WAIT_OBJECT_0 || views.Count == 0) continue;

            if (mode == Mode.Preview && !PInvoke.IsWindow(previewParent))
            {
                break;   // the Settings dialog closed or switched savers
            }
            var now = Stopwatch.GetTimestamp();
            // Clamp so a stall (sleep, display wake) doesn't teleport the rain.
            var dt = Math.Min((double)(now - last) / Stopwatch.Frequency, 0.1);
            last = now;
            if (now >= nextPowerCheck)
            {
                nextPowerCheck = now + PowerCheckSeconds * Stopwatch.Frequency;
                FollowPowerSource();
            }
            Frame(dt);

            // Absolute schedule, so timer jitter never accumulates into drift;
            // after a long stall it restarts from now instead of catching up.
            var interval = Stopwatch.Frequency / settings.FrameRate;
            next += interval;
            now = Stopwatch.GetTimestamp();
            if (next <= now) next = now + interval;
            Schedule(timer, next - now);
        }
        PInvoke.CloseHandle(timer);
        foreach (var view in views.Values) Dispose(view);
        gpu.Dispose();
    }

    /// Frame rate, gliding and glow change with the power source while running.
    private static void FollowPowerSource()
    {
        var onBattery = PowerSource.OnBattery;
        if (onBattery == settings.OnBattery) return;
        settings = settings with { OnBattery = onBattery };
        foreach (var view in views.Values) view.Scene.Apply(settings);
    }

    /// Development window only: steps through the themes in menu order.
    private static void StepTheme(HWND hwnd, int by)
    {
        var themes = Enum.GetValues<RainTheme>();
        var next = themes[(Array.IndexOf(themes, settings.Color) + by + themes.Length) % themes.Length];
        settings = settings with { Color = next };
        foreach (var view in views.Values) view.Scene.Apply(settings);
        ShowThemeName(hwnd);
    }

    private static void ShowThemeName(HWND hwnd) =>
        PInvoke.SetWindowText(hwnd, $"{settings.Color.DisplayName()}  (Left/Right: change theme, Esc: close)");

    private static void Schedule(HANDLE timer, long stopwatchTicks)
    {
        // Negative due times are relative, in 100 ns units.
        var due = -Math.Max(stopwatchTicks * 10_000_000 / Stopwatch.Frequency, 1);
        PInvoke.SetWaitableTimer(timer, &due, 0, null, null, false);
    }

    private static void Frame(double dt)
    {
        foreach (var view in views.Values)
        {
            view.Scene.Advance(dt);
            view.Scene.Draw(view.Surface);
        }
        var lost = false;
        foreach (var view in views.Values) lost |= !view.Surface.Present();
        if (lost) RecreateDevice();
    }

    /// After a driver update, TDR or adapter change: rebuild every GPU object
    /// on a new device, keeping each window's rain where it was.
    private static void RecreateDevice()
    {
        var old = gpu;
        gpu = new GpuDevice();
        foreach (var (hwnd, view) in views)
        {
            view.Surface.Dispose();
            view.Scene.Recreate(gpu);
            PInvoke.GetClientRect(hwnd, out var client);
            view.Surface = SwapChainSurface.ForWindow(gpu, hwnd, client.right, client.bottom);
        }
        old.Dispose();
    }

    // MARK: - Window messages

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT WindowProc(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam)
    {
        var fullScreen = mode == Mode.FullScreen;
        switch (message)
        {
            case PInvoke.WM_SIZE when views.TryGetValue(hwnd, out var view):
                view.Surface.Resize((int)(lParam.Value & 0xFFFF), (int)((lParam.Value >> 16) & 0xFFFF));
                return default;

            case PInvoke.WM_DPICHANGED when views.TryGetValue(hwnd, out var view):
                view.Scene.SetScale((wParam.Value >> 16) / 96f * view.FontScale);
                var suggested = (RECT*)lParam.Value;
                PInvoke.SetWindowPos(hwnd, HWND.Null, suggested->left, suggested->top,
                    suggested->right - suggested->left, suggested->bottom - suggested->top,
                    SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
                return default;

            case PInvoke.WM_DESTROY:
                if (views.Remove(hwnd, out var closed)) Dispose(closed);
                if (views.Count == 0) PInvoke.PostQuitMessage(0);
                return default;

            case PInvoke.WM_KEYDOWN when mode == Mode.Windowed && wParam.Value == 0x1B:   // Esc
                PInvoke.DestroyWindow(hwnd);
                return default;

            case PInvoke.WM_KEYDOWN when mode == Mode.Windowed && (wParam.Value is 0x25 or 0x27):   // Left, Right
                StepTheme(hwnd, wParam.Value == 0x25 ? -1 : 1);
                return default;

            case PInvoke.WM_SETCURSOR when fullScreen:
                PInvoke.SetCursor(HCURSOR.Null);
                return (LRESULT)1;

            // Don't let Windows start another saver on top of this one.
            case PInvoke.WM_SYSCOMMAND when fullScreen && (wParam.Value & 0xFFF0) == PInvoke.SC_SCREENSAVE:
                return default;

            case PInvoke.WM_MOUSEMOVE when fullScreen:
                PInvoke.GetCursorPos(out var cursor);
                if (Math.Abs(cursor.X - startCursor.X) + Math.Abs(cursor.Y - startCursor.Y) > MouseTolerance) Quit();
                return default;

            case PInvoke.WM_ACTIVATEAPP when fullScreen && wParam.Value == 0:
            case PInvoke.WM_KEYDOWN or PInvoke.WM_SYSKEYDOWN or PInvoke.WM_LBUTTONDOWN or PInvoke.WM_RBUTTONDOWN
                or PInvoke.WM_MBUTTONDOWN or PInvoke.WM_XBUTTONDOWN or PInvoke.WM_MOUSEWHEEL when fullScreen:
                Quit();
                return default;
        }
        return PInvoke.DefWindowProc(hwnd, message, wParam, lParam);
    }

    private static void Quit()
    {
        foreach (var hwnd in views.Keys.ToArray()) PInvoke.DestroyWindow(hwnd);
    }

    private static void Dispose(View view)
    {
        view.Surface.Dispose();
        view.Scene.Dispose();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static BOOL CollectMonitor(HMONITOR monitor, HDC dc, RECT* rect, LPARAM data)
    {
        monitors.Add(*rect);
        return true;
    }
}
