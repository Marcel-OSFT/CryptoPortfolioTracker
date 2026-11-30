using CommunityToolkit.Mvvm.Messaging;
using LanguageExt;
using System.Collections.ObjectModel;

namespace CryptoPortfolioTracker.ViewModels;

public interface IAccountOrderViewModel
{
    #region Public Events

    event EventHandler? AccountOrderChanged;

    #endregion Public Events
}

public sealed partial class AccountsViewModel : BaseViewModel, IRecipient<UpdatePricesMessage>, IAccountOrderViewModel
{
    #region Private Fields

    private readonly IAccountService _accountService;
    private readonly IAppState _appState;
    private readonly IAssetService _assetService;
    private Func<AssetTotalsDisplay, object> currentSortFunc;
    private SortingOrder currentSortingOrder;

    #endregion Private Fields

    #region Public Events

    public event EventHandler? AccountOrderChanged;

    #endregion Public Events

    #region Public Properties

    public static AccountsViewModel Current { get; private set; }
    [ObservableProperty] public partial int AccountsCount { get; set; }

    public Settings AppSettings => base._appSettings;

    [ObservableProperty] public partial string ExplainerText { get; set; }

    [ObservableProperty] public partial string GlyphPrivacy { get; set; } = "\uE890";

    [ObservableProperty] public partial bool IsAssetsExtendedView { get; set; } = false;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ShowAccountDialogToAddCommand))]
    public partial bool IsExtendedView { get; set; } = false;

    public bool IsHidingZeroBalances => _assetService.IsHidingZeroBalances;

    [ObservableProperty] public partial bool IsPrivacyMode { get; set; }

    [ObservableProperty] public partial ObservableCollection<AccountDisplay> ListAccounts { get; set; } = new();

    [ObservableProperty] public partial ObservableCollection<AssetTotalsDisplay>? ListAssetTotals { get; set; } = new ObservableCollection<AssetTotalsDisplay>();

    public string PortfolioName => _appState.CurrentPortfolio?.Name ?? string.Empty;

    [ObservableProperty] public partial Visibility SearchBoxVisibility { get; set; } = Visibility.Collapsed;

    public AccountDisplay? SelectedAccount { get; set; } = null;

    [ObservableProperty] public partial int? SelectedAccountId { get; set; }

    [ObservableProperty] public partial string? SelectedAssetApiId { get; set; }

    // expose AppSettings publicly so that it can be used in dialogs called by this ViewModel
    [ObservableProperty] public partial string SortGroup { get; set; }

    [ObservableProperty] public partial string ViewTitle { get; set; }

    #endregion Public Properties

    #region Public Constructors

    public AccountsViewModel(IAccountService accountService, IAssetService assetService, IAppState appState, Settings appSettings, IDialogService dialogService, IMessenger messenger) : base(appSettings, dialogService, messenger)
    {
        Logger = Log.Logger.ForContext(Constants.SourceContextPropertyName, typeof(AccountsViewModel).Name.PadRight(22));
        Current = this;
        _accountService = accountService;
        _assetService = assetService;
        _appState = appState;
        _appState.CurrentPortfolioChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(PortfolioName));
            // reload data if needed
        };
        messenger.Register<UpdatePricesMessage>(this);

        SortGroup = "Accounts";
        currentSortFunc = x => x.MarketValue;
        currentSortingOrder = SortingOrder.Descending;

        _assetService.IsHidingZeroBalances = AppSettings.IsHidingZeroBalances;
        IsPrivacyMode = AppSettings.AreValuesMasked;
    }

    #endregion Public Constructors

    #region Public Methods

    [RelayCommand]
    public static void AssetItemClicked(AssetTotalsDisplay clickedAsset)
    {
        //In the AccountsView we ignore this command. The AssetsListViewControl is used in the AssetsView as well.
    }

    [RelayCommand]
    public static void SortOnNetInvestment(SortingOrder sortingOrder)
    {
        //*** disabled in AccountsView
    }

    [RelayCommand]
    public async Task AccountItemClicked(AccountDisplay clickedAccount)
    {
        //Clicked a new Account.... -> Resize Account ListView to small and Show Assets for this Account
        if (SelectedAccount == null || SelectedAccount.Id != clickedAccount.Id)
        {
            IsExtendedView = true;
            await ShowAssets(clickedAccount);
            SelectedAccount = clickedAccount;
        }
        //clicked the already selected Account.... ->
        else if (SelectedAccount != null && SelectedAccount.Id == clickedAccount.Id)
        {
            // if Assets are not shown -> Decrease Account Listview to small and show assets for this account
            if (!IsExtendedView)
            {
                IsExtendedView = true;
                await ShowAssets(clickedAccount);
                SelectedAccount = clickedAccount;
            }
            else //if Assets are shown -> close Assets List and resize Accounts Listview to full-size
            {
                ListAssetTotals?.Clear();
                IsExtendedView = false;
                SelectedAccount = null;
            }
        }
    }

    [RelayCommand(CanExecute = nameof(CanDeleteAccount))]
    public async Task DeleteAccount(AccountDisplay account)
    {
        var loc = Localizer.Get();
        // *** Delete option normally never available when an Account contains assets
        //*** but nevertheless lets check it...
        try
        {
            Logger.Information("Deletion request for Account ({0})", account.Name);
            var IsDeleteAllowed = (await _accountService.AccountHasNoAssets(account.Id))
            .Match(Succ: succ => succ, Fail: err => { return false; });

            if (IsDeleteAllowed)
            {
                Logger.Information("Deleting Account");
                await (await _accountService.RemoveAccount(account.Id))
                    .Match(Succ: s => RemoveFromListAccounts(account.Id),
                        Fail: async err =>
                        {
                            await _dialogService.ShowMessageAsync(
                            loc.GetLocalizedString("Messages_AccountDeleteFailed_Title"),
                            err.Message,
                            loc.GetLocalizedString("Common_CloseButton"));
                            Logger.Error(err, "Deleting Account failed");
                        });
            }
            else
            {
                Logger.Information("Deleting Account not allowed");

                await _dialogService.ShowMessageAsync(
                    loc.GetLocalizedString("Messages_AccountDeleteNotAllowd_Title"),
                    loc.GetLocalizedString("Messages_AccountDeleteNotAllowed_Msg"),
                    loc.GetLocalizedString("Common_CloseButton"));
            }
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Failed to delete Account");
            await _dialogService.ShowMessageAsync(
                loc.GetLocalizedString("Messages_AccountDeleteFailed_Title"),
                            ex.Message,
                            loc.GetLocalizedString("Common_CloseButton"));
        }
    }

    [RelayCommand]
    public async Task HideZeroBalances(bool param)
    {
        _assetService.IsHidingZeroBalances = param;
        await ShowAssets(SelectedAccount);
    }

    public void Receive(UpdatePricesMessage message)
    {
        _ = RefreshAccountsList();
        _ = RefreshAssetTotalsList();
        AccountsCount = ListAccounts.Count;
    }

    [RelayCommand(CanExecute = nameof(CanShowAccountDialogToAdd))]
    public async Task ShowAccountDialogToAdd()
    {
        var loc = Localizer.Get();
        try
        {
            Logger.Information("Showing AccountDialog for Adding");

            var newAccount = await _dialogService.ShowAsync<AccountDialog, Account>(new AccountDialogParameters(DialogAction.Add, null));

            if (newAccount != null)
            {
                Logger.Information("Adding Account ({0})", newAccount.Name);
                await (await _accountService.CreateAccount(newAccount))
                    .Match(Succ: async succ => await AddToListAccounts(newAccount),
                        Fail: async err =>
                        {
                            await _dialogService.ShowMessageAsync(
                            loc.GetLocalizedString("Messages_AccountAddFailed_Title"),
                            err.Message,
                            loc.GetLocalizedString("Common_CloseButton"));
                            Logger.Error(err, "Adding Account failed");
                        });
            }
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Showing Account Dialog failed");
            await _dialogService.ShowMessageAsync(
                loc.GetLocalizedString("Messages_AccountDialogFailed_Title"),
                ex.Message,
                loc.GetLocalizedString("Common_CloseButton"));
        }
    }

    [RelayCommand]
    public async Task ShowAccountDialogToEdit(AccountDisplay account)
    {
        var loc = Localizer.Get();
        try
        {
            Logger.Information("Showing Account Dialog for Editing");
            var domainAccount = ModelMapper.MapToDomain(account);
            var newAccount = await _dialogService.ShowAsync<AccountDialog, Account>(new AccountDialogParameters(DialogAction.Edit, domainAccount));

            if (newAccount != null)
            {
                Logger.Information("Editing Account ({0})", account.Name);
                await (await _accountService.EditAccount(newAccount, domainAccount))
                    .Match(Succ: async succ => await UpdateListAccounts(domainAccount),
                        Fail: async err =>
                        {
                            await _dialogService.ShowMessageAsync(
                            loc.GetLocalizedString("Messages_AccountUpdateFailed_Title"),
                            err.Message,
                            loc.GetLocalizedString("Common_CloseButton"));
                            Logger.Error(err, "Updating Account failed");
                        });
            }
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Failed to show Account Dialog");
            await _dialogService.ShowMessageAsync(
                loc.GetLocalizedString("Messages_AccountDialogFailed_Title"),
                ex.Message,
                loc.GetLocalizedString("Common_CloseButton"));
        }
    }

    [RelayCommand]
    public void SortOn1Month(SortingOrder sortingOrder)
    {
        SortList(sortingOrder, x => x.Coin.Change1Month);
    }

    [RelayCommand]
    public void SortOn24Hour(SortingOrder sortingOrder)
    {
        SortList(sortingOrder, x => x.Coin.Change24Hr);
    }

    [RelayCommand]
    public void SortOnCostBase(SortingOrder sortingOrder)
    {
        SortList(sortingOrder, x => x.CostBase);
    }

    [RelayCommand]
    public void SortOnMarketValue(SortingOrder sortingOrder)
    {
        SortList(sortingOrder, x => x.MarketValue);
    }

    [RelayCommand]
    public void SortOnName(SortingOrder sortingOrder)
    {
        SortList(sortingOrder, x => x.Coin.Name);
    }

    [RelayCommand]
    public void SortOnNetPnLPerc(SortingOrder sortingOrder)
    {
        SortList(sortingOrder, x => x.NetProfitLossPerc);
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

    public void Terminate()
    {
        _accountService.ClearAccountsList();
        _accountService.ClearAccountsByAssetList();
        ListAccounts.Clear();
        SelectedAccount = null;
        IsExtendedView = false;
    }

    [RelayCommand]
    public void ToggleSearch(bool? isChecked)
    {
        SearchBoxVisibility = isChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// Initialize async task is called from the View_Loaded event of the associated View
    /// this to prevent to have it called from the ViewModels constructor
    /// </summary>
    /// <returns></returns>
    public async Task ViewLoading()
    {
        ExplainerText = loc.GetLocalizedString("Accounts_Explainer");
        ViewTitle = loc.GetLocalizedString("Accounts_Title");
        IsPrivacyMode = AppSettings.AreValuesMasked;
        await PopulateAccountsList();
    }

    #endregion Public Methods

    #region Private Methods

    private async Task AddToListAccounts(Account account)
    {
        var result = await _accountService.AddToListAccounts(account);
        if (result)
        {
            ListAccounts.Add(ModelMapper.MapToDisplay(account));
            AccountsCount = ListAccounts.Count;
        }
    }

    private bool CanDeleteAccount(AccountDisplay account)
    {
        var item = ListAccounts.FirstOrDefault(x => x.Id == account.Id);
        return item != null && (!item.IsHoldingAsset);
    }

    private bool CanShowAccountDialogToAdd()
    {
        return !IsExtendedView;
    }

    private void MaskRelatedUiRefresh()
    {
        var tempListAccounts = ListAccounts;
        ListAccounts = null;
        ListAccounts = tempListAccounts;

        var tempListAssetTotals = ListAssetTotals;
        ListAssetTotals = null;
        ListAssetTotals = tempListAssetTotals;
    }

    partial void OnIsPrivacyModeChanged(bool value)
    {
        GlyphPrivacy = value ? "\uED1A" : "\uE890";

        AppSettings.AreValuesMasked = value;

        //*** force a repaint of the UI to (un)mask values
        MaskRelatedUiRefresh();
    }

    private async Task PopulateAccountsList()
    {
        var list = (await _accountService.PopulateAccountsList())
            .Select(ModelMapper.MapToDisplay)
            .ToList();

        ListAccounts = [with(list)];
        AccountsCount = ListAccounts.Count;
    }

    private void RaiseAccountOrderChanged()
    {
        AccountOrderChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task RefreshAccountsList()
    {
        if (ListAccounts == null || ListAccounts.Count == 0) { return; }
        var refreshedList = await _accountService.PopulateAccountsList();
        foreach (var item in refreshedList)
        {
            // Find the corresponding item in the existing collection and update its properties
            var existingItem = ListAccounts?.FirstOrDefault(x => x.Id == item.Id);
            existingItem?.TotalValue = item.TotalValue;
        }
    }

    private async Task RefreshAssetTotalsList()
    {
        if (ListAssetTotals == null || ListAssetTotals.Count == 0) { return; }

        var selectedAccount = ListAccounts.FirstOrDefault(x => x.Id == SelectedAccountId.Value);

        var refreshedList = (await _assetService.PopulateAssetTotalsByAccountList(ModelMapper.MapToDomain(selectedAccount)))
            .Select(ModelMapper.MapToDisplay)
            .ToList();

        foreach (var item in refreshedList)
        {
            // Find the corresponding item in the existing collection and update its properties
            var existingItem = ListAssetTotals?.FirstOrDefault(x => x.Coin.Id == item.Coin.Id);
            if (existingItem != null)
            {
                existingItem.Coin.Price = item.Coin.Price;
                existingItem.Coin.Change1Month = item.Coin.Change1Month;
                existingItem.Coin.Change24Hr = item.Coin.Change24Hr;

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

        await CollectionReorderHelper.ApplyOrderedSequence(ListAssetTotals, sorted, x => x.Coin.Id, IsExtendedView);
        if (IsExtendedView)
        {
            RaiseAccountOrderChanged();
        }
    }

    private async Task RemoveFromListAccounts(int accountId)
    {
        var result = await _accountService.RemoveFromListAccounts(accountId);
        if (result)
        {
            var accountToRemove = ListAccounts.FirstOrDefault(x => x.Id == accountId);
            if (accountToRemove != null)
            {
                ListAccounts.Remove(accountToRemove);
                AccountsCount = ListAccounts.Count;
            }
        }
    }

    private async Task ShowAssets(AccountDisplay clickedAccount)
    {
        var list = (await _assetService.PopulateAssetTotalsByAccountList(ModelMapper.MapToDomain(clickedAccount)))
            .Select(ModelMapper.MapToDisplay)
            .ToList();

        var sorted = currentSortingOrder == SortingOrder.Ascending
            ? [.. list.OrderBy(currentSortFunc)]
            : list.OrderByDescending(currentSortFunc).ToList();

        ListAssetTotals = [with(sorted)];
    }

    private void SortList(SortingOrder sortingOrder, Func<AssetTotalsDisplay, object> sortFunc)
    {
        if (ListAssetTotals is null || ListAssetTotals.Count == 0)
        {
            return;
        }

        currentSortFunc = sortFunc;
        currentSortingOrder = sortingOrder;

        ListAssetTotals = currentSortingOrder == SortingOrder.Ascending
            ? [with(ListAssetTotals.OrderBy(currentSortFunc))]
            : [with(ListAssetTotals.OrderByDescending(currentSortFunc))];
    }

    [RelayCommand]
    private void TogglePrivacyMode()
    {
        IsPrivacyMode = !IsPrivacyMode;
    }

    private async Task UpdateListAccounts(Account account)
    {
        var selectedAccount = SelectedAccountId;
        var UpdatedAccounts = (await _accountService.UpdateListAccounts(account))
            .Select(ModelMapper.MapToDisplay)
            .ToList();

        await ReplaceOrAddUpdatedItems(ListAccounts, UpdatedAccounts, x => x.Id);
        AccountsCount = ListAccounts.Count;
        if (selectedAccount.HasValue)
        {
            var selectedItem = ListAccounts.FirstOrDefault(x => x.Id == selectedAccount.Value);
            SelectedAccountId = selectedItem?.Id;
        }
    }

    #endregion Private Methods
}