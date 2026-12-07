namespace CryptoPortfolioTracker.Dialogs;

public sealed partial class AboutDialog : BaseDialog, IDialog<bool>
{
    // WinUI 3 AOT (Ahead Of Time) requires ObservableObject inheritance so CsWinRT can generate
    // the necessary WinRT marshalling code; [ObservableObject] on the dialog is not compatible.
    public AboutDialogViewModel AboutViewModel { get; }

    public bool Result { get; private set; }

    public AboutDialog()
    {
        AboutViewModel = new AboutDialogViewModel();
        InitializeComponent();
        DataContext = this;
        SetDialogTitleAndButtons();
    }

    private async void Dialog_Loading(FrameworkElement sender, object args)
    {
        await GetCryptoAddresses();
    }

    private async Task GetCryptoAddresses()
    {
        /* Temporary output file to work with (located in AppData)*/
        var temp_file = AppConstants.AppDataPath + "\\addresses.txt";
        var addressesUrl = AppConstants.Url + "//addresses.txt";

        /* Use the WebClient class to download the file from your server */
        using (var httpClient = new HttpClient())
        {
            try
            {
                var response = await httpClient.GetAsync(addressesUrl);

                using var fs = new FileStream(temp_file, FileMode.Create);
                await response.Content.CopyToAsync(fs);
            }
            catch (Exception)
            {
                /* Handle exceptions */
                return;
            }
        }

        /* Check if temporary file was downloaded of not */
        if (File.Exists(temp_file))
        {
            /* Get the file content and split it in two */
            var address_data = (await File.ReadAllTextAsync(temp_file)).Split(';');

            /* Variable to store the app new version (without the periods)*/
            AboutViewModel.BtcAddress = address_data[0];
            AboutViewModel.EthAddress = address_data[1];
            AboutViewModel.UsdcBscAddress = address_data[2];
        }
        /* Delete the temporary file after using it */
        if (File.Exists(temp_file))
        {
            File.Delete(temp_file);
        }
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
}