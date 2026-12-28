using System.Windows;

namespace ZoneOut;

public partial class SettingsWindow : Window
{
    private readonly Preferences _preferences;
    private readonly bool _ready;

    public SettingsWindow(HeadsetView headset, Preferences preferences)
    {
        InitializeComponent();
        DataContext = headset;
        Height = Math.Min(Height, SystemParameters.WorkArea.Height - 24);
        _preferences = preferences;

        BatteryLevel.ItemsSource = new[] { 10, 20, 30, 40, 50 };
        BatteryLevel.ItemStringFormat = "{0}%";
        BatteryLevel.SelectedItem = preferences.AlertBatteryLevel;
        AlertBattery.IsChecked = preferences.AlertBattery;
        AlertMicrophone.IsChecked = preferences.AlertMicrophone;
        AlertNoise.IsChecked = preferences.AlertNoise;
        _ready = true;

        // It can also be changed in Task Manager or Windows Settings.
        Activated += (_, _) => Startup.IsChecked = StartupItem.IsOn;
    }

    // Checked and Unchecked rather than Click, which screen readers do not raise.
    private void StartupChanged(object sender, RoutedEventArgs e)
    {
        if (Startup.IsChecked == StartupItem.IsOn) return;
        StartupItem.IsOn = Startup.IsChecked == true;
        Startup.IsChecked = StartupItem.IsOn;
    }

    private void AlertsChanged(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        _preferences.AlertBattery = AlertBattery.IsChecked == true;
        _preferences.AlertMicrophone = AlertMicrophone.IsChecked == true;
        _preferences.AlertNoise = AlertNoise.IsChecked == true;
        if (BatteryLevel.SelectedItem is int level) _preferences.AlertBatteryLevel = level;
        _preferences.Save();
    }
}
