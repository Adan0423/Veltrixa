using System.Runtime.InteropServices;
using Veltrixa.Interop;

namespace Veltrixa.Services;

// WDDM adapter performance data and per-engine counters for the active display.
// Match by display name and LUID so a hybrid laptop never mixes two adapters.
internal sealed class WindowsGpuMetrics : IDisposable
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Display
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Adapter { public nint DC; public uint Handle, Low, High, Source; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Query { public uint Handle, Type; public nint Buffer; public uint Size; }
    [StructLayout(LayoutKind.Explicit, Size = 64)]
    private struct Performance
    {
        [FieldOffset(48)] public uint FanRpm;
        [FieldOffset(56)] public uint DeciCelsius;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplayDevices(string? device, int index, ref Display display, uint flags);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateDC(string driver, string device, string? output, nint options);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] private static extern int D3DKMTOpenAdapterFromHdc(ref Adapter adapter);
    [DllImport("gdi32.dll")] private static extern int D3DKMTQueryAdapterInfo(ref Query query);
    [DllImport("gdi32.dll")] private static extern int D3DKMTCloseAdapter(ref uint handle);
    [DllImport("pdh.dll", ExactSpelling = true)]
    private static extern uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint bytes, out uint count, nint data);

    public bool WarmingUp { get; private set; }
    private nint _query, _counter, _buffer;
    private uint _capacity;
    private readonly Dictionary<string, double> _engines = new(StringComparer.OrdinalIgnoreCase);

    public (double? Temperature, double? Fan, double? Load) Read(string name)
    {
        WarmingUp = false;
        var display = new Display { Size = Marshal.SizeOf<Display>() };
        for (int i = 0; EnumDisplayDevices(null, i, ref display, 0); i++)
        {
            if ((display.Flags & 1) == 0 || !string.Equals(name.Trim(), display.Description.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
            var adapter = new Adapter { DC = CreateDC("DISPLAY", display.Name, null, 0) };
            if (adapter.DC == 0) continue;
            try
            {
                if (D3DKMTOpenAdapterFromHdc(ref adapter) != 0) continue;
                try
                {
                    var load = ReadLoad($"_luid_0x{adapter.High:x8}_0x{adapter.Low:x8}_phys_0_eng_");
                    var query = new Query { Handle = adapter.Handle, Type = 62, Size = 64, Buffer = Marshal.AllocHGlobal(64) };
                    try
                    {
                        Marshal.StructureToPtr(default(Performance), query.Buffer, false);
                        if (D3DKMTQueryAdapterInfo(ref query) != 0) return (null, null, load);
                        var perf = Marshal.PtrToStructure<Performance>(query.Buffer);
                        return (perf.DeciCelsius is > 0 and < 1500 ? perf.DeciCelsius / 10d : null,
                            perf.FanRpm is > 0 and < 30000 ? perf.FanRpm : null, load);
                    }
                    finally { Marshal.FreeHGlobal(query.Buffer); }
                }
                finally { D3DKMTCloseAdapter(ref adapter.Handle); }
            }
            finally { DeleteDC(adapter.DC); }
        }
        return default;
    }

    private double? ReadLoad(string luid)
    {
        if (_query == 0)
        {
            if (NativeMethods.PdhOpenQuery(null, 0, out _query) != 0) return null;
            if (NativeMethods.PdhAddEnglishCounter(_query, @"\GPU Engine(*)\Utilization Percentage", 0, out _counter) != 0)
            {
                Dispose();
                return null;
            }
            WarmingUp = true;
            NativeMethods.PdhCollectQueryData(_query);
            return null;
        }
        if (NativeMethods.PdhCollectQueryData(_query) != 0) return null;
        const uint formatDouble = 0x200;
        var bytes = _capacity;
        var status = PdhGetFormattedCounterArrayW(_counter, formatDouble, ref bytes, out var count, _buffer);
        if (status == 0x800007D2 && bytes is > 0 and < 16777216)
        {
            _buffer = _buffer == 0 ? Marshal.AllocHGlobal((int)bytes) : Marshal.ReAllocHGlobal(_buffer, (nint)bytes);
            _capacity = bytes;
            status = PdhGetFormattedCounterArrayW(_counter, formatDouble, ref bytes, out count, _buffer);
        }
        // PDH_FMT_COUNTERVALUE_ITEM_W is 24 bytes on the x64 target.
        if (status != 0 || count > _capacity / 24) return null;
        _engines.Clear();
        for (int i = 0; i < count; i++)
        {
            var item = _buffer + i * 24;
            if (Marshal.ReadInt32(item, 8) is not (0 or 1)) continue;
            var value = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item, 16));
            if (!double.IsFinite(value) || value < 0) continue;
            var instance = Marshal.PtrToStringUni(Marshal.ReadIntPtr(item));
            if (instance is null) continue;
            var start = instance.IndexOf(luid, StringComparison.OrdinalIgnoreCase);
            if (start < 0) continue;
            start += luid.Length;
            var end = instance.IndexOf('_', start);
            if (end <= start) continue;
            var engine = instance[start..end];
            _engines[engine] = _engines.GetValueOrDefault(engine) + value;
        }
        return _engines.Count == 0 ? null : Math.Min(100, _engines.Values.Max());
    }

    public void Dispose()
    {
        if (_query != 0) NativeMethods.PdhCloseQuery(_query);
        if (_buffer != 0) Marshal.FreeHGlobal(_buffer);
        _query = _counter = _buffer = 0;
        _capacity = 0;
    }
}
