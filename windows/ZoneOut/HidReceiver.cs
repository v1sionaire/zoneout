using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace ZoneOut;

/// <summary>
/// The USB transceiver through the Windows HID driver. Opened shared, so INZONE Hub
/// and media keys keep working.
/// </summary>
public sealed partial class HidReceiver : IReceiver
{
    public event Action<Presence>? PresenceChanged;
    public event Action<byte[]>? ReportReceived;

    private FileStream? _device;
    private Task _writes = Task.CompletedTask;

    /// <summary>Call on the UI thread: everything below then continues on it.</summary>
    public async void Start()
    {
        var last = Presence.Absent;
        while (true)
        {
            var (presence, device) = await Task.Run(Find);
            if (presence != last)
            {
                last = presence;
                _device = device;
                PresenceChanged?.Invoke(presence);
            }
            if (device is not null)
            {
                await ReadUntilUnplugged(device);
                _device = null;
                await device.DisposeAsync();
                last = Presence.Absent;
                PresenceChanged?.Invoke(last);
            }
            await Task.Delay(2000);
        }
    }

    public void Send(byte[] packet)
    {
        if (_device is not { } device) return;
        // One at a time and off the UI thread, because a USB write can block briefly.
        _writes = _writes.ContinueWith(_ =>
        {
            try { device.Write(packet); }
            catch (Exception e) when (e is IOException or ObjectDisposedException or UnauthorizedAccessException) { /* unplugged: the read loop notices */ }
        }, TaskScheduler.Default);
    }

    private async Task ReadUntilUnplugged(FileStream device)
    {
        var buffer = new byte[Packet.Size];
        try
        {
            while (true)
            {
                var count = await device.ReadAsync(buffer);
                if (count == 0) return;
                ReportReceived?.Invoke(buffer[..count]);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or UnauthorizedAccessException) { }
    }

    private static (Presence, FileStream?) Find()
    {
        var paths = InterfacePaths();
        foreach (var (productId, presence) in new[] { (Models.BudsProductId, Presence.Buds), (Models.H9IIProductId, Presence.H9II) })
        {
            // Windows shows each HID collection as its own device. Only one carries the control reports.
            foreach (var path in Matching(paths, productId))
                if (OpenControl(path) is { } device) return (presence, device);
        }
        return (Matching(paths, Models.BudsMobileProductId).Any() ? Presence.WrongSwitch : Presence.Absent, null);
    }

    private static IEnumerable<string> Matching(string[] paths, int productId) =>
        paths.Where(p => p.Contains($"vid_{Models.VendorId:x4}&pid_{productId:x4}", StringComparison.OrdinalIgnoreCase));

    private static FileStream? OpenControl(string path)
    {
        const uint readWrite = 0xC0000000, shareReadWrite = 3, openExisting = 3, overlapped = 0x40000000;
        var handle = CreateFile(path, readWrite, shareReadWrite, 0, openExisting, overlapped, 0);
        if (!handle.IsInvalid && IsControl(handle))
            return new FileStream(handle, FileAccess.ReadWrite, bufferSize: 0, isAsync: true);
        handle.Dispose();
        return null;
    }

    private static bool IsControl(SafeFileHandle handle)
    {
        const int success = 0x00110000;
        if (!HidD_GetPreparsedData(handle, out var data)) return false;
        try
        {
            // Report 0x02 is in the collection with usage page 0xFF04.
            return HidP_GetCaps(data, out var caps) == success
                && caps.UsagePage == 0xFF04
                && caps.InputReportByteLength == Packet.Size
                && caps.OutputReportByteLength == Packet.Size;
        }
        finally { HidD_FreePreparsedData(data); }
    }

    private static string[] InterfacePaths()
    {
        const int success = 0, bufferSmall = 0x1A;
        HidD_GetHidGuid(out var hid);
        while (true)
        {
            if (CM_Get_Device_Interface_List_Size(out var length, hid, null, 0) != success) return [];
            var buffer = new char[length];
            var result = CM_Get_Device_Interface_List(hid, null, buffer, length, 0);
            if (result == bufferSmall) continue;  // something was plugged in between the two calls
            return result == success ? new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries) : [];
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct HidCaps
    {
        public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
        public fixed ushort Rest[27];
    }

    [LibraryImport("hid.dll")]
    private static partial void HidD_GetHidGuid(out Guid guid);

    [LibraryImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool HidD_GetPreparsedData(SafeFileHandle device, out nint data);

    [LibraryImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool HidD_FreePreparsedData(nint data);

    [LibraryImport("hid.dll")]
    private static partial int HidP_GetCaps(nint data, out HidCaps caps);

    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_Interface_List_SizeW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int CM_Get_Device_Interface_List_Size(out int length, in Guid guid, string? device, int flags);

    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_Interface_ListW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int CM_Get_Device_Interface_List(in Guid guid, string? device, [Out] char[] buffer, int length, int flags);

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial SafeFileHandle CreateFile(string path, uint access, uint share, nint security, uint creation, uint flags, nint template);
}
