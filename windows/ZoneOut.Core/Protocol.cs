namespace ZoneOut;

// The INZONE HID protocol. See SPECS.md at the top of the repository.

public enum Model { Buds, H9II }

public static class Models
{
    public const int VendorId = 0x054c;
    public const int BudsProductId = 0x0ec2;
    public const int H9IIProductId = 0x0fa8;

    /// <summary>The Buds transceiver with its switch on PS5/MOBILE: audio only, no control.</summary>
    public const int BudsMobileProductId = 0x0ec3;

    public static string Name(this Model model) => model == Model.Buds ? "INZONE Buds" : "INZONE H9 II";

    public static int[] AutoOffChoices(this Model model) =>
        model == Model.Buds ? [0, 15] : [0, 5, 10, 30, 60, 180];
}

public enum NoiseMode { Off = 0, Cancelling = 1, Ambient = 2 }

public static class Command
{
    public const byte Battery = 0x04;
    public const byte AudioStatus = 0x06;
    public const byte NoiseStatus = 0x07;
    public const byte SystemStatus = 0x08;
    public const byte Volume = 0x21;
    public const byte Balance = 0x22;
    public const byte Sidetone = 0x23;
    public const byte Microphone = 0x24;
    public const byte Noise = 0x41;
    public const byte StartupNoise = 0x43;
    public const byte AutoOff = 0x81;
    public const byte Language = 0x83;
    public const byte VoiceGuide = 0x84;
    public const byte MicAttached = 0x8F;
}

public static class Packet
{
    public const int Size = 64;
    public const byte ReportId = 0x02;

    public static byte[] Read(byte command) => Build(command, 0x01, 1, []);

    public static byte[] Write(byte command, byte[] values, byte sequence) => Build(command, 0x02, sequence, values);

    private static byte[] Build(byte command, byte mode, byte sequence, byte[] values)
    {
        var type = (byte)(0x0C + values.Length);
        var packet = new byte[Size];
        byte[] header = [ReportId, type, 0x01, 0x00, 0xFC, (byte)(type - 4),
                         0x96, 0xC3, 0x41, command, mode, sequence, 0x00];
        header.CopyTo(packet, 0);
        values.CopyTo(packet, header.Length);

        // The checksum covers everything from the magic bytes onwards.
        var end = header.Length + values.Length;
        packet[end] = (byte)packet[6..end].Sum(b => b);
        return packet;
    }
}

/// <summary>A setting the user can change.</summary>
public enum Field { Volume, Balance, Sidetone, Noise, StartupNoise, AutoOff, Language, VoiceGuide }

/// <summary>Everything the headset has told us. Null means not reported.</summary>
public sealed record HeadsetState
{
    public int? BatteryLeft { get; init; }
    public int? BatteryRight { get; init; }
    public int? BatteryCase { get; init; }
    public int? Battery { get; init; }
    public bool Charging { get; init; }

    public int Volume { get; init; }
    public int Balance { get; init; } = 50;
    public int Sidetone { get; init; }

    public NoiseMode Noise { get; init; }
    public int AmbientLevel { get; init; } = 20;
    public bool FocusOnVoice { get; init; }

    public bool MicMuted { get; init; }
    public bool MicAttached { get; init; } = true;

    public int? StartupNoise { get; init; }
    public int? AutoOff { get; init; }
    public int? Language { get; init; }
    public bool? VoiceGuide { get; init; }

    /// <summary>The level worth warning about: the emptier bud, or the headset.</summary>
    public int? LowestBattery => new[] { BatteryLeft, BatteryRight, Battery }.Min();

    /// <summary>
    /// The state after one incoming report, or null if it did not come from the headset.
    /// Held fields keep their local value, so a slider being dragged is not pulled
    /// back by an older reply.
    /// </summary>
    public HeadsetState? Apply(byte[] d, Model model, IReadOnlySet<Field>? held = null)
    {
        // Category 0x14 is the headset; the transceiver answers for itself as 0x12.
        if (d.Length < 32 || d[0] != Packet.ReportId || d[2] != 0x04 || d[8] != 0x14) return null;
        // 0x10 answers a read and 0xA0 is an event. Write acknowledgements carry no values.
        if (d[10] is not (0x10 or 0xA0)) return this;

        bool Free(Field field) => held is null || !held.Contains(field);
        var s = this;

        switch (d[9])
        {
            case Command.AudioStatus:
                s = s.WithBattery(d, 14, model);
                var audio = model == Model.Buds ? 20 : 16;
                if (Free(Field.Volume)) s = s with { Volume = Math.Min((int)d[audio + 1], 30) };
                if (Free(Field.Balance)) s = s with { Balance = Math.Min((int)d[audio + 3], 100) };
                if (Free(Field.Sidetone)) s = s with { Sidetone = Math.Min((int)d[audio + 4], 10) };
                break;
            case Command.Battery:
                s = s.WithBattery(d, 13, model);
                break;
            case Command.Volume when Free(Field.Volume):
                s = s with { Volume = Math.Min((int)d[14], 30) };
                break;
            case Command.Balance when Free(Field.Balance):
                s = s with { Balance = Math.Min((int)d[13], 100) };
                break;
            case Command.Sidetone when Free(Field.Sidetone):
                s = s with { Sidetone = Math.Min((int)d[13], 10) };
                break;
            case Command.NoiseStatus:
                s = s with { MicMuted = d[13] == 1 };
                if (Free(Field.Noise)) s = s.WithNoise(d, 16);
                break;
            case Command.Noise when Free(Field.Noise):
                s = s.WithNoise(d, 13);
                break;
            case Command.Microphone:
                s = s with { MicMuted = d[13] == 1 };
                break;
            case Command.MicAttached:
                s = s with { MicAttached = d[13] == 0 };
                break;
            case Command.SystemStatus:
                // The Buds hold language and voice guide one byte earlier.
                var system = model == Model.Buds ? 20 : 21;
                if (Free(Field.StartupNoise)) s = s with { StartupNoise = d[13] <= 3 ? d[13] : null };
                if (Free(Field.AutoOff)) s = s with { AutoOff = d[18] == 0xFF ? null : d[18] };
                if (Free(Field.Language)) s = s with { Language = d[system] <= 2 ? d[system] : null };
                if (Free(Field.VoiceGuide)) s = s with { VoiceGuide = d[system + 1] == 0xFF ? null : d[system + 1] == 1 };
                if (model == Model.H9II) s = s with { MicAttached = d[24] == 0 };
                break;
        }
        return s;
    }

    private HeadsetState WithNoise(byte[] d, int at) => d[at] > 2 ? this : this with
    {
        Noise = (NoiseMode)d[at],
        AmbientLevel = d[at + 1] <= 20 ? Math.Max(1, (int)d[at + 1]) : AmbientLevel,
        FocusOnVoice = d[at + 3] == 1,
    };

    private HeadsetState WithBattery(byte[] d, int at, Model model)
    {
        int? Level(int i) => d[i] <= 100 ? d[i] : null;
        return model == Model.Buds
            // (charging, level) for left, right and case
            ? this with { BatteryLeft = Level(at + 1), BatteryRight = Level(at + 3), BatteryCase = Level(at + 5) }
            : this with { Charging = d[at] == 1, Battery = Level(at + 1) };
    }
}
