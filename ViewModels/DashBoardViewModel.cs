using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CryptoPortfolioTracker.Controls;
using CryptoPortfolioTracker.Converters;
using CryptoPortfolioTracker.Dialogs;
using CryptoPortfolioTracker.Enums;
using CryptoPortfolioTracker.Infrastructure;
using CryptoPortfolioTracker.Models;
using CryptoPortfolioTracker.Services;
using CryptoPortfolioTracker.Views;
using Microsoft.UI.Xaml.Controls;
using Serilog;
using Serilog.Core;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Windows.Security.Authentication.Web.Provider;
using WinUI3Localizer;

namespace CryptoPortfolioTracker.ViewModels;

[ObservableRecipient]
public partial class DashboardViewModel : BaseViewModel, IRecipient<DashboardSettingsChangedMessage>, IRecipient<UpdateDashboardMessage>, IRecipient<UpdateProgressValueMessage>, IRecipient<GraphUpdatedMessage>, IRecipient<CurrencyChangedMessage>
{
    private readonly IAppState _appState;

    public Portfolio? CurrentPortfolio => _appState.CurrentPortfolio;
    public static DashboardViewModel? Current { get; private set; }
    private readonly static ILocalizer loc = Localizer.Get();
    public readonly IDashboardService _dashboardService;
    private readonly IGraphService _graphService;
    private readonly IPriceLevelService _priceLevelService;
    private readonly ICapitalFlowService _capitalFlowService;
    public Settings AppSettings => base._appSettings; // expose AppSettings publicly so that it can be used in dialogs called by this ViewModel

    [ObservableProperty] public partial string Glyph { get; set; } = "\uEE47";

    [ObservableProperty] public partial string GlyphPrivacy { get; set; } = "\uE890";

    partial void OnToggleFsModeChanged(FullScreenMode value)
    {
        Glyph = value == FullScreenMode.None ? "\uEE47" : "\uEE49";
    }

    private Func<double, string> labelerYAxis;

    [ObservableProperty] public partial bool IsPrivacyMode { get; set; }

    private string currentGraphSignature;

    partial void OnIsPrivacyModeChanged(bool value)
    {
        GlyphPrivacy = value ? "\uED1A" : "\uE890";
        ApplyPrivacyModeToYAxis();
        AppSettings.AreValuesMasked = value;
        ApplyPrivacyModeToControls();
    }

    [ObservableProperty] public partial FullScreenMode ToggleFsMode { get; set; } = FullScreenMode.None;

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

    public void Receive(UpdateDashboardMessage message)
    {
        if (message is null) return;
        Logger.Information("Received UpdateDashBoard Message");
        _ = UpdateDashboardAsync();
    }
    public void Receive(UpdateProgressValueMessage message)
    {
        if (message is null) return;
        Logger.Information("Received UpdateProgressValue Message");

        ProgressValueGraph = message.ProgressValue;
    }

    public void Receive(GraphUpdatedMessage message)
    {
        if (message is null) return;
        Logger.Information("Received GraphUpdated Message");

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


    /// <summary>  
    /// This method is called by the DashboardView_Loaded event.  
    /// </summary>  
    public void ViewLoading()
    {
        IsPrivacyMode = AppSettings.AreValuesMasked;
    }

    private async Task UpdateDashboardAsync()
    {
        await RefreshHeatMapPoints();
        await GetTop5();
        GetValueGains();
    }

    [RelayCommand]
    private void TogglePrivacyMode()
    {
        IsPrivacyMode = !IsPrivacyMode;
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
    
    [RelayCommand]
    public async Task ShowSettingsDialog()
    {
        var loc = Localizer.Get();
        try
        {
            Logger.Information("Showing DashboardSettings Dialog");

            await _dialogService.ShowAsync<DashboardSettingsDialog, bool>();

        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Failed to show DashboardSettings Dialog");
            await _dialogService.ShowMessageAsync(
                loc.GetLocalizedString("Messages_DashboardSettingsDialogFailed_Title"),
                ex.Message,
                loc.GetLocalizedString("Common_CloseButton"));
        }
    }   


    private void ApplyPrivacyModeToControls()
    {
        ReloadValueGains();
        ReloadGraph();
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

    public async Task RefreshMaBubblesAsync()
    {
        MaRbContent = $"1D {AppSettings.MaType}({AppSettings.MaPeriod})";
        await _dashboardService.RecalculateMaAllCoins();
        if (SelectedHeatMapIndex == 2)
        {
            //SetCustomSeparatorsMa();
            await RefreshHeatMapPoints();
        }
    }
    public async Task RefreshBreakEvenBubbles()
    {
       // await _dashboardService.CalculateMaAllCoins();
        if (SelectedHeatMapIndex == 3)
        {
            //SetCustomSeparatorsMa();
            await RefreshHeatMapPoints();
        }
    }

    public async Task RefreshPortfolioPieAsync()
    {
        var portfolioPie = PieChartControls?.FirstOrDefault(p => string.Equals(p?.Name, "PortfolioPie", StringComparison.OrdinalIgnoreCase));
        if (portfolioPie is not null)
        {
            SetSeriesPie(portfolioPie);
        }
    }

    public async Task RefreshTargetBubblesAsync()
    {
        //RsiRbContent = $"1D RSI({AppSettings.RsiPeriod})";
        if (SelectedHeatMapIndex == 0) 
        {
            //SetCustomSeparatorsTarget();
            //await _dashboardService.EvaluatePriceLevels();
            await SetSeriesHeatMap();
        }
    }
}





















