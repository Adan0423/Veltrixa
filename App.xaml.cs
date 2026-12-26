using Microsoft.UI.Xaml;
using Veltrixa.Services;
using Veltrixa.Views;
using Veltrixa.ViewModels;
using Microsoft.UI.Dispatching;
using System.Threading;

namespace Veltrixa;

public partial class App : Application
{
    public MemoryService MemoryService => CompactStartup.Memory;
    public HardwareMonitorService HardwareMonitorService { get; } = new();
    public ProcessMemoryService ProcessMemoryService { get; } = new();
    public MonitoringCoordinator Monitor { get; }

    private WidgetWindow? _widget;
    private DashboardWindow? _dashboard;
    private MonitorViewModel _session = null!;
    private bool _closing, _allowClose;
    private bool _updateChecked;

    public App()
    {
        InitializeComponent();
        Monitor = new MonitoringCoordinator(
            MemoryService.ReadSnapshot,
            HardwareMonitorService.ReadSnapshot,
            ProcessMemoryService.ReadProcesses,
            StorageService.ReadSummary,
            MonitoringIntervals.ForProfile(AppSettingsService.Current.Values.PowerSaving));
        UnhandledException += (sender, e) =>
        {
            LoggingService.Write("UnhandledException", e.Exception);
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _session = new MonitorViewModel(MemoryService, Monitor, DispatcherQueue.GetForCurrentThread());
        _widget = new WidgetWindow(Monitor, _session, ShowDashboard);
        _widget.AppWindow.Closing += (_, e) =>
        {
            if (_allowClose) return;
            e.Cancel = true;
            _widget.DispatcherQueue.TryEnqueue(RequestShutdown);
        };
        if (CompactStartup.LastResult is { } result)
            _session.ShowCleanResult(result, CompactStartup.CompletedAt);
        Monitor.Start();
        _widget.Activate();
        if (CompactStartup.Destination == 1) _widget.Expand();
        if (CompactStartup.Destination is >= 2 and <= 4)
            ShowDashboard((DashboardSection)(CompactStartup.Destination - 2));
    }

    private async Task CheckForUpdatesAsync()
    {
        var current = typeof(App).Assembly.GetName().Version ?? new Version(1, 0);
        var result = await new UpdateService().CheckAsync(current);
        if (!_closing && result.Available)
            _session.UpdateNotice = $"Versión {result.Version} disponible en GitHub";
    }

    private void ShowDashboard(DashboardSection section)
    {
        if (_closing) return;
        if (_dashboard is null)
        {
            _dashboard = new DashboardWindow(Monitor, _session);
            _dashboard.Closed += (_, _) => _dashboard = null;
        }

        _dashboard.ShowSection(section);
        _dashboard.Activate();
        if (!_updateChecked)
        {
            _updateChecked = true;
            _ = CheckForUpdatesAsync();
        }
    }

    public async void RequestShutdown()
    {
        if (_closing) return;
        _closing = true;
        await _session.StopAsync();
        _session.Dispose();
        await Monitor.DisposeAsync();
        MemoryService.Dispose();
        HardwareMonitorService.Dispose();
        AppSettingsService.Current.Save();
        _allowClose = true;
        _dashboard?.Close();
        _widget?.Close();
        Exit();
    }
}
