namespace ZoneOut;

public enum Presence { Absent, WrongSwitch, Buds, H9II }

/// <summary>The USB transceiver. Events arrive on the thread that called Start.</summary>
public interface IReceiver
{
    event Action<Presence>? PresenceChanged;
    event Action<byte[]>? ReportReceived;
    void Start();
    void Send(byte[] packet);
}

public enum Link { NoReceiver, WrongSwitch, Connecting, NotLinked, Connected }

/// <summary>
/// The headset as the interface sees it: live values in, user changes out.
/// Use it from one thread with a synchronization context, such as the UI thread.
/// </summary>
public sealed class Headset
{
    private static readonly byte[] StatusCommands = [Command.AudioStatus, Command.NoiseStatus, Command.SystemStatus];

    private readonly IReceiver _receiver;
    private readonly HashSet<byte> _initialStatus = [];
    private readonly Dictionary<Field, long> _heldUntil = [];
    private readonly Dictionary<Field, (byte Command, byte[] Values)> _pending = [];
    private CancellationTokenSource? _polling;
    private long _lastReply = long.MinValue;
    private byte _sequence = 1;
    private bool _flushing;

    public Headset(IReceiver receiver)
    {
        _receiver = receiver;
        receiver.PresenceChanged += OnPresence;
        receiver.ReportReceived += OnReport;
    }

    public Link Link { get; private set; } = Link.NoReceiver;
    public Model Model { get; private set; } = Model.Buds;
    public HeadsetState State { get; private set; } = new();

    /// <summary>Anything above changed.</summary>
    public event Action? Changed;

    /// <summary>The headset itself reported a change: (old, new).</summary>
    public event Action<HeadsetState, HeadsetState>? HeadsetReported;

    public void Start() => _receiver.Start();

    public void SetVolume(int value)
    {
        State = State with { Volume = value };
        Write(Field.Volume, Command.Volume, 0, (byte)value, 0xFF);
    }

    public void SetBalance(int value)
    {
        // The Buds ignore writes that fall between their ten-point balance steps.
        if (Model == Model.Buds) value = (Math.Clamp(value, 0, 100) + 5) / 10 * 10;
        State = State with { Balance = value };
        Write(Field.Balance, Command.Balance, (byte)value);
    }

    public void SetSidetone(int value)
    {
        State = State with { Sidetone = value };
        Write(Field.Sidetone, Command.Sidetone, (byte)value, 0xFF);
    }

    public void SetNoise(NoiseMode mode) => SetNoise(State with { Noise = mode });
    public void SetAmbientLevel(int value) => SetNoise(State with { AmbientLevel = value });
    public void SetFocusOnVoice(bool on) => SetNoise(State with { FocusOnVoice = on });

    private void SetNoise(HeadsetState state)
    {
        State = state;
        Write(Field.Noise, Command.Noise,
            (byte)state.Noise, (byte)state.AmbientLevel, 0xFF, (byte)(state.FocusOnVoice ? 1 : 0));
    }

    public void SetStartupNoise(int value)
    {
        State = State with { StartupNoise = value };
        Write(Field.StartupNoise, Command.StartupNoise, (byte)value);
    }

    public void SetAutoOff(int minutes)
    {
        State = State with { AutoOff = minutes };
        Write(Field.AutoOff, Command.AutoOff, Model == Model.Buds ? [(byte)minutes] : [(byte)minutes, 0x05]);
    }

    public void SetLanguage(int value)
    {
        State = State with { Language = value };
        Write(Field.Language, Command.Language, (byte)value);
    }

    public void SetVoiceGuide(bool on)
    {
        State = State with { VoiceGuide = on };
        Write(Field.VoiceGuide, Command.VoiceGuide, (byte)(on ? 1 : 0));
    }

    /// <summary>
    /// Sends at most one packet every 60 ms, keeping only the newest value of each
    /// setting, so dragging a slider does not flood the headset.
    /// </summary>
    private async void Write(Field field, byte command, params byte[] values)
    {
        _heldUntil[field] = Environment.TickCount64 + 1500;
        _pending[field] = (command, values);
        Changed?.Invoke();
        if (_flushing) return;

        _flushing = true;
        while (_pending.Count > 0)
        {
            var (next, packet) = _pending.First();
            _pending.Remove(next);
            _receiver.Send(Packet.Write(packet.Command, packet.Values, _sequence));
            _sequence = _sequence == 255 ? (byte)1 : (byte)(_sequence + 1);
            await Task.Delay(60);
        }
        _flushing = false;
    }

    private void OnPresence(Presence presence)
    {
        _polling?.Cancel();
        _polling = null;
        _pending.Clear();
        _heldUntil.Clear();
        _initialStatus.Clear();

        if (presence is Presence.Buds or Presence.H9II)
        {
            Model = presence == Presence.Buds ? Model.Buds : Model.H9II;
            State = new HeadsetState();
            Link = Link.Connecting;
            _polling = new CancellationTokenSource();
            Poll(_polling.Token);
        }
        else
        {
            Link = presence == Presence.Absent ? Link.NoReceiver : Link.WrongSwitch;
        }
        Changed?.Invoke();
    }

    /// <summary>
    /// The transceiver stays on USB when the headset is off but stops answering, so
    /// silence after two rounds of questions means the headset is gone.
    /// </summary>
    private async void Poll(CancellationToken stop)
    {
        var misses = 0;
        while (!stop.IsCancellationRequested)
        {
            _lastReply = long.MinValue;
            foreach (var command in StatusCommands)
            {
                _receiver.Send(Packet.Read(command));
                // The Buds take up to 300 ms to answer.
                await Task.Delay(400);
                if (stop.IsCancellationRequested) return;
            }

            if (_lastReply != long.MinValue)
            {
                misses = 0;
                await Task.Delay(Link == Link.Connected ? 10_000 : 500);
            }
            else
            {
                misses++;
                if (misses >= 2) _initialStatus.Clear();
                if (misses >= 2 && Link != Link.NotLinked)
                {
                    Link = Link.NotLinked;
                    Changed?.Invoke();
                }
                await Task.Delay(misses >= 2 ? 2000 : 500);
            }
        }
    }

    private void OnReport(byte[] report)
    {
        if (_polling is null) return;
        var now = Environment.TickCount64;
        var held = _heldUntil.Where(h => h.Value > now).Select(h => h.Key).ToHashSet();
        var old = State;
        if (old.Apply(report, Model, held) is not { } state) return;

        _lastReply = now;
        var wasConnected = Link == Link.Connected;
        State = state;
        // The Buds can start answering partway through a polling round.
        if (!wasConnected && report[10] == 0x10 && StatusCommands.Contains(report[9]))
        {
            _initialStatus.Add(report[9]);
            if (_initialStatus.Count == StatusCommands.Length) Link = Link.Connected;
        }

        if (state != old || wasConnected != (Link == Link.Connected)) Changed?.Invoke();
        if (wasConnected && state != old) HeadsetReported?.Invoke(old, state);
    }
}
