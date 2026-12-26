using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Veltrixa.Services;
using Veltrixa.Interop;
using Veltrixa.ViewModels;
using Windows.Graphics;

namespace Veltrixa.Views;

public sealed partial class DashboardWindow : Window
{
    private readonly MonitoringCoordinator _monitor;
    public MonitorViewModel ViewModel { get; }

    public DashboardWindow(MonitoringCoordinator monitor, MonitorViewModel session)
    {
        _monitor = monitor;
        ViewModel = session;
        InitializeComponent();
        ConfigureWindow();
        MonitoringProfile.SelectedIndex = AppSettingsService.Current.Values.PowerSaving ? 1 : 0;
        MonitoringProfile.SelectionChanged += (_, _) =>
        {
            var powerSaving = MonitoringProfile.SelectedIndex == 1;
            _monitor.SetIntervals(MonitoringIntervals.ForProfile(powerSaving));
            AppSettingsService.Current.Values.PowerSaving = powerSaving;
            AppSettingsService.Current.Save();
        };
        ThemeSelector.SelectedIndex = AppSettingsService.Current.Values.Theme switch
        {
            "Light" => 1,
            "Dark" => 2,
            _ => 0
        };
        ViewModel.FilterProcesses(ProcessSearch.Text);
        _monitor.SetDashboardState(true, false);
        Closed += (_, _) => { _monitor.SetDashboardState(false, false); };
    }

    public void ShowSection(DashboardSection section)
    {
        MainTabs.SelectedIndex = section switch
        {
            DashboardSection.Overview => 0,
            DashboardSection.Hardware => 1,
            DashboardSection.Processes => 2,
            _ => 0
        };

        _monitor.SetDashboardState(true, section == DashboardSection.Processes);
    }

    private void ConfigureWindow()
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hwnd);
        var appWindow = AppWindow.GetFromWindowId(windowId);
        appWindow.Changed += (_, _) =>
        {
            var visible = appWindow.Presenter is not OverlappedPresenter presenter ||
                          presenter.State != OverlappedPresenterState.Minimized;
            _monitor.SetDashboardState(visible, visible && MainTabs.SelectedIndex == 2);
            if (visible)
            {
                var size = appWindow.Size;
                var settings = AppSettingsService.Current.Values;
                if (settings.DashboardWidth != size.Width || settings.DashboardHeight != size.Height)
                {
                    settings.DashboardWidth = size.Width;
                    settings.DashboardHeight = size.Height;
                    AppSettingsService.Current.Save();
                }
            }
        };
        var settings = AppSettingsService.Current.Values;
        var scale = NativeMethods.WindowScale(hwnd);
        var area = DisplayArea.GetFromWindowId(windowId, DisplayAreaFallback.Primary).WorkArea;
        // Start compact once, then respect the user's subsequent size changes.
        var useDefault = !settings.CompactLayoutInitialized || settings.DashboardWidth <= 0 || settings.DashboardHeight <= 0 ||
                         (settings.DashboardWidth == 1080 && settings.DashboardHeight == 720);
        var width = useDefault ? (int)Math.Round(724 * scale) : settings.DashboardWidth;
        var height = useDefault ? (int)Math.Round(422 * scale) : settings.DashboardHeight;
        settings.CompactLayoutInitialized = true;
        appWindow.Resize(new SizeInt32(
            Math.Min(area.Width, Math.Max((int)(480 * scale), width)),
            Math.Min(area.Height, Math.Max((int)(340 * scale), height))));
        appWindow.Title = "Veltrixa";
        try
        {
            var iconPath = System.IO.Path.Combine(System.AppContext.BaseDirectory, "Assets", "app_icon-v2.ico");
            if (System.IO.File.Exists(iconPath))
            {
                appWindow.SetIcon(iconPath);
            }
        }
        catch
        {
            // Ignorar errores al cargar el icono
        }
    }

    private void ProcessSearch_TextChanged(object sender, Microsoft.UI.Xaml.Controls.TextChangedEventArgs e) =>
        ViewModel.FilterProcesses(((Microsoft.UI.Xaml.Controls.TextBox)sender).Text);

    private void MainTabs_SelectionChanged(object sender, Microsoft.UI.Xaml.Controls.SelectionChangedEventArgs e) =>
        _monitor.SetDashboardState(true, MainTabs.SelectedIndex == 2);

    private void ThemeSelector_SelectionChanged(object sender, Microsoft.UI.Xaml.Controls.SelectionChangedEventArgs e)
    {
        if (ThemeSelector.SelectedItem is not Microsoft.UI.Xaml.Controls.ComboBoxItem item) return;
        var theme = item.Tag?.ToString() switch
        {
            "Light" => ElementTheme.Light,
            "Dark" => ElementTheme.Dark,
            _ => ElementTheme.Default
        };
        ViewModel.Theme = theme;
        AppSettingsService.Current.Values.Theme = item.Tag?.ToString() switch
        {
            "Light" => "Light",
            "Dark" => "Dark",
            _ => "Default"
        };
        AppSettingsService.Current.Save();
    }
}
