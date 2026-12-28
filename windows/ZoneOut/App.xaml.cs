using System.Windows;
using Forms = System.Windows.Forms;

namespace ZoneOut;

public partial class App : Application
{
    private const string InstanceName = @"Local\ZoneOut.Show";

    private readonly Preferences _preferences = Preferences.Load();
    private readonly AlertRules _alerts = new();
    private Forms.NotifyIcon? _tray;
    private SettingsWindow? _settings;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args is ["--snapshots", var folder])
        {
            Snapshots.Save(folder);
            Shutdown();
            return;
        }

        // Starting ZoneOut again opens the flyout of the copy that is already running.
        var show = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName, out var first);
        if (!first)
        {
            show.Set();
            Shutdown();
            return;
        }

        var headset = new Headset(new HidReceiver());
        var view = new HeadsetView(headset);
        var flyout = new Flyout(view, () => OpenSettings(view));
        AddTrayIcon(view, flyout);

        headset.HeadsetReported += (old, state) =>
        {
            var choices = new AlertChoices(_preferences.AlertBattery, _preferences.AlertBatteryLevel,
                                           _preferences.AlertMicrophone, _preferences.AlertNoise);
            foreach (var (title, text) in _alerts.For(old, state, headset.Model.Name(), choices))
                _tray!.ShowBalloonTip(5000, title, text, Forms.ToolTipIcon.None);
        };
        headset.Start();

        ThreadPool.RegisterWaitForSingleObject(show, (_, _) => Dispatcher.BeginInvoke(flyout.Open), null, -1, false);
        if (!e.Args.Contains(StartupItem.BackgroundArgument)) flyout.Open();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        base.OnExit(e);
    }

    private void AddTrayIcon(HeadsetView view, Flyout flyout)
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open", null, (_, _) => flyout.Open());
        menu.Items.Add("Settings", null, (_, _) => OpenSettings(view));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Quit ZoneOut", null, (_, _) => Shutdown());

        using var icon = GetResourceStream(new Uri("ZoneOut.ico", UriKind.Relative)).Stream;
        _tray = new Forms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(icon, Forms.SystemInformation.SmallIconSize),
            Text = view.Summary,
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) flyout.Toggle(); };
        view.PropertyChanged += (_, _) => _tray.Text = view.Summary;
    }

    private void OpenSettings(HeadsetView view)
    {
        if (_settings is null)
        {
            _settings = new SettingsWindow(view, _preferences);
            _settings.Closed += (_, _) => _settings = null;
        }
        _settings.Show();
        _settings.Activate();
    }
}
