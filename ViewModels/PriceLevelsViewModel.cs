using CommunityToolkit.Mvvm.Messaging;
using System.Collections.ObjectModel;

namespace CryptoPortfolioTracker.ViewModels;

public partial class PriceLevelsViewModel : BaseViewModel, IRecipient<UpdatePricesMessage>
{
    #region Private Fields

    private readonly IAppState _appState;
    private readonly IPriceLevelService _priceLevelService;
    private Func<CoinDisplay, object> currentSortFunc = x => x.PriceLevels.First(t => t.Type == PriceLevelType.TakeProfit).DistanceToValuePerc;
    private SortingOrder currentSortingOrder = SortingOrder.Descending;

    #endregion Private Fields

    #region Public Properties

    [ObservableProperty] public partial long CoinsCount { get; set; }
    [ObservableProperty] public partial string ExplainerText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LoadingVisibility))]
    public partial bool IsLoading { get; set; }

    [ObservableProperty] public partial ObservableCollection<CoinDisplay> ListCoins { get; set; } = new();
    public Visibility LoadingVisibility => IsLoading ? Visibility.Visible : Visibility.Collapsed;
    public string PortfolioName => _appState.CurrentPortfolio.Name;
    [ObservableProperty] public partial string SortGroup { get; set; } = "Library";
    [ObservableProperty] public partial string ViewTitle { get; set; } = string.Empty;

    #endregion Public Properties

    #region Public Constructors

    public PriceLevelsViewModel(IAppState appState, IPriceLevelService priceLevelService, IMessenger messenger, Settings appSettings, IDialogService dialogService) : base(appSettings, dialogService, messenger)
    {
        Logger = Log.Logger.ForContext(Constants.SourceContextPropertyName, typeof(PriceLevelsViewModel).Name.PadRight(22));
        _priceLevelService = priceLevelService;

        messenger.Register<UpdatePricesMessage>(this);
        _appState = appState;
        _appState.CurrentPortfolioChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(PortfolioName));
        };
    }

    #endregion Public Constructors

    #region Public Methods

    public void Receive(UpdatePricesMessage message)
    {
        _ = RefreshCoinsListAsync();
    }

    [RelayCommand(CanExecute = nameof(CanResetPriceLevels))]
    public async Task ResetPriceLevels(CoinDisplay coin)
    {
        Logger?.Information("Deleting price levels for coin {0}", coin.Name);
        var loc = Localizer.Get();
        var domainCoin = ModelMapper.MapToDomain(coin);
        await (await _priceLevelService.ResetPriceLevels(domainCoin))
                    .Match(
                        async updatedCoin =>
                        {
                            await UpdateCoinsList(domainCoin);
                        },
                        async err =>
                        {
                            await _dialogService.ShowMessageAsync(
                                loc.GetLocalizedString("Messages_ResetLevelsFailed_Title"),
                                err.Message,
                                loc.GetLocalizedString("Common_CloseButton"));
                            Logger?.Error(err, "Resetting levels failed");
                        });
    }

    [RelayCommand]
    public async Task ShowAddLevelsDialog(CoinDisplay coin)
    {
        var loc = Localizer.Get();
        Logger?.Information("Showing Price Levels Dialog");
        try
        {
            var domainCoin = ModelMapper.MapToDomain(coin);
            var newPriceLevels = await _dialogService.ShowAsync<AddPriceLevelsDialog, ICollection<PriceLevel>>(new AddPriceLevelsDialogParameters(domainCoin));

            if (newPriceLevels != null)
            {
                Logger?.Information("Adding Price Levels for {0}", coin.Name);
                await (await _priceLevelService.UpdatePriceLevels(domainCoin, newPriceLevels))
                    .Match(
                        async updatedCoin =>
                        {
                            await UpdateCoinsList(updatedCoin);
                        },
                        async err =>
                        {
                            await _dialogService.ShowMessageAsync(
                                loc.GetLocalizedString("Messages_PriceLevelsAddFailed_Title"),
                                err.Message,
                                loc.GetLocalizedString("Common_CloseButton"));
                            Logger?.Error(err, "Adding/Updating Price Levels failed");
                        });
            }
        }
        catch (Exception ex)
        {
            Logger?.Error(ex, "Showing Price Levels Dialog failed");

            await _dialogService.ShowMessageAsync(
                loc.GetLocalizedString("Messages_PriceLevelsDialogFailed_Title"),
                ex.Message,
                loc.GetLocalizedString("Common_CloseButton"));
        }
    }

    [RelayCommand]
    public void SortOnDistanceToBuyLevel(SortingOrder sortingOrder)
    {
        SortList(sortingOrder, x => x.PriceLevels.First(t => t.Type == PriceLevelType.Buy).DistanceToValuePerc);
    }

    [RelayCommand]
    public void SortOnDistanceToEmaLevel(SortingOrder sortingOrder)
    {
        SortList(sortingOrder, x => x.PriceLevels.First(t => t.Type == PriceLevelType.Ema).DistanceToValuePerc);
    }

    [RelayCommand]
    public void SortOnDistanceToStopLevel(SortingOrder sortingOrder)
    {
        SortList(sortingOrder, x => x.PriceLevels.First(t => t.Type == PriceLevelType.Stop).DistanceToValuePerc);
    }

    [RelayCommand]
    public void SortOnDistanceToTpLevel(SortingOrder sortingOrder)
    {
        SortList(sortingOrder, x => x.PriceLevels.First(t => t.Type == PriceLevelType.TakeProfit).DistanceToValuePerc);
    }

    public void Terminate()
    {
        _priceLevelService.ClearCoinsList();
        ListCoins.Clear();
    }

    public async Task ViewLoading()
    {
        try
        {
            ExplainerText = loc.GetLocalizedString("PriceLevels_Explainer");
            ViewTitle = loc.GetLocalizedString("PriceLevels_Title");
            IsLoading = true;

            await Task.Yield();

            await PopulateCoinsList();
        }
        catch (Exception)
        {
            // Your existing error handling
        }
        finally
        {
            IsLoading = false;
        }
    }

    #endregion Public Methods

    #region Private Methods

    private bool CanResetPriceLevels(CoinDisplay coin)
    {
        var item = ListCoins.FirstOrDefault(x => x.Id == coin.Id);
        return item != null && (item.PriceLevels.Any(x => x.Value != 0));
    }

    private async Task PopulateCoinsList()
    {
        var list = (await _priceLevelService.PopulateCoinsList())
            .Select(ModelMapper.MapToDisplay)
            .ToList();

        var sorted = currentSortingOrder == SortingOrder.Ascending
            ? [.. list.OrderBy(currentSortFunc)]
            : list.OrderByDescending(currentSortFunc).ToList();

        ListCoins = [with(sorted)];
        CoinsCount = ListCoins.Count;
    }

    private async Task RefreshCoinsListAsync()
    {
        var refreshedList = (await _priceLevelService.PopulateCoinsListAsync())
            .Select(ModelMapper.MapToDisplay)
            .ToList();

        foreach (var coin in refreshedList)
        {
            UpdateCoinInList(coin);
        }
    }

    private void SortList(SortingOrder sortingOrder, Func<CoinDisplay, object> sortFunc)
    {
        if (ListCoins is null || !ListCoins.Any()) return;

        currentSortFunc = sortFunc;
        currentSortingOrder = sortingOrder;

        if (currentSortingOrder == SortingOrder.Ascending)
        {
            ListCoins = [with(ListCoins.OrderBy(currentSortFunc))];
        }
        else
        {
            ListCoins = [with(ListCoins.OrderByDescending(currentSortFunc))];
        }
    }

    [RelayCommand]
    private void SortOnName(SortingOrder sortingOrder)
    {
        SortList(sortingOrder, x => x.Name);
    }

    private void UpdateCoinInList(CoinDisplay? coin)
    {
        if (coin is null) { return; }
        var existingItem = ListCoins?.FirstOrDefault(x => x.Id == coin.Id);
        if (existingItem != null)
        {
            existingItem.PriceLevels = coin.PriceLevels;
            existingItem.Price = coin.Price;
            existingItem.Change1Month = coin.Change1Month;
            existingItem.Change24Hr = coin.Change24Hr;
        }
    }

    private async Task UpdateCoinsList(Coin coin)
    {
        var updatedCoin = (await _priceLevelService.UpdateCoinsList(coin))
            .Select(ModelMapper.MapToDisplay)
            .SingleOrDefault();

        UpdateCoinInList(updatedCoin);
    }

    #endregion Private Methods
}