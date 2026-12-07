namespace CryptoPortfolioTracker.ViewModels
{
    public partial class AssignNarrativeDialogViewModel : ObservableObject
    {
        // WinUI 3 AOT (Ahead Of Time) requires ObservableObject inheritance so CsWinRT can generate
        // the necessary WinRT marshalling code; [ObservableObject] on the dialog is not compatible.
        [ObservableProperty] public partial List<Narrative> Narratives { get; set; } = new();

        [ObservableProperty] public partial Narrative SelectedNarrative { get; set; } = new();
        [ObservableProperty] public partial string About { get; set; } = string.Empty;

        partial void OnSelectedNarrativeChanged(Narrative oldValue, Narrative newValue)
        {
            About = newValue?.About ?? string.Empty;
        }

        public AssignNarrativeDialogViewModel(AssignNarrativeDialogParameters parameters)
        {
            Narratives = parameters.narratives ?? new List<Narrative>();
            SelectedNarrative = Narratives.FirstOrDefault(x => x.Name == parameters.coin.Narrative.Name) ?? new();
            About = SelectedNarrative?.About ?? string.Empty;
        }
    }
}