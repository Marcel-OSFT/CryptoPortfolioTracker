namespace CryptoPortfolioTracker.Models;

public partial class AssetDisplay : BaseModel
{
    public AssetDisplay()
    {

    }

    [ObservableProperty] public partial int Id { get; set; }

    [ObservableProperty] public partial double Qty { get; set; }

    [ObservableProperty] public partial double AverageCostPrice { get; set; }

    [ObservableProperty] public partial double RealizedPnL { get; set; }

    [ObservableProperty] public partial CoinDisplay Coin { get; set; } = new();

    [ObservableProperty] public partial AccountDisplay Account { get; set; } = new();

    [ObservableProperty] public partial ICollection<MutationDisplay> Mutations { get; set; } = [];
}
