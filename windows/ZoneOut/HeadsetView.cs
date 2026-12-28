using System.ComponentModel;

namespace ZoneOut;

public sealed record Choice(int Value, string Text);

/// <summary>The headset in the shape the windows bind to.</summary>
public sealed class HeadsetView : INotifyPropertyChanged
{
    private readonly Headset _headset;

    public HeadsetView(Headset headset)
    {
        _headset = headset;
        headset.Changed += () => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private HeadsetState S => _headset.State;

    // Connection

    public bool IsConnected => _headset.Link == Link.Connected;
    public string Name => _headset.Link == Link.NoReceiver ? "ZoneOut" : _headset.Model.Name();
    public string SectionName => _headset.Link == Link.NoReceiver ? "Headset" : _headset.Model.Name();

    public string MessageTitle => _headset.Link switch
    {
        Link.NoReceiver => "No transceiver found",
        Link.WrongSwitch => "Switch the transceiver to PC",
        Link.NotLinked => "Headset not connected",
        _ => "Connecting…",
    };

    public string MessageText => _headset.Link switch
    {
        Link.NoReceiver => "Plug in the USB transceiver that came with your headset.",
        Link.WrongSwitch => "It is set to PS5/MOBILE, which plays sound but can’t be controlled. Move the slide switch on it to PC.",
        Link.NotLinked => "Take the buds out of the case, or turn the headset on.",
        _ => "Reading the headset’s settings.",
    };

    public string MessageGlyph => _headset.Link switch
    {
        Link.NoReceiver or Link.WrongSwitch => "\uE88E",  // USB
        _ => "\uE7F6",  // Headphone
    };

    // Battery and microphone

    public bool IsBuds => _headset.Model == Model.Buds;
    public int? BatteryLeft => S.BatteryLeft;
    public int? BatteryRight => S.BatteryRight;
    public int? BatteryCase => S.BatteryCase;
    public int? Battery => S.Battery;
    public string BatteryLabel => S.Charging ? "Charging" : "Battery";
    public bool MicMuted => S.MicMuted;
    public string MicGlyph => S.MicMuted ? "\uEC54" : "\uE720";
    public string MicText => !S.MicAttached ? "Microphone detached" : S.MicMuted ? "Microphone muted" : "Microphone on";

    /// <summary>For the tray icon. Windows allows 127 characters.</summary>
    public string Summary
    {
        get
        {
            if (!IsConnected) return $"{Name}\n{MessageTitle}";
            static string Percent(int? level) => level is null ? "–" : $"{level}%";
            return IsBuds
                ? $"{Name}\nLeft {Percent(BatteryLeft)}, right {Percent(BatteryRight)}, case {Percent(BatteryCase)}"
                : $"{Name}\n{BatteryLabel} {Percent(Battery)}";
        }
    }

    // Controls

    public bool NoiseCancelling { get => S.Noise == NoiseMode.Cancelling; set { if (value) _headset.SetNoise(NoiseMode.Cancelling); } }
    public bool NoiseOff { get => S.Noise == NoiseMode.Off; set { if (value) _headset.SetNoise(NoiseMode.Off); } }
    public bool Ambient { get => S.Noise == NoiseMode.Ambient; set { if (value) _headset.SetNoise(NoiseMode.Ambient); } }

    public double AmbientLevel { get => S.AmbientLevel; set => Set(value, S.AmbientLevel, _headset.SetAmbientLevel); }
    public bool FocusOnVoice { get => S.FocusOnVoice; set { if (value != S.FocusOnVoice) _headset.SetFocusOnVoice(value); } }
    public double Volume { get => S.Volume; set => Set(value, S.Volume, _headset.SetVolume); }
    public double Balance { get => S.Balance; set => Set(value, S.Balance, _headset.SetBalance); }
    public double Sidetone { get => S.Sidetone; set => Set(value, S.Sidetone, _headset.SetSidetone); }

    public string BalanceText => S.Balance switch
    {
        50 => "Even",
        < 50 => $"Game +{(50 - S.Balance) * 2}%",
        _ => $"Chat +{(S.Balance - 50) * 2}%",
    };

    public string SidetoneText => S.Sidetone == 0 ? "Off" : $"{S.Sidetone}";

    // Headset settings

    public bool HasAutoOff => S.AutoOff is not null;
    public bool HasStartupNoise => S.StartupNoise is not null;
    public bool HasVoiceGuide => S.VoiceGuide is not null;
    public bool HasLanguage => S.Language is not null;

    public IReadOnlyList<Choice> AutoOffChoices
    {
        get
        {
            var minutes = _headset.Model.AutoOffChoices().Append(S.AutoOff ?? 0).Distinct().Order().ToArray();
            // A new list would reset the drop-down, so keep the old one while it still fits.
            if (!minutes.SequenceEqual(_autoOffChoices.Select(c => c.Value)))
                _autoOffChoices = [.. minutes.Select(m => new Choice(m, m == 0 ? "Never" : $"After {m} minutes"))];
            return _autoOffChoices;
        }
    }
    private Choice[] _autoOffChoices = [];

    public IReadOnlyList<Choice> StartupNoiseChoices { get; } =
        [new(3, "Same as last time"), new(0, "Off"), new(1, "Noise cancelling"), new(2, "Ambient sound")];

    public IReadOnlyList<Choice> LanguageChoices { get; } = [new(0, "English"), new(1, "Japanese"), new(2, "Chinese")];

    public int? AutoOff { get => S.AutoOff; set => Set(value, S.AutoOff, _headset.SetAutoOff); }
    public int? StartupNoise { get => S.StartupNoise; set => Set(value, S.StartupNoise, _headset.SetStartupNoise); }
    public int? Language { get => S.Language; set => Set(value, S.Language, _headset.SetLanguage); }
    public bool VoiceGuide { get => S.VoiceGuide == true; set { if (value != VoiceGuide) _headset.SetVoiceGuide(value); } }

    private static void Set(double value, int current, Action<int> set)
    {
        var rounded = (int)Math.Round(value);
        if (rounded != current) set(rounded);
    }

    private static void Set(int? value, int? current, Action<int> set)
    {
        if (value is { } chosen && chosen != current) set(chosen);
    }
}
