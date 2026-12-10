namespace CryptoPortfolioTracker.Models;

public partial class NarrativeDisplay : BaseModel
{
    public NarrativeDisplay()
    {
    }

    [ObservableProperty] public partial int Id { get; set; }

    [ObservableProperty] public partial string Name { get; set; } = string.Empty;

    [ObservableProperty] public partial string About { get; set; } = string.Empty;

    [ObservableProperty] public partial bool IsHoldingCoins { get; set; } = false;

    [ObservableProperty] public partial double TotalValue { get; set; }

    [ObservableProperty] public partial double CostBase { get; set; }

    [ObservableProperty] public partial double ProfitLoss { get; set; }

    [ObservableProperty] public partial double ProfitLossPerc { get; set; }

    [ObservableProperty] public partial ICollection<CoinDisplay> Coins { get; set; } = [];
}