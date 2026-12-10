namespace CryptoPortfolioTracker.Models;

public partial class MutationDisplay : BaseModel
{
    public MutationDisplay()
    {
    }

    [ObservableProperty] public partial int Id { get; set; }

    [ObservableProperty] public partial TransactionKind Type { get; set; } = TransactionKind.Deposit;

    [ObservableProperty] public partial double Qty { get; set; }

    [ObservableProperty] public partial double Price { get; set; }

    [ObservableProperty] public partial MutationDirection Direction { get; set; } = MutationDirection.In;

    [ObservableProperty] public partial AssetDisplay Asset { get; set; } = new();

    [ObservableProperty] public partial TransactionDisplay Transaction { get; set; } = new();
}