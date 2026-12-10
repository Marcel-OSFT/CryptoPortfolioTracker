namespace CryptoPortfolioTracker.Models;

public partial class AccountDisplay : BaseModel
{
    public AccountDisplay()
    {
    }

    [ObservableProperty] public partial int Id { get; set; }

    [ObservableProperty] public partial string Name { get; set; } = string.Empty;

    [ObservableProperty] public partial string About { get; set; } = string.Empty;

    [ObservableProperty] public partial bool IsHoldingAsset { get; set; }

    [ObservableProperty] public partial double TotalValue { get; set; }

    [ObservableProperty] public partial ICollection<AssetDisplay> Assets { get; set; } = new List<AssetDisplay>();
}