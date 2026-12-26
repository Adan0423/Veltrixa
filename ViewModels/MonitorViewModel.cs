using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Dispatching;
using Veltrixa.Models;
using Veltrixa.Services;
using System.Collections.ObjectModel;

namespace Veltrixa.ViewModels;

/// <summary>Shared session state. All binding notifications run on the UI thread.</summary>
public class MonitorViewModel : ObservableObject, IDisposable
{
    private readonly MemoryService _memory;
    private readonly MonitoringCoordinator _monitor;
    private readonly DispatcherQueue _dispatcher;
    private IReadOnlyList<ProcessMemoryItem> _processes = [];
    private string _filter = "";
    private bool _disposed, _memoryAvailable;
    private Task? _cleanTask;

    public ObservableCollection<ProcessMemoryItem> TopProcesses { get; } = new();
    private string _installedRam = "—";
    private string _totalRam = "—";
    private string _usedRam = "—";
    private string _availableRam = "—";
    private string _standby = "—";
    private string _standbyPercent = "Sin lectura";
    private string _standbyPercentShort = "";
    private double _standbyProgress;
    private double _usedPercent;
    private double _availablePercent;
    private string _memorySummary = "Leyendo memoria de Windows…";
    private string _cpuTemperature = "—";
    private string _gpuTemperature = "—";
    private bool _hasCpuTemperature;
    private bool _hasGpuTemperature;
    private bool _hasStandby;
    private string _gpuHotspot = "—";
    private string _cpuLoad = "—";
    private string _gpuLoad = "—";
    private string _gpuVram = "—";
    private string _cpuFan = "—";
    private string _gpuFan = "—";
    private string _cpuName = "Procesador";
    private string _gpuName = "Gráfica";
    private string _storageInfo = "Leyendo unidad del sistema…";
    private string _sensorStatus = "Detectando sensores…";
    private string _lastUpdated = "Esperando primera lectura";
    private string _monitoringStatus = "Iniciando monitoreo";
    private string _statusMessage = "";
    private bool _hasStatus;
    private string _lastClean = "Sin limpiezas en esta sesión";
    private string _released = "—";
    private bool _isCleaning;
    private bool _canClean;
    private bool _isRefreshingProcesses = true;
    private bool _hasProcesses;
    private bool _isProcessListEmpty = true;
    private string _processEmptyMessage = "Leyendo procesos…";

    public string InstalledRam { get => _installedRam; set => SetProperty(ref _installedRam, value); }
    public string TotalRam { get => _totalRam; set => SetProperty(ref _totalRam, value); }
    public string UsedRam { get => _usedRam; set => SetProperty(ref _usedRam, value); }
    public string AvailableRam { get => _availableRam; set => SetProperty(ref _availableRam, value); }
    public string Standby { get => _standby; set => SetProperty(ref _standby, value); }
    public string StandbyPercent { get => _standbyPercent; set => SetProperty(ref _standbyPercent, value); }
    public string StandbyPercentShort { get => _standbyPercentShort; set => SetProperty(ref _standbyPercentShort, value); }
    public double StandbyProgress { get => _standbyProgress; set => SetProperty(ref _standbyProgress, value); }
    public double UsedPercent { get => _usedPercent; set => SetProperty(ref _usedPercent, value); }
    public double AvailablePercent { get => _availablePercent; set => SetProperty(ref _availablePercent, value); }
    public string MemorySummary { get => _memorySummary; set => SetProperty(ref _memorySummary, value); }
    public string CpuTemperature { get => _cpuTemperature; set => SetProperty(ref _cpuTemperature, value); }
    public string GpuTemperature { get => _gpuTemperature; set => SetProperty(ref _gpuTemperature, value); }
    public bool HasCpuTemperature { get => _hasCpuTemperature; set => SetProperty(ref _hasCpuTemperature, value); }
    public bool HasGpuTemperature { get => _hasGpuTemperature; set => SetProperty(ref _hasGpuTemperature, value); }
    public bool HasStandby { get => _hasStandby; set => SetProperty(ref _hasStandby, value); }
    public string GpuHotspot { get => _gpuHotspot; set => SetProperty(ref _gpuHotspot, value); }
    public string CpuLoad { get => _cpuLoad; set => SetProperty(ref _cpuLoad, value); }
    public string GpuLoad { get => _gpuLoad; set => SetProperty(ref _gpuLoad, value); }
    public string GpuVram { get => _gpuVram; set => SetProperty(ref _gpuVram, value); }
    public string CpuFan { get => _cpuFan; set => SetProperty(ref _cpuFan, value); }
    public string GpuFan { get => _gpuFan; set => SetProperty(ref _gpuFan, value); }
    public string CpuName { get => _cpuName; set => SetProperty(ref _cpuName, value); }
    public string GpuName { get => _gpuName; set => SetProperty(ref _gpuName, value); }
    public string StorageInfo { get => _storageInfo; set => SetProperty(ref _storageInfo, value); }
    public string SensorStatus { get => _sensorStatus; set => SetProperty(ref _sensorStatus, value); }
    public string LastUpdated { get => _lastUpdated; set => SetProperty(ref _lastUpdated, value); }
    public string MonitoringStatus { get => _monitoringStatus; set => SetProperty(ref _monitoringStatus, value); }
    public string StatusMessage { get => _statusMessage; set => SetProperty(ref _statusMessage, value); }
    public bool HasStatus { get => _hasStatus; set => SetProperty(ref _hasStatus, value); }
    public string LastClean { get => _lastClean; set => SetProperty(ref _lastClean, value); }
    public string Released { get => _released; set => SetProperty(ref _released, value); }
    public bool IsCleaning { get => _isCleaning; set => SetProperty(ref _isCleaning, value); }
    public bool CanClean { get => _canClean; set => SetProperty(ref _canClean, value); }
    public bool IsRefreshingProcesses { get => _isRefreshingProcesses; set => SetProperty(ref _isRefreshingProcesses, value); }
    public bool HasProcesses { get => _hasProcesses; set => SetProperty(ref _hasProcesses, value); }
    public bool IsProcessListEmpty { get => _isProcessListEmpty; set => SetProperty(ref _isProcessListEmpty, value); }
    public string ProcessEmptyMessage { get => _processEmptyMessage; set => SetProperty(ref _processEmptyMessage, value); }

    public MonitorViewModel(MemoryService memory, MonitoringCoordinator monitor, DispatcherQueue dispatcher)
    {
        _memory = memory;
        _monitor = monitor;
        _dispatcher = dispatcher;
        monitor.MemoryUpdated += OnMemory;
        monitor.HardwareUpdated += OnHardware;
        monitor.ProcessesUpdated += OnProcesses;
        monitor.StorageUpdated += OnStorage;
        monitor.ReadFailed += OnFailure;
    }

    private void Dispatch(Action update)
    {
        if (!_disposed) _dispatcher.TryEnqueue(() => { if (!_disposed) update(); });
    }

    private void OnMemory(MemorySnapshot value) => Dispatch(() =>
    {
        InstalledRam = $"{value.InstalledGb:F1} GB";
        TotalRam = $"{value.TotalGb:F1} GB";
        UsedRam = $"{value.UsedGb:F1} GB";
        AvailableRam = $"{value.AvailableGb:F1} GB";
        Standby = value.StandbyDisplay ?? "—";
        HasStandby = value.StandbyGb.HasValue;
        StandbyPercent = value.StandbyPercent.HasValue ? $"{value.StandbyPercent:F0}% de la RAM utilizable" : "Lectura no disponible";
        StandbyPercentShort = value.StandbyPercent.HasValue ? $"{value.StandbyPercent:F0}%" : "";
        StandbyProgress = Math.Clamp(value.StandbyPercent ?? 0, 0, 100);
        UsedPercent = value.TotalBytes == 0 ? 0 : value.UsedBytes * 100d / value.TotalBytes;
        AvailablePercent = value.TotalBytes == 0 ? 0 : value.AvailableBytes * 100d / value.TotalBytes;
        MemorySummary = $"{UsedPercent:F0}% en uso · {value.AvailableGb:F1} GB disponibles";
        _memoryAvailable = value.StandbyBytes.HasValue;
        CanClean = _memoryAvailable && !IsCleaning;
        LastUpdated = $"Actualizado a las {value.Timestamp:HH:mm:ss}";
        MonitoringStatus = value.Error ?? "Monitoreo activo · RAM 2 s / sensores 3 s";
    });

    private void OnHardware(HardwareSnapshot value) => Dispatch(() =>
    {
        HasCpuTemperature = value.CpuTemperatureC.HasValue;
        HasGpuTemperature = value.GpuTemperatureC.HasValue;
        CpuTemperature = Temperature(value.CpuTemperatureC);
        GpuTemperature = Temperature(value.GpuTemperatureC);
        GpuHotspot = Temperature(value.GpuHotspotC);
        CpuLoad = Percent(value.CpuLoadPercent);
        GpuLoad = Percent(value.GpuLoadPercent);
        CpuFan = value.CpuFanRpm.HasValue ? $"{value.CpuFanRpm:F0} RPM" : "—";
        GpuFan = value.GpuFanRpm.HasValue ? $"{value.GpuFanRpm:F0} RPM" : "—";
        CpuName = value.CpuName;
        GpuName = value.GpuName;
        GpuVram = value.GpuMemoryUsedMb.HasValue && value.GpuMemoryTotalMb.HasValue
            ? $"{value.GpuMemoryUsedMb / 1024:F1} / {value.GpuMemoryTotalMb / 1024:F1} GB"
            : value.GpuMemoryUsedMb.HasValue ? $"{value.GpuMemoryUsedMb:F0} MB usadas" : "—";
        SensorStatus = value.Error ?? "Sensores activos · — indica un sensor no disponible en este equipo";
    });

    private void OnProcesses(IReadOnlyList<ProcessMemoryItem> values) => Dispatch(() =>
    {
        _processes = values;
        IsRefreshingProcesses = false;
        ApplyFilter();
    });

    private void OnStorage(string value) => Dispatch(() => StorageInfo = value);

    private void OnFailure(string source, string error) => Dispatch(() =>
    {
        switch (source)
        {
            case "Memoria":
                _memoryAvailable = false;
                CanClean = false;
                HasStandby = false;
                Standby = "—";
                StandbyProgress = 0;
                StandbyPercent = "Lectura no disponible";
                StandbyPercentShort = "";
                MonitoringStatus = "Memoria no disponible: " + error;
                break;
            case "Sensores": SensorStatus = "Sensores no disponibles: " + error; break;
            case "Almacenamiento": StorageInfo = "Unidad no disponible"; break;
            case "Procesos":
                IsRefreshingProcesses = false;
                _processes = [];
                TopProcesses.Clear();
                HasProcesses = false;
                IsProcessListEmpty = true;
                ProcessEmptyMessage = "No se pudieron leer los procesos: " + error;
                break;
        }
    });

    public void FilterProcesses(string text)
    {
        _filter = text.Trim();
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var desired = _processes.Where(p => _filter.Length == 0 ||
            p.Name.Contains(_filter, StringComparison.OrdinalIgnoreCase) ||
            p.Pid.ToString().Contains(_filter, StringComparison.Ordinal)).ToArray();
        ProcessListUpdater.Update(TopProcesses, desired);
        HasProcesses = desired.Length > 0;
        IsProcessListEmpty = !HasProcesses;
        ProcessEmptyMessage = IsRefreshingProcesses ? "Leyendo procesos…" :
            _filter.Length > 0 ? "No hay procesos que coincidan con la búsqueda." : "No hay procesos accesibles en esta lectura.";
    }

    public Task CleanAsync()
    {
        if (IsCleaning) return _cleanTask ?? Task.CompletedTask;
        if (!CanClean) return Task.CompletedTask;
        _cleanTask = CleanCoreAsync();
        return _cleanTask;
    }

    private async Task CleanCoreAsync()
    {
        IsCleaning = true;
        CanClean = false;
        HasStatus = true;
        StatusMessage = "Liberando caché standby…";
        try
        {
            var result = await Task.Run(_memory.PurgeStandby);
            StatusMessage = result.Message;
            if (result.Success)
            {
                Released = result.ReleasedGb.HasValue ? $"{result.ReleasedGb:F2} GB" : "Sin medición fiable";
                LastClean = DateTime.Now.ToString("HH:mm:ss");
            }
            _monitor.RefreshMemory();
        }
        catch (Exception ex) { StatusMessage = "No se pudo limpiar: " + ex.Message; }
        finally
        {
            IsCleaning = false;
            CanClean = _memoryAvailable;
        }
    }

    public Task WaitForCleanAsync() => _cleanTask ?? Task.CompletedTask;
    private static string Temperature(double? value) => value.HasValue ? $"{value:F0} °C" : "Sin datos";
    private static string Percent(double? value) => value.HasValue ? $"{value:F0}%" : "Sin datos";

    public void Dispose()
    {
        _disposed = true;
        _monitor.MemoryUpdated -= OnMemory;
        _monitor.HardwareUpdated -= OnHardware;
        _monitor.ProcessesUpdated -= OnProcesses;
        _monitor.StorageUpdated -= OnStorage;
        _monitor.ReadFailed -= OnFailure;
    }
}
