using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using Veltrixa.Contracts;
using Veltrixa.Interop;
using Veltrixa.Models;

namespace Veltrixa.Services;

public sealed class MemoryService : IDisposable
{
    private const uint ErrorSuccess = 0;
    private const uint PdhFmtLarge = 0x00000400;
    private const uint PdhValidData = 0;
    private const uint PdhNewData = 1;
    private static readonly object PurgeSync = new();
    private static readonly string[] StandbyCounterPaths =
    [
        @"\Memory\Standby Cache Reserve Bytes",
        @"\Memory\Standby Cache Normal Priority Bytes",
        @"\Memory\Standby Cache Core Bytes"
    ];

    private readonly object _sync = new();
    private readonly List<nint> _counters = new(3);
    private nint _query;
    private bool _disposed;
    private string? _pdhError;
    private long _retryPdhAt;
    private int _pdhFailures;
    private ulong? _installedBytes;

    public MemorySnapshot ReadSnapshot()
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var memory = new NativeMethods.MEMORYSTATUSEX
            {
                dwLength = (uint)Marshal.SizeOf<NativeMethods.MEMORYSTATUSEX>()
            };

            if (!NativeMethods.GlobalMemoryStatusEx(ref memory))
                throw new Win32Exception(Marshal.GetLastWin32Error());

            if (!_installedBytes.HasValue && NativeMethods.GetPhysicallyInstalledSystemMemory(out var installedKb))
                _installedBytes = installedKb * 1024;

            var used = memory.ullTotalPhys > memory.ullAvailPhys ? memory.ullTotalPhys - memory.ullAvailPhys : 0;
            var standby = ReadStandbyBytes();

            return new MemorySnapshot(_installedBytes ?? memory.ullTotalPhys, memory.ullTotalPhys,
                used, memory.ullAvailPhys, standby, DateTimeOffset.Now) { Error = _pdhError };
        }
    }

    // Serialize the complete operation across all windows and service instances. No automatic purges.
    public CleanResult PurgeStandby()
    {
        lock (PurgeSync)
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var before = ReadSnapshot();

            try
            {
                var response = RequestStandbyPurge();
                if (response != StandbyPipeProtocol.SuccessResponse)
                    return new CleanResult(false, before.StandbyBytes, before.StandbyBytes,
                        GetPurgeFailureMessage(response));

                Thread.Sleep(180);
                var after = ReadSnapshot();
                var message = before.StandbyBytes.HasValue && after.StandbyBytes.HasValue
                    ? "Caché Standby liberada."
                    : "Caché Standby liberada; no se pudo medir la variación de memoria.";
                return new CleanResult(true, before.StandbyBytes, after.StandbyBytes, message);
            }
            catch (TimeoutException)
            {
                return new CleanResult(false, before.StandbyBytes, before.StandbyBytes,
                    "El servicio Standby no respondió a tiempo. Reinicia Veltrixa o reinstálala.");
            }
            catch (IOException)
            {
                return new CleanResult(false, before.StandbyBytes, before.StandbyBytes,
                    "El servicio Standby no está disponible. Instala Veltrixa con el instalador oficial.");
            }
            catch (UnauthorizedAccessException)
            {
                return new CleanResult(false, before.StandbyBytes, before.StandbyBytes,
                    "Windows denegó el acceso al servicio Standby. Reinstala Veltrixa con permisos de administrador.");
            }
        }
    }

    private static string? RequestStandbyPurge()
    {
        using var pipe = new NamedPipeClientStream(
            ".",
            StandbyPipeProtocol.PipeName,
            PipeDirection.InOut,
            PipeOptions.None);
        pipe.Connect(5_000);

        using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 128, leaveOpen: true);
        using var reader = new StreamReader(pipe, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: false, 128, leaveOpen: true);
        writer.WriteLine(StandbyPipeProtocol.PurgeRequest);
        writer.Flush();

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        try
        {
            return reader.ReadLineAsync(timeout.Token).AsTask().GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            throw new TimeoutException("The Standby service response timed out.");
        }
    }

    private static string GetPurgeFailureMessage(string? response)
    {
        if (response is null)
            return "El servicio Standby cerró la conexión sin completar la limpieza.";
        if (response == "ERR:HELPER_MISSING")
            return "Falta el componente de limpieza del servicio. Reinstala Veltrixa.";
        if (response == "ERR:HELPER_START")
            return "El servicio Standby no pudo iniciar la limpieza.";
        if (response == "ERR:HELPER_TIMEOUT")
            return "La limpieza de la memoria Standby excedió el tiempo de espera.";
        if (response.StartsWith("ERR:HELPER:", StringComparison.Ordinal))
            return $"No se pudo liberar la lista Standby (código {response["ERR:HELPER:".Length..]}).";
        return response switch
        {
            "ERR:TIMEOUT" => "El servicio Standby no recibió la solicitud completa a tiempo.",
            _ => "El servicio Standby rechazó la solicitud de limpieza."
        };
    }

    // All PDH operations run under _sync, including close and retries.
    private bool InitializePdh()
    {
        if (Environment.TickCount64 < _retryPdhAt) return false;

        var status = NativeMethods.PdhOpenQuery(null, 0, out _query);
        if (status != ErrorSuccess)
        {
            FailPdh($"Standby no disponible: no se pudo abrir PDH (0x{status:X8}).");
            return false;
        }

        foreach (var path in StandbyCounterPaths)
        {
            status = NativeMethods.PdhAddEnglishCounter(_query, path, 0, out var counter);
            if (status != ErrorSuccess)
            {
                FailPdh($"Standby no disponible: faltan contadores de Windows (0x{status:X8}).");
                return false;
            }
            _counters.Add(counter);
        }
        return true;
    }

    private ulong? ReadStandbyBytes()
    {
        if (_query == 0 && !InitializePdh()) return null;
        if (_counters.Count != StandbyCounterPaths.Length)
        {
            FailPdh("Standby no disponible: el conjunto de contadores está incompleto.");
            return null;
        }

        var status = NativeMethods.PdhCollectQueryData(_query);
        if (status != ErrorSuccess)
        {
            FailPdh($"Standby no disponible: error de lectura PDH (0x{status:X8}).");
            return null;
        }

        ulong total = 0;
        foreach (var counter in _counters)
        {
            status = NativeMethods.PdhGetFormattedCounterValue(counter, PdhFmtLarge, out _, out var value);
            if (status != ErrorSuccess || (value.CStatus != PdhValidData && value.CStatus != PdhNewData) || value.longValue < 0)
            {
                FailPdh($"Standby no disponible: contador no válido (PDH 0x{status:X8}; estado 0x{value.CStatus:X8}).");
                return null;
            }
            total += (ulong)value.longValue;
        }

        _pdhError = null;
        _pdhFailures = 0;
        return total;
    }

    private void FailPdh(string error)
    {
        _pdhError = error;
        _pdhFailures = Math.Min(_pdhFailures + 1, 5);
        _retryPdhAt = Environment.TickCount64 + Math.Min(60_000, 5_000L << (_pdhFailures - 1));
        ClosePdh();
    }

    private void ClosePdh()
    {
        if (_query != 0) NativeMethods.PdhCloseQuery(_query);
        _query = 0;
        _counters.Clear();
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed) return;
            _disposed = true;
            ClosePdh();
        }
    }
}

public sealed record CleanResult(bool Success, ulong? BeforeBytes, ulong? AfterBytes, string Message)
{
    public ulong? ReleasedBytes => Success && BeforeBytes is ulong before && AfterBytes is ulong after
        ? (before > after ? before - after : 0)
        : null;
    public double? ReleasedGb => ReleasedBytes / 1024d / 1024d / 1024d;
}
