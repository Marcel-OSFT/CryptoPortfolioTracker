using LanguageExt;
using LanguageExt.Common;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.Win32.TaskScheduler;
using Newtonsoft.Json.Linq;
using System.Collections.ObjectModel;
using Task = System.Threading.Tasks.Task;

namespace CryptoPortfolioTracker.Dialogs;

[ObservableObject]
public sealed partial class TransactionDialog : BaseDialog, IDialog<Transaction>
{
    public Transaction? Result { get; private set; }
    private readonly DialogAction dialogAction;
    public Transaction? transactionToEdit;
    public Transaction transactionNew;
    private readonly ITransactionService _transactionService;
    private readonly TransactionFactory _transactionFactory;
    private readonly DispatcherTimer _notificationTimer;
    public Exception Exception;
    private readonly AssetsViewModel _viewModel;
    [ObservableProperty] private TransactionKind transactionType;
    [ObservableProperty] private List<string> listCoinA;
    [ObservableProperty] private List<string> listCoinB;
    [ObservableProperty] private List<string> listAccountFrom;
    [ObservableProperty] private List<string> listAccountTo;
    [ObservableProperty] private List<string> listFeeCoin;
    [ObservableProperty] private string coinA;
    [ObservableProperty] private string coinB;
    [ObservableProperty] private string accountFrom;
    [ObservableProperty] private string accountTo;
    [ObservableProperty] private bool isAccountsLinked;
    [ObservableProperty] private bool isValidTest = false;
    [ObservableProperty] private string transactionText;
    [ObservableProperty] private string selectedTypeDisplay = string.Empty;
    [ObservableProperty] private string headerAccountFrom;
    [ObservableProperty] private string headerAccountTo;
    [ObservableProperty] private string headerCoinA;
    [ObservableProperty] private string headerCoinB;
    [ObservableProperty] private double maxQtyA;
    [ObservableProperty] private double maxFeeQty;
    [ObservableProperty] private double qtyA;
    [ObservableProperty] private double actualPriceA;
    [ObservableProperty] private double priceA;
    [ObservableProperty] private double qtyB;
    [ObservableProperty] private double priceB;
    [ObservableProperty] private string feeCoin;
    [ObservableProperty] private double feeQty;
    [ObservableProperty] private string note;
    [ObservableProperty] private Validator validator;
    [ObservableProperty] private string decimalSeparator;
    [ObservableProperty] private Visibility earningsCheckBoxVisibility;
    [ObservableProperty] private bool isEarnings;
    [ObservableProperty] private DateTimeOffset timeStamp;
    [ObservableProperty] private string dialogTitle;
    private double balanceCoinAEqualsFeeCoin;

    partial void OnTimeStampChanged(DateTimeOffset oldValue, DateTimeOffset newValue)
    {
        OnPropertyChanged(nameof(Date));
        OnPropertyChanged(nameof(Time));
    }

    public DateTimeOffset Date
    {
        get => TimeStamp.Date;
        set => TimeStamp = value.Date + TimeStamp.TimeOfDay;
    }

    public TimeSpan Time
    {
        get => TimeStamp.TimeOfDay;
        set => TimeStamp = TimeStamp.Date + value;
    }


    partial void OnIsEarningsChanged(bool value)
    {
        if (value)
        {
            PriceA = 0;
        }
        else
        {
            GetPrice();
        }
    }
    partial void OnTransactionTypeChanged(TransactionKind value)
    {
        SelectedTypeDisplay = value.AsDisplayString();
        if (value == TransactionKind.Deposit)
        {
            EarningsCheckBoxVisibility = Visibility.Visible;
        }
        else EarningsCheckBoxVisibility = Visibility.Collapsed;
    }
    
    partial void OnQtyAChanged(double value)
    {
        MaxFeeQty = FeeCoin == CoinA ? balanceCoinAEqualsFeeCoin - QtyA : MaxFeeQty;
        CalculatePriceB();
    }

    partial void OnFeeQtyChanged(double value)
    {
        MaxQtyA = FeeCoin == CoinA ? balanceCoinAEqualsFeeCoin - FeeQty : MaxQtyA;
        CalculatePriceB();
    }

    partial void OnQtyBChanged(double value)
    {
        CalculatePriceB();
    }
    partial void OnPriceAChanged(double value)
    {
        CalculatePriceB();
    }



    partial void OnFeeCoinChanged(string? oldValue, string newValue)
    {
        if (!ASBoxFeeCoin.IsEntryMatched) return;

        GetAvailableQty();
        
        if (FeeQty > MaxFeeQty)
        {
            FeeQty = 0.0;
        }
    }


    public TransactionDialog(AssetsViewModel viewModel, ITransactionService transactionService, TransactionFactory mutationFactory, TransactionDialogParameters parameters)
    {
        _viewModel = viewModel;
        InitializeComponent();
        dialogAction = parameters.dialogAction ;
        _transactionService = transactionService;
        _transactionFactory = mutationFactory;
        transactionToEdit = parameters.transaction;
        InitializeAllFields();
        TimeStamp = DateTimeOffset.Parse(DateTime.Now.ToString());
        Validator = new Validator(10, true);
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

    }

    private void Dialog_Loaded(object sender, RoutedEventArgs e)
    {
        SetDialogButtonsAndTitle(dialogAction);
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
            TransactionType = transactionToEdit.Details.TransactionType;
            SelectedTypeDisplay = TransactionType.AsDisplayString();
            DialogTitle = loc.GetLocalizedString("TransactionDialog_Title_Edit");
        }
        else
        {
            TransactionTypeRadioButtons.SelectedIndex = 0;
            TransactionType = TransactionKind.Deposit;
            SelectedTypeDisplay = TransactionType.AsDisplayString();
            DialogTitle = loc.GetLocalizedString("TransactionDialog_Title_Add");
        }
        PrimaryButtonText = loc.GetLocalizedString("TransactionDialog_PrimaryButton");
        CloseButtonText = loc.GetLocalizedString("TransactionDialog_CloseButton");
    }


    private async void GetPrice()
    {
        if (dialogAction == DialogAction.Add && TransactionType != TransactionKind.Deposit)
        {
            var result = await _transactionService.GetPrice(CoinA, AccountFrom);
            result.IfSucc(values =>
            {
                ActualPriceA = PriceA = TransactionType != TransactionKind.Transfer ? values[0] : values[1];
            });
        }
        else
        {
            var priceResult = await _transactionService.GetPriceFromLibrary(CoinA);
            ActualPriceA = PriceA = priceResult.Match(price => price, _ => 0);
        }
    }

    //private async void GetAvailableQty(string coin)
    //{
    //    if (dialogAction == DialogAction.Add && TransactionType != TransactionKind.Deposit)
    //    {
    //        var result = await _transactionService.GetMaxQtyAndPrice(coin, AccountFrom);
    //        result.IfSucc(values =>
    //        {
    //            availableQty = values[0];
    //        });
    //    }
    //    else if (dialogAction == DialogAction.Edit && TransactionType != TransactionKind.Deposit)
    //    {
    //        var result = await _transactionService.GetMaxQtyAndPrice(coin, AccountFrom);
    //        result.IfSucc(values =>
    //        {
    //            availableQty = FeeCoin == CoinA ? values[0] + QtyA + FeeQty : values[0] + FeeQty;
    //        });
    //    }
    //    else
    //    {
    //        availableQty = -1;
    //    }
    //}

    private async void GetAvailableQty()
    {
        if (TransactionType == TransactionKind.Deposit)
        {
            MaxFeeQty = -1;
            MaxQtyA = -1;
            return;
        }

        //*** coin is null when initializing an 'Edit Transaction' at a point where all fields are set
        if (dialogAction == DialogAction.Edit)
        {
            var coinABalance = (await _transactionService.GetQuantity(CoinA, AccountFrom)).IfFail(0.0);
            var feeCoinBalance = (await _transactionService.GetQuantity(FeeCoin, AccountFrom)).IfFail(0.0);
            var originalCoinABalance = FeeCoin == CoinA ? coinABalance + QtyA + FeeQty : coinABalance + QtyA;

            balanceCoinAEqualsFeeCoin = CoinA == FeeCoin ? originalCoinABalance : 0.0;

            MaxFeeQty = FeeCoin == CoinA ? originalCoinABalance - QtyA : feeCoinBalance + FeeQty;
            MaxQtyA = FeeCoin == CoinA ? originalCoinABalance - FeeQty : coinABalance + QtyA;

        }
        else
        {
            if (CoinA == FeeCoin)
            {
                var coinABalance = (await _transactionService.GetQuantity(CoinA, AccountFrom)).IfFail(0.0);
                balanceCoinAEqualsFeeCoin = coinABalance;
                MaxFeeQty = coinABalance - QtyA;
                MaxQtyA = coinABalance - FeeQty;

            }
            else
            {
                var coinABalance = (await _transactionService.GetQuantity(CoinA, AccountFrom)).IfFail(0.0);
                var feeCoinBalance = (await _transactionService.GetQuantity(FeeCoin, AccountFrom)).IfFail(0.0);
                balanceCoinAEqualsFeeCoin = 0.0;
                MaxFeeQty = feeCoinBalance;
                MaxQtyA = coinABalance;
            }

            //var quantity = (await _transactionService.GetQuantity(coin, AccountFrom)).IfFail(0.0);

            //availableQty = FeeCoin == CoinA ? quantity + QtyA + FeeQty : quantity + FeeQty;

        }
    }


    private async Task<Transaction> WrapUpTransactionData()
    {

        var _coinA = CoinA != string.Empty && CoinA.Contains(' ') ? CoinA.Split(" ", 2) : new string[2] { string.Empty, string.Empty };
        var _coinB = CoinB != string.Empty && CoinB.Contains(' ') ? CoinB.Split(" ", 2) : new string[2] { string.Empty, string.Empty };
        var _coinFee = FeeCoin != string.Empty && FeeCoin.Contains(' ') ? FeeCoin.Split(" ", 2) : new string[2] { string.Empty, string.Empty };

        var timeStamp = DateTime.Parse(TimeStamp.ToString());
        var note = Note;
        var requestedAsset = dialogAction == DialogAction.Edit && transactionToEdit != null ? transactionToEdit.RequestedAsset : null;
        var id = dialogAction == DialogAction.Edit && transactionToEdit != null ? transactionToEdit.Id : 0;

        var details = TransactionDetailsBuilder.Create()
            .OfTransactionType(TransactionType)
            .Direction(dialogAction == DialogAction.Edit && transactionToEdit != null ? transactionToEdit.Details.TransactionDirection : MutationDirection.NotSet)
            .FromCoinSymbol(_coinA[0])
            .FromCoinName(_coinA[1])
            .FromPrice(PriceA)
            .FromQty(QtyA)
            .FromAccount(AccountFrom)
            .FromImage(dialogAction == DialogAction.Edit && transactionToEdit != null ? transactionToEdit.Details.ImageUriA : null)
            .ToCoinSymbol(_coinB[0])
            .ToCoinName(_coinB[1])
            .ToPrice(PriceB)
            .ToQty(QtyB)
            .ToAccount(AccountTo)
            .ToImage(dialogAction == DialogAction.Edit && transactionToEdit != null ? transactionToEdit.Details.ImageUriB : null)
            .FeeCoinSymbol(_coinFee[0])
            .FeeCoinName(_coinFee[1])
            .FeeQty(FeeQty)
            .Build();


        return await _transactionFactory.WrapUpAsync(details, timeStamp, note, requestedAsset, id);
    }



    private void CalculatePriceB()
    {
        if (QtyB == 0)
        {
            PriceB = 0;
        }
        else
        {
            PriceB = QtyA * PriceA / QtyB;
        }
        OnPropertyChanged(nameof(QtyA));
    }

    private void ConfigureDialogFields(string explainType, string assetTextA, string assetTextB, string accountTextA, string accountTextB, bool isAccountLinkEnabled = true)
    {
        TransactionText = explainType;
        HeaderAccountFrom = accountTextA;
        HeaderAccountTo = accountTextB;
        HeaderCoinA = assetTextA;
        HeaderCoinB = assetTextB;

        IsAccountsLinked = isAccountLinkEnabled;
        FromCardPrice.Visibility = isAccountLinkEnabled ? Visibility.Visible : Visibility.Collapsed;

        ToCardCoin.Visibility = string.IsNullOrEmpty(HeaderCoinB) ? Visibility.Collapsed : Visibility.Visible;
        ToCardQtyAndPrice.Visibility = string.IsNullOrEmpty(HeaderCoinB) ? Visibility.Collapsed : Visibility.Visible;

        ToCardAccount.Visibility = string.IsNullOrEmpty(HeaderAccountTo) ? Visibility.Collapsed : Visibility.Visible;
        LinkAccountsButton.Visibility = isAccountLinkEnabled && !string.IsNullOrEmpty(HeaderAccountTo) ? Visibility.Visible : Visibility.Collapsed;

        FeePanel.Visibility = string.IsNullOrEmpty(HeaderCoinB) && string.IsNullOrEmpty(HeaderAccountTo) ? Visibility.Collapsed : Visibility.Visible;

        ToCard.Visibility = TransactionTypeRadioButtons.SelectedIndex < 2 ? Visibility.Collapsed : Visibility.Visible;
    }

    private static string ClearStringIfNoMatchWithList(string _string, List<string> list)
    {
        return list.Contains(_string) ? _string : string.Empty;
    }

    private void InitializeAllFields()
    {
        DecimalSeparator = _viewModel.AppSettings.NumberFormat.NumberDecimalSeparator;

        CoinA = CoinB = AccountFrom = AccountTo = Note = FeeCoin = "";
        HeaderCoinA = HeaderCoinB = HeaderAccountFrom = HeaderAccountTo = "";

        QtyA = MaxQtyA = PriceA = PriceB = QtyB = FeeQty = -1;
        QtyA = MaxQtyA = PriceA = PriceB = QtyB = FeeQty = 0;
        ListCoinA = new List<string>();
        ListCoinB = new List<string>();
        ListAccountFrom = new List<string>();
        ListAccountTo = new List<string>();
        ListFeeCoin = new List<string>();
    }

    private async void TransactionType_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        InitializeAllFields();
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
                _ => System.Threading.Tasks.Task.FromResult(new Result<List<string>>(new List<string>()))
            };

            var coinSymbolsResult = await coinSymbolsTask;
            ListCoinA = coinSymbolsResult.Match(Succ: list => list, Fail: err => new List<string>());

            switch (selectedIndex)
            {
                case 0: // Deposit
                    Validator.RegisterEntriesToValidate(new int[4] { 0, 2, 4, 5 });
                    TransactionType = TransactionKind.Deposit;
                    ConfigureDialogFields(loc.GetLocalizedString("TransactionDialog_Deposit_Explainer"), CoinHeader, "", AccountToHeader, "");
                    ListCoinB = new List<string>();
                    ListAccountTo = new List<string>();
                    //ListFeeCoin = new List<string>();
                    break;
                case 1: // Withdraw
                    Validator.RegisterEntriesToValidate(new int[4] { 0, 2, 4, 5 });
                    TransactionType = TransactionKind.Withdraw;
                    ConfigureDialogFields(loc.GetLocalizedString("TransactionDialog_Withdraw_Explainer"), CoinHeader, "", AccountFromHeader, "");
                    ListCoinB = new List<string>();
                    ListAccountTo = new List<string>();
                    //ListFeeCoin = new List<string>();
                    break;
                case 2: // Transfer
                    Validator.RegisterEntriesToValidate(new int[6] { 0, 2, 3, 4, 8, 9 });
                    TransactionType = TransactionKind.Transfer;
                    ConfigureDialogFields(loc.GetLocalizedString("TransactionDialog_Transfer_Explainer"), CoinHeader, "", AccountFromHeader, AccountToHeader, false);
                    ListFeeCoin = ListCoinA;
                    ListCoinB = new List<string>();
                    break;
                case 3: // Convert
                    Validator.RegisterEntriesToValidate(new int[10] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 });
                    TransactionType = TransactionKind.Convert;
                    ConfigureDialogFields(loc.GetLocalizedString("TransactionDialog_Convert_Explainer"), CoinFromHeader, CoinToHeader, AccountFromHeader, AccountToHeader);
                    ListCoinB = new List<string>() ;//(await _transactionService.GetCoinSymbolsExcludingStablecoinsFromLibrary()).Match(Succ: list => list, Fail: err => new List<string>());
                    ListAccountTo = new List<string>();
                    //ListFeeCoin = ListCoinA;
                    break;
                case 4: // Buy
                    Validator.RegisterEntriesToValidate(new int[10] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 });
                    TransactionType = TransactionKind.Buy;
                    ConfigureDialogFields(loc.GetLocalizedString("TransactionDialog_Buy_Explainer"), CoinFromHeader, CoinToHeader, AccountFromHeader, AccountToHeader);
                    ListCoinB = (await _transactionService.GetCoinSymbolsExcludingStablecoinsFromLibrary()).Match(Succ: list => list, Fail: err => new List<string>());
                    ListAccountTo = new List<string>();
                    //ListFeeCoin = (await _transactionService.GetCoinSymbolsFromAssets()).Match(Succ: list => list, Fail: err => new List<string>());
                    break;
                case 5: // Sell
                    Validator.RegisterEntriesToValidate(new int[10] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 });
                    TransactionType = TransactionKind.Sell;
                    ConfigureDialogFields(loc.GetLocalizedString("TransactionDialog_Sell_Explainer"), CoinFromHeader, CoinToHeader, AccountFromHeader, AccountToHeader);
                    ListCoinB = (await _transactionService.GetStablecoinsFromLibrary()).Match(Succ: list => list, Fail: err => new List<string>());
                    ListAccountTo = new List<string>();
                   // ListFeeCoin = ListCoinA;
                    break;
            }

            if (dialogAction == DialogAction.Add)
            {
                TimeStamp = DateTimeOffset.Parse(DateTime.Now.ToString());
            }
            else if (dialogAction == DialogAction.Edit && transactionToEdit != null)
            {
                CoinA = transactionToEdit.Details.CoinASymbol + " " + transactionToEdit.Details.CoinAName;
                CoinB = transactionToEdit.Details.CoinBSymbol + " " + transactionToEdit.Details.CoinBName;
                AccountFrom = transactionToEdit.Details.AccountFrom;
                AccountTo = transactionToEdit.Details.AccountTo;
                Validator.UnRegisterEntriesToValidate(new int[4] { 0, 1, 2, 3 });
                QtyA = transactionToEdit.Details.QtyA;
                QtyB = transactionToEdit.Details.QtyB;
                PriceA = transactionToEdit.Details.PriceA;
                PriceB = transactionToEdit.Details.PriceB;
                FeeCoin = transactionToEdit.Details.FeeCoinSymbol + " " + transactionToEdit.Details.FeeCoinName;
                FeeQty = transactionToEdit.Details.FeeQty;
                Note = transactionToEdit.Note;
                TimeStamp = DateTimeOffset.Parse(transactionToEdit.TimeStamp.ToString());
                TransactionTypeRadioButtons.IsEnabled = false;
                ASBoxCoinA.IsEnabled = false;
                ASBoxCoinB.IsEnabled = false;
                ASBoxAccountFrom.IsEnabled = false;
                ASBoxAccountTo.IsEnabled = false;
                LinkAccountsButton.IsEnabled = false;
                IsEarnings = PriceA == 0;

                GetAvailableQty();


            }
        }
        DispatcherQueue.TryEnqueue(() =>
        {
            ASBoxFeeCoin.CloseSuggestions();
            ASBoxCoinA.FocusSearchBox();
        });
    }

    private async void ASBoxCoinA_TextChanged(object sender, EventArgs e)
    {
        if (sender is AutoSuggestBoxWithValidation asBox)
        {
            ListCoinB = new();
            ListAccountFrom = new List<string>();
            AccountFrom = string.Empty;
        }
    }

    private async void ASBoxCoinA_SuggestionChosen(object sender, AutoSuggestBoxSuggestionChosenEventArgs args)
    {
        var selectedText = args.SelectedItem.ToString() ?? string.Empty;
        
        //FeeCoin = selectedText; //initially mimic CoinA
        await SetEntriesBasedOnCoinA(selectedText);
    }

    private async void ASBoxCoinA_SuggestionChosenOnEnter(object sender, string selectedText)
    {
        //FeeCoin = selectedText; //initially mimic CoinA
        await SetEntriesBasedOnCoinA(selectedText);
    }


    private async Task SetEntriesBasedOnCoinA(string coin)
    {
        List<string> accountNames;
        List<string> coinSymbols;

        switch (TransactionType)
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
                ListCoinB = coinSymbols;
                ListAccountTo = await GetAccountNames();
                CoinB = ClearStringIfNoMatchWithList(CoinB, ListCoinB);
                break;
            case TransactionKind.Buy:
                accountNames = await GetAccountNames(coin, true);
                ListAccountTo = await GetAccountNames();
                coinSymbols = await GetCoinSymbolsExcludingStablecoinsFromLibrary();
                ListCoinB = coinSymbols;
                CoinB = ClearStringIfNoMatchWithList(CoinB, ListCoinB);
                break;
            case TransactionKind.Sell:
                accountNames = await GetAccountNames(coin, true);
                ListAccountTo = await GetAccountNames();
                coinSymbols = await GetStablecoinsFromLibrary();
                ListCoinB = coinSymbols;
                CoinB = ClearStringIfNoMatchWithList(CoinB, ListCoinB);
                break;
            default:
                accountNames = new List<string>();
                break;
        }

        ListAccountFrom = accountNames;
        AccountFrom = ClearStringIfNoMatchWithList(AccountFrom, ListAccountFrom);
    }

    private async Task SetFeeCoinBasedOnAccountFromAndCoinA(string coin)
    {
        ListFeeCoin = (await _transactionService.GetCoinSymbolsWithBalanceByAccount(AccountFrom)).Match(Succ: list => list, Fail: err => new List<string>());
        FeeCoin = CoinA;
    }



    private async Task<bool> IsCoinStablecoin(string coin)
    {           
        var result = await _transactionService.IsCoinStablecoin(coin);
        return result.Match(Succ: isStablecoin => isStablecoin, Fail: err => false);
    }

    private async Task<List<string>> GetAccountNames(string coin, bool needLiquidity)
    {
        return (await _transactionService.GetAccountNames(coin, needLiquidity))
            .Match(Succ: list => list, Fail: err => new List<string>());
    }

    private async Task<List<string>> GetAccountNames()
    {
        return (await _transactionService.GetAccountNames(string.Empty, false))
            .Match(Succ: list => list, Fail: err => new List<string>());
    }
    private async Task<List<string>> GetCoinSymbolsExcludingStablecoinsFromLibraryExcluding(string coin)
    {
        return (await _transactionService.GetCoinSymbolsExcludingStablecoinsFromLibraryExcluding(coin))
            .Match(Succ: list => list, Fail: err => new List<string>());
    }
    private async Task<List<string>> GetStablecoinsFromLibraryExcluding(string coin)
    {
        return (await _transactionService.GetStablecoinsFromLibraryExcluding(coin))
            .Match(Succ: list => list, Fail: err => new List<string>());
    }
    private async Task<List<string>> GetStablecoinsFromLibrary()
    {
        return (await _transactionService.GetStablecoinsFromLibrary())
            .Match(Succ: list => list, Fail: err => new List<string>());
    }

    private async Task<List<string>> GetCoinSymbolsExcludingStablecoinsFromLibrary()
    {
        return (await _transactionService.GetCoinSymbolsExcludingStablecoinsFromLibrary())
            .Match(Succ: list => list, Fail: err => new List<string>());
    }

    private async void ASBoxAccountFrom_TextChanged(object sender, EventArgs e)
    {
        switch (TransactionType)
        {
            case TransactionKind.Transfer:
                if (AccountFrom == AccountTo)
                {
                    AccountTo = "";
                }
                ListAccountTo = (await _transactionService.GetAccountNamesExcluding(AccountFrom))
                    .Match(Succ: list => list, Fail: err => new List<string>());
                break;
            case TransactionKind.Convert:
            case TransactionKind.Buy:
            case TransactionKind.Sell:
                if (IsAccountsLinked && ListAccountFrom.Contains(AccountFrom))
                {
                    AccountTo = AccountFrom;
                }
                break;
        }
    }

    private async void ASBoxAccountFrom_SuggestionChosen(object sender, AutoSuggestBoxSuggestionChosenEventArgs args)
    {
        AccountFrom = args.SelectedItem.ToString() ?? string.Empty;
        SetAccountToAndFee();
    }

    private async void ASBoxAccountFrom_SuggestionChosenOnEnter(object sender, string e)
    {
        AccountFrom = e ?? string.Empty;
        await SetAccountToAndFee();
    }

    private async Task SetAccountToAndFee()
    {
        if (IsAccountsLinked)
        {
            AccountTo = AccountFrom;
        }

        if (TransactionType == TransactionKind.Transfer)
        {
            ListAccountTo = (await _transactionService.GetAccountNamesExcluding(AccountFrom))
                .Match(Succ: list => list, Fail: err => new List<string>());
            AccountTo = ClearStringIfNoMatchWithList(AccountTo, ListAccountTo);
        }

        if (TransactionType != TransactionKind.Deposit && TransactionType != TransactionKind.Withdraw)
        {
            await SetFeeCoinBasedOnAccountFromAndCoinA(AccountFrom);
        }

        if (CoinA != null && CoinA != "")
        {
            GetAvailableQty();
            GetPrice();
        }
    }

    private void LinkAccountsButton_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        IsAccountsLinked = !IsAccountsLinked;
        AccountTo = IsAccountsLinked ? AccountFrom : string.Empty;
    }
    
    private void QtyOrPrice_pressed(object sender, PointerRoutedEventArgs e)
    {
        if (sender is RegExTextBox tbox)
        {
            tbox.SelectAll();
        }
    }

    private void TBoxPriceA_TextChanged(object sender, EventArgs e)
    {
        if (sender is RegExTextBox { Text: "" })
        {
            PriceA = ActualPriceA;
            OnPropertyChanged(nameof(PriceA));
        }
    }
    
    public async void PrimaryButton_AcceptTransaction(ContentDialog sender, ContentDialogButtonClickEventArgs e)
    {
        try
        {
            
            Validator.Stop();
            transactionNew = await WrapUpTransactionData();
            Result = transactionNew;
        }
        catch (Exception ex)
        {
            transactionNew = new();
            Exception = ex;
        }
    }
   
    private void CloseButton_Cancel(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        Validator.Stop();
    }

    private void EarningsCheckbox_Checked(object sender, RoutedEventArgs e)
    {
        PriceA = 0;
    }


    private void TBoxFeeQty_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox tbox)
        {
            if (double.TryParse(tbox.Text, NumberStyles.Any, new CultureInfo(loc.GetCurrentLanguage()) { NumberFormat = _viewModel.AppSettings.NumberFormat }, out double value))
            {
                if (MaxFeeQty != -1 && value > MaxFeeQty)
                {
                    tbox.Text = MaxFeeQty.ToString(CultureInfo.CurrentCulture);

                    var message = loc.GetLocalizedString("TransactionDialog_FeeQty_LimiterMsg") + " (" + tbox.Text + ")";

                    ShowTransientNotification("", message , InfoBarSeverity.Warning);
                    QuantityLimitFlashQtyFee.Stop();
                    QuantityLimitFlashQtyFee.Begin();
                }
            }
        }
    }

    private void TBoxQtyA_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox tbox)
        {
            if (double.TryParse(tbox.Text, NumberStyles.Any, new CultureInfo(loc.GetCurrentLanguage()) { NumberFormat = _viewModel.AppSettings.NumberFormat }, out double value))
            {
                if (MaxQtyA != -1 && value > MaxQtyA)
                {
                    tbox.Text = MaxQtyA.ToString(CultureInfo.CurrentCulture);
                    var message = loc.GetLocalizedString("TransactionDialog_QtyA_LimiterMsg") + " (" + tbox.Text + ")";
                    ShowTransientNotification("", message, InfoBarSeverity.Warning);
                    QuantityLimitFlashQtyA.Stop();
                    QuantityLimitFlashQtyA.Begin();
                }
            }
        }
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

    private async void RegExTextBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter)
        {
            e.Handled = true;
            
            FocusTarget.Focus(FocusState.Programmatic);

            await Task.Yield();
        }
    }
}

