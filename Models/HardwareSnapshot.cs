namespace Veltrixa.Models;

public sealed record HardwareSnapshot(
    double? CpuTemperatureC,
    double? GpuTemperatureC,
    double? GpuHotspotC,
    double? CpuLoadPercent,
    double? GpuLoadPercent,
    double? GpuMemoryUsedMb,
    double? GpuMemoryTotalMb,
    double? CpuFanRpm,
    double? GpuFanRpm,
    string CpuName,
    string GpuName,
    DateTimeOffset Timestamp)
{
    public double? GpuSharedUsedMb { get; init; }
    public double? GpuSharedTotalMb { get; init; }
    public double? GpuClockMhz { get; init; }
    public double? CpuClockMhz { get; init; }
    public string? OtherFans { get; init; }
    public string? Battery { get; init; }
    public string? Error { get; init; }
}
