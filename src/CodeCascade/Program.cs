// Code-Cascade.scr. Windows runs a screen saver with one of:
//
//   /s           full screen on every monitor
//   /p <hwnd>    live thumbnail inside the Screen Saver Settings dialog
//   /c[:hwnd]    the Settings window (also what no arguments means)
//
// Setup runs it with:
//
//   /activate    make this the current user's screen saver
//
// Development extras:
//
//   /w [--color <name>]   resizable window; Esc closes
//   --snapshot <out.png> [width] [height] [color] [glyphStyle] [seconds] [scale] [battery]
//                         headless render to PNG, printing the steady-state frame time

using System.Diagnostics;
using CascadeRain;
using CodeCascade;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

var mode = args.Length > 0 ? args[0].TrimStart('/', '-').ToLowerInvariant() : "c";
// Windows passes the handle either as "/p 1234" or "/p:1234".
nint HandleArgument() =>
    nint.TryParse(mode.Length > 2 ? mode[2..] : args.ElementAtOrDefault(1), out var handle) ? handle : 0;

switch (mode)
{
    case "snapshot":
        return Snapshot.Run(args[1..]);
    case ['s', ..]:
        Saver.RunFullScreen(RainSettings.Load());
        return 0;
    case ['p', ..]:
        var parent = HandleArgument();
        if (parent != 0) Saver.RunPreview(RainSettings.Load(), parent);
        return 0;
    case "activate":
        return Activation.Run();
    case ['w', ..]:
        var settings = RainSettings.Load();
        var color = args.SkipWhile(a => a != "--color").ElementAtOrDefault(1);
        if (color is not null) settings.Color = RainThemes.Parse(color) ?? settings.Color;
        Saver.RunWindowed(settings);
        return 0;
    default:
        return OpenSettings(HandleArgument());
}

// The Settings window is a separate WinUI app, so the saver itself never loads
// any UI framework. It's installed next to this file, or in Program Files when
// this file is in System32 (installed for everyone). Waiting for it means Windows
// restarts its thumbnail only after the new settings are saved.
static int OpenSettings(nint owner)
{
    var folder = AppContext.BaseDirectory;
    if (string.Equals(Path.TrimEndingDirectorySeparator(folder), Environment.SystemDirectory, StringComparison.OrdinalIgnoreCase))
        folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Code-Cascade");
    var path = Path.Combine(folder, "Settings", "CodeCascadeSettings.exe");
    if (!File.Exists(path))
    {
        PInvoke.MessageBox((HWND)owner, $"Code Cascade Settings is missing:\n{path}\n\nReinstall the screen saver to restore it.",
            "Code Cascade", MESSAGEBOX_STYLE.MB_ICONERROR);
        return 1;
    }
    using var process = Process.Start(new ProcessStartInfo(path, owner != 0 ? $"/c:{owner}" : "/c"));
    process?.WaitForExit();
    return 0;
}
