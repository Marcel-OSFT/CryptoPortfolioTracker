namespace CryptoPortfolioTracker.Dialogs;

public sealed partial class AboutDialog : BaseDialog, IDialog<bool>
{
    // WinUI 3 AOT (Ahead Of Time) requires ObservableObject inheritance so CsWinRT can generate
    // the necessary WinRT marshalling code; [ObservableObject] on the dialog is not compatible.
    public AboutDialogViewModel AboutViewModel { get; }
    private bool _openSupportDevelopmentDialog;
    private readonly IDialogService _dialogService;
    public bool Result { get; private set; }

    public AboutDialog()
    {
        AboutViewModel = new AboutDialogViewModel();
        InitializeComponent();
        DataContext = this;
        SetDialogTitleAndButtons();
        _dialogService = App.Container.GetRequiredService<IDialogService>();
        Closed += AboutDialog_Closed;
    }

    
    private void PrimaryButton_Click(ContentDialog sender, ContentDialogButtonClickEventArgs e)
    {
        Result = true;
    }

    private void SetDialogTitleAndButtons()
    {
        Title = loc.GetLocalizedString("AboutDialog_Title");
        PrimaryButtonText = loc.GetLocalizedString("Common_CloseButton");
        IsPrimaryButtonEnabled = true;
    }

    private void SupportDevelopment_Click( object sender, RoutedEventArgs e)
    {
        _openSupportDevelopmentDialog = true;

        Hide();
    }

    private async void AboutDialog_Closed( ContentDialog sender, ContentDialogClosedEventArgs args)
    {
        if (!_openSupportDevelopmentDialog)
            return;

        _openSupportDevelopmentDialog = false;

        await _dialogService.ShowAsync<SupportDevelopmentDialog, bool>();
    }


}