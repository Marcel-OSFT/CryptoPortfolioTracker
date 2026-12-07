namespace CryptoPortfolioTracker.Models
{
    public partial class Portfolio : ObservableObject
    {
        public string Name { get; set; } = string.Empty;
        public string Signature { get; set; } = string.Empty;

        [ObservableProperty] public partial DateTime LastAccess { get; set; } = DateTime.MinValue;
    }
}
