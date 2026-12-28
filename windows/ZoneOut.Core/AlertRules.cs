namespace ZoneOut;

public sealed record AlertChoices(bool Battery, int BatteryLevel, bool Microphone, bool Noise);

/// <summary>Decides which notifications a change deserves.</summary>
public sealed class AlertRules
{
    private bool _warnedAboutBattery;

    public IEnumerable<(string Title, string Text)> For(HeadsetState old, HeadsetState state, string name, AlertChoices choices)
    {
        if (state.LowestBattery is { } level)
        {
            if (level > choices.BatteryLevel)
            {
                _warnedAboutBattery = false;
            }
            else if (!_warnedAboutBattery && !state.Charging && choices.Battery)
            {
                _warnedAboutBattery = true;
                yield return ($"{name} battery is low", $"{level}% remaining");
            }
        }
        if (old.MicMuted != state.MicMuted && choices.Microphone)
            yield return (name, state.MicMuted ? "Microphone muted" : "Microphone on");
        if (old.Noise != state.Noise && choices.Noise)
            yield return (name, "Noise control: " + state.Noise switch
            {
                NoiseMode.Cancelling => "Noise cancelling",
                NoiseMode.Ambient => "Ambient sound",
                _ => "Off",
            });
    }
}
