using Microsoft.UI.Windowing;

namespace CryptoPortfolioTracker;

public sealed partial class MainWindow : Window
{
    private WindowManager _manager;
    public static MainWindow? Current;
    private readonly Settings _appSettings;
    private bool _shutdownStarted;
    private bool _allowClose;

#pragma warning disable CS8618 // Non-nullable field must contain a non-null value when exiting constructor. Consider declaring as nullable.
    public MainWindow(Settings appSettings)
    {
        _appSettings = appSettings;
        InitializeComponent();
        Current = this;
        ConfigureWindow();
    }
#pragma warning restore CS8618 // Non-nullable field must contain a non-null value when exiting constructor. Consider declaring as nullable.

    private void ConfigureWindow()
    {
        _manager = WindowManager.Get(this);
        _manager.AppWindow.Closing += OnAppWindowClosing;
        _manager.MinWidth = 800;
        _manager.MinHeight = 450;
        _manager.PersistenceId = "MainWindow";
        
        var monitor = MonitorInfo.GetDisplayMonitors().FirstOrDefault();
        if (monitor != null && monitor.RectMonitor.Width <= 1024 && monitor.RectMonitor.Height <= 768)
        {
            this.Maximize();
        }
        else
        {
            _manager.Height = 768;
            _manager.Width = 1024;
        }
#if !DEBUG
        this.CenterOnScreen();
        //Window.CenterOnScreen();
#endif
        _manager.AppWindow.Title = "Crypto Portfolio Tracker";
        _manager.AppWindow.SetIcon(AppConstants.AppPath + "\\Assets\\AppIcons\\CPT_multi.ico");
       
        
        SetTitleBar(null);
        Content =  App.Container.GetService<MainPage>();

        if (Content is FrameworkElement frameworkElement)
        {
            frameworkElement.RequestedTheme = _appSettings.AppTheme;
        }
    }

    private async void OnAppWindowClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_allowClose)
        {
            return;
        }

        args.Cancel = true;
        if (_shutdownStarted)
        {
            return;
        }

        _shutdownStarted = true;
        try
        {
            await App.StopUpdateServicesAsync();
        }
        catch (Exception ex)
        {
            Serilog.Log.Error(ex, "Failed to stop update services during application shutdown");
        }
        finally
        {
            _allowClose = true;
            Close();
        }
    }



}

