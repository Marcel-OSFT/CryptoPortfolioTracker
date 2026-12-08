namespace CryptoPortfolioTracker.Models;

public partial class AssetTotalsDisplay : BaseModel
{
    public AssetTotalsDisplay()
    {
        
    }

    [ObservableProperty] public partial double AverageCostPrice { get; set; }
    [ObservableProperty] public partial CoinDisplay Coin { get; set; } = new();
    [ObservableProperty] public partial double CostBase { get; set; }
    [ObservableProperty] public partial bool IsHidden { get; set; } = false;
    [ObservableProperty] public partial double MarketValue { get; set; }
    [ObservableProperty] public partial double NetInvestment { get; set; }
    [ObservableProperty] public partial double NetProfitLossPerc { get; set; }
    [ObservableProperty] public partial double ProfitLoss { get; set; }
    [ObservableProperty] public partial double ProfitLossPerc { get; set; }
    [ObservableProperty] public partial double Qty { get; set; }
    [ObservableProperty] public partial double RealizedPnL { get; set; }
}
