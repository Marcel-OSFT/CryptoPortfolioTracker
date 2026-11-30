using CommunityToolkit.Mvvm.ComponentModel;
using CryptoPortfolioTracker.Enums;
using CryptoPortfolioTracker.Services;
using LiveChartsCore.Themes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using WinUI3Localizer;

namespace CryptoPortfolioTracker.Dialogs;

[ObservableObject]
public sealed partial class AboutDialog : BaseDialog, IDialog<bool>
{
    #region Private Fields

    [ObservableProperty] private string btcAddress;
    [ObservableProperty] private string btcImage;
    [ObservableProperty] private string ethAddress;
    [ObservableProperty] private string ethImage;
    [ObservableProperty] private string imageCPT;
    [ObservableProperty] private string usdcArbAddress;
    [ObservableProperty] private string usdcBscAddress;
    [ObservableProperty] private string usdcImage;
    [ObservableProperty] private string version;

    #endregion Private Fields

    #region Public Properties

    public bool Result { get; private set; }

    #endregion Public Properties

    #region Public Constructors

    public AboutDialog()
    {
        ImageCPT = AppConstants.AppPath + "\\Assets\\AppIcons\\CPT_multi.ico";
        BtcImage = AppConstants.AppPath + "\\Assets\\bitcoin.png";
        EthImage = AppConstants.AppPath + "\\Assets\\ethereum.png";
        UsdcImage = AppConstants.AppPath + "\\Assets\\usdc.png";
        Version = AppConstants.ProductVersion;
        BtcAddress = string.Empty;
        EthAddress = string.Empty;
        UsdcArbAddress = string.Empty;
        UsdcBscAddress = string.Empty;
        InitializeComponent();
        DataContext = this;
        SetDialogTitleAndButtons();
    }

    #endregion Public Constructors

    #region Public Methods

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
            var address_data = File.ReadAllText(temp_file).Split(';');

            /* Variable to store the app new version (without the periods)*/
            BtcAddress = address_data[0];
            EthAddress = address_data[1];
            UsdcBscAddress = address_data[2];
            //UsdcBscAddress = address_data[3];
        }
        /* Delete the temporary file after using it */
        if (File.Exists(temp_file))
        {
            File.Delete(temp_file);
        }
    }

    #endregion Public Methods

    #region Private Methods

    private async void Dialog_Loading(Microsoft.UI.Xaml.FrameworkElement sender, object args)
    {
        await GetCryptoAddresses();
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

    #endregion Private Methods
}