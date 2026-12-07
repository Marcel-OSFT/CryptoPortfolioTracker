namespace CryptoPortfolioTracker.Dialogs;

public sealed partial class AssignNarrativeDialog : BaseDialog, IDialog<Narrative>
{
    // WinUI 3 AOT (Ahead Of Time) requires ObservableObject inheritance so CsWinRT can generate
    // the necessary WinRT marshalling code; [ObservableObject] on the dialog is not compatible.
    public AssignNarrativeDialogViewModel AssignNarrativeViewModel { get; }

    public Narrative? Result { get; private set; }

    private Coin _coin;

    public AssignNarrativeDialog(AssignNarrativeDialogParameters parameters)
    {
        AssignNarrativeViewModel = new AssignNarrativeDialogViewModel(parameters);
        _coin = parameters.coin;
        InitializeComponent();
        SetDialogTitleAndButtons();
    }

    private void SetDialogTitleAndButtons()
    {
        Title = loc.GetLocalizedString("AssignNarrativeDialog_Title_Edit") + " " + _coin.Name;
        PrimaryButtonText = loc.GetLocalizedString("AssignNarrativeDialog_PrimaryButton_Edit");
        CloseButtonText = loc.GetLocalizedString("NarrativeDialog_CloseButton");
    }

    private void Button_Click_AcceptNarrative(ContentDialog sender, ContentDialogButtonClickEventArgs e)
    {
        Result = AssignNarrativeViewModel.SelectedNarrative;
    }
}