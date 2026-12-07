namespace CryptoPortfolioTracker.Dialogs;

public partial class PortfolioSettingsDialog : BaseDialog, IDialog<bool>
{
    public PortfolioSettingsDialogViewModel PortfolioSettingsViewModel { get; }
    public bool Result { get; private set; } = true;

    public PortfolioSettingsDialog(Settings appSettings)
    {
        PortfolioSettingsViewModel = new PortfolioSettingsDialogViewModel(appSettings);
        InitializeComponent();
        DataContext = this;
        SetDialogTitleAndButtons();
    }

    private void SetDialogTitleAndButtons()
    {
        Title = loc.GetLocalizedString("PortfolioSettingsDialog_Title");
        PrimaryButtonText = loc.GetLocalizedString("Common_CloseButton");
        IsPrimaryButtonEnabled = true;
    }
}