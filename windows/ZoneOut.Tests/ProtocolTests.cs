using Xunit;

namespace ZoneOut.Tests;

public class ProtocolTests
{
    // Captured from INZONE Buds (054c:0ec2).
    internal const string Audio = "02 19 04 ff 16 00 96 c3 14 06 10 01 00 04 00 62 00 61 ff 43 00 13 ff 32 00 ff d0";
    internal const string Noise = "02 16 04 ff 13 00 96 c3 14 07 10 01 00 00 ff ff 01 14 ff 00 01 01 01 9a";
    internal const string System = "02 16 04 ff 13 00 96 c3 14 08 10 01 00 03 ff ff ff ff 0f ff 00 01 00 94";

    internal static byte[] Report(string hex)
    {
        var report = new byte[64];
        hex.Split(' ').Select(h => Convert.ToByte(h, 16)).ToArray().CopyTo(report, 0);
        return report;
    }

    [Fact]
    public void ReadsBuds()
    {
        var s = new[] { Audio, Noise, System }
            .Aggregate(new HeadsetState(), (state, r) => state.Apply(Report(r), Model.Buds)!);

        Assert.Equal((98, 97, 67), (s.BatteryLeft, s.BatteryRight, s.BatteryCase));
        Assert.Equal((19, 50, 0), (s.Volume, s.Balance, s.Sidetone));
        Assert.Equal((NoiseMode.Cancelling, 20, false), (s.Noise, s.AmbientLevel, s.FocusOnVoice));
        Assert.Equal((3, 15, 0, true), (s.StartupNoise, s.AutoOff, s.Language, s.VoiceGuide));
        Assert.False(s.MicMuted);
        Assert.Equal(97, s.LowestBattery);
    }

    [Fact]
    public void DockedBudHasNoLevel()
    {
        var s = new HeadsetState().Apply(Report(Audio.Replace("00 62 00 61", "ff ff 00 61")), Model.Buds)!;
        Assert.Null(s.BatteryLeft);
        Assert.Equal(97, s.LowestBattery);
    }

    [Fact]
    public void HeldFieldIsNotOverwritten()
    {
        var s = new HeadsetState { Volume = 7 }.Apply(Report(Audio), Model.Buds, new HashSet<Field> { Field.Volume })!;
        Assert.Equal((7, 98), (s.Volume, s.BatteryLeft));
    }

    [Fact]
    public void IgnoresTheTransceiverAndShortReports()
    {
        Assert.Null(new HeadsetState().Apply(Report("02 0e 04 ff 0b 00 96 c3 12 01 10 01 00 01 01 7f"), Model.Buds));
        Assert.Null(new HeadsetState().Apply([0x02, 0x00], Model.Buds));
    }

    // Constants from the command table in SPECS.md: (sequence + values + constant) & 0xFF.
    [Theory]
    [InlineData(Command.Volume, new byte[] { 0, 20, 0xFF }, 20, 0xBC)]
    [InlineData(Command.Balance, new byte[] { 70 }, 70, 0xBE)]
    [InlineData(Command.Sidetone, new byte[] { 4, 0xFF }, 4, 0xBE)]
    [InlineData(Command.Noise, new byte[] { 2, 12, 0xFF, 1 }, 15, 0xDC)]
    [InlineData(Command.VoiceGuide, new byte[] { 1 }, 1, 0x20)]
    [InlineData(Command.Language, new byte[] { 2 }, 2, 0x1F)]
    [InlineData(Command.StartupNoise, new byte[] { 3 }, 3, 0xDF)]
    public void ChecksumsMatchSpecs(byte command, byte[] values, int sum, int constant)
    {
        var packet = Packet.Write(command, values, 9);
        Assert.Equal(64, packet.Length);
        Assert.Equal((9 + sum + constant) & 0xFF, packet[13 + values.Length]);
    }

    [Fact]
    public void ReadRequestMatchesSpecs() => Assert.Equal(0x06 + 0x9C, Packet.Read(0x06)[13]);
}
