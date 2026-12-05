
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.WinUI;
using CryptoPortfolioTracker.Controls;
using CryptoPortfolioTracker.Dialogs;
using CryptoPortfolioTracker.Enums;
using CryptoPortfolioTracker.Infrastructure.Response.Coins;
using CryptoPortfolioTracker.Models;
using CryptoPortfolioTracker.Services;
using CryptoPortfolioTracker.Views;
using LanguageExt;
using LanguageExt.Common;
using LiveChartsCore.Kernel;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Serilog;
using Serilog.Core;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics.Tracing;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Windows.Devices.Sms;
using WinUI3Localizer;

namespace CryptoPortfolioTracker.ViewModels;


public interface IAssetOrderViewModel
{
    event EventHandler? AssetOrderChanged;
}


[ObservableRecipient]
public sealed partial class AssetsViewModel : BaseViewModel, IRecipient<UpdatePricesMessage>, IRecipient<PortfolioConnectionChangedMessage>, IRecipient<CurrencyChangedMessage>, IAssetOrderViewModel
{
    private readonly IAssetService _assetService;
    private readonly ITransactionService _transactionService;
    private readonly IAccountService _accountService;

    private readonly ICapitalFlowService _capitalFlowService;
    private readonly IAppState _appState;

    public string PortfolioName => _appState.CurrentPortfolio?.Name ?? string.Empty;
    public Settings AppSettings  => base._appSettings; // expose AppSettings publicly so that it can be used in dialogs called by this ViewModel
    
    private readonly IGraphService _graphService;

    [ObservableProperty] public partial string SortGroup { get; set; }
    [ObservableProperty] public partial List<DataPoint> ChartData { get; private set; }
    [ObservableProperty] public partial AssetTotalsDisplay? SelectedAsset { get; set; } = null;
    private AssetAccount? selectedAccount = null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ShowTransactionDialogToAddCommand))]
    public partial bool IsAssetsExtendedView { get; set; } = false;
    private SortingOrder currentSortingOrder;
    private Func<AssetTotalsDisplay, object> currentSortFunc;
    [ObservableProperty] public partial string GlyphPrivacy { get; set; } = "\uE890";
    [ObservableProperty] public partial bool IsPrivacyMode { get; set; }
    [ObservableProperty] public partial string ExplainerText { get; set; }
    [ObservableProperty] public partial string ViewTitle { get; set; }
    public string Currency => _appState.Currency ?? "usd";

    partial void OnIsPrivacyModeChanged(bool value)
    {
        GlyphPrivacy = value ? "\uED1A" : "\uE890";
        AppSettings.AreValuesMasked = value;
        MaskRelatedUiRefresh();
        ReloadTotals();
    }

    [ObservableProperty] public partial double TotalPortfolioValue { get; set; }
    [ObservableProperty] public partial double TotalCostBase { get; set; }
    [ObservableProperty] public partial double TotalPnlPerc { get; set; }
    [ObservableProperty] public partial long VisibleAssetsCount { get; set; }
    [ObservableProperty] public partial bool IsBlankInstall { get; set; }
    [ObservableProperty] public partial CapitalFlowData CapitalFlow { get; set; }
    [ObservableProperty] public partial ObservableCollection<AssetAccount>? ListAssetAccounts { get; set; } = new ObservableCollection<AssetAccount>();
    [ObservableProperty] public partial ObservableCollection<AssetTotalsDisplay>? ListAssetTotals { get; set; } = new ObservableCollection<AssetTotalsDisplay>();
    [ObservableProperty] public partial ObservableCollection<TransactionDisplay>? ListAssetTransactions { get; set; } = new ObservableCollection<TransactionDisplay>();
    [ObservableProperty] public partial ObservableCollection<TransactionDisplay>? ListTransactions { get; set; } = new ObservableCollection<TransactionDisplay>();

    [ObservableProperty] public partial List<TransactionDateTimePoint> InComingTransactionsDataPoints { get; set; } = new List<TransactionDateTimePoint>();
    [ObservableProperty] public partial List<TransactionDateTimePoint> OutGoingTransactionsDataPoints { get; set; } = new List<TransactionDateTimePoint>();

    [ObservableProperty] public partial int? SelectedAccountId { get; set; }
    [ObservableProperty] public partial string? SelectedAssetApiId { get; set; }
    [ObservableProperty] public partial int SelectedAssetDetailTabIndex { get; set; }
    [ObservableProperty] public partial bool IsHidingZeroBalances { get; set; }

    partial void OnIsHidingZeroBalancesChanged(bool oldValue, bool newValue)
    {
        _assetService.IsHidingZeroBalances = newValue;
    }

    [ObservableProperty] public partial Visibility SearchBoxVisibility { get; set; } = Visibility.Collapsed;

    partial void OnCapitalFlowChanged(CapitalFlowData value)
    {
        _capitalFlowService.GetNetFlowForCurrency();
    }

    public event EventHandler? AssetOrderChanged;
    private void RaiseAssetOrderChanged()
    {
        AssetOrderChanged?.Invoke(this, EventArgs.Empty);
    }

    public AssetsViewModel(IGraphService graphService, 
                            IAssetService assetService, 
                            IAccountService accountService, 
                            IAppState appState,
                            ITransactionService transactionService, 
                            IMessenger messenger, 
                            ICapitalFlowService capitalFlowService,
                            IDialogService dialogService,
                            Settings settings) : base (settings, dialogService, messenger)
    {
        Logger = Log.Logger.ForContext(Constants.SourceContextPropertyName, typeof(AssetsViewModel).Name.PadRight(22));

        messenger.Register<UpdatePricesMessage>(this);
        messenger.Register<PortfolioConnectionChangedMessage>(this);
        messenger.Register<CurrencyChangedMessage>(this);
        
        _assetService = assetService;
        _transactionService = transactionService;
        _graphService = graphService;
        _accountService = accountService;
        _capitalFlowService = capitalFlowService;
        _appState = appState;
        _appState.CurrentPortfolioChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(PortfolioName));
            // reload data if needed
        };

        InitializeView();

    }

    public void Receive(UpdatePricesMessage message)
    {
        if (message is null) return;
        _ = RefreshDataAsync();
    }

    public void Receive(PortfolioConnectionChangedMessage message)
    {
        if (message is null) return;
        OnPropertyChanged(nameof(PortfolioName)); // Refreshes portfolioName in case Portfolio has switched.
    
    }

    public void Receive(CurrencyChangedMessage message)
    {
        if (message is null) return;
        OnPropertyChanged(nameof(Currency));
    }

    /// <summary>
    /// Initialize async task is called from the View_Loaded event of the associated View
    /// this to prevent to have it called from the ViewModels constructor
    /// </summary>
    private async Task InitializeView()
    {
        SortGroup = "Assets";
        currentSortFunc = x => x.MarketValue;
        currentSortingOrder = SortingOrder.Descending;
        IsHidingZeroBalances = AppSettings.IsHidingZeroBalances;
        _assetService.IsHidingZeroBalances = IsHidingZeroBalances;
        CapitalFlow = _capitalFlowService.CapitalFlow;
        IsPrivacyMode = AppSettings.AreValuesMasked;
        ExplainerText = loc.GetLocalizedString("Assets_Explainer");
        ViewTitle = loc.GetLocalizedString("Assets_Title");
    }

    
    public async Task ViewLoading()
    {
        await LoadViewDataAsync();
    }

    private async Task LoadViewDataAsync()
    {
        await PopulateAssetTotalsList();
        await GetPortfolioTotals();


        //Todo: remove this
        //_ = await _dialogService.ShowAsync<MarketChartMergeDialog, bool>();


    }
    private async Task RefreshDataAsync()
    {
        await RefreshAssetTotalsList(currentSortingOrder, currentSortFunc);
        await GetPortfolioTotals();
    }

    private async Task GetPortfolioTotals()
    {
        TotalPortfolioValue = 0;
        TotalCostBase = 0;
        TotalPnlPerc = 0;
        TotalPortfolioValue = _assetService.GetTotalsAssetsValue();
        TotalCostBase = _assetService.GetTotalsAssetsCostBase();
        TotalPnlPerc = _assetService.GetTotalsAssetsPnLPerc();
        VisibleAssetsCount = _assetService.GetVisibleAssetsCount();
        await _assetService.CalculateYearlyCapitalFlow();
    }


    /// <summary>
    /// ReleaseDataSource async task is called from the View_UnLoaded event of the associated View
    /// </summary>
    public void Terminate()
    {
        selectedAccount = null;
        SelectedAsset = null;
        IsAssetsExtendedView = false;
        
    }

    private void ReloadTotals()
    {
        OnPropertyChanged(nameof(TotalPortfolioValue));
        OnPropertyChanged(nameof(TotalCostBase));

    }

    private void MaskRelatedUiRefresh()
    {
        var temp0 = ListAssetAccounts;
        ListAssetAccounts = null;
        ListAssetAccounts = temp0;

        var temp1 = ListAssetTransactions;
        ListAssetTransactions = null;
        ListAssetTransactions = temp1;

        var temp2 = ListAssetTotals;
        ListAssetTotals = null;
        ListAssetTotals = temp2;
    }

    [RelayCommand]
    public void ToggleSearch(bool? isChecked)
    {
        SearchBoxVisibility = isChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    [RelayCommand]
    public void SortOnName(SortingOrder sortingOrder)
    {
        SortList(sortingOrder, x => x.Coin.Name);
    }


    [RelayCommand]
    public void SortOn24Hour(SortingOrder sortingOrder)
    {
        SortList(sortingOrder, x => x.Coin.Change24Hr);
        
    }

    [RelayCommand]
    public void SortOn1Month(SortingOrder sortingOrder)
    {
        SortList(sortingOrder, x => x.Coin.Change1Month);
        
    }

    [RelayCommand]
    public void SortOnMarketValue(SortingOrder sortingOrder)
    {
        SortList(sortingOrder, x => x.MarketValue);
        
    }

    [RelayCommand]
    public void SortOnCostBase(SortingOrder sortingOrder)
    {
        SortList(sortingOrder, x => x.CostBase);
        
    }

    [RelayCommand]
    public void SortOnNetInvestment(SortingOrder sortingOrder)
    {
        SortList(sortingOrder, x => x.NetInvestment);
        
    }

    [RelayCommand]
    public void SortOnPnL(SortingOrder sortingOrder)
    {
        SortList(sortingOrder, x => x.ProfitLoss);
        
    }

    [RelayCommand]
    public void SortOnPnLPerc(SortingOrder sortingOrder)
    {
        SortList(sortingOrder, x => x.ProfitLossPerc);
        
    }

    [RelayCommand]
    public void SortOnNetPnLPerc(SortingOrder sortingOrder)
    {
        SortList(sortingOrder, x => x.NetProfitLossPerc);
        
    }

    private void SortList(SortingOrder sortingOrder, Func<AssetTotalsDisplay, object> sortFunc)
    {
        if (ListAssetTotals is null || ListAssetTotals.Count == 0) return;

        currentSortFunc = sortFunc;
        currentSortingOrder = sortingOrder;

        if (currentSortingOrder == SortingOrder.Ascending)
        {
            ListAssetTotals = [with(ListAssetTotals.OrderBy(currentSortFunc))];
        }
        else
        {
            ListAssetTotals = [with(ListAssetTotals.OrderByDescending(currentSortFunc))];
        }
    }


    [RelayCommand]
    public async Task AssetItemClicked(AssetTotalsDisplay clickedAsset)
    {
        //new item clicked and selected ?
        if (SelectedAsset is null || SelectedAsset.Coin.Id != clickedAsset.Coin.Id)
        {
            await ShowDetailsTabView(clickedAsset);
        }
        //clicked already selected item
        else 
        {
            if (!IsAssetsExtendedView)
            {
                await ShowDetailsTabView(clickedAsset);
            }
            else
            {
                ClearAccountsAndTransactions();
            }
        }
    }


    //public async Task ShowAccountsAndTransactions(AssetTotalsDisplay? clickedAsset = null)
    //{
    //    if (clickedAsset == null) return;

    //    var result = await PopulateAccountsByAssetList(clickedAsset.Coin.Id);
    //    if (result != null && result.Count != 0)
    //    {
    //        var firstAccount = result[0];
    //        if (firstAccount is not null)
    //        {
    //            await PopulateTransactionsByAssetList(firstAccount.AssetId);
    //        }
    //    }
    //    //get the chartData for the ChartsControl
    //    ChartData = await _graphService.GetChartDataForAsset(clickedAsset.Coin.ApiId, _appState.Currency);

    //    SelectedAsset = clickedAsset;
    //    IsAssetsExtendedView = true;
    //}

    public async Task ShowDetailsTabView(AssetTotalsDisplay? clickedAsset = null)
    {
        if (clickedAsset == null) return;
        SelectedAsset = clickedAsset;

        //*** Tab 0 = Chart, Tab 1 = Transactions by Account, Tab 3 = Transactions by Coin
        ChartData = await _graphService.GetChartDataForAsset(SelectedAsset.Coin.ApiId, _appState.Currency);

        ListTransactions = [with((await _transactionService.GetTransactionsByCoin(SelectedAsset.Coin.Id))
            .Select(ModelMapper.MapToDisplay)
            .ToList())];

        ListAssetAccounts = [with((await _accountService.PopulateAccountsByAssetList(SelectedAsset.Coin.Id)).ToList())];

        SelectedAccountId = ListAssetAccounts.FirstOrDefault()?.AssetId;

        if (ListAssetAccounts != null && ListAssetAccounts.Count > 0)
        {
            var firstAccount = ListAssetAccounts[0];
            if (firstAccount is not null)
            {
                ListAssetTransactions = [with((await _transactionService.GetTransactionsByAsset(firstAccount.AssetId))
                    .Select(ModelMapper.MapToDisplay)
                    .ToList())];
            }
        }
        //get the data regarding In and Out transactions for the ChartsControl

        var inComingTransactions = GetTransactionsWithDirection(MutationDirection.In, SelectedAsset.Coin.Id);
        var outGoingTransactions = GetTransactionsWithDirection(MutationDirection.Out, SelectedAsset.Coin.Id);

        InComingTransactionsDataPoints = BuildTransactionDataPoints(inComingTransactions, MutationDirection.In);
        OutGoingTransactionsDataPoints = BuildTransactionDataPoints(outGoingTransactions, MutationDirection.Out);

        IsAssetsExtendedView = true;
    }

    private List<TransactionDateTimePoint> BuildTransactionDataPoints(List<TransactionDisplay> transactions, MutationDirection direction)
    {
        var valuesByDate = ChartData
            .GroupBy(point => point.Date)
            .ToDictionary(group => group.Key, group => group.Last().GetValue(Currency));

        var points = new List<TransactionDateTimePoint>();

        foreach (var dailyGroup in transactions.GroupBy(transaction => DateOnly.FromDateTime(transaction.TimeStamp)))
        {
            if (!valuesByDate.TryGetValue(dailyGroup.Key, out var value)) continue;

            var dailyTransactions = dailyGroup.ToList();
            var summary = string.Join(", ", dailyTransactions
                .GroupBy(transaction => transaction.Details.TransactionType)
                .OrderBy(typeGroup => typeGroup.Key)
                .Select(typeGroup => $"{typeGroup.Key}: {typeGroup.Count()}"));

            var directionName = direction == MutationDirection.In ? loc.GetLocalizedString("AssetsChart_Incoming") : loc.GetLocalizedString("AssetsChart_Outgoing");
            var hourOffset = direction == MutationDirection.In ? 6 : 18;

            points.Add(new TransactionDateTimePoint
            {
                DateTime = dailyGroup.Key.ToDateTime(TimeOnly.MinValue).AddHours(hourOffset),
                Value = value,
                ToolTipContent = $"{dailyTransactions.Count} transaction(s)\n{summary}"
            });
        }

        return points;
    }

    private List<TransactionDisplay> GetTransactionsWithDirection(MutationDirection direction, int coinId)
    {
        if (SelectedAsset is null || ListTransactions is null) return [];

        return ListTransactions
            .Where(transaction =>
                transaction.Details.TransactionType != TransactionKind.Transfer &&
                transaction.Mutations.Any(mutation =>
                    mutation.Direction == direction &&
                    mutation.Asset.Coin.Id == coinId))
            .ToList();
    }





    [RelayCommand]
    public async Task AccountItemClicked(AssetAccount clickedAccount)
    {
        //new item clicked and selected?
        if (selectedAccount == null || selectedAccount.AssetId != clickedAccount.AssetId)
        {
            ListAssetTransactions = [with((await _transactionService.GetTransactionsByAsset(clickedAccount.AssetId))
                    .Select(ModelMapper.MapToDisplay)
                    .ToList())];
        }
        selectedAccount = clickedAccount;
    }

    

    [RelayCommand(CanExecute = nameof(CanShowTransactionDialogToAdd))]
    public async Task ShowTransactionDialogToAdd()
    {
        var loc = Localizer.Get();
        try
        {
            Logger.Information("Showing Transaction Dialog for Adding");

            var transaction = await _dialogService.ShowAsync<TransactionDialog, Transaction>(new TransactionDialogParameters(DialogAction.Add, null));

            if (transaction != null)
            {
                Logger.Information("Adding a new Transaction - {0}", transaction.Details.TransactionType);
                await (await _transactionService.AddTransaction(transaction))
                    .Match(Succ: async newAsset =>
                    {
                        await UpdateListAssetTotals(transaction);
                        //check if new transaction is anti-dated
                        if (transaction.TimeStamp.Date < DateTime.Now.Date)
                        {
                            await _graphService.RegisterModification(transaction, null);
                        }
                    },
                        Fail: async err =>
                        { 
                            await _dialogService.ShowMessageAsync(
                            loc.GetLocalizedString("Messages_TransactionAddFailed_Title"),
                            err.Message,
                            loc.GetLocalizedString("Common_CloseButton"));
                            Logger.Error(err, "Adding Transaction failed");
                        });
                await _assetService.CalculateAssetsTotalValues();
            }
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Failed to show Transaction Dialog");
            await _dialogService.ShowMessageAsync(
                loc.GetLocalizedString("Messages_TransactionDialogFailed_Title"),
                ex.Message,
                loc.GetLocalizedString("Common_CloseButton"));
        }
        
    }
    private bool CanShowTransactionDialogToAdd()
    {
        return _accountService.HasAtLeastOneAccount() && !IsAssetsExtendedView;
    }

    [RelayCommand]
    public async Task ShowTransactionDialogToEdit(TransactionDisplay transactionToEdit)
    {
        var domainTransactionToEdit = ModelMapper.MapToDomain(transactionToEdit);
        var loc = Localizer.Get();
        try
        {
            Logger.Information("Showing Transaction Dialog for Editing");
            var modifiedTransaction = await _dialogService.ShowAsync<TransactionDialog, Transaction>(new TransactionDialogParameters(DialogAction.Edit, domainTransactionToEdit));

            if (modifiedTransaction != null)
            {
                Logger.Information("Editing Transaction ({0}) - {1}", transactionToEdit.Id, transactionToEdit.Details.TransactionType);
                await (await _transactionService.EditTransaction(modifiedTransaction, domainTransactionToEdit))
                        .Match(Succ: async newAsset =>
                        {
                            await UpdateListAssetTotals(modifiedTransaction);
                            await UpdateListAssetAccount(modifiedTransaction);
                            await UpdateListAssetTransactions(modifiedTransaction);
                            RaiseAssetOrderChanged(); //*** this will keep the selected item in view

                            await _graphService.RegisterModification(modifiedTransaction, domainTransactionToEdit);
                        },
                            Fail: async err =>
                            {
                                await _dialogService.ShowMessageAsync(
                                loc.GetLocalizedString("Messages_TransactionUpdateFailed_Title"),
                                err.Message,
                                loc.GetLocalizedString("Common_CloseButton"));
                                Logger.Error(err, "Editing Transaction failed");
                            });
                await _assetService.CalculateAssetsTotalValues();
            }
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Failed to show Transaction Dialog");

            await _dialogService.ShowMessageAsync(
                loc.GetLocalizedString("Messages_TransactionDialogFailed_Title"),
                ex.Message,
                loc.GetLocalizedString("Common_CloseButton"));
        }
    }

    [RelayCommand]
    public async Task DeleteTransaction(TransactionDisplay transaction)
    {
        var loc = Localizer.Get();
        var domainTransaction = ModelMapper.MapToDomain(transaction);
        try
        {
            Logger.Information("Deletion Request for Transaction ({0}) - {1}", transaction.Id, transaction.Details.TransactionType);

            var dlgResult = await _dialogService.ShowMessageAsync(
                loc.GetLocalizedString("Messages_TransactionDelete_Title"),
                loc.GetLocalizedString("Messages_TransactionDelete_Msg"),
                loc.GetLocalizedString("Common_ConfirmButton"),
                loc.GetLocalizedString("Common_CancelButton"));


            if (dlgResult == ContentDialogResult.Primary)
            {
                Logger.Information("Deleting Transaction");

                await (await _transactionService.DeleteTransaction(domainTransaction))
                         .Match(Succ: async s =>
                         {
                             await RemoveFromListAssetTransactions(domainTransaction);
                             await UpdateListAssetAccount(domainTransaction);
                             await UpdateListAssetTotals(domainTransaction);
                             RaiseAssetOrderChanged(); //*** this will keep the selected item in view
                             await _graphService.RegisterModification(domainTransaction);
                         },
                            Fail: async err =>
                            {
                                await _dialogService.ShowMessageAsync(
                                    loc.GetLocalizedString("Messages_TransactionDeleteFailed_Title"),
                                    err.Message,
                                    loc.GetLocalizedString("Common_CloseButton"));
                                Logger.Error(err, "Deleting Transaction failed");

                            });
            }
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Deleting Transaction failed");

            await _dialogService.ShowMessageAsync(
                loc.GetLocalizedString("Messages_TransactionDeleteFailed_Title"),
                ex.Message,
                loc.GetLocalizedString("Common_CloseButton"));
        }
    }

   

    [RelayCommand]
    public async Task HideZeroBalances(bool param)
    {
        IsHidingZeroBalances = param;
        await PopulateAssetTotalsList();
        VisibleAssetsCount = _assetService.GetVisibleAssetsCount();
    }

    [RelayCommand]
    private void TogglePrivacyMode()
    {
        IsPrivacyMode = !IsPrivacyMode;
    }

    [RelayCommand]
    public async Task ShowSettingsDialog()
    {
        var loc = Localizer.Get();
        try
        {
            Logger.Information("Showing PortfolioSettings Dialog");
            await _dialogService.ShowAsync<PortfolioSettingsDialog, bool>();

        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Failed to show PortfolioSettings Dialog");
            await _dialogService.ShowMessageAsync(
                loc.GetLocalizedString("Messages_PortfolioSettingsDialogFailed_Title"),
                ex.Message,
                loc.GetLocalizedString("Common_CloseButton"));
        }
    }

    private async Task PopulateAssetTotalsList()
    {
        var list = (await _assetService.PopulateAssetTotalsList())
                .Select(ModelMapper.MapToDisplay)
                .ToList();
       
        var sorted = currentSortingOrder == SortingOrder.Ascending
            ? [.. list.OrderBy(currentSortFunc)]
            : list.OrderByDescending(currentSortFunc).ToList();

        ListAssetTotals = [with(sorted)];
        IsBlankInstall = ListAssetTotals.Count == 0;
    }

    private async Task<ObservableCollection<AssetAccount>> PopulateAccountsByAssetList(int coinId)
    {
        var list = (await _accountService.PopulateAccountsByAssetList(coinId)).ToList();

        ListAssetAccounts = [with(list)];

        SelectedAccountId = ListAssetAccounts.FirstOrDefault()?.AssetId;
        return ListAssetAccounts;
    }

    //public async Task PopulateTransactionsByAssetList(int accountId)
    //{
    //    var list = (await _transactionService.PopulateTransactionsByAssetList(accountId))
    //            .Select(ModelMapper.MapToDisplay)
    //            .ToList();

    //    ListAssetTransactions = [with(list)];
    //}

    private async Task RefreshAssetTotalsList(SortingOrder currentSortingOrder, Func<AssetTotalsDisplay, object> currentSortFunc)
    {
        if (ListAssetTotals is null || ListAssetTotals.Count == 0) { return;  }

        var selectedApiId = SelectedAssetApiId; // store the selected asset API ID before updating the list
        
        var refreshedList = (await _assetService.PopulateAssetTotalsList()).Select(ModelMapper.MapToDisplay).ToList();

        foreach (var item in refreshedList)
        {
            // Find the corresponding item in the existing collection and update its properties
            var existingItem = ListAssetTotals?.FirstOrDefault(x => x.Coin.Id == item.Coin.Id);
            if (existingItem != null)
            {
                existingItem.Coin.Price = item.Coin.Price;
                existingItem.Coin.Change1Month = item.Coin.Change1Month;
                existingItem.Coin.Change24Hr = item.Coin.Change24Hr;
                existingItem.Coin.IsMissingFromSource = item.Coin.IsMissingFromSource;

                existingItem.MarketValue = item.MarketValue;
                existingItem.ProfitLoss = item.ProfitLoss;
                existingItem.ProfitLossPerc = item.ProfitLossPerc;
                existingItem.NetProfitLossPerc = item.NetProfitLossPerc;
            }
        }

        var copy = new List<AssetTotalsDisplay>(ListAssetTotals);
        var sorted = currentSortingOrder == SortingOrder.Ascending
            ? [.. copy.OrderBy(currentSortFunc)]
            : copy.OrderByDescending(currentSortFunc).ToList();

        await CollectionReorderHelper.ApplyOrderedSequence(ListAssetTotals, sorted, x => x.Coin.Id, IsAssetsExtendedView);

        if (!string.IsNullOrEmpty(selectedApiId))
        {
            var selectedItem = ListAssetTotals.FirstOrDefault(x => x.Coin.ApiId == selectedApiId);

            SelectedAssetApiId = selectedItem?.Coin.ApiId;
        }

        if (IsAssetsExtendedView)
        {
            RaiseAssetOrderChanged(); //*** this will keep the selected item in view
        }
    }

    private async Task UpdateListAssetTotals(Transaction transaction)
    {
        var selectedApiId = SelectedAssetApiId; // store the selected asset API ID before updating the list
        //*** execute update also in the assetService
        await _assetService.UpdateListAssetTotals(transaction);

        (Coin assetToRemove, AssetTotalsDisplay assetToAdd, List<AssetTotalsDisplay> assetsToUpdate) = await ResolveAffectedAssets(transaction);

        if (assetToRemove is not null)
        {
            var item = ListAssetTotals.SingleOrDefault(x => x.Coin.Id == assetToRemove.Id);
            if (item is not null)
            {
                ListAssetTotals.Remove(item);
            }
            if (item.Coin.ApiId == selectedApiId )
            {
                selectedApiId = string.Empty;
                SelectedAssetApiId = string.Empty;
                ClearAccountsAndTransactions();
            }
            VisibleAssetsCount = ListAssetTotals.Count;
            IsBlankInstall = VisibleAssetsCount == 0;
        }

        if (assetToAdd is not null)
        {
            ListAssetTotals.Add(assetToAdd);
            VisibleAssetsCount = ListAssetTotals.Count;
            IsBlankInstall = VisibleAssetsCount == 0;
        }

        if (assetsToUpdate is not null && assetsToUpdate.Count != 0)
        {
            await ReplaceOrAddUpdatedItems(ListAssetTotals, assetsToUpdate, x => x.Coin.Id);
            if (!string.IsNullOrEmpty(selectedApiId))
            {
                var selectedItem = ListAssetTotals.FirstOrDefault(x => x.Coin.ApiId == selectedApiId);

                SelectedAssetApiId = selectedItem?.Coin.ApiId;
            }
        }
    }

    private async Task UpdateListAssetTransactions(Transaction modifiedTransaction)
    {
        var updatedList = (await _transactionService.UpdateListAssetTransactions(modifiedTransaction))
            .Select(ModelMapper.MapToDisplay)
            .ToList();

        await ReplaceOrAddUpdatedItems(ListAssetTransactions, updatedList, x => x.Id);
        await ReplaceOrAddUpdatedItems(ListTransactions, updatedList, x => x.Id);
    }

    private async Task RemoveFromListAssetTransactions(Transaction removedTransaction)
    {
        await _transactionService.RemoveFromListAssetTransactions(removedTransaction);

        var transactionToDelete = ListAssetTransactions.FirstOrDefault(x => x.Id == removedTransaction.Id);
        ListAssetTransactions.Remove(transactionToDelete);
        
        transactionToDelete = ListTransactions.FirstOrDefault(x => x.Id == removedTransaction.Id);
        ListTransactions.Remove(transactionToDelete);
    }

    private async Task<(Coin? Remove, AssetTotalsDisplay? Add, List<AssetTotalsDisplay> Update)> ResolveAffectedAssets(Transaction transaction)
    {
        var affectedCoins = transaction.Mutations
            .Select(x => x.Asset.Coin)
            .DistinctBy(x => x.Id)
            .ToList();

        var affectedIds = affectedCoins.Select(x => x.Id).ToHashSet();
        var existingAssets = ListAssetTotals
            .Where(x => affectedIds.Contains(x.Coin.Id))
            .ToList();

        var existingIds = existingAssets.Select(x => x.Coin.Id).ToHashSet();
        var contextAssets = _assetService.GetAffectedAssetsFromContext(affectedIds);
        var contextIds = contextAssets.Select(x => x.Coin.Id).ToHashSet();

        var assetToRemove = affectedCoins.FirstOrDefault(x => !contextIds.Contains(x.Id));

        AssetTotalsDisplay? assetToAdd = null;
        var assetToCreate = contextAssets.FirstOrDefault(x => !existingIds.Contains(x.Coin.Id));

        if (assetToCreate is not null)
        {
            var result = await _assetService.GetAssetTotalsByCoinFromContext(assetToCreate.Coin);
            assetToAdd = ModelMapper.MapToDisplay(result.IfFail(_ => new()));
        }

        var assetsToUpdate = new List<AssetTotalsDisplay>();
        foreach (var asset in existingAssets.Where(x => contextIds.Contains(x.Coin.Id)))
        {
            var domainAsset = ModelMapper.MapToDomain(asset);
            var result = await _assetService.GetAssetTotalsByCoinFromContext(domainAsset.Coin);
            assetsToUpdate.Add(ModelMapper.MapToDisplay(result.IfFail(_ => new())));
        }

        return (assetToRemove, assetToAdd, assetsToUpdate);
    }


    private async Task<(AssetAccount? Remove, AssetAccount? Add, List<AssetAccount> Update)> ResolveAffectedAssetAccounts(Transaction transaction)
    {
        //*** get required info
        var affectedAssetAccountIds = transaction.Mutations
            .Select(x => x.Asset.Id).ToHashSet();

        var contextAssetAccounts = (await _accountService.GetAssetAccountsByIds(affectedAssetAccountIds)).IfFail(_ => []);
        var contextAssetAccountIds = contextAssetAccounts.Select(x => x.AssetId).ToHashSet();


        var existingAssetAccounts = ListAssetAccounts
            .Where(x => affectedAssetAccountIds.Contains(x.AssetId))
            .ToList();

        var existingAssetAccountIds = existingAssetAccounts.Select(x => x.AssetId).ToHashSet();

        //*** now we can determine Remove, Add and Update portions
        var assetAccountToRemove = existingAssetAccounts.FirstOrDefault(x => !contextAssetAccountIds.Contains(x.AssetId));
        var assetAccountToAdd = contextAssetAccounts.FirstOrDefault(x => !existingAssetAccountIds.Contains(x.AssetId));

        var assetAccountsToUpdate = new List<AssetAccount>();
        foreach (var assetAccount in existingAssetAccounts.Where(x => contextAssetAccountIds.Contains(x.AssetId)))
        {
            var updatedResult = contextAssetAccounts.FirstOrDefault(x => x.AssetId == assetAccount.AssetId);
            if (updatedResult is not null)
            {
                assetAccountsToUpdate.Add(updatedResult);
            }
        }

        return (assetAccountToRemove, assetAccountToAdd, assetAccountsToUpdate);
    }



    private async Task UpdateListAssetAccount(Transaction transaction)
    {
        var selectedId = SelectedAccountId;
        // execute update also on the accountService
        await _accountService.UpdateListAssetAccount(transaction);


        (AssetAccount? toRemove, AssetAccount? toAdd, List<AssetAccount> toUpdate) = await ResolveAffectedAssetAccounts(transaction);

        if (toRemove is not null)
        {
            var item = ListAssetAccounts.FirstOrDefault(x => x.AssetId == toRemove.AssetId);
            if (item is not null)
            {
                ListAssetAccounts.Remove(toRemove);
            }
            if ( toRemove.AssetId == selectedId)
            {
                SelectedAccountId = ListAssetAccounts.FirstOrDefault()?.AssetId;
            }

        }
        if (toAdd is not null)
        {
            ListAssetAccounts.Add(toAdd);
        }
        if (toUpdate is not null && toUpdate.Count != 0)
        {
            await ReplaceOrAddUpdatedItems(ListAssetAccounts, toUpdate, x => x.AssetId);
            if (selectedId.HasValue)
            {
                var selectedItem = ListAssetAccounts.FirstOrDefault(x => x.AssetId == selectedId.Value);
                SelectedAccountId = selectedItem?.AssetId;
            }
        }
    }

    private void ClearAccountsAndTransactions()
    {
        _accountService.ClearAccountsByAssetList();
        _transactionService.ClearAssetTransactionsList();

        ListAssetAccounts?.Clear();
        ListAssetTransactions?.Clear();
        ListTransactions?.Clear();
        ChartData.Clear();

        IsAssetsExtendedView = false;

    }

}


