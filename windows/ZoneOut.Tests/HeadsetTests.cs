using System.Collections.Concurrent;
using Xunit;

namespace ZoneOut.Tests;

public class HeadsetTests
{
    /// <summary>Answers like real Buds, or stays silent like a transceiver with none connected.</summary>
    private sealed class FakeReceiver : IReceiver
    {
        public event Action<Presence>? PresenceChanged;
        public event Action<byte[]>? ReportReceived;
        public bool Linked = true;
        public readonly List<byte[]> Writes = [];

        public void Start() => Plug(Presence.Buds);
        public void Plug(Presence presence) => PresenceChanged?.Invoke(presence);
        public void Report(string hex) => ReportReceived?.Invoke(ProtocolTests.Report(hex));

        public async void Send(byte[] packet)
        {
            if (packet[10] == 0x02) { Writes.Add(packet); return; }
            if (!Linked) return;
            await Task.Delay(20);
            Report(packet[9] switch
            {
                Command.AudioStatus => ProtocolTests.Audio,
                Command.NoiseStatus => ProtocolTests.Noise,
                _ => ProtocolTests.System,
            });
        }
    }

    /// <summary>Runs a test on one thread, as the UI does.</summary>
    private static void OnOneThread(Func<Task> test)
    {
        var context = new PumpContext();
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            var task = test();
            task.ContinueWith(_ => context.Queue.CompleteAdding(), TaskScheduler.Default);
            foreach (var work in context.Queue.GetConsumingEnumerable()) work();
            task.GetAwaiter().GetResult();
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    private sealed class PumpContext : SynchronizationContext
    {
        public readonly BlockingCollection<Action> Queue = [];
        public override void Post(SendOrPostCallback d, object? state)
        {
            try { Queue.Add(() => d(state)); } catch (InvalidOperationException) { /* test is over */ }
        }
    }

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 100 && !done(); i++) await Task.Delay(50);
        Assert.True(done());
    }

    [Fact]
    public void ConnectsOnlyWithRealValues() => OnOneThread(async () =>
    {
        var headset = new Headset(new FakeReceiver());
        headset.Changed += () => Assert.True(headset.Link != Link.Connected || headset.State.AutoOff == 15);
        headset.Start();
        Assert.Equal(Link.Connecting, headset.Link);
        await Until(() => headset.Link == Link.Connected);
        Assert.Equal(19, headset.State.Volume);
    });

    [Fact]
    public void ReconnectWaitsForFreshAudioNoiseAndSystemStatus() => OnOneThread(async () =>
    {
        var receiver = new FakeReceiver { Linked = false };
        var headset = new Headset(receiver);
        headset.Start();
        await Until(() => headset.Link == Link.NotLinked);

        // A bud can wake after the audio and noise requests have already been sent.
        receiver.Report(ProtocolTests.System);
        Assert.Equal(Link.NotLinked, headset.Link);
        receiver.Report(ProtocolTests.Audio);
        Assert.Equal(Link.NotLinked, headset.Link);
        receiver.Report(ProtocolTests.Noise);

        Assert.Equal(Link.Connected, headset.Link);
        Assert.Equal((98, 97, 19, NoiseMode.Cancelling, 15),
            (headset.State.BatteryLeft, headset.State.BatteryRight, headset.State.Volume,
             headset.State.Noise, headset.State.AutoOff));
    });

    [Fact]
    public void SilenceMeansNotLinkedAndItRecovers() => OnOneThread(async () =>
    {
        var receiver = new FakeReceiver { Linked = false };
        var headset = new Headset(receiver);
        headset.Start();
        await Until(() => headset.Link == Link.NotLinked);
        receiver.Linked = true;
        await Until(() => headset.Link == Link.Connected);
    });

    [Fact]
    public void DraggingSendsOnlyTheNewestValue() => OnOneThread(async () =>
    {
        var receiver = new FakeReceiver();
        var headset = new Headset(receiver);
        headset.Start();
        await Until(() => headset.Link == Link.Connected);

        for (var v = 0; v <= 30; v++) headset.SetVolume(v);
        headset.SetNoise(NoiseMode.Ambient);
        receiver.Report(ProtocolTests.Audio);  // an older reply must not pull the slider back
        Assert.Equal(30, headset.State.Volume);

        await Task.Delay(400);
        var volumes = receiver.Writes.Where(w => w[9] == Command.Volume).Select(w => w[14]).ToArray();
        Assert.Equal([0, 30], volumes);
        var noise = Assert.Single(receiver.Writes, w => w[9] == Command.Noise);
        Assert.Equal([2, 20, 0xFF, 0], noise[13..17]);
    });

    [Theory]
    [InlineData(44, 40)]
    [InlineData(55, 60)]
    [InlineData(-1, 0)]
    [InlineData(101, 100)]
    public void BudsBalanceUsesSupportedSteps(int requested, int expected) => OnOneThread(async () =>
    {
        var receiver = new FakeReceiver();
        var headset = new Headset(receiver);
        headset.Start();
        await Until(() => headset.Link == Link.Connected);

        headset.SetBalance(requested);

        Assert.Equal(expected, headset.State.Balance);
        var write = Assert.Single(receiver.Writes, w => w[9] == Command.Balance);
        Assert.Equal(expected, write[13]);
    });

    [Fact]
    public void WrongSwitchAndUnplugging() => OnOneThread(async () =>
    {
        var receiver = new FakeReceiver();
        var headset = new Headset(receiver);
        headset.Start();
        await Until(() => headset.Link == Link.Connected);
        receiver.Plug(Presence.Absent);
        Assert.Equal(Link.NoReceiver, headset.Link);
        receiver.Plug(Presence.WrongSwitch);
        Assert.Equal(Link.WrongSwitch, headset.Link);
        await Task.Delay(500);
        Assert.Equal(Link.WrongSwitch, headset.Link);
    });

    [Fact]
    public void WarnsAboutLowBatteryOnce()
    {
        var rules = new AlertRules();
        var choices = new AlertChoices(Battery: true, BatteryLevel: 20, Microphone: false, Noise: true);
        HeadsetState At(int level) => new() { BatteryLeft = level, BatteryRight = 90 };

        Assert.Empty(rules.For(At(30), At(21), "Buds", choices));
        Assert.Single(rules.For(At(21), At(20), "Buds", choices));
        Assert.Empty(rules.For(At(20), At(19), "Buds", choices));
        Assert.Empty(rules.For(At(19), At(80), "Buds", choices));
        Assert.Single(rules.For(At(80), At(15), "Buds", choices));
        Assert.Empty(rules.For(At(90), At(90) with { MicMuted = true }, "Buds", choices));
        Assert.Single(rules.For(At(90), At(90) with { Noise = NoiseMode.Ambient }, "Buds", choices));
    }
}
