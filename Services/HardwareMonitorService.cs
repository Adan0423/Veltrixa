using LibreHardwareMonitor.Hardware;
using Veltrixa.Models;
using Veltrixa.Contracts;

namespace Veltrixa.Services;

public sealed class HardwareMonitorService : IDisposable
{
    private static readonly string[] CpuTemperatureNames = ["Tctl/Tdie", "Tdie", "CPU Package", "Package", "Core", "CCD"];
    private static readonly string[] CpuLoadNames = ["CPU Total", "Total"];
    private static readonly string[] CpuFanNames = ["CPU"];
    private static readonly string[] BoardCpuTemperatureNames = ["CPU", "Package"];
    private static readonly string[] GpuTemperatureNames = ["GPU Core", "GPU Edge", "Edge", "Core"];
    private static readonly string[] HotspotNames = ["Hot Spot", "Hotspot", "Junction"];
    private static readonly string[] GpuLoadNames = ["GPU Core", "Core", "GPU D3D"];
    private static readonly string[] GpuUsedMemoryNames = ["D3D Dedicated Memory Used", "GPU Memory Used", "GPU Memory Allocated"];
    private static readonly string[] GpuTotalMemoryNames = ["D3D Dedicated Memory Total", "GPU Memory Total"];
    private static readonly string[] GpuFanNames = ["GPU"];

    private readonly object _sync = new();
    private readonly WindowsGpuMetrics _windowsGpu = new();
    private Computer? _computer;
    private DeviceEntry? _cpu;
    private DeviceEntry? _gpu;
    private DeviceEntry? _motherboard;
    private DeviceEntry[] _batteries = [];
    private long _nextFirmwareTry;
    private readonly bool _acer = StandbyPipeProtocol.IsAcer;

    public static (double? Cpu, double? Fan, double? GraphicsFan) ParseSensors(string? line)
    {
        var fields = line?.Split(':');
        if (fields is not ["READ", _, _, _]) return default;
        static double? Reading(string text, int max) =>
            int.TryParse(text, out var value) && value > 0 && value <= max ? value : null;
        return (Reading(fields[1], 149), Reading(fields[2], 30000), Reading(fields[3], 30000));
    }

    private (double? Cpu, double? Fan, double? GraphicsFan) ReadFirmware()
    {
        if (!_acer || Environment.TickCount64 < _nextFirmwareTry) return default;
        try
        {
            var line = LocalServiceClient.Request(StandbyPipeProtocol.SensorsRequest, 200, 1800);
            if (line?.StartsWith("READ:", StringComparison.Ordinal) == true) return ParseSensors(line);
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException) { }
        _nextFirmwareTry = Environment.TickCount64 + 30000;
        return default;
    }
    private bool _disposed;
    private int _startFailures;
    private long _retryStartAt;
    private string? _startupError;

    public void Start()
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_computer is not null || Environment.TickCount64 < _retryStartAt) return;

            Computer? computer;
            string? warning = null;
            if (!TryOpen(includeMotherboard: true, out computer, out var fullError))
            {
                if (!TryOpen(includeMotherboard: false, out computer, out var basicError))
                {
                    ScheduleStartRetry($"Sensores no disponibles: {basicError}");
                    return;
                }
                warning = $"Sensores de placa no disponibles: {fullError}";
            }

            _computer = computer;
            try
            {
                var hardware = _computer!.Hardware;
                var cpu = hardware.FirstOrDefault(h => h.HardwareType == HardwareType.Cpu);
                var gpu = hardware.Where(h => h.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel)
                    .OrderByDescending(GpuPreference)
                    .ThenBy(h => h.Identifier.ToString(), StringComparer.Ordinal)
                    .FirstOrDefault();
                var board = hardware.FirstOrDefault(h => h.HardwareType == HardwareType.Motherboard);

                _batteries = hardware.Where(h => h.HardwareType == HardwareType.Battery)
                    .Select(h => new DeviceEntry(h)).ToArray();
                _cpu = cpu is null ? null : new DeviceEntry(cpu);
                _gpu = gpu is null ? null : new DeviceEntry(gpu);
                _motherboard = board is null ? null : new DeviceEntry(board);
                _startupError = warning;
                _startFailures = 0;
            }
            catch (Exception ex)
            {
                CloseComputer();
                ScheduleStartRetry($"No se pudo preparar el inventario de sensores: {ex.Message}");
            }
        }
    }

    public HardwareSnapshot ReadSnapshot()
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_computer is null) Start();
            if (_computer is null)
                return EmptySnapshot(_startupError ?? "Sensores no disponibles.");

            var errors = new List<string>(4);
            if (_startupError is not null) errors.Add(_startupError);
            var cpuSensors = ReadSensors(_cpu, errors);
            var gpuSensors = ReadSensors(_gpu, errors);
            var boardSensors = ReadSensors(_motherboard, errors);

            var cpuTemp = FindTemperature(cpuSensors, CpuTemperatureNames, allowFallback: true)
                ?? FindTemperature(boardSensors, BoardCpuTemperatureNames);
            var windows = _gpu is null ? default : _windowsGpu.Read(_gpu.Name);
            var gpuTemp = windows.Temperature ?? FindTemperature(gpuSensors, GpuTemperatureNames);
            // A core/edge temperature is never substituted for a missing hotspot sensor.
            var gpuHotspot = FindTemperature(gpuSensors, HotspotNames);
            var cpuLoad = FindSensor(cpuSensors, SensorType.Load, CpuLoadNames);
            var gpuLoad = windows.Load ?? (_windowsGpu.WarmingUp ? null : FindSensor(gpuSensors, SensorType.Load, GpuLoadNames));
            var cpuFan = FindSensor(cpuSensors, SensorType.Fan, CpuFanNames)
                ?? FindSensor(boardSensors, SensorType.Fan, CpuFanNames);
            var gpuFan = windows.Fan ?? FindSensor(gpuSensors, SensorType.Fan, GpuFanNames)
                ?? gpuSensors.Where(s => s.SensorType == SensorType.Fan).Select(ReadValue).FirstOrDefault(v => v.HasValue);
            var gpuMemUsed = FindSensor(gpuSensors, SensorType.SmallData, GpuUsedMemoryNames);
            var gpuMemTotal = FindSensor(gpuSensors, SensorType.SmallData, GpuTotalMemoryNames);

            var firmware = ReadFirmware();
            cpuTemp ??= firmware.Cpu;
            cpuFan ??= firmware.Fan;
            gpuFan ??= firmware.GraphicsFan;
            var fans = boardSensors.Where(sensor => sensor.SensorType == SensorType.Fan &&
                !sensor.Name.Contains("CPU", StringComparison.OrdinalIgnoreCase) && ReadValue(sensor).HasValue)
                .Select(sensor => $"{sensor.Name} {sensor.Value:F0} RPM");
            var batteryReadings = new List<string>();
            foreach (var battery in _batteries)
            {
                var sensors = ReadSensors(battery, errors);
                var level = FindSensor(sensors, SensorType.Level, ["Charge Level"]);
                if (level is not double charge) continue;
                var rate = FindSensor(sensors, SensorType.Power, ["Discharge Rate"]);
                var charging = sensors.FirstOrDefault(s => s.SensorType == SensorType.Power &&
                    s.Name.Equals("Charge Rate", StringComparison.OrdinalIgnoreCase)) is { } input
                    ? ReadValue(input) : null;
                var detail = rate > 0 ? $" · Descarga {rate:F1} W" :
                    charging > 0 ? $" · Carga {charging:F1} W" : "";
                batteryReadings.Add($"{charge:F0}%{detail}");
            }
            if (_cpu is null) errors.Add("CPU no detectada.");
            else if (cpuTemp is null) errors.Add("Temperatura CPU no disponible.");
            if (_gpu is null) errors.Add("GPU no detectada.");
            else if (gpuTemp is null) errors.Add("Temperatura GPU no disponible.");

            return new HardwareSnapshot(cpuTemp, gpuTemp, gpuHotspot, cpuLoad, gpuLoad,
                gpuMemUsed, gpuMemTotal, cpuFan, gpuFan, _cpu?.Name ?? "CPU", _gpu?.Name ?? "GPU", DateTimeOffset.Now)
            {
                Battery = string.Join("  ·  ", batteryReadings),
                OtherFans = string.Join("  ·  ", fans),
                GpuSharedUsedMb = FindSensor(gpuSensors, SensorType.SmallData, ["D3D Shared Memory Used"]),
                GpuSharedTotalMb = FindSensor(gpuSensors, SensorType.SmallData, ["D3D Shared Memory Total"]),
                CpuClockMhz = FindSensor(cpuSensors, SensorType.Clock, ["Cores (Average)", "Core Average"]),
                GpuClockMhz = FindSensor(gpuSensors, SensorType.Clock, ["GPU Core", "Graphics"]),
                Error = errors.Count == 0 ? null : string.Join(" ", errors)
            };
        }
    }

    private static bool TryOpen(bool includeMotherboard, out Computer? computer, out string? error)
    {
        var candidate = new Computer
        {
            IsBatteryEnabled = true,
            IsCpuEnabled = true,
            IsGpuEnabled = true,
            IsMemoryEnabled = false, // RAM comes from MemoryService; do not sample it twice.
            IsMotherboardEnabled = includeMotherboard,
            IsControllerEnabled = false
        };
        try
        {
            candidate.Open();
            computer = candidate;
            error = null;
            return true;
        }
        catch (Exception ex)
        {
            try { candidate.Close(); }
            catch { /* Opening may have left only part of the driver tree initialized. */ }
            computer = null;
            error = ex.Message;
            return false;
        }
    }

    private void ScheduleStartRetry(string error)
    {
        _startupError = error;
        _startFailures = Math.Min(_startFailures + 1, 5);
        _retryStartAt = Environment.TickCount64 + RetryDelay(_startFailures);
    }

    // LibreHardwareMonitor has no common IsDiscrete flag. Prefer clearly identified
    // discrete families; always keep every metric tied to the same selected adapter.
    private static int GpuPreference(IHardware hardware)
    {
        if (hardware.HardwareType == HardwareType.GpuNvidia) return 2;
        string[] discreteFamilies = ["Radeon RX", "Radeon Pro", "FirePro", "Arc A", "Arc B", "Arc Pro"];
        return discreteFamilies.Any(family => hardware.Name.Contains(family, StringComparison.OrdinalIgnoreCase)) ? 2 : 1;
    }

    private static ISensor[] ReadSensors(DeviceEntry? entry, List<string> errors)
    {
        if (entry is null) return [];
        if (entry.TryUpdate(out var error)) return entry.Sensors;
        if (error is not null) errors.Add(error);
        return [];
    }

    private static double? FindTemperature(ISensor[] sensors, string[] preferredNames, bool allowFallback = false)
    {
        var preferred = FindSensor(sensors, SensorType.Temperature, preferredNames);
        if (preferred.HasValue || !allowFallback) return preferred;

        double? maximum = null;
        foreach (var sensor in sensors)
        {
            if (sensor.SensorType == SensorType.Temperature && ReadValue(sensor) is double value)
                maximum = maximum.HasValue ? Math.Max(maximum.Value, value) : value;
        }
        return maximum;
    }

    private static double? FindSensor(ISensor[] sensors, SensorType type, string[] names)
    {
        foreach (var name in names)
        foreach (var sensor in sensors)
        {
            if (sensor.SensorType == type && sensor.Name.Contains(name, StringComparison.OrdinalIgnoreCase)
                && ReadValue(sensor) is double value)
                return value;
        }
        return null;
    }

    private static double? ReadValue(ISensor sensor)
    {
        if (sensor.Value is not float value || !float.IsFinite(value)) return null;
        return sensor.SensorType switch
        {
            SensorType.Temperature when value is > 0 and < 150 => value,
            SensorType.Clock or SensorType.Power when value > 0 => value,
            SensorType.Load or SensorType.Level when value is >= 0 and <= 100 => value,
            SensorType.Fan or SensorType.SmallData when value >= 0 => value,
            _ => null
        };
    }

    private static long RetryDelay(int failures) => Math.Min(60_000, 5_000L << (Math.Clamp(failures, 1, 5) - 1));

    private static HardwareSnapshot EmptySnapshot(string error) =>
        new(null, null, null, null, null, null, null, null, null, "CPU", "GPU", DateTimeOffset.Now) { Error = error };

    private void CloseComputer()
    {
        foreach (var battery in _batteries) battery.Dispose();
        _batteries = [];
        _cpu?.Dispose();
        _gpu?.Dispose();
        _motherboard?.Dispose();
        _cpu = null;
        _gpu = null;
        _motherboard = null;
        var computer = _computer;
        _computer = null;
        try { computer?.Close(); }
        catch { /* Shutdown must still release the remaining app resources. */ }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed) return;
            _disposed = true;
            _windowsGpu.Dispose();
            CloseComputer();
        }
    }

    // Cache the device tree and sensor objects. Activation/removal events invalidate
    // the sensor array, so sensors that become available after the first poll appear.
    private sealed class DeviceEntry : IDisposable
    {
        private readonly IHardware[] _hardware;
        private int _inventoryDirty = 1;
        private int _failures;
        private long _retryAt;
        private string? _error;

        public string Name { get; }
        public ISensor[] Sensors { get; private set; } = [];

        public DeviceEntry(IHardware root)
        {
            Name = root.Name;
            _hardware = EnumerateHardware(root).ToArray();
            foreach (var hardware in _hardware)
            {
                hardware.SensorAdded += SensorInventoryChanged;
                hardware.SensorRemoved += SensorInventoryChanged;
            }
        }

        public bool TryUpdate(out string? error)
        {
            if (Environment.TickCount64 < _retryAt)
            {
                error = _error;
                return false;
            }
            try
            {
                foreach (var hardware in _hardware) hardware.Update();
                if (Interlocked.Exchange(ref _inventoryDirty, 0) == 1)
                    Sensors = _hardware.SelectMany(h => h.Sensors).ToArray();
                _failures = 0;
                _error = null;
                error = null;
                return true;
            }
            catch (Exception ex)
            {
                Interlocked.Exchange(ref _inventoryDirty, 1);
                _failures = Math.Min(_failures + 1, 5);
                _retryAt = Environment.TickCount64 + RetryDelay(_failures);
                _error = $"No se pudo leer {Name}: {ex.Message}";
                error = _error;
                return false;
            }
        }

        private void SensorInventoryChanged(ISensor _) => Interlocked.Exchange(ref _inventoryDirty, 1);

        private static IEnumerable<IHardware> EnumerateHardware(IHardware hardware)
        {
            yield return hardware;
            foreach (var child in hardware.SubHardware)
            foreach (var descendant in EnumerateHardware(child))
                yield return descendant;
        }

        public void Dispose()
        {
            foreach (var hardware in _hardware)
            {
                hardware.SensorAdded -= SensorInventoryChanged;
                hardware.SensorRemoved -= SensorInventoryChanged;
            }
            Sensors = [];
        }
    }
}
