namespace CryptoPortfolioTracker.ViewModels
{
    // WinUI 3 AOT (Ahead Of Time) requires ObservableObject inheritance so CsWinRT can generate
    // the necessary WinRT marshalling code; [ObservableObject] on the dialog is not compatible.
    public partial class AddCoinDialogViewModel : ObservableObject
    {
        [ObservableProperty] public partial Visibility BePatientVisibility { get; set; } = Visibility.Collapsed;
        [ObservableProperty] public partial List<string> CoinList { get; set; }
        [ObservableProperty] public partial List<Narrative> Narratives { get; set; }
        [ObservableProperty] public partial string CoinName { get; set; } = string.Empty;
        [ObservableProperty] public partial Narrative InitialNarrative { get; set; }

        public AddCoinDialogViewModel(AddCoinDialogParameters parameters)
        {
            CoinList = parameters.searchList ?? new List<string>();
            Narratives = parameters.narratives ?? new List<Narrative>();
            InitialNarrative = Narratives.FirstOrDefault(x => x.Name == "- Not Assigned -") ?? new();
        }
    }
}