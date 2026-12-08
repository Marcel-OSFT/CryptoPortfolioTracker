using CommunityToolkit.Mvvm.Messaging;

namespace CryptoPortfolioTracker.ViewModels;

[ObservableRecipient]
public partial class DashboardViewModel : BaseViewModel, IRecipient<DashboardSettingsChangedMessage>, IRecipient<UpdateDashboardMessage>, IRecipient<UpdateProgressValueMessage>, IRecipient<GraphUpdatedMessage>, IRecipient<CurrencyChangedMessage>
{
    #region Public Fields

    public readonly IDashboardService _dashboardService;

    #endregion Public Fields

    #region Private Fields

    private static readonly ILocalizer loc = Localizer.Get();
    private readonly IAppState _appState;

    private readonly ICapitalFlowService _capitalFlowService;
    private readonly IGraphService _graphService;
    private readonly IPriceLevelService _priceLevelService;
    private string currentGraphSignature = string.Empty;
    private Func<double, string> labelerYAxis;

    #endregion Private Fields

    #region Public Properties

    public static DashboardViewModel? Current { get; private set; }
    public Settings AppSettings => base._appSettings;
    public Portfolio? CurrentPortfolio => _appState.CurrentPortfolio;
    [ObservableProperty] public partial string Glyph { get; set; } = "\uEE47";

    // expose AppSettings publicly so that it can be used in dialogs called by this ViewModel
    [ObservableProperty] public partial string GlyphPrivacy { get; set; } = "\uE890";

    [ObservableProperty] public partial bool IsPrivacyMode { get; set; }
    [ObservableProperty] public partial FullScreenMode ToggleFsMode { get; set; } = FullScreenMode.None;

    #endregion Public Properties

    #region Public Constructors

    public DashboardViewModel(IDashboardService dashboardService,
                                IGraphService graphService,
                                IPriceLevelService priceLevelService,
                                IMessenger messenger,
                                ICapitalFlowService capitalFlowService,
                                Settings appSettings,
                                IAppState appState,
                                IDialogService dialogService) : base(appSettings, dialogService, messenger)
    {
        Current = this;
        Logger = Log.Logger.ForContext(Constants.SourceContextPropertyName, typeof(DashboardViewModel).Name.PadRight(22));

        messenger.Register<UpdateDashboardMessage>(this);
        messenger.Register<UpdateProgressValueMessage>(this);
        messenger.Register<GraphUpdatedMessage>(this);
        messenger.Register<CurrencyChangedMessage>(this);
        messenger.Register<DashboardSettingsChangedMessage>(this); //this works with IRecipient<DashboardSettingsChangedMessage> at the top of the class, which is a better way to handle messages than the previous approach of using a lambda expression
        _appState = appState;
        _appState.CurrentPortfolioChanged += async (_, _) =>
        {
            OnPropertyChanged(nameof(CurrentPortfolio));
        };

        _dashboardService = dashboardService;
        _graphService = graphService;
        _priceLevelService = priceLevelService;
        IsPrivacyMode = AppSettings.AreValuesMasked;
        _capitalFlowService = capitalFlowService;

        NetCapitalFlow = _capitalFlowService.GetNetFlowForCurrency();
        labelerYAxis = value => string.Format("{0} {1:N0}", string.Equals(AppSettings.Currency, "eur", StringComparison.OrdinalIgnoreCase) ? "€" : "$", value);
        SetLabelerYAxisCapitalFlow(labelerYAxis);
    }

    #endregion Public Constructors

    #region Public Methods

    public void Receive(UpdateDashboardMessage message)
    {
        if (message is null) return;
        Logger?.Information("Received UpdateDashBoard Message");
        _ = UpdateDashboardAsync();
    }

    public void Receive(UpdateProgressValueMessage message)
    {
        if (message is null) return;
        Logger?.Information("Received UpdateProgressValue Message");

        ProgressValueGraph = message.ProgressValue;
    }

    public void Receive(GraphUpdatedMessage message)
    {
        if (message is null) return;
        Logger?.Information("Received GraphUpdated Message");

        SetValuesGraph();
    }

    public void Receive(CurrencyChangedMessage message)
    {
        if (message is null) return;
        _ = ForceUiUpdateAsync();
    }
    
    public void Receive(DashboardSettingsChangedMessage message)
    {
        if (message == null) return;

        if (message.ChangedSettings.Contains(nameof(Settings.MaPeriod)) || message.ChangedSettings.Contains(nameof(Settings.MaType)))
        {
            _ = RefreshMaBubblesAsync();
        }
        if (message.ChangedSettings.Contains(nameof(Settings.RsiPeriod)))
        {
            _ = RefreshRsiBubblesAsync();
        }
        if (message.ChangedSettings.Contains(nameof(Settings.MaxPieCoins)))
        {
            _ = RefreshPortfolioPieAsync();
        }

        if (message.ChangedSettings.Contains(nameof(Settings.WithinRangePerc)))
        {
            _ = RefreshTargetBubblesAsync();
        }
    }

    public async Task RefreshBreakEvenBubbles()
    {
        if (SelectedHeatMapIndex == 3)
        {
            await RefreshHeatMapPoints();
        }
    }

    public async Task RefreshMaBubblesAsync()
    {
        MaRbContent = $"1D {AppSettings.MaType}({AppSettings.MaPeriod})";
        await _dashboardService.RecalculateMaAllCoins();
        if (SelectedHeatMapIndex == 2)
        {
            await RefreshHeatMapPoints();
        }
    }

    public async Task RefreshPortfolioPieAsync()
    {
        var portfolioPie = PieChartControls?.FirstOrDefault(p => string.Equals(p?.Name, "PortfolioPie", StringComparison.OrdinalIgnoreCase));
        if (portfolioPie is not null)
        {
            await SetSeriesPie(portfolioPie);
        }
    }

    public async Task RefreshRsiBubblesAsync()
    {
        RsiRbContent = $"1D RSI({AppSettings.RsiPeriod})";
        await _dashboardService.RecalculateRsiAllCoins();
        if (SelectedHeatMapIndex == 1)
        {
            await RefreshHeatMapPoints();
        }
    }

    public async Task RefreshTargetBubblesAsync()
    {
        if (SelectedHeatMapIndex == 0)
        {
            await SetSeriesHeatMap();
        }
    }

    /// <summary>
    /// Shows the settings dialog.
    /// </summary>
    [RelayCommand]
    public async Task ShowSettingsDialog()
    {
        try
        {
            Logger?.Information("Showing DashboardSettings Dialog");

            await _dialogService.ShowAsync<DashboardSettingsDialog, bool>();
        }
        catch (Exception ex)
        {
            Logger?.Error(ex, "Failed to show DashboardSettings Dialog");
            await _dialogService.ShowMessageAsync(
                loc.GetLocalizedString("Messages_DashboardSettingsDialogFailed_Title"),
                ex.Message,
                loc.GetLocalizedString("Common_CloseButton"));
        }
    }

    /// <summary>
    /// This method is called by the DashboardView_Loaded event.
    /// </summary>
    public void ViewLoading()
    {
        IsPrivacyMode = AppSettings.AreValuesMasked;
    }

    #endregion Public Methods

    #region Private Methods

    private void ApplyPrivacyModeToControls()
    {
        ReloadValueGains();
        ReloadGraph();
    }

    private void ApplyPrivacyModeToYAxis()
    {
        labelerYAxis = IsPrivacyMode
            ? _ => "****"
            : value => string.Format(
                "{0} {1:N0}",
                string.Equals(AppSettings.Currency, "eur", StringComparison.OrdinalIgnoreCase) ? "€" : "$",
                value);

        SetLabelerYAxisCapitalFlow(labelerYAxis);
    }

    partial void OnIsPrivacyModeChanged(bool value)
    {
        GlyphPrivacy = value ? "\uED1A" : "\uE890";
        ApplyPrivacyModeToYAxis();
        AppSettings.AreValuesMasked = value;
        ApplyPrivacyModeToControls();
    }

    partial void OnToggleFsModeChanged(FullScreenMode value)
    {
        Glyph = value == FullScreenMode.None ? "\uEE47" : "\uEE49";
    }

    [RelayCommand]
    private void TogglePrivacyMode()
    {
        IsPrivacyMode = !IsPrivacyMode;
    }

    private async Task UpdateDashboardAsync()
    {
        await RefreshHeatMapPoints();
        await GetTop5();
        GetValueGains();
    }

    #endregion Private Methods
}