namespace CryptoPortfolioTracker.Models;

public partial class AssetAccount : BaseModel
{
    public AssetAccount()
    {
        Name = string.Empty;
        Symbol = string.Empty;
    }

    [ObservableProperty] public partial string Name { get; set; }

    [ObservableProperty] public partial double Qty { get; set; }

    [ObservableProperty] public partial string Symbol { get; set; }

    [ObservableProperty] public partial int AssetId { get; set; }
}
