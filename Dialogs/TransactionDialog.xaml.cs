using LanguageExt.Common;
using Microsoft.UI.Xaml.Input;
using Task = System.Threading.Tasks.Task;

namespace CryptoPortfolioTracker.Dialogs;

public sealed partial class TransactionDialog : BaseDialog, INotifyPropertyChanged, IDialog<Transaction>
{
    #region Public Fields

    public Exception Exception = new();

    public Transaction transactionNew = new();

    public Transaction? transactionToEdit;

    #endregion Public Fields

    #region Private Fields
    private readonly Settings _appSettings;

    private readonly DispatcherTimer _notificationTimer;

    private readonly TransactionFactory _transactionFactory;

    private readonly ITransactionService _transactionService;

    private readonly DialogAction dialogAction;

    public event PropertyChangedEventHandler? PropertyChanged;

    #endregion Private Fields

    #region Public Properties

    public DateTimeOffset Date
    {
        get => TransactionViewModel.TimeStamp.Date;
        set => TransactionViewModel.TimeStamp = value.Date + TransactionViewModel.TimeStamp.TimeOfDay;
    }

    public Transaction? Result { get; private set; }

    public TimeSpan Time
    {
        get => TransactionViewModel.TimeStamp.TimeOfDay;
        set => TransactionViewModel.TimeStamp = TransactionViewModel.TimeStamp.Date + value;
    }

    // WinUI 3 AOT (Ahead Of Time) requires ObservableObject inheritance so CsWinRT can generate
    // the necessary WinRT marshalling code; [ObservableObject] on the dialog is not compatible.
    // The TransactionDialogViewModel is used to hold the state of the dialog and is passed to the dialog's DataContext.
    public TransactionDialogViewModel TransactionViewModel { get; }

    #endregion Public Properties

    #region Public Constructors

    public TransactionDialog(Settings appSettings, ITransactionService transactionService, TransactionFactory mutationFactory, TransactionDialogParameters parameters)
    {
        TransactionViewModel = new TransactionDialogViewModel(appSettings);
        _appSettings = appSettings;
        InitializeComponent();
        dialogAction = parameters.dialogAction;
        _transactionService = transactionService;
        _transactionFactory = mutationFactory;
        transactionToEdit = parameters.transaction;

        _notificationTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(5)
        };
        _notificationTimer.Tick += (_, _) =>
        {
            NotificationInfoBar.IsOpen = false;
            NotificationInfoBar.Title = string.Empty;
            NotificationInfoBar.Message = string.Empty;
        };
        TransactionViewModel.PriceRequested += OnPriceRequested;
        TransactionViewModel.FeeCoinChanged += OnFeeCoinChanged;
        TransactionViewModel.DialogValidator.Start();
    }

    #endregion Public Constructors

    #region Public Methods

    public async void PrimaryButton_AcceptTransaction(ContentDialog sender, ContentDialogButtonClickEventArgs e)
    {
        try
        {

            await TransactionViewModel.DialogValidator.StopAsync();
            transactionNew = await WrapUpTransactionData();
            Result = transactionNew;
        }
        catch (Exception ex)
        {
            transactionNew = new();
            Exception = ex;
        }
    }

    #endregion Public Methods

    #region Private Methods

    private static string ClearStringIfNoMatchWithList(string _string, List<string> list)
    {
        return list.Contains(_string) ? _string : string.Empty;
    }

    private static string[] SplitCoin(string coin)
    {
        return coin != string.Empty && coin.Contains(' ')
            ? coin.Split(" ", 2)
            : [string.Empty, string.Empty];
    }

    private async void ASBoxAccountFrom_SuggestionChosen(object sender, AutoSuggestBoxSuggestionChosenEventArgs args)
    {
        if (sender is not AutoSuggestBoxWithValidation) { return; }
        TransactionViewModel.AccountFrom = args.SelectedItem.ToString() ?? string.Empty;
        await SetAccountToAndFee();
    }

    private async void ASBoxAccountFrom_SuggestionChosenOnEnter(object sender, SuggestionChosenOnEnterEventArgs e)
    {
        if (sender is not AutoSuggestBoxWithValidation) { return; }
        TransactionViewModel.AccountFrom = e.Text ?? string.Empty;
        await SetAccountToAndFee();
    }

    private async void ASBoxAccountFrom_TextChanged(object sender, EventArgs e)
    {
        switch (TransactionViewModel.TransactionType)
        {
            case TransactionKind.Transfer:
                if (TransactionViewModel.AccountFrom == TransactionViewModel.AccountTo)
                {
                    TransactionViewModel.AccountTo = "";
                }
                TransactionViewModel.ListAccountTo = (await _transactionService.GetAccountNamesExcluding(TransactionViewModel.AccountFrom))
                    .Match(Succ: list => list, Fail: err => []);
                break;
            case TransactionKind.Convert:
            case TransactionKind.Buy:
            case TransactionKind.Sell:
                if (TransactionViewModel.IsAccountsLinked && TransactionViewModel.ListAccountFrom.Contains(TransactionViewModel.AccountFrom))
                {
                    TransactionViewModel.AccountTo = TransactionViewModel.AccountFrom;
                }
                break;
        }
    }

    private async void ASBoxCoinA_SuggestionChosen(object sender, AutoSuggestBoxSuggestionChosenEventArgs args)
    {
        if (sender is not AutoSuggestBoxWithValidation) { return; }

        var selectedText = args.SelectedItem.ToString() ?? string.Empty;

        await SetEntriesBasedOnCoinA(selectedText);
    }

    private async void ASBoxCoinA_SuggestionChosenOnEnter(object sender, SuggestionChosenOnEnterEventArgs e)
    {
        if (sender is not AutoSuggestBoxWithValidation) { return; }

        await SetEntriesBasedOnCoinA(e.Text);
    }

    private async void ASBoxCoinA_TextChanged(object sender, EventArgs e)
    {
        if (sender is not AutoSuggestBoxWithValidation) { return; }
        TransactionViewModel.ListCoinB = [];
        TransactionViewModel.ListAccountFrom = [];
        TransactionViewModel.AccountFrom = string.Empty;
    }

    private async void CloseButton_Cancel(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        await TransactionViewModel.DialogValidator.StopAsync();
    }

    private void ConfigureDialogFields(string explainType, string assetTextA, string assetTextB, string accountTextA, string accountTextB, bool isAccountLinkEnabled = true)
    {
        TransactionViewModel.TransactionText = explainType;
        TransactionViewModel.HeaderAccountFrom = accountTextA;
        TransactionViewModel.HeaderAccountTo = accountTextB;
        TransactionViewModel.HeaderCoinA = assetTextA;
        TransactionViewModel.HeaderCoinB = assetTextB;

        TransactionViewModel.IsAccountsLinked = isAccountLinkEnabled;
        FromCardPrice.Visibility = isAccountLinkEnabled ? Visibility.Visible : Visibility.Collapsed;

        ToCardCoin.Visibility = string.IsNullOrEmpty(TransactionViewModel.HeaderCoinB) ? Visibility.Collapsed : Visibility.Visible;
        ToCardQtyAndPrice.Visibility = string.IsNullOrEmpty(TransactionViewModel.HeaderCoinB) ? Visibility.Collapsed : Visibility.Visible;

        ToCardAccount.Visibility = string.IsNullOrEmpty(TransactionViewModel.HeaderAccountTo) ? Visibility.Collapsed : Visibility.Visible;
        LinkAccountsButton.Visibility = isAccountLinkEnabled && !string.IsNullOrEmpty(TransactionViewModel.HeaderAccountTo) ? Visibility.Visible : Visibility.Collapsed;

        FeePanel.Visibility = string.IsNullOrEmpty(TransactionViewModel.HeaderCoinB) && string.IsNullOrEmpty(TransactionViewModel.HeaderAccountTo) ? Visibility.Collapsed : Visibility.Visible;

        ToCard.Visibility = TransactionTypeRadioButtons.SelectedIndex < 2 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Dialog_Loaded(object sender, RoutedEventArgs e)
    {
        SetDialogButtonsAndTitle(dialogAction);
    }

    private async Task<List<string>> GetAccountNames(string coin, bool needLiquidity)
    {
        return (await _transactionService.GetAccountNames(coin, needLiquidity))
            .Match(Succ: list => list, Fail: err => []);
    }

    private async Task<List<string>> GetAccountNames()
    {
        return (await _transactionService.GetAccountNames(string.Empty, false))
            .Match(Succ: list => list, Fail: err => []);
    }

    private async Task GetAvailableQty()
    {
        if (TransactionViewModel.TransactionType == TransactionKind.Deposit)
        {
            TransactionViewModel.MaxFeeQty = -1;
            TransactionViewModel.MaxQtyA = -1;
            return;
        }

        //*** coin is null when initializing an 'Edit Transaction' at a point where all fields are set
        if (dialogAction == DialogAction.Edit)
        {
            var coinABalance = (await _transactionService.GetQuantity(TransactionViewModel.CoinA, TransactionViewModel.AccountFrom)).IfFail(0.0);
            var feeCoinBalance = (await _transactionService.GetQuantity(TransactionViewModel.FeeCoin, TransactionViewModel.AccountFrom)).IfFail(0.0);
            var originalCoinABalance = TransactionViewModel.FeeCoin == TransactionViewModel.CoinA ? coinABalance + TransactionViewModel.QtyA + TransactionViewModel.FeeQty : coinABalance + TransactionViewModel.QtyA;

            TransactionViewModel.BalanceCoinAEqualsFeeCoin = TransactionViewModel.CoinA == TransactionViewModel.FeeCoin ? originalCoinABalance : 0.0;

            TransactionViewModel.MaxFeeQty = TransactionViewModel.FeeCoin == TransactionViewModel.CoinA ? originalCoinABalance - TransactionViewModel.QtyA : feeCoinBalance + TransactionViewModel.FeeQty;
            TransactionViewModel.MaxQtyA = TransactionViewModel.FeeCoin == TransactionViewModel.CoinA ? originalCoinABalance - TransactionViewModel.FeeQty : coinABalance + TransactionViewModel.QtyA;

        }
        else
        {
            if (TransactionViewModel.CoinA == TransactionViewModel.FeeCoin)
            {
                var coinABalance = (await _transactionService.GetQuantity(TransactionViewModel.CoinA, TransactionViewModel.AccountFrom)).IfFail(0.0);
                TransactionViewModel.BalanceCoinAEqualsFeeCoin = coinABalance;
                TransactionViewModel.MaxFeeQty = coinABalance - TransactionViewModel.QtyA;
                TransactionViewModel.MaxQtyA = coinABalance - TransactionViewModel.FeeQty;

            }
            else
            {
                var coinABalance = (await _transactionService.GetQuantity(TransactionViewModel.CoinA, TransactionViewModel.AccountFrom)).IfFail(0.0);
                var feeCoinBalance = (await _transactionService.GetQuantity(TransactionViewModel.FeeCoin, TransactionViewModel.AccountFrom)).IfFail(0.0);
                TransactionViewModel.BalanceCoinAEqualsFeeCoin = 0.0;
                TransactionViewModel.MaxFeeQty = feeCoinBalance;
                TransactionViewModel.MaxQtyA = coinABalance;
            }
        }
    }

    private async Task<List<string>> GetCoinSymbolsExcludingStablecoinsFromLibrary()
    {
        return (await _transactionService.GetCoinSymbolsExcludingStablecoinsFromLibrary())
            .Match(Succ: list => list, Fail: err => []);
    }

    private async Task<List<string>> GetCoinSymbolsExcludingStablecoinsFromLibraryExcluding(string coin)
    {
        return (await _transactionService.GetCoinSymbolsExcludingStablecoinsFromLibraryExcluding(coin))
            .Match(Succ: list => list, Fail: err => []);
    }

    private async Task GetPrice()
    {
        if (dialogAction == DialogAction.Add && TransactionViewModel.TransactionType != TransactionKind.Deposit)
        {
            var result = await _transactionService.GetPrice(TransactionViewModel.CoinA, TransactionViewModel.AccountFrom);
            result.IfSucc(values =>
            {
                TransactionViewModel.ActualPriceA = TransactionViewModel.PriceA = TransactionViewModel.TransactionType != TransactionKind.Transfer ? values[0] : values[1];
            });
        }
        else
        {
            var priceResult = await _transactionService.GetPriceFromLibrary(TransactionViewModel.CoinA);
            TransactionViewModel.ActualPriceA = TransactionViewModel.PriceA = priceResult.Match(price => price, _ => 0);
        }
    }

    private async Task<List<string>> GetStablecoinsFromLibrary()
    {
        return (await _transactionService.GetStablecoinsFromLibrary())
            .Match(Succ: list => list, Fail: err => []);
    }

    private async Task<List<string>> GetStablecoinsFromLibraryExcluding(string coin)
    {
        return (await _transactionService.GetStablecoinsFromLibraryExcluding(coin))
            .Match(Succ: list => list, Fail: err => []);
    }

    private async Task<bool> IsCoinStablecoin(string coin)
    {
        var result = await _transactionService.IsCoinStablecoin(coin);
        return result.Match(Succ: isStablecoin => isStablecoin, Fail: err => false);
    }

    private void LinkAccountsButton_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        TransactionViewModel.IsAccountsLinked = !TransactionViewModel.IsAccountsLinked;
        TransactionViewModel.AccountTo = TransactionViewModel.IsAccountsLinked ? TransactionViewModel.AccountFrom : string.Empty;
    }

    private async void OnFeeCoinChanged()
    {
        if (!ASBoxFeeCoin.IsEntryMatched)
        {
            return;
        }

        await GetAvailableQty();

        if (TransactionViewModel.FeeQty > TransactionViewModel.MaxFeeQty)
        {
            TransactionViewModel.FeeQty = 0.0;
        }
    }

    private async void OnPriceRequested()
    {
        await GetPrice();
    }
    private void OnPropertyChanged(string propertyName) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private void QtyOrPrice_pressed(object sender, PointerRoutedEventArgs e)
    {
        if (sender is RegExTextBox tbox)
        {
            tbox.SelectAll();
        }
    }

    private async void RegExTextBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter)
        {
            e.Handled = true;

            FocusTarget.Focus(FocusState.Programmatic);

            await Task.Yield();
        }
    }

    private async Task SetAccountToAndFee()
    {
        if (TransactionViewModel.IsAccountsLinked)
        {
            TransactionViewModel.AccountTo = TransactionViewModel.AccountFrom;
        }

        if (TransactionViewModel.TransactionType == TransactionKind.Transfer)
        {
            TransactionViewModel.ListAccountTo = (await _transactionService.GetAccountNamesExcluding(TransactionViewModel.AccountFrom))
                .Match(Succ: list => list, Fail: err => []);
            TransactionViewModel.AccountTo = ClearStringIfNoMatchWithList(TransactionViewModel.AccountTo, TransactionViewModel.ListAccountTo);
        }

        if (TransactionViewModel.TransactionType != TransactionKind.Deposit && TransactionViewModel.TransactionType != TransactionKind.Withdraw)
        {
            await SetFeeCoinBasedOnAccountFromAndCoinA();
        }

        if (TransactionViewModel.CoinA != null && TransactionViewModel.CoinA != "")
        {
            await GetAvailableQty();
            await GetPrice();
        }
    }

    private void SetDialogButtonsAndTitle(DialogAction dialogAction)
    {
        var index = -1;
        if (dialogAction == DialogAction.Edit && transactionToEdit != null)
        {

            for (var i = 0; i < TransactionTypeRadioButtons.Items.Count; i++)
            {
                if ((TransactionTypeRadioButtons.Items[i] is RadioButton rbutton) && rbutton.Content.ToString() == transactionToEdit.Details.TransactionType.AsDisplayString())
                {
                    index = i;
                    break;
                }
            }
            TransactionTypeRadioButtons.SelectedIndex = index;
            TransactionViewModel.TransactionType = transactionToEdit.Details.TransactionType;
            TransactionViewModel.SelectedTypeDisplay = TransactionViewModel.TransactionType.AsDisplayString();
            TransactionViewModel.DialogTitle = loc.GetLocalizedString("TransactionDialog_Title_Edit");
        }
        else
        {
            TransactionTypeRadioButtons.SelectedIndex = 0;
            TransactionViewModel.TransactionType = TransactionKind.Deposit;
            TransactionViewModel.SelectedTypeDisplay = TransactionViewModel.TransactionType.AsDisplayString();
            TransactionViewModel.DialogTitle = loc.GetLocalizedString("TransactionDialog_Title_Add");
        }
        PrimaryButtonText = loc.GetLocalizedString("TransactionDialog_PrimaryButton");
        CloseButtonText = loc.GetLocalizedString("TransactionDialog_CloseButton");
    }
    private async Task SetEntriesBasedOnCoinA(string coin)
    {
        List<string> accountNames;
        List<string> coinSymbols;

        switch (TransactionViewModel.TransactionType)
        {
            case TransactionKind.Deposit:
                accountNames = await GetAccountNames();
                break;
            case TransactionKind.Withdraw:
            case TransactionKind.Transfer:
                accountNames = await GetAccountNames(coin, true);
                break;
            case TransactionKind.Convert:
                accountNames = await GetAccountNames(coin, true);
                bool isStablecoin = await IsCoinStablecoin(coin);
                if (isStablecoin)
                {
                    coinSymbols = await GetStablecoinsFromLibraryExcluding(coin);
                }
                else
                {
                    coinSymbols = await GetCoinSymbolsExcludingStablecoinsFromLibraryExcluding(coin);
                }
                TransactionViewModel.ListCoinB = coinSymbols;
                TransactionViewModel.ListAccountTo = await GetAccountNames();
                TransactionViewModel.CoinB = ClearStringIfNoMatchWithList(TransactionViewModel.CoinB, TransactionViewModel.ListCoinB);
                break;
            case TransactionKind.Buy:
                accountNames = await GetAccountNames(coin, true);
                TransactionViewModel.ListAccountTo = await GetAccountNames();
                coinSymbols = await GetCoinSymbolsExcludingStablecoinsFromLibrary();
                TransactionViewModel.ListCoinB = coinSymbols;
                TransactionViewModel.CoinB = ClearStringIfNoMatchWithList(TransactionViewModel.CoinB, TransactionViewModel.ListCoinB);
                break;
            case TransactionKind.Sell:
                accountNames = await GetAccountNames(coin, true);
                TransactionViewModel.ListAccountTo = await GetAccountNames();
                coinSymbols = await GetStablecoinsFromLibrary();
                TransactionViewModel.ListCoinB = coinSymbols;
                TransactionViewModel.CoinB = ClearStringIfNoMatchWithList(TransactionViewModel.CoinB, TransactionViewModel.ListCoinB);
                break;
            default:
                accountNames = [];
                break;
        }

        TransactionViewModel.ListAccountFrom = accountNames;
        TransactionViewModel.AccountFrom = ClearStringIfNoMatchWithList(TransactionViewModel.AccountFrom, TransactionViewModel.ListAccountFrom);
    }

    private async Task SetFeeCoinBasedOnAccountFromAndCoinA()
    {
        TransactionViewModel.ListFeeCoin = (await _transactionService.GetCoinSymbolsWithBalanceByAccount(TransactionViewModel.AccountFrom)).Match(Succ: list => list, Fail: err => []);
        TransactionViewModel.FeeCoin = TransactionViewModel.CoinA;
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

    private void TBoxFeeQty_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox tbox
            && double.TryParse(tbox.Text, NumberStyles.Any, new CultureInfo(loc.GetCurrentLanguage()) { NumberFormat = _appSettings.NumberFormat }, out double value)
            && TransactionViewModel.MaxFeeQty < 0
            && value > TransactionViewModel.MaxFeeQty)
        {
            tbox.Text = TransactionViewModel.MaxFeeQty.ToString(CultureInfo.CurrentCulture);

            var message = loc.GetLocalizedString("TransactionDialog_FeeQty_LimiterMsg") + " (" + tbox.Text + ")";

            ShowTransientNotification("", message, InfoBarSeverity.Warning);
            QuantityLimitFlashQtyFee.Stop();
            QuantityLimitFlashQtyFee.Begin();
        }
    }

    private void TBoxPriceA_TextChanged(object sender, EventArgs e)
    {
        if (sender is RegExTextBox { Text: "" })
        {
            TransactionViewModel.PriceA = TransactionViewModel.ActualPriceA;
            OnPropertyChanged(nameof(TransactionViewModel.PriceA));
        }
    }

    private void TBoxQtyA_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox tbox
            && double.TryParse(tbox.Text, NumberStyles.Any, new CultureInfo(loc.GetCurrentLanguage()) { NumberFormat = _appSettings.NumberFormat }, out double value)
            && TransactionViewModel.MaxQtyA >= 0 
            && value > TransactionViewModel.MaxQtyA)
        {
            tbox.Text = TransactionViewModel.MaxQtyA.ToString(CultureInfo.CurrentCulture);
            var message = loc.GetLocalizedString("TransactionDialog_QtyA_LimiterMsg") + " (" + tbox.Text + ")";
            ShowTransientNotification("", message, InfoBarSeverity.Warning);
            QuantityLimitFlashQtyA.Stop();
            QuantityLimitFlashQtyA.Begin();
        }
    }

    private async void TransactionType_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        TransactionViewModel.InitializeAllFields();
        var CoinFromHeader = loc.GetLocalizedString("TransactionDialog_CoinFromHeader");
        var CoinToHeader = loc.GetLocalizedString("TransactionDialog_CoinToHeader");
        var CoinHeader = loc.GetLocalizedString("TransactionDialog_CoinHeader");
        var AccountFromHeader = loc.GetLocalizedString("TransactionDialog_AccountFromHeader");
        var AccountToHeader = loc.GetLocalizedString("TransactionDialog_AccountToHeader");

        if (sender is RadioButtons rb)
        {
            var selectedIndex = rb.SelectedIndex;
            var coinSymbolsTask = selectedIndex switch
            {
                0 => _transactionService.GetCoinSymbolsFromLibrary(),
                1 => _transactionService.GetCoinSymbolsFromAssets(),
                2 => _transactionService.GetCoinSymbolsFromAssets(),
                // 3 => _transactionService.GetCoinSymbolsExcludingStablecoinsFromAssets(),
                3 => _transactionService.GetCoinSymbolsFromAssets(),
                4 => _transactionService.GetStablecoinsFromAssets(),
                5 => _transactionService.GetCoinSymbolsExcludingStablecoinsFromAssets(),
                _ => System.Threading.Tasks.Task.FromResult(new Result<List<string>>([]))
            };

            var coinSymbolsResult = await coinSymbolsTask;
            TransactionViewModel.ListCoinA = coinSymbolsResult.Match(Succ: list => list, Fail: err => []);

            switch (selectedIndex)
            {
                case 0: // Deposit
                    TransactionViewModel.DialogValidator.RegisterEntriesToValidate([0, 2, 4, 5]);
                    TransactionViewModel.TransactionType = TransactionKind.Deposit;
                    ConfigureDialogFields(loc.GetLocalizedString("TransactionDialog_Deposit_Explainer"), CoinHeader, "", AccountToHeader, "");
                    break;
                case 1: // Withdraw
                    TransactionViewModel.DialogValidator.RegisterEntriesToValidate([0, 2, 4, 5]);
                    TransactionViewModel.TransactionType = TransactionKind.Withdraw;
                    ConfigureDialogFields(loc.GetLocalizedString("TransactionDialog_Withdraw_Explainer"), CoinHeader, "", AccountFromHeader, "");
                    break;
                case 2: // Transfer
                    TransactionViewModel.DialogValidator.RegisterEntriesToValidate([0, 2, 3, 4, 8, 9]);
                    TransactionViewModel.TransactionType = TransactionKind.Transfer;
                    ConfigureDialogFields(loc.GetLocalizedString("TransactionDialog_Transfer_Explainer"), CoinHeader, "", AccountFromHeader, AccountToHeader, false);
                    break;
                case 3: // Convert
                    TransactionViewModel.DialogValidator.RegisterEntriesToValidate([0, 1, 2, 3, 4, 5, 6, 7, 8, 9]);
                    TransactionViewModel.TransactionType = TransactionKind.Convert;
                    ConfigureDialogFields(loc.GetLocalizedString("TransactionDialog_Convert_Explainer"), CoinFromHeader, CoinToHeader, AccountFromHeader, AccountToHeader);
                    break;
                case 4: // Buy
                    TransactionViewModel.DialogValidator.RegisterEntriesToValidate([0, 1, 2, 3, 4, 5, 6, 7, 8, 9]);
                    TransactionViewModel.TransactionType = TransactionKind.Buy;
                    ConfigureDialogFields(loc.GetLocalizedString("TransactionDialog_Buy_Explainer"), CoinFromHeader, CoinToHeader, AccountFromHeader, AccountToHeader);
                    TransactionViewModel.ListCoinB = (await _transactionService.GetCoinSymbolsExcludingStablecoinsFromLibrary()).Match(Succ: list => list, Fail: err => []);
                    break;
                case 5: // Sell
                    TransactionViewModel.DialogValidator.RegisterEntriesToValidate([0, 1, 2, 3, 4, 5, 6, 7, 8, 9]);
                    TransactionViewModel.TransactionType = TransactionKind.Sell;
                    ConfigureDialogFields(loc.GetLocalizedString("TransactionDialog_Sell_Explainer"), CoinFromHeader, CoinToHeader, AccountFromHeader, AccountToHeader);
                    TransactionViewModel.ListCoinB = (await _transactionService.GetStablecoinsFromLibrary()).Match(Succ: list => list, Fail: err => []);
                    break;
            }

            if (dialogAction == DialogAction.Add)
            {
                TransactionViewModel.TimeStamp = DateTimeOffset.Now;
            }
            else if (dialogAction == DialogAction.Edit && transactionToEdit != null)
            {
                TransactionViewModel.CoinA = transactionToEdit.Details.CoinASymbol + " " + transactionToEdit.Details.CoinAName;
                TransactionViewModel.CoinB = transactionToEdit.Details.CoinBSymbol + " " + transactionToEdit.Details.CoinBName;
                TransactionViewModel.AccountFrom = transactionToEdit.Details.AccountFrom;
                TransactionViewModel.AccountTo = transactionToEdit.Details.AccountTo;
                TransactionViewModel.DialogValidator.UnRegisterEntriesToValidate([0, 1, 2, 3]);
                TransactionViewModel.QtyA = transactionToEdit.Details.QtyA;
                TransactionViewModel.QtyB = transactionToEdit.Details.QtyB;
                TransactionViewModel.PriceA = transactionToEdit.Details.PriceA;
                TransactionViewModel.PriceB = transactionToEdit.Details.PriceB;
                TransactionViewModel.FeeCoin = transactionToEdit.Details.FeeCoinSymbol + " " + transactionToEdit.Details.FeeCoinName;
                TransactionViewModel.ListFeeCoin = (await _transactionService.GetCoinSymbolsWithBalanceByAccount(TransactionViewModel.AccountFrom)).Match(Succ: list => list, Fail: err => []);
                TransactionViewModel.FeeQty = transactionToEdit.Details.FeeQty;
                TransactionViewModel.Note = transactionToEdit.Note;
                TransactionViewModel.TimeStamp = transactionToEdit.TimeStamp;
                TransactionTypeRadioButtons.IsEnabled = false;
                ASBoxCoinA.IsEnabled = false;
                ASBoxCoinB.IsEnabled = false;
                ASBoxAccountFrom.IsEnabled = false;
                ASBoxAccountTo.IsEnabled = false;
                LinkAccountsButton.IsEnabled = false;
                TransactionViewModel.IsEarnings = TransactionViewModel.PriceA == 0;

                await GetAvailableQty();
            }
        }
        DispatcherQueue.TryEnqueue(() =>
        {
            ASBoxFeeCoin.CloseSuggestions();
        });
    }

    private async Task<Transaction> WrapUpTransactionData()
    {
        var _coinA = SplitCoin(TransactionViewModel.CoinA);
        var _coinB = SplitCoin(TransactionViewModel.CoinB);
        var _coinFee = SplitCoin(TransactionViewModel.FeeCoin);
        var editedTransaction = dialogAction == DialogAction.Edit ? transactionToEdit : null;
        var originalDetails = editedTransaction?.Details;

        var details = TransactionDetailsBuilder.Create()
            .OfTransactionType(TransactionViewModel.TransactionType)
            .Direction(originalDetails?.TransactionDirection ?? MutationDirection.NotSet)
            .FromCoinSymbol(_coinA[0])
            .FromCoinName(_coinA[1])
            .FromPrice(TransactionViewModel.PriceA)
            .FromQty(TransactionViewModel.QtyA)
            .FromAccount(TransactionViewModel.AccountFrom)
            .FromImage(originalDetails?.ImageUriA)
            .ToCoinSymbol(_coinB[0])
            .ToCoinName(_coinB[1])
            .ToPrice(TransactionViewModel.PriceB)
            .ToQty(TransactionViewModel.QtyB)
            .ToAccount(TransactionViewModel.AccountTo)
            .ToImage(originalDetails?.ImageUriB)
            .FeeCoinSymbol(_coinFee[0])
            .FeeCoinName(_coinFee[1])
            .FeeQty(TransactionViewModel.FeeQty)
            .Build();

        return await _transactionFactory.WrapUpAsync(details, TransactionViewModel.TimeStamp, TransactionViewModel.Note, editedTransaction?.RequestedAsset, editedTransaction?.Id ?? 0);
    }
    #endregion Private Methods

    private void DatePicker_DateChanged(object sender, DatePickerValueChangedEventArgs e)
    {
        var today = new DateTimeOffset(DateTime.Today);
        if (e.NewDate.Date > today.Date)
            DatePicker.Date = today;
    }

}

