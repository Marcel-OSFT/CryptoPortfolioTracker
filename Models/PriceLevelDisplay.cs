namespace CryptoPortfolioTracker.Models
{
    public partial class PriceLevelDisplay : BaseModel
    {
        public PriceLevelDisplay()
        {
        }

        [ObservableProperty] public partial int Id { get; set; }

        [ObservableProperty] public partial PriceLevelType Type { get; set; }

        [ObservableProperty] public partial double Value { get; set; }

        [ObservableProperty] public partial string Note { get; set; } = string.Empty;

        [ObservableProperty] public partial PriceLevelStatus Status { get; set; }

        [ObservableProperty] public partial double DistanceToValuePerc { get; set; }

        [ObservableProperty] public partial CoinDisplay Coin { get; set; } = new();

        partial void OnValueChanged(double oldValue, double newValue)
        {
            CalculateDistanceToValue(newValue);
        }

        public void CalculateDistanceToValue(double newValue)
        {
            if (Coin == null || Coin.Price == 0 || newValue == 0)
            {
                DistanceToValuePerc = 0;
                return;
            }
            var dist = (100 * (Coin.Price - newValue) / Value);
            DistanceToValuePerc = dist;
        }
    }
}