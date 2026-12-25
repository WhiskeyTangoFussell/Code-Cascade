using System.Runtime.InteropServices;
using CascadeRain;
using CascadeRain.Rendering;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Graphics;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace CodeCascade.SettingsApp;

/// Edits a working copy of the settings with a live preview of every change;
/// only OK saves them.
public sealed partial class MainWindow : Window
{
    private RainSettings settings = RainSettings.Load();
    private RainPreview? preview;
    /// Each pushes `settings` into one control; run in on-screen order.
    private readonly List<Action> populate = [];
    private bool populating;

    public MainWindow(nint owner)
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        PlaceWindow(owner);

        BuildRows();
        Populate();
        PreviewPanel.Loaded += (_, _) => preview = new RainPreview(PreviewPanel, settings);
        Closed += (_, _) => preview?.Dispose();
    }

    // MARK: - Layout

    private void BuildRows()
    {
        AddChoice("Theme", Enum.GetValues<RainTheme>(), Swatch, s => s.Color, (s, v) => s.Color = v);
        AddChoice("Characters", Enum.GetValues<GlyphStyle>(), style => Text(style.DisplayName()),
            s => s.GlyphStyle, (s, v) => s.GlyphStyle = v);
        AddSteps("Size", RainSettings.FontSizes, i => $"{i + 1}", s => s.FontSize, (s, v) => s.FontSize = v);
        AddSteps("Speed", RainSettings.Speeds, i => $"{i + 1}", s => s.Speed, (s, v) => s.Speed = v);
        AddSteps("Density", RainSettings.Densities, i => $"{i + 1}", s => s.Density, (s, v) => s.Density = v);
        var variances = Enum.GetValues<Variance>();
        AddSteps("Variance", variances, i => variances[i].ToString(), s => s.Variance, (s, v) => s.Variance = v);
    }

    private void AddRow(string label, FrameworkElement control)
    {
        var row = Rows.RowDefinitions.Count;
        Rows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var text = new TextBlock
        {
            Text = label,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetLabeledBy(control, text);
        Grid.SetRow(text, row);
        Grid.SetRow(control, row);
        Grid.SetColumn(control, 1);
        Rows.Children.Add(text);
        Rows.Children.Add(control);
    }

    /// A slider with one stop per value and the chosen one's name alongside.
    private void AddSteps<T>(string label, T[] values, Func<int, string> name,
                             Func<RainSettings, T> get, Action<RainSettings, T> set)
    {
        var slider = new Slider
        {
            Maximum = values.Length - 1,
            StepFrequency = 1,
            TickFrequency = 1,
            TickPlacement = TickPlacement.Outside,
            SnapsTo = SliderSnapsTo.StepValues,
            IsThumbToolTipEnabled = false,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(slider, label);
        var readout = new TextBlock { Width = 60, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        slider.ValueChanged += (_, e) =>
        {
            var step = (int)Math.Round(e.NewValue);
            readout.Text = name(step);
            Update(s => set(s, values[step]));
        };
        populate.Add(() =>
        {
            var step = Math.Max(0, Array.IndexOf(values, get(settings)));
            slider.Value = step;
            readout.Text = name(step);
        });

        var row = new Grid { ColumnSpacing = 8 };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(readout, 1);
        row.Children.Add(slider);
        row.Children.Add(readout);
        AddRow(label, row);
    }

    private void AddChoice<T>(string label, IReadOnlyList<T> values, Func<T, UIElement> content,
                              Func<RainSettings, T> get, Action<RainSettings, T> set)
    {
        var box = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var value in values) box.Items.Add(new ComboBoxItem { Content = content(value) });
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex >= 0) Update(s => set(s, values[box.SelectedIndex]));
        };
        populate.Add(() => box.SelectedIndex = Math.Max(0, values.ToList().IndexOf(get(settings))));
        AddRow(label, box);
    }

    private static TextBlock Text(string text) => new() { Text = text };

    /// The color's name beside a small gradient of the colors it uses.
    private static UIElement Swatch(RainTheme color)
    {
        Rgb[] stops = color.Scheme() switch
        {
            ColorScheme.Solid solid => [solid.Color, solid.Color],
            ColorScheme.Families families => [.. families.Colors.Select(f => f[1])],
            _ => [.. Enumerable.Range(0, 7).Select(i => Rgb.Hue(i / 6f))],
        };
        var gradient = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 0) };
        for (var i = 0; i < stops.Length; i++)
        {
            var c = stops[i];
            gradient.GradientStops.Add(new GradientStop
            {
                Color = ColorHelper.FromArgb(255, (byte)(c.R * 255), (byte)(c.G * 255), (byte)(c.B * 255)),
                Offset = (double)i / (stops.Length - 1),
            });
        }
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        panel.Children.Add(new Rectangle
        {
            Width = 20, Height = 12, RadiusX = 3, RadiusY = 3, Fill = gradient,
            Stroke = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"], StrokeThickness = 1,
            VerticalAlignment = VerticalAlignment.Center,
        });
        panel.Children.Add(Text(color.DisplayName()));
        return panel;
    }

    // MARK: - Actions

    private void Update(Action<RainSettings> change)
    {
        if (populating) return;
        var next = settings with { };   // a fresh copy, so the preview sees a change
        change(next);
        settings = next;
        preview?.Apply(settings);
    }

    private void Populate()
    {
        populating = true;
        foreach (var action in populate) action();
        populating = false;
        preview?.Apply(settings);
    }

    private void RestoreDefaults(object sender, RoutedEventArgs e)
    {
        settings = new RainSettings();
        Populate();
    }

    private void Save(object sender, RoutedEventArgs e)
    {
        settings.Save();
        Close();
    }

    private void Cancel(object sender, RoutedEventArgs e) => Close();

    // MARK: - Window placement

    /// A fixed-size dialog, owned by and centered over the Screen Saver
    /// Settings dialog when Windows opened us from there.
    private void PlaceWindow(nint owner)
    {
        var hwnd = (HWND)WinRT.Interop.WindowNative.GetWindowHandle(this);
        var scale = PInvoke.GetDpiForWindow(hwnd) / 96.0;
        var size = new SizeInt32((int)(520 * scale), (int)(600 * scale));
        AppWindow.Resize(size);
        // A new presenter rather than casting AppWindow.Presenter, which Native
        // AOT projects as the base class, so the cast fails.
        var presenter = OverlappedPresenter.Create();
        presenter.IsResizable = false;
        presenter.IsMaximizable = false;
        presenter.IsMinimizable = false;
        AppWindow.SetPresenter(presenter);

        RectInt32 area;
        if (owner != 0 && PInvoke.GetWindowRect((HWND)owner, out var ownerRect))
        {
            SetWindowLongPtr(hwnd, GWLP_HWNDPARENT, owner);
            area = new RectInt32(ownerRect.left, ownerRect.top, ownerRect.right - ownerRect.left, ownerRect.bottom - ownerRect.top);
        }
        else
        {
            area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        }
        AppWindow.Move(new PointInt32(area.X + (area.Width - size.Width) / 2, Math.Max(area.Y, area.Y + (area.Height - size.Height) / 2)));
    }

    private const int GWLP_HWNDPARENT = -8;

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static partial nint SetWindowLongPtr(nint hwnd, int index, nint value);
}
