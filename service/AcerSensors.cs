using System.Management;
using Veltrixa.Contracts;

namespace Veltrixa.StandbyService;

// Read-only Acer WMI sensors. No client-supplied method, path or firmware parameter.
// Sensor indices follow the acer-wmi hwmon mapping in drivers/platform/x86/acer-wmi.c.
internal sealed class AcerSensors
{
    private long _nextRead;
    private string _cached = "NA";

    public string Read()
    {
        var now = Environment.TickCount64;
        if (now < _nextRead) return _cached;
        _cached = "NA";
        _nextRead = now + 60000;
        try
        {
            if (!StandbyPipeProtocol.IsAcer) return _cached;
            using var search = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM AcerGamingFunction");
            using var devices = search.Get();
            foreach (ManagementObject device in devices)
            {
                using (device)
                {
                    if (device["Active"] is not true) continue;
                    var cpu = ReadSensor(device, 1, 149);
                    var fan = ReadSensor(device, 2, 30000);
                    var graphicsFan = ReadSensor(device, 6, 30000);
                    if (cpu == 0 && fan == 0 && graphicsFan == 0) continue;
                    _cached = $"READ:{cpu}:{fan}:{graphicsFan}";
                    _nextRead = now + 1500;
                    break;
                }
            }
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or
            System.Runtime.InteropServices.COMException or InvalidOperationException or System.Security.SecurityException)
        {
            // Optional firmware provider. Absence must not stop the Standby service.
        }
        return _cached;
    }

    private static int ReadSensor(ManagementObject device, uint index, int max)
    {
        using var input = device.GetMethodParameters("GetGamingSysInfo");
        input["gmInput"] = (index << 8) | 1u;
        using var output = device.InvokeMethod("GetGamingSysInfo", input, null);
        if (output?["gmOutput"] is not ulong raw || (raw & 255) != 0) return 0;
        int value = (int)((raw >> 8) & 65535);
        return value <= max ? value : 0;
    }
}
