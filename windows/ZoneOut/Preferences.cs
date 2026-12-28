using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace ZoneOut;

/// <summary>This app's own settings. The headset keeps its settings itself.</summary>
public sealed class Preferences
{
    public bool AlertBattery { get; set; }
    public int AlertBatteryLevel { get; set; } = 20;
    public bool AlertMicrophone { get; set; }
    public bool AlertNoise { get; set; }

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZoneOut", "settings.json");

    public static Preferences Load()
    {
        try { return JsonSerializer.Deserialize<Preferences>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
    }
}

/// <summary>
/// "Start when you sign in". Windows owns this setting, and Task Manager and
/// Settings can turn it off too, so it is read back rather than stored.
/// </summary>
public static class StartupItem
{
    public const string BackgroundArgument = "--background";
    private const string Name = "ZoneOut";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    private static string CommandLine => $"\"{Environment.ProcessPath}\" {BackgroundArgument}";

    public static bool IsOn
    {
        get
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey);
            if (run?.GetValue(Name) as string != CommandLine) return false;
            // An odd first byte means it was switched off in Task Manager or Settings.
            using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
            return approved?.GetValue(Name) is not byte[] { Length: > 0 } flags || flags[0] % 2 == 0;
        }
        set
        {
            using var run = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) run.SetValue(Name, CommandLine); else run.DeleteValue(Name, throwOnMissingValue: false);
            using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
            approved?.DeleteValue(Name, throwOnMissingValue: false);
        }
    }
}
