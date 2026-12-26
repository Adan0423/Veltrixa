using Veltrixa.Models;
using Veltrixa.Services;
using Xunit;

namespace Veltrixa.Tests;

public sealed class ModelTests
{
    [Fact]
    public void MemorySnapshotCalculatesUsedAndStandbyPercent()
    {
        const ulong gb = 1024UL * 1024UL * 1024UL;
        var snapshot = new MemorySnapshot(16 * gb, 16 * gb, 10 * gb, 6 * gb, 2 * gb, DateTimeOffset.Now);

        Assert.Equal(10d, snapshot.UsedGb);
        Assert.Equal(6d, snapshot.AvailableGb);
        Assert.Equal(12.5d, snapshot.StandbyPercent);
    }

    [Fact]
    public void MemorySnapshotFormatsStandbyCacheInUsefulUnits()
    {
        const ulong mb = 1024UL * 1024UL;
        const ulong gb = 1024UL * mb;

        var smallCache = new MemorySnapshot(20 * gb, 19 * gb, 5 * gb, 13 * gb, 345 * mb, DateTimeOffset.Now);
        var largeCache = new MemorySnapshot(20 * gb, 19 * gb, 5 * gb, 13 * gb, 2 * gb, DateTimeOffset.Now);
        var unavailable = new MemorySnapshot(20 * gb, 19 * gb, 5 * gb, 13 * gb, null, DateTimeOffset.Now);

        Assert.Equal("345 MB", smallCache.StandbyDisplay);
        Assert.Equal($"{largeCache.StandbyGb:F1} GB", largeCache.StandbyDisplay);
        Assert.Null(unavailable.StandbyDisplay);
    }

    [Fact]
    public void CleanResultDoesNotReportReleasedMemoryWhenStandbyIncreased()
    {
        const ulong gb = 1024UL * 1024UL * 1024UL;
        var result = new CleanResult(true, 2 * gb, 3 * gb, "OK");

        Assert.Equal(0UL, result.ReleasedBytes);
    }

    [Fact]
    public void ProcessMemoryItemFormatsMemoryInMegabytes()
    {
        const long mb = 1024L * 1024L;
        var item = new ProcessMemoryItem(123, "test.exe", 512 * mb, 256 * mb, "Activo");

        Assert.Equal("512 MB", item.WorkingSetDisplay);
        Assert.Equal("256 MB", item.PrivateDisplay);
    }
}
