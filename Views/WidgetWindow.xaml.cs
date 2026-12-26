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
    private bool _isExpanded, _sizing;
    private int _compactX, _compactY, _compactWidth;
    public MonitorViewModel ViewModel { get; }

    public WidgetWindow(MonitoringCoordinator monitor, MonitorViewModel session, Action<DashboardSection> showDashboard)
    {
        _monitor = monitor;
        ViewModel = session;
        InitializeComponent();
        _showDashboard = showDashboard;

        RootGrid.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(RootGrid_PointerPressed), handledEventsToo: true);

        ConfigureWindow();
        _monitor.SetWidgetVisible(true);
        Closed += (_, _) => { _monitor.SetWidgetVisible(false); };
    }

    private void ConfigureWindow()
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hwnd);
        var appWindow = AppWindow.GetFromWindowId(windowId);
        _appWindow = appWindow;
        _sizing = true;
        appWindow.Changed += (_, _) =>
        {
            var visible = appWindow.Presenter is not OverlappedPresenter presenter ||
                          presenter.State != OverlappedPresenterState.Minimized;
            _monitor.SetWidgetVisible(visible, _isExpanded);
            if (visible && !_sizing)
            {
                var position = appWindow.Position;
                var settings = AppSettingsService.Current.Values;
                if (_isExpanded) return;
                _compactX = position.X;
                _compactY = position.Y;
                if (settings.WidgetX != position.X || settings.WidgetY != position.Y)
                {
                    settings.WidgetX = position.X;
                    settings.WidgetY = position.Y;
                    AppSettingsService.Current.Save();
                }
            }
        };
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

        var work = DisplayArea.GetFromWindowId(windowId, DisplayAreaFallback.Primary).WorkArea;
        var saved = AppSettingsService.Current.Values;
        var firstRun = saved.WidgetX == -1 && saved.WidgetY == -1;
        _compactX = firstRun ? work.X + work.Width - (int)(280 * NativeMethods.WindowScale(hwnd)) : saved.WidgetX;
        _compactY = firstRun ? work.Y + 24 : saved.WidgetY;
        ResizeIsland(_compactX, _compactY);
    }

    private void ResizeIsland(int x, int y)
    {
        if (_appWindow is null) return;
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var scale = NativeMethods.WindowScale(hwnd);
        var work = DisplayArea.GetFromWindowId(_appWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        _sizing = true;
        try
        {
            var width = (int)Math.Ceiling((_isExpanded ? 292 : 252) * scale);
            var height = (int)Math.Ceiling((_isExpanded ? 182 : 58) * scale);
            // The borderless presenter still adds a caption allowance to ResizeClient.
            _appWindow.Resize(new SizeInt32(width + 2, height + 2));
            var size = _appWindow.Size;
            if (_isExpanded) x -= size.Width - _compactWidth;
            _appWindow.Move(new PointInt32(
                Math.Clamp(x, work.X, work.X + Math.Max(0, work.Width - size.Width)),
                Math.Clamp(y, work.Y, work.Y + Math.Max(0, work.Height - size.Height))));
        }
        finally { _sizing = false; }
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
            if (_isExpanded && _appWindow is not null)
            {
                _compactX = _appWindow.Position.X + _appWindow.Size.Width - _compactWidth;
                _compactY = _appWindow.Position.Y;
            }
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

    private void ToggleIsland_Click(object sender, RoutedEventArgs e) => SetExpanded(!_isExpanded);

    internal void Expand() => SetExpanded(true);

    private void SetExpanded(bool expanded)
    {
        if (_appWindow is null || _isExpanded == expanded) return;
        if (expanded)
        {
            _compactX = _appWindow.Position.X;
            _compactY = _appWindow.Position.Y;
            _compactWidth = _appWindow.Size.Width;
        }
        _isExpanded = expanded;
        _monitor.SetWidgetVisible(true, expanded);
        ExpandedContent.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        ExpandGlyph.Glyph = expanded ? "\uE70E" : "\uE70D";

        ResizeIsland(_compactX, _compactY);
    }

    private void Hardware_Click(object sender, RoutedEventArgs e)
    {
        SetExpanded(false);
        _showDashboard(DashboardSection.Hardware);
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
        ((App)Application.Current).RequestShutdown();
    }
}
