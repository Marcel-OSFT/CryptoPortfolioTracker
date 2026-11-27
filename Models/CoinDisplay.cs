namespace CryptoPortfolioTracker.Models;

public partial class CoinDisplay : BaseModel
{
    public CoinDisplay()
    {

    }

    public ICollection<AssetDisplay> Assets { get; set; } = [];
    public NarrativeDisplay Narrative { get; set; } = new NarrativeDisplay();
    [ObservableProperty] public partial ICollection<PriceLevelDisplay> PriceLevels { get; set; } = new List<PriceLevelDisplay>();

    [ObservableProperty] public partial int Id { get; set; }

    [ObservableProperty] public partial string ApiId { get; set; } = string.Empty;

    [ObservableProperty] public partial string Name { get; set; } = string.Empty;

    [ObservableProperty] public partial string Symbol { get; set; } = string.Empty;

    [ObservableProperty] public partial long Rank { get; set; }

    [ObservableProperty] public partial string ImageUri { get; set; } = string.Empty;

    [ObservableProperty] public partial double Price { get; set; }

    [ObservableProperty] public partial double Ath { get; set; }

    [ObservableProperty] public partial double Change52Week { get; set; }

    [ObservableProperty] public partial double Change1Month { get; set; }

    [ObservableProperty] public partial double MarketCap { get; set; }

    [ObservableProperty] public partial string About { get; set; } = string.Empty;

    [ObservableProperty] public partial double Change24Hr { get; set; }

    [ObservableProperty] public partial string Note { get; set; } = string.Empty;

    [ObservableProperty] public partial bool IsAsset { get; set; }

    [ObservableProperty] public partial bool IsMissingFromSource { get; set; }


}
