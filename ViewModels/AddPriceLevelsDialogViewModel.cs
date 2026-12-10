namespace CryptoPortfolioTracker.ViewModels
{
    // WinUI 3 AOT (Ahead Of Time) requires ObservableObject inheritance so CsWinRT can generate
    // the necessary WinRT marshalling code; [ObservableObject] on the dialog is not compatible.
    public partial class AddPriceLevelsDialogViewModel : ObservableObject
    {
        [ObservableProperty] public partial double TpValue { get; set; }
        [ObservableProperty] public partial string TpNote { get; set; } = string.Empty;
        [ObservableProperty] public partial double BuyValue { get; set; }
        [ObservableProperty] public partial string BuyNote { get; set; } = string.Empty;
        [ObservableProperty] public partial double StopValue { get; set; }
        [ObservableProperty] public partial string StopNote { get; set; } = string.Empty;
        [ObservableProperty] public partial bool IsValidTest { get; set; } = false;
        [ObservableProperty] public partial string DecimalSeparator { get; set; }

        public AddPriceLevelsDialogViewModel(Settings appSettings, AddPriceLevelsDialogParameters parameters)
        {
            DecimalSeparator = appSettings.NumberFormat.NumberDecimalSeparator;
            InitializeFields(parameters.coin.PriceLevels);
        }

        private void InitializeFields(ICollection<PriceLevel> priceLevels)
        {
            foreach (var level in priceLevels)
            {
                if (level.Type == PriceLevelType.TakeProfit)
                {
                    TpValue = level.Value;
                    TpNote = level.Note;
                }
                else if (level.Type == PriceLevelType.Buy)
                {
                    BuyValue = level.Value;
                    BuyNote = level.Note;
                }
                else if (level.Type == PriceLevelType.Stop)
                {
                    StopValue = level.Value;
                    StopNote = level.Note;
                }
            }
        }
    }
}