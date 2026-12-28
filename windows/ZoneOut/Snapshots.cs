using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ZoneOut;

/// <summary>ZoneOut.exe --snapshots folder: renders each screen with sample values, for design checks.</summary>
internal static class Snapshots
{
    private sealed class SampleReceiver(Presence presence) : IReceiver
    {
        public event Action<Presence>? PresenceChanged;
        public event Action<byte[]>? ReportReceived;
        public void Start() => PresenceChanged?.Invoke(presence);
        public void Send(byte[] packet) { }

        public void Report(string hex)
        {
            var report = new byte[Packet.Size];
            Convert.FromHexString(hex).CopyTo(report, 0);
            ReportReceived?.Invoke(report);
        }
    }

    public static void Save(string folder)
    {
        Directory.CreateDirectory(folder);
#pragma warning disable WPF0001 // ThemeMode is marked experimental
        foreach (var theme in new[] { ThemeMode.Light, ThemeMode.Dark })
        {
            Application.Current.ThemeMode = theme;
#pragma warning restore WPF0001
            var name = theme.Value.ToLowerInvariant();
            var connected = Sample(Presence.Buds, NoiseMode.Cancelling);
            Render(new Flyout(connected, () => { }), $"{folder}/flyout-{name}.png");
            Render(new Flyout(Sample(Presence.Buds, NoiseMode.Ambient), () => { }), $"{folder}/flyout-ambient-{name}.png");
            Render(new Flyout(Sample(Presence.WrongSwitch, NoiseMode.Off), () => { }), $"{folder}/flyout-switch-{name}.png");
            Render(new SettingsWindow(connected, new Preferences { AlertBattery = true }), $"{folder}/settings-{name}.png");
        }
    }

    private static HeadsetView Sample(Presence presence, NoiseMode noise)
    {
        var receiver = new SampleReceiver(presence);
        var headset = new Headset(receiver);
        headset.Start();
        if (presence == Presence.Buds)
        {
            receiver.Report("021904ff160096c314061001000400620011ff430015ff3200ffd0");
            receiver.Report($"021604ff130096c3140710010000ffff{(int)noise:x2}14ff000101019a");
            receiver.Report("021604ff130096c3140810010003ffffffff0fff00010094");
        }
        return new HeadsetView(headset);
    }

    private static void Render(Window window, string path)
    {
        window.ShowActivated = false;
        window.Show();
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        var content = (FrameworkElement)window.Content;
        var size = new Size(content.ActualWidth, content.ActualHeight);

        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
        {
            var area = new Rect(size);
            context.DrawRectangle((Brush)window.FindResource("SolidBackgroundFillColorBaseBrush"), null, area);
            context.DrawRectangle(new VisualBrush(content) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, area);
        }
        var bitmap = new RenderTargetBitmap((int)(size.Width * 2), (int)(size.Height * 2), 192, 192, PixelFormats.Pbgra32);
        bitmap.Render(drawing);

        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
        using var file = File.Create(path);
        encoder.Save(file);
        window.Close();
    }
}
