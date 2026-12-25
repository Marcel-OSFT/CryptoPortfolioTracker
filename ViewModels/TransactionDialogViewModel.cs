namespace CryptoPortfolioTracker.ViewModels;

// WinUI 3 AOT (Ahead Of Time) requires ObservableObject inheritance so CsWinRT can generate
// the necessary WinRT marshalling code; [ObservableObject] on the dialog is not compatible.
public partial class TransactionDialogViewModel : ObservableObject
{
    private readonly Settings _appSettings;

    public event Action? FeeCoinChanged;

    public event Action? PriceRequested;

    [ObservableProperty] public partial string AccountFrom { get; set; } = string.Empty;
    [ObservableProperty] public partial string AccountTo { get; set; } = string.Empty;
    [ObservableProperty] public partial double ActualPriceA { get; set; }
    public double BalanceCoinAEqualsFeeCoin { get; set; }
    [ObservableProperty] public partial string CoinA { get; set; } = string.Empty;
    [ObservableProperty] public partial string CoinB { get; set; } = string.Empty;
    public DateTimeOffset Date
    {
        get => TimeStamp.Date;
        set => TimeStamp = value.Date + TimeStamp.TimeOfDay;
    }

    [ObservableProperty] public partial string DecimalSeparator { get; set; } = string.Empty;
    [ObservableProperty] public partial string DialogTitle { get; set; } = string.Empty;
    [ObservableProperty] public partial Validator DialogValidator { get; set; } = new(10);
    [ObservableProperty] public partial Visibility EarningsCheckBoxVisibility { get; set; }
    [ObservableProperty] public partial string FeeCoin { get; set; } = string.Empty;
    [ObservableProperty] public partial double FeeQty { get; set; }
    [ObservableProperty] public partial string HeaderAccountFrom { get; set; } = string.Empty;
    [ObservableProperty] public partial string HeaderAccountTo { get; set; } = string.Empty;
    [ObservableProperty] public partial string HeaderCoinA { get; set; } = string.Empty;
    [ObservableProperty] public partial string HeaderCoinB { get; set; } = string.Empty;
    [ObservableProperty] public partial bool IsAccountsLinked { get; set; }
    [ObservableProperty] public partial bool IsEarnings { get; set; }
    [ObservableProperty] public partial bool IsValidTest { get; set; }
    [ObservableProperty] public partial List<string> ListAccountFrom { get; set; } = [];
    [ObservableProperty] public partial List<string> ListAccountTo { get; set; } = [];
    [ObservableProperty] public partial List<string> ListCoinA { get; set; } = [];
    [ObservableProperty] public partial List<string> ListCoinB { get; set; } = [];
    [ObservableProperty] public partial List<string> ListFeeCoin { get; set; } = [];
    [ObservableProperty] public partial double MaxFeeQty { get; set; }
    [ObservableProperty] public partial double MaxQtyA { get; set; }
    [ObservableProperty] public partial string Note { get; set; } = string.Empty;
    [ObservableProperty] public partial double PriceA { get; set; }
    [ObservableProperty] public partial double PriceB { get; set; }
    [ObservableProperty] public partial double QtyA { get; set; }
    [ObservableProperty] public partial double QtyB { get; set; }
    [ObservableProperty] public partial string SelectedTypeDisplay { get; set; } = string.Empty;
    public TimeSpan Time
    {
        get => TimeStamp.TimeOfDay;
        set => TimeStamp = TimeStamp.Date + value;
    }

    [ObservableProperty] public partial DateTimeOffset TimeStamp { get; set; } = DateTimeOffset.Now;
    [ObservableProperty] public partial string TransactionText { get; set; } = string.Empty;
    [ObservableProperty] public partial TransactionKind TransactionType { get; set; }

    public DateTimeOffset MaxTransactionDate { get; } = new(DateTime.Today);

    partial void OnFeeCoinChanged(string oldValue, string newValue) => FeeCoinChanged?.Invoke();

    partial void OnFeeQtyChanged(double value)
    {
        MaxQtyA = FeeCoin == CoinA ? BalanceCoinAEqualsFeeCoin - FeeQty : MaxQtyA;
        CalculatePriceB();
    }

    partial void OnIsEarningsChanged(bool value)
    {
        if (value)
        {
            PriceA = 0;
        }
        else
        {
            PriceRequested?.Invoke();
        }
    }

    partial void OnPriceAChanged(double value) => CalculatePriceB();

    partial void OnQtyAChanged(double value)
    {
        MaxFeeQty = FeeCoin == CoinA ? BalanceCoinAEqualsFeeCoin - QtyA : MaxFeeQty;
        CalculatePriceB();
    }

    partial void OnQtyBChanged(double value) => CalculatePriceB();

    partial void OnTimeStampChanged(DateTimeOffset oldValue, DateTimeOffset newValue)
    {
        OnPropertyChanged(nameof(Date));
        OnPropertyChanged(nameof(Time));
    }
    partial void OnTransactionTypeChanged(TransactionKind value)
    {
        SelectedTypeDisplay = value.AsDisplayString();
        EarningsCheckBoxVisibility = value == TransactionKind.Deposit ? Visibility.Visible : Visibility.Collapsed;
    }

    public TransactionDialogViewModel(Settings appSettings)
    {
        _appSettings = appSettings;
        InitializeAllFields();
    }

    public void InitializeAllFields()
    {
        DecimalSeparator = _appSettings.NumberFormat.NumberDecimalSeparator;

        CoinA = CoinB = AccountFrom = AccountTo = Note = FeeCoin = "";
        HeaderCoinA = HeaderCoinB = HeaderAccountFrom = HeaderAccountTo = "";

        QtyA = MaxQtyA = PriceA = PriceB = QtyB = FeeQty = -1;
        QtyA = MaxQtyA = PriceA = PriceB = QtyB = FeeQty = 0;
        ListCoinA = [];
        ListCoinB = [];
        ListAccountFrom = [];
        ListAccountTo = [];
        ListFeeCoin = [];
    }

    private void CalculatePriceB()
    {
        PriceB = QtyB == 0 ? 0 : QtyA * PriceA / QtyB;
    }


}