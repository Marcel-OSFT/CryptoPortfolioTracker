namespace CryptoPortfolioTracker.Models;

public partial class TransactionDisplay : BaseModel
{
    public TransactionDisplay()
    {
    }

    // properties obtained from Context
    [ObservableProperty] public partial int Id { get; set; }

    [ObservableProperty] public partial DateTime TimeStamp { get; set; }

    [ObservableProperty] public partial string Note { get; set; } = string.Empty;

    [ObservableProperty] public partial ICollection<MutationDisplay> Mutations { get; set; } = [];

    [ObservableProperty] public partial AssetDisplay? RequestedAsset { get; set; } = null;

    [ObservableProperty] public partial TransactionDetails Details { get; set; } = new();
}