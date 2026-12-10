namespace CryptoPortfolioTracker.Models;

public partial class AssetTotals : BaseModel
{
    [ObservableProperty] public partial double AverageCostPrice { get; set; }
    [ObservableProperty] public partial Coin Coin { get; set; } = new();
    [ObservableProperty] public partial double CostBase { get; set; }
    [ObservableProperty] public partial bool IsHidden { get; set; } = false;
    [ObservableProperty] public partial double MarketValue { get; set; }
    [ObservableProperty] public partial double NetInvestment { get; set; }
    [ObservableProperty] public partial double NetProfitLossPerc { get; set; }
    [ObservableProperty] public partial double ProfitLoss { get; set; }
    [ObservableProperty] public partial double ProfitLossPerc { get; set; }
    [ObservableProperty] public partial double Qty { get; set; }
    [ObservableProperty] public partial double RealizedPnL { get; set; }

    public AssetTotals()
    {
    }

    partial void OnCoinChanged(Coin value)
    {
        MarketValue = Qty * value.Price;
    }

    partial void OnCostBaseChanged(double value)
    {
        AverageCostPrice = value / Qty;
        ProfitLoss = MarketValue - value;
        ProfitLossPerc = 100 * ((MarketValue - value) / value);
    }

    partial void OnMarketValueChanged(double value)
    {
        ProfitLoss = value - CostBase;
        ProfitLossPerc = 100 * ((value - CostBase) / CostBase);
    }

    partial void OnQtyChanged(double value)
    {
        if (Coin != null && Coin.Name != string.Empty) MarketValue = value * Coin.Price;
        AverageCostPrice = CostBase / value;
    }
}