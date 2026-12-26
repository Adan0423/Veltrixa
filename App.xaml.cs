using Microsoft.UI.Xaml;
using Veltrixa.Services;
using Veltrixa.Views;
using System.Reflection;
using System.Threading;

namespace Veltrixa;

public partial class App : Application
{
    public MemoryService MemoryService { get; } = new();
    public HardwareMonitorService HardwareMonitorService { get; } = new();
    public ProcessMemoryService ProcessMemoryService { get; } = new();
    public MonitoringCoordinator Monitor { get; }

    private WidgetWindow? _widget;
    private DashboardWindow? _dashboard;
    private readonly Mutex _singleInstance;
    private Task? _shutdownTask;
    private bool _ownsSingleInstance;

    public App()
    {
        InitializeComponent();
        _singleInstance = new Mutex(initiallyOwned: false, "Local\\Veltrixa.SingleInstance");
        _ownsSingleInstance = _singleInstance.WaitOne(TimeSpan.FromMilliseconds(100));
        Monitor = new MonitoringCoordinator(
            MemoryService.ReadSnapshot,
            HardwareMonitorService.ReadSnapshot,
            () => ProcessMemoryService.GetTopProcesses(),
            StorageService.ReadSummary);
        UnhandledException += (sender, e) =>
        {
            e.Handled = true;
            LoggingService.Write("UnhandledException", e.Exception);
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        if (!_ownsSingleInstance)
        {
            Exit();
            return;
        }

        Monitor.Start();
        _widget = new WidgetWindow(Monitor, ShowDashboard);
        _widget.Activate();
        _ = CheckForUpdatesAsync();
    }

    private void ShowDashboard(DashboardSection section)
    {
        if (_dashboard is null)
        {
            _dashboard = new DashboardWindow(Monitor);
            _dashboard.Closed += (_, _) => _dashboard = null;
        }

        _dashboard.ShowSection(section);
        _dashboard.Activate();
    }

    private async Task CheckForUpdatesAsync()
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0);
        var result = await new UpdateService().CheckAsync(version);
        if (result.Available)
            LoggingService.Write("Update",
                $"Nueva version disponible: {result.Version}. {result.Url}");
    }

    public Task ShutdownAsync()
    {
        _shutdownTask ??= ShutdownCoreAsync();
        return _shutdownTask;
    }

    private async Task ShutdownCoreAsync()
    {
        _widget?.Close();
        _dashboard?.Close();
        await Monitor.DisposeAsync();
        MemoryService.Dispose();
        HardwareMonitorService.Dispose();
        AppSettingsService.Current.Save();
        if (_ownsSingleInstance)
        {
            _singleInstance.ReleaseMutex();
            _ownsSingleInstance = false;
        }
        _singleInstance.Dispose();
    }
}
