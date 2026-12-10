namespace CryptoPortfolioTracker.Dialogs;

public enum AuthenticationDialogAction
{
    None,
    Authenticated,
    Cancelled,
    ForgotPassword
}

public sealed partial class AuthenticationDialog : BaseDialog, IDialog<AuthenticationDialogResult>
{
    private string _password = string.Empty;

    public string CancelButtonText { get; }
    public string ForgotPasswordText { get; }
    public string OkButtonText { get; }
    public string Password => _password;
    public string PasswordLabel { get; }
    public string PasswordPlaceholder { get; }
    public AuthenticationDialogResult Result { get; private set; } = new AuthenticationDialogResult(string.Empty, AuthenticationDialogAction.None);
    public string TitleText { get; }

    public AuthenticationDialog(string? titleText = null)
    {
        InitializeComponent();

        TitleText = titleText ?? loc.GetLocalizedString("Messages_Authentication_Required");

        OkButtonText = loc.GetLocalizedString("Common_OkButton");

        CancelButtonText = loc.GetLocalizedString("Common_CancelButton");

        PasswordLabel = loc.GetLocalizedString("Messages_Authentication_Password");

        PasswordPlaceholder = loc.GetLocalizedString("Messages_Authentication_PlaceholderText");

        ForgotPasswordText = loc.GetLocalizedString("Messages_Authentication_ForgotPassword");
    }

    private void ContentDialog_CloseButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        Result = new AuthenticationDialogResult(string.Empty, AuthenticationDialogAction.Cancelled);
    }

    private void ContentDialog_PrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        Result = new AuthenticationDialogResult(_password, AuthenticationDialogAction.Authenticated);
    }

    private void ForgotPasswordLink_Click(object sender, RoutedEventArgs e)
    {
        Result = new AuthenticationDialogResult(string.Empty, AuthenticationDialogAction.ForgotPassword);
        Hide();
    }

    private void PasswordInput_PasswordChanged(object sender, RoutedEventArgs e)
    {
        _password = PasswordInput.Password;
    }
}