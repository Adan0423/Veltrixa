using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Controls.Primitives;
using Veltrixa.Interop;
using Veltrixa.Services;
using Veltrixa.ViewModels;
using Windows.Graphics;

namespace Veltrixa.Views;

public sealed partial class WidgetWindow : Window
{
    private readonly Action<DashboardSection> _showDashboard;
    private readonly MonitoringCoordinator _monitor;
    private AppWindow? _appWindow;
    private bool _isExpanded;
    public MonitorViewModel ViewModel { get; }

    public WidgetWindow(MonitoringCoordinator monitor, Action<DashboardSection> showDashboard)
    {
        _monitor = monitor;
        ViewModel = new MonitorViewModel(((App)Application.Current).MemoryService, monitor, Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread());
        InitializeComponent();
        _showDashboard = showDashboard;

        RootGrid.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(RootGrid_PointerPressed), handledEventsToo: true);

        ConfigureWindow();
        _monitor.SetWidgetVisible(true);
        Closed += (_, _) => { _monitor.SetWidgetVisible(false); ViewModel.Dispose(); };
    }

    private void ConfigureWindow()
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hwnd);
        var appWindow = AppWindow.GetFromWindowId(windowId);
        _appWindow = appWindow;
        appWindow.Changed += (_, _) =>
        {
            var visible = appWindow.Presenter is not OverlappedPresenter presenter ||
                          presenter.State != OverlappedPresenterState.Minimized;
            _monitor.SetWidgetVisible(visible);
            if (visible)
            {
                var position = appWindow.Position;
                var settings = AppSettingsService.Current.Values;
                if (settings.WidgetX != position.X || settings.WidgetY != position.Y)
                {
                    settings.WidgetX = position.X;
                    settings.WidgetY = position.Y;
                    AppSettingsService.Current.Save();
                }
            }
        };
        appWindow.Resize(new SizeInt32(280, 84));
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

        if (appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsAlwaysOnTop = true;
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = true;
            presenter.SetBorderAndTitleBar(true, false);
        }

        var area = DisplayArea.GetFromWindowId(windowId, DisplayAreaFallback.Primary);
        if (area is not null)
        {
            var work = area.WorkArea;
            var settings = AppSettingsService.Current.Values;
            var position = settings.WidgetX >= 0 && settings.WidgetY >= 0
                ? new PointInt32(settings.WidgetX, settings.WidgetY)
                : new PointInt32(work.X + work.Width - 320, work.Y + 32);
            appWindow.Move(position);
        }

        RootGrid.RequestedTheme = AppSettingsService.Current.Values.Theme switch
        {
            "Light" => ElementTheme.Light,
            "Dark" => ElementTheme.Dark,
            _ => ElementTheme.Default
        };
    }

    private void RootGrid_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (e.GetCurrentPoint(sender as UIElement).Properties.IsLeftButtonPressed)
        {
            if (IsButtonClick(e.OriginalSource as DependencyObject))
                return;

            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            NativeMethods.ReleaseCapture();
            NativeMethods.SendMessage(hwnd, NativeMethods.WM_NCLBUTTONDOWN, NativeMethods.HTCAPTION, 0);
            e.Handled = true;
        }
    }

    private static bool IsButtonClick(DependencyObject? element)
    {
        while (element is not null)
        {
            if (element is ButtonBase) return true;
            element = VisualTreeHelper.GetParent(element);
        }
        return false;
    }

    private void WidgetDragRegion_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        e.Handled = false;
    }

    private async void Clean_Click(object sender, RoutedEventArgs e) => await ViewModel.CleanAsync();
    private async void Optimize_Click(object sender, RoutedEventArgs e) => await ViewModel.CleanAsync();
    private void ToggleIsland_Click(object sender, RoutedEventArgs e) => SetExpanded(!_isExpanded);

    private void SetExpanded(bool expanded)
    {
        _isExpanded = expanded;
        ExpandedContent.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        ExpandGlyph.Glyph = expanded ? "\uE70E" : "\uE70D";

        if (_appWindow is null) return;
        var width = expanded ? 376 : 280;
        var height = expanded ? 204 : 84;
        var current = _appWindow.Size;
        var position = _appWindow.Position;
        _appWindow.Resize(new SizeInt32(width, height));
        _appWindow.Move(new PointInt32(position.X + current.Width - width, position.Y));
    }

    private void Details_Click(object sender, RoutedEventArgs e)
    {
        SetExpanded(false);
        _showDashboard(DashboardSection.Overview);
    }

    private void Processes_Click(object sender, RoutedEventArgs e)
    {
        SetExpanded(false);
        _showDashboard(DashboardSection.Processes);
    }

    private void Minimize_Click(object sender, RoutedEventArgs e)
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hwnd);
        var appWindow = AppWindow.GetFromWindowId(windowId);
        if (appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.Minimize();
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        _ = ((App)Application.Current).ShutdownAsync().ContinueWith(
            _ => Application.Current.Exit(),
            TaskScheduler.FromCurrentSynchronizationContext());
    }
}
