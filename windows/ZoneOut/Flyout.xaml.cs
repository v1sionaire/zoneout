using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace ZoneOut;

/// <summary>The panel above the tray icon, in the style of Windows quick settings.</summary>
public partial class Flyout : Window
{
    private readonly Action _openSettings;
    private long _hiddenAt;

    public Flyout(HeadsetView headset, Action openSettings)
    {
        InitializeComponent();
        DataContext = headset;
        _openSettings = openSettings;

        SourceInitialized += (_, _) => RoundCorners();
        // Grows and shrinks upwards, staying above the taskbar.
        SizeChanged += (_, _) => Place();
        Deactivated += (_, _) => Dismiss();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Dismiss(); };
    }

    public void Toggle()
    {
        // Clicking the tray icon takes focus from the flyout, which has just hidden it.
        if (IsVisible || Environment.TickCount64 - _hiddenAt < 300) Dismiss();
        else Open();
    }

    public void Open()
    {
        Show();
        Place();
        Activate();
        if (!SystemParameters.ClientAreaAnimation) return;
        var slide = new TranslateTransform();
        Root.RenderTransform = slide;
        slide.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(24, 0, TimeSpan.FromMilliseconds(180)) { EasingFunction = new CubicEase() });
    }

    private void Dismiss()
    {
        if (!IsVisible) return;
        _hiddenAt = Environment.TickCount64;
        Hide();
    }

    private void Place()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Right - ActualWidth - 12;
        Top = area.Bottom - ActualHeight - 12;
    }

    private void OpenSettings(object sender, RoutedEventArgs e)
    {
        Dismiss();
        _openSettings();
    }

    private void RoundCorners()
    {
        const int cornerPreference = 33;
        var round = 2;
        // Fails harmlessly on Windows 10, which has square corners.
        _ = DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, cornerPreference, round, sizeof(int));
    }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint window, int attribute, in int value, int size);
}
