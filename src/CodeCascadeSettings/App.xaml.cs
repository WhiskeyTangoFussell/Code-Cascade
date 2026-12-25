using Microsoft.UI.Xaml;

namespace CodeCascade.SettingsApp;

public partial class App : Application
{
    private Window? window;

    public App() => InitializeComponent();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // Code-Cascade.scr passes "/c:<hwnd>" when Windows' Screen Saver Settings
        // dialog opened us, so the window can belong to that dialog.
        var owner = Environment.GetCommandLineArgs()
            .Select(a => a.TrimStart('/', '-'))
            .Where(a => a.StartsWith("c:", StringComparison.OrdinalIgnoreCase))
            .Select(a => nint.TryParse(a[2..], out var hwnd) ? hwnd : 0)
            .FirstOrDefault();
        window = new MainWindow(owner);
        window.Activate();
    }
}
