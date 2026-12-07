namespace CryptoPortfolioTracker.Dialogs;

public sealed partial class CopyPortfolioDialog : BaseDialog, IDialog<CopyPortfolioDialogResult>
{
    private readonly PortfolioService _portfolioService;
    private readonly Portfolio? _portfolioToCopy;

    public bool NeedPartialCopy { get; private set; }
    public string NewPortfolioName { get; private set; } = string.Empty;
    public CopyPortfolioDialogResult Result { get; private set; } = new CopyPortfolioDialogResult(string.Empty, false);

    public CopyPortfolioDialog(PortfolioService portfolioservice, CopyPortfolioDialogParameters parameters)
    {
        this.InitializeComponent();
        _portfolioService = portfolioservice;
        _portfolioToCopy = parameters.portfolio;
        SetDialogTitleAndButtons();
    }

    private void Button_Click_Accept(ContentDialog sender, ContentDialogButtonClickEventArgs e)
    {
        NewPortfolioName = MkOsft.NormalizeName(txtName.Text);
        Result = new CopyPortfolioDialogResult(NewPortfolioName, NeedPartialCopy);
    }

    private void CopyOptions_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is RadioButtons rb && rb.SelectedIndex >= 0)
        {
            if (rb.SelectedIndex == 0)
            {
                NeedPartialCopy = false;
            }
            else
            {
                NeedPartialCopy = true;
            }
        }
    }

    private void PortfolioName_LosingFocus(Microsoft.UI.Xaml.UIElement sender, Microsoft.UI.Xaml.Input.LosingFocusEventArgs args)
    {
        var doesExist = _portfolioService.DoesPortfolioNameExist(txtName.Text);

        txtName.Text = MkOsft.NormalizeName(txtName.Text);

        if (doesExist)
        {
            txtName.Text = string.Empty;
            txtName.PlaceholderText = loc.GetLocalizedString("PortfolioDialog_NameExists");
        }
    }

    private void PortfolioName_TextChanging(TextBox sender, TextBoxTextChangingEventArgs args)
    {
        IsPrimaryButtonEnabled = txtName.Text.Length > 0;
    }

    private void SetDialogTitleAndButtons()
    {
        txtName.Text = _portfolioToCopy is not null ? _portfolioToCopy.Name + " - Copy" : string.Empty;

        Title = loc.GetLocalizedString("PortfolioDialog_Title_Copy") + $" {_portfolioToCopy?.Name}";
        PrimaryButtonText = loc.GetLocalizedString("PortfolioDialog_PrimaryButton_Copy");
        CloseButtonText = loc.GetLocalizedString("PortfolioDialog_CloseButton");
        IsPrimaryButtonEnabled = txtName.Text.Length > 0;
    }
}