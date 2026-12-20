using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.WinUI.Behaviors;
using CryptoPortfolioTracker.Reporting.Documents;
using CryptoPortfolioTracker.Reporting.Services;
using Microsoft.UI;
using Microsoft.UI.Xaml.Media;
using Microsoft.Win32.TaskScheduler;
using QuestPDF.Companion;
using Microsoft.UI.Xaml.Media.Animation;
using Task = System.Threading.Tasks.Task;

namespace CryptoPortfolioTracker;

[ObservableObject]
public partial class MainPage : Page, IRecipient<ExchangeRateMissingMessage>
{
    #region Public Fields

    public IGraphUpdateService _graphUpdateService;
    public IPriceUpdateService _priceUpdateService;

    #endregion Public Fields

    #region Protected Fields

    protected readonly ILocalizer loc = Localizer.Get();

    #endregion Protected Fields

    #region Private Fields

    private readonly Settings _appSettings;
    private readonly IDialogService _dialogService;
    private readonly IExchangeRateService _exchangeRateService;
    private readonly DispatcherTimer _exchangeRateStatusTimer;
    private readonly IMessenger _messenger;
    private readonly DispatcherTimer _notificationTimer;
    private readonly IQuestPdfService _pdfService;
    private readonly bool _showDarkThemeSuggestionThisLaunch;

    //[ObservableProperty]
    private SolidColorBrush _exchangeRateStatusBrush;

    private SolidColorBrush _marketChartsStatusBrush;
    private string _marketChartsUpdateStatusText = string.Empty;
    private string _priceUpdateStatusText = string.Empty;
    private Type lastPageType;
    private NavigationViewItem lastSelectedNavigationItem;

    #endregion Private Fields

    #region Public Properties

    public static MainPage Current { get; private set; }

    public SolidColorBrush ExchangeRateStatusBrush
    {
        get => _exchangeRateStatusBrush;
        set => SetProperty(ref _exchangeRateStatusBrush, value);
    }

    [ObservableProperty] public partial string ExchangeRateText { get; set; } = "Exchange rate: --";
    [ObservableProperty] public partial string ExchangeRateUpdatedText { get; set; } = "Updated: --";
    [ObservableProperty] public partial Visibility ExchangeRateVisibility { get; set; }
    [ObservableProperty] public partial bool IsSettingsVisible { get; set; }

    public SolidColorBrush MarketChartsStatusBrush
    {
        get => _marketChartsStatusBrush;
        set => SetProperty(ref _marketChartsStatusBrush, value);
    }

    [ObservableProperty] public partial string MarketChartsText { get; set; } = "Market Charts: --";
    [ObservableProperty] public partial string MarketChartsUpdatedText { get; set; } = "Updated: --";

    public string MarketChartsUpdateStatusText
    {
        get => _marketChartsUpdateStatusText;
        set => SetProperty(ref _marketChartsUpdateStatusText, value);
    }

    [ObservableProperty] public partial Visibility NavigationVisibility { get; set; }

    public string PriceUpdateStatusText
    {
        get => _priceUpdateStatusText;
        set => SetProperty(ref _priceUpdateStatusText, value);
    }

    #endregion Public Properties

    #region Private Properties

    private ILogger Logger { get; set; } = Log.Logger.ForContext(Constants.SourceContextPropertyName, typeof(MainPage).Name.PadRight(22));

    #endregion Private Properties

    #region Public Constructors

    public MainPage(IGraphUpdateService graphUpdateService, IPriceUpdateService priceUpdateService, IMessenger messenger, IQuestPdfService pdfService, IExchangeRateService exchangeRateService, IDialogService dialogService, Settings appSettings)
    {
        _appSettings = appSettings;
        _showDarkThemeSuggestionThisLaunch = appSettings.IsDarkThemeSuggestionPending;

        if (appSettings.HasSeenDarkThemeSuggestion)
        {
            appSettings.IsDarkThemeSuggestionPending = false;
        }
        else if (!_showDarkThemeSuggestionThisLaunch && appSettings.AppTheme == ElementTheme.Light)
        {
            appSettings.IsDarkThemeSuggestionPending = true;
        }
        _exchangeRateService = exchangeRateService;
        _graphUpdateService = graphUpdateService;
        _priceUpdateService = priceUpdateService;
        _pdfService = pdfService;
        _messenger = messenger;
        _dialogService = dialogService;
        InitializeComponent();
        Current = this;
        DataContext = this;
        _exchangeRateStatusTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(30)
        };
        _exchangeRateStatusTimer.Tick += (_, _) => UpdateExchangeRateAndMarketChartsStatus();

        _notificationTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(20)
        };
        _notificationTimer.Tick += (_, _) =>
        {
            NotificationInfoBar.IsOpen = false;
            NotificationInfoBar.Title = string.Empty;
            NotificationInfoBar.Message = string.Empty;
        };

        // Set default value for ExchangeRateStatusBrush
        ExchangeRateStatusBrush = new SolidColorBrush(Colors.Red);

        _exchangeRateService.PropertyChanged += ExchangeRateService_PropertyChanged;
        UpdateExchangeRateAndMarketChartsStatus();

        _messenger.Register<ExchangeRateMissingMessage>(this);
    }

    #endregion Public Constructors

    #region Public Methods

    public async Task CheckUpdateNow()
    {
        Logger.Information("Checking for updates");
        AppUpdater appUpdater = new();
        var result = await appUpdater.Check(AppConstants.VersionUrl, AppConstants.ProductVersion);

        if (result == AppUpdaterResult.NeedUpdate)
        {
            Logger.Information("Update Available");

            var dlgResult = await _dialogService.ShowMessageAsync(loc.GetLocalizedString("Messages_UpdateChecker_NewVersionTitle"), loc.GetLocalizedString("Messages_UpdateChecker_NewVersionMsg"), loc.GetLocalizedString("Common_DownloadButton"), loc.GetLocalizedString("Common_CancelButton"));

            if (dlgResult == ContentDialogResult.Primary)
            {
                Logger.Information("Downloading update");
                var downloadResult = await appUpdater.DownloadSetupFile();
                //Download is running async, so the user can continue to do other stuff
                if (downloadResult == AppUpdaterResult.DownloadSuccesfull)
                {
                    //*** Download is doen, wait till there is no other dialog box open
                    await App.DialogCompletionTask;
                    Logger.Information("Download Succesfull");
                    var installRequest = await _dialogService.ShowMessageAsync(loc.GetLocalizedString("Messages_UpdateChecker_DownloadSuccesTitle"), loc.GetLocalizedString("Messages_UpdateChecker_DownloadSuccesMsg"), loc.GetLocalizedString("Common_InstallButton"), loc.GetLocalizedString("Common_CancelButton"));
                    if (installRequest == ContentDialogResult.Primary)
                    {
                        Logger.Information("Closing Application and Installing Update");
                        await App.InstallUpdateAsync(appUpdater);
                    }
                }
                else
                {
                    Logger.Warning("Download failed");
                    await _dialogService.ShowMessageAsync(loc.GetLocalizedString("Messages_UpdateChecker_DownloadFailedTitle"), loc.GetLocalizedString("Messages_UpdateChecker_DownloadFailedMsg"), loc.GetLocalizedString("Common_CloseButton"));
                }
            }
        }
    }

    public void Receive(ExchangeRateMissingMessage message)
    {
        if (message.Date == default)
        {
            return;
        }
        ShowTransientNotification("Capital Flow calculation warning.", message.Reason, InfoBarSeverity.Warning);
    }

    #endregion Public Methods

    #region Private Methods

    private static async void DisplayTestPDF()
    {
        try
        {
            //var document = Document.Create(container =>
            //{
            //    container.Page(page =>
            //    {
            //        page.Size(PageSizes.A4);
            //        page.Margin(2, Unit.Centimetre);
            //        page.DefaultTextStyle(x => x.FontSize(20));
            //        page.Header().Text("Test123").SemiBold().FontSize(36).FontColor(Colors.Blue.Medium);
            //        page.Content().PaddingVertical(1, Unit.Centimetre).Column(x =>
            //        {
            //            x.Spacing(20);
            //            x.Item().Text(Placeholders.LoremIpsum());
            //            x.Item().Image(Placeholders.Image(200, 110));
            //        });
            //        page.Footer().AlignCenter().Text(x => { x.Span("Page "); x.CurrentPageNumber(); });
            //    });
            //});

            //// Create document instance
            var doc = new TestDocument("What's New");
            doc.ShowInCompanionAsync();

            ////Render & save off UI thread inside service
            //var outputPath = Path.Combine(AppConstants.AppDataPath, "Reports", "TestDocument.pdf");
            //await _pdfService.SaveAsync(doc, outputPath);
            //Process.Start(new ProcessStartInfo(outputPath) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }
    }

    private async Task DisplayHelpFile()
    {
        var fileName = "HelpFile_NL.pdf";

        if (string.Equals(_appSettings.AppCultureLanguage, "en-US", StringComparison.OrdinalIgnoreCase))
        {
            fileName = "HelpFile_EN.pdf";
        }
        try
        {
            Process.Start(new ProcessStartInfo(AppConstants.Url + fileName) { UseShellExecute = true });
            Logger.Information("HelpFile Displayed");
        }
        catch (Exception ex)
        {
            Logger.Warning(ex, "Failed to display HelpFile");
            await _dialogService.ShowMessageAsync(
                loc.GetLocalizedString("Messages_HelpFile_FailedTitle"),
                loc.GetLocalizedString("Messages_HelpFile_FailedMsg"),
                loc.GetLocalizedString("Common_CloseButton"));
        }
    }

    private async Task DisplayWhatsNewFile()
    {
        var fileName = Path.Combine("docs", "WhatsNew_NL.pdf");

        if (string.Equals(_appSettings.AppCultureLanguage, "en-US", StringComparison.OrdinalIgnoreCase))
        {
            fileName = Path.Combine("docs", "WhatsNew_EN.pdf");
        }
        try
        {
            Process.Start(new ProcessStartInfo(AppConstants.Url + fileName) { UseShellExecute = true });
            Logger.Information("What's New File Displayed");
        }
        catch (Exception ex)
        {
            Logger.Warning(ex, "Failed to display What's New File");
            await _dialogService.ShowMessageAsync(
                loc.GetLocalizedString("Messages_WhatsNewFile_FailedTitle"),
                loc.GetLocalizedString("Messages_WhatsNewFile_FailedMsg"),
                loc.GetLocalizedString("Common_CloseButton"));
        }
    }

    private void ExchangeRateService_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(IExchangeRateService.EurUsdRate) or nameof(IExchangeRateService.LastUpdated) or nameof(IExchangeRateService.LastUpdatedDisplay))
        {
            if (DispatcherQueue.HasThreadAccess)
                UpdateExchangeRateAndMarketChartsStatus();
            else
                DispatcherQueue.TryEnqueue(UpdateExchangeRateAndMarketChartsStatus);
        }
    }

    private void LoadView(Type pageType)
    {
        if (pageType.Name == "CoinLibraryView")
        {
            _graphUpdateService.Pause();
            _priceUpdateService.Pause();
            UpdatePriceUpdateStatus(true);
        }
        else if (lastPageType is not null && (lastPageType.Name == "CoinLibraryView"))
        {
            if (_graphUpdateService != null)
            {
                _graphUpdateService.Resume();
            }
            else
            {
                _graphUpdateService = App.Container.GetService<IGraphUpdateService>();
                _graphUpdateService?.Start();
            }

            if (_priceUpdateService != null)
            {
                _priceUpdateService.Resume();
            }
            else
            {
                _priceUpdateService = App.Container.GetService<IPriceUpdateService>();
                _priceUpdateService?.Start();
            }

            UpdatePriceUpdateStatus(false);
        }
        else
        {
            UpdatePriceUpdateStatus(false);
        }

        lastPageType = pageType;
        contentFrame.Content = App.Container.GetService(pageType);
    }

    private async void MainPage_Loaded(object sender, RoutedEventArgs e)
    {
        ((Storyboard)Resources["DonateHeartBeat"]).Begin();
        
        _dialogService.XamlRoot = this.XamlRoot;
        _exchangeRateStatusTimer.Start();

        if (_showDarkThemeSuggestionThisLaunch)
        {
            await ShowDarkThemeSuggestionIfNeeded();
        }

        navigationView.SelectedItem = navigationView.MenuItems.OfType<NavigationViewItem>().First(x => x.Name == "AssetsView");
        DispatcherQueue.TryEnqueue(() => StatusGrid.Focus(FocusState.Programmatic));
        App.Splash?.Close();
        App.Splash = null;

        await ShowWhatsNewDialogIfNeeded();

        _graphUpdateService.Start();
        _priceUpdateService.Start();

        // Hide items if duress mode is enabled
        if (App.IsDuressMode)
        {
            NavigationVisibility = Visibility.Collapsed;
            IsSettingsVisible = false;
        }
        else
        {
            NavigationVisibility = Visibility.Visible;
            IsSettingsVisible = true;
            if (_appSettings.IsCheckForUpdate)
            {
                await CheckUpdateNow();
                
            }
        }
    }

    private async Task ShowDarkThemeSuggestionIfNeeded()
    {
        if (_appSettings.AppTheme != ElementTheme.Light || _appSettings.HasSeenDarkThemeSuggestion)
        {
            return;
        }

        var result = await _dialogService.ShowMessageAsync(
            loc.GetLocalizedString("Messages_DarkThemeSuggestion_Title"),
            loc.GetLocalizedString("Messages_DarkThemeSuggestion_Message"),
            loc.GetLocalizedString("Messages_DarkThemeSuggestion_Switch"),
            loc.GetLocalizedString("Messages_DarkThemeSuggestion_NotNow"));

        _appSettings.HasSeenDarkThemeSuggestion = true;
        _appSettings.IsDarkThemeSuggestionPending = false;

        if (result == ContentDialogResult.Primary)
        {
            _appSettings.AppTheme = ElementTheme.Dark;
            RequestedTheme = ElementTheme.Dark;
        }
    }

    private void NavigationView_PaneClosed(NavigationView sender, object args)
    {
        StatusGrid.ColumnDefinitions[0].Width = new GridLength(navigationView.CompactPaneLength);
    }

    private void NavigationView_PaneOpened(NavigationView sender, object args)
    {
        StatusGrid.ColumnDefinitions[0].Width = new GridLength(navigationView.OpenPaneLength);
    }

    private async void NavigationView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        var selectedItem = (NavigationViewItem)args.SelectedItem;
        Type? pageType;
        if (args.IsSettingsSelected)
        {
            pageType = Type.GetType("CryptoPortfolioTracker.Views.SettingsView");
            if (pageType != null && pageType != lastPageType)
            {
                LoadView(pageType);
                lastSelectedNavigationItem = selectedItem;
                Logger.Information("Navigated to {0}", (string)selectedItem.Tag);
            }
        }
        else if (selectedItem != null)
        {
            pageType = Type.GetType("CryptoPortfolioTracker.Views." + (string)selectedItem.Tag);
            if (pageType is not null && pageType != lastPageType)
            {
                LoadView(pageType);
                lastSelectedNavigationItem = selectedItem;
                Logger.Information("Navigated to {0}", (string)selectedItem.Tag);
            }
            else if (pageType is null)
            {
                switch ((string)selectedItem.Tag)
                {
                    case "Exit":
                        {
                            Logger.Information("Application Exit");
                            await App.ShutdownAsync();
                            break;
                        }
                    case "Help":
                        {
                            DisplayHelpFile();
                            Logger.Information("Help File Requested");
                            break;
                        }
                    case "WhatsNew":
                        {
                            DisplayWhatsNewFile();
                            Logger.Information("What's New File Requested");
                            break;
                        }
                    case "About":
                        {
                            await _dialogService.ShowAsync<AboutDialog, bool>();
                            break;
                        }
                    case "Donate":
                        {
                            await _dialogService.ShowAsync<SupportDevelopmentDialog, bool>();
                            break;
                        }
                }
                navigationView.SelectedItem = lastSelectedNavigationItem;
            }
        }
    }

    private void NavigationView_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        double paneWidth = navigationView.IsPaneOpen ? navigationView.OpenPaneLength : navigationView.CompactPaneLength;
        StatusGrid.ColumnDefinitions[0].Width = new GridLength(paneWidth);
    }

    private void ShowTransientNotification(string title, string message, InfoBarSeverity severity)
    {
        NotificationInfoBar.Title = title;
        NotificationInfoBar.Message = message;
        NotificationInfoBar.Severity = severity;
        NotificationInfoBar.IsOpen = true;

        _notificationTimer.Stop();
        _notificationTimer.Start();
    }

    private async Task ShowWhatsNewDialogIfNeeded()
    {
        string currentVersion = AppConstants.ProductVersion ?? "";
        string lastVersion = _appSettings.LastVersion;

        if (!string.Equals(currentVersion, lastVersion, StringComparison.OrdinalIgnoreCase))
        {
            await _dialogService.ShowAsync<WhatsNewDialog, bool>();

            _appSettings.LastVersion = currentVersion;
        }
    }

    private void UpdateExchangeRateAndMarketChartsStatus()
    {
        bool isFresh = _exchangeRateService.LastUpdated != default &&
            DateTimeOffset.UtcNow - _exchangeRateService.LastUpdated < TimeSpan.FromMinutes(15);

        if (_exchangeRateService.EurUsdRate <= 0)
        {
            ExchangeRateText = loc.GetLocalizedString("MainPage_Status_ExchangeRateUnavailable");
            ExchangeRateUpdatedText = $"{loc.GetLocalizedString("MainPage_Status_Updated")}: {_exchangeRateService.LastUpdatedDisplay}";
            ExchangeRateStatusBrush = isFresh ? new SolidColorBrush(Colors.Green) : new SolidColorBrush(Colors.Red);
            return;
        }

        ExchangeRateText = $"1 EUR = {_exchangeRateService.EurUsdRate:F4} USD";
        ExchangeRateUpdatedText = $"{loc.GetLocalizedString("MainPage_Status_Updated")}: {_exchangeRateService.LastUpdatedDisplay}";  
        ExchangeRateStatusBrush = isFresh ? new SolidColorBrush(Colors.Green) : new SolidColorBrush(Colors.Red);

        //*** MarketChartsUpdateTask
        var state = _graphUpdateService.ScheduledTaskState;
        bool isAlive = state != TaskState.Disabled && state != TaskState.Unknown;

        string stateDisplay = loc.GetLocalizedString("MainPage_Status_StateUnknow");

        switch (state)
        {
            case TaskState.Unknown:
                {
                    stateDisplay = loc.GetLocalizedString("MainPage_Status_StateUnknow");
                    break;
                }
            case TaskState.Ready:
                {
                    stateDisplay = loc.GetLocalizedString("MainPage_Status_StateReady");
                    break;
                }
            case TaskState.Disabled:
                {
                    stateDisplay = loc.GetLocalizedString("MainPage_Status_StateDisabled");
                    break;
                }
            case TaskState.Queued:
                {
                    stateDisplay = loc.GetLocalizedString("MainPage_Status_StateQueued");
                    break;
                }
            case TaskState.Running:
                {
                    stateDisplay = loc.GetLocalizedString("MainPage_Status_StateRunning");
                    break;
                }
            default: break;
        }

        MarketChartsText = $"MarketCharts Update Task: {stateDisplay}";
        MarketChartsUpdatedText = $"{loc.GetLocalizedString("MainPage_Status_Updated")}: {_graphUpdateService.ScheduledTaskLastUpdatedDisplay}";  
        MarketChartsStatusBrush = isAlive ? new SolidColorBrush(Colors.Green) : new SolidColorBrush(Colors.Red);
    }

    private void UpdatePriceUpdateStatus(bool isPaused)
    {
        if (isPaused)
        {
            PriceUpdateStatusText = "Price updates paused while Coin Library is open to avoid CoinGecko API conflicts.";
            ExchangeRateVisibility = Visibility.Collapsed;
        }
        else
        {
            PriceUpdateStatusText = string.Empty;
            ExchangeRateVisibility = Visibility.Visible;
        }
    }

    #endregion Private Methods

    private void MainPage_Unloaded(object sender, RoutedEventArgs e)
    {
        ((Storyboard)Resources["DonateHeartBeat"]).Stop();
    }
}