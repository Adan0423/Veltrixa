using System.Runtime.InteropServices;
using Microsoft.Win32;
using Veltrixa.Services;

namespace Veltrixa;

// The compact Win32 loop runs on the same STA as WinUI. Only one loop owns the
// window at a time. No background launcher, second app or duplicate memory reader.
internal static class CompactStartup
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Position { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Sample
    {
        public double Used;
        public long Standby;
        public double Percent;
        public int Status;
    }

    private delegate void SampleReader(int clean, out Sample sample);

    [DllImport("veltrixa_widget.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.ApplicationDirectory)]
    private static extern int run_island(SampleReader read, ref Position position, int dark, uint interval);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool SystemParametersInfoW(uint action, uint parameter, out int enabled, uint flags);

    internal static MemoryService Memory { get; } = new();
    internal static int Destination { get; private set; }
    internal static CleanResult? LastResult { get; private set; }
    internal static DateTime CompletedAt { get; private set; }
    private static Task<CleanResult>? _operation;

    [STAThread]
    public static void Main()
    {
        using var instance = new Mutex(false, @"Local\Veltrixa.SingleInstance");
        try { if (!instance.WaitOne(100)) return; }
        catch (AbandonedMutexException) { }
        try
        {
            _ = Task.Run(LocalServiceClient.StartIfInstalled);
            Destination = StartWidget();
            if (_operation is not null) Complete();
            if (Destination != 0) XamlGeneratedProgram.XamlGeneratedMain();
        }
        finally
        {
            Memory.Dispose();
            instance.ReleaseMutex();
        }
    }

    private static int StartWidget()
    {
        // Preserve the XAML accessibility tree when a screen reader is active.
        if (SystemParametersInfoW(0x46, 0, out var reader, 0) && reader != 0) return -1;
        var settings = AppSettingsService.Current.Values;
        var position = new Position { X = settings.WidgetX, Y = settings.WidgetY };
        try
        {
            var dark = settings.Theme switch
            {
                "Light" => false,
                "Dark" => true,
                _ => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                                        "AppsUseLightTheme", 1) is 0
            };
            var interval = MonitoringIntervals.ForProfile(settings.PowerSaving).Memory;
            var destination = run_island(Read, ref position, dark ? 1 : 0, (uint)interval.TotalMilliseconds);
            settings.WidgetX = position.X;
            settings.WidgetY = position.Y;
            AppSettingsService.Current.Save();
            return destination;
        }
        catch (Exception ex)
        {
            LoggingService.Write("Widget", ex);
            return -1;
        }
    }

    private static void Read(int clean, out Sample sample)
    {
        sample = new Sample { Used = -1, Standby = -1 };
        try
        {
            if (_operation?.IsCompleted == true) Complete();
            if (clean != 0 && _operation is null) _operation = Task.Run(Memory.PurgeStandby);
            var memory = Memory.ReadSnapshot();
            sample.Used = memory.UsedGb;
            sample.Percent = memory.TotalBytes == 0 ? 0 : memory.UsedBytes * 100d / memory.TotalBytes;
            sample.Standby = memory.StandbyBytes is ulong bytes ? (long)bytes : -1;
            sample.Status = _operation != null ? 1 : LastResult is null ? 0 : LastResult.Success ? 2 : 3;
        }
        catch (Exception ex)
        {
            sample.Status = 3;
            LoggingService.Write("Widget", ex);
        }
    }

    private static void Complete()
    {
        try { LastResult = _operation!.GetAwaiter().GetResult(); }
        catch (Exception ex) { LastResult = new(false, null, null, ex.Message); }
        _operation = null;
        CompletedAt = DateTime.Now;
        if (!LastResult.Success) LoggingService.Write("Standby", LastResult.Message);
    }
}
