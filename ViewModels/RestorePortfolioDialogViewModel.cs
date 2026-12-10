namespace CryptoPortfolioTracker.ViewModels
{
    public partial class RestorePortfolioDialogViewModel : ObservableObject
    {
        [ObservableProperty] public partial string PortfolioName { get; set; } = string.Empty;
        [ObservableProperty] public partial string FileName { get; set; } = string.Empty;
        [ObservableProperty] public partial string Explanation { get; set; } = string.Empty;
    }
}
