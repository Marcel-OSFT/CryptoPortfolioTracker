using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.ApplicationModel.DataTransfer;

namespace CryptoPortfolioTracker.Dialogs;

public sealed partial class SupportDevelopmentDialog : BaseDialog, IDialog<bool>
{
    private DonationOption? _selectedDonationOption;

    public bool Result { get; private set; }

    public SupportDevelopmentDialog()
    {
        InitializeComponent();
        SetDialogTitleAndButtons();
    }

    private void DonationCurrencySelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DonationCurrencySelector.SelectedItem is not RadioButton selected || selected.Tag is not string key)
            return;

        var option = key switch
        {
            "BTC" => new DonationOption("Bitcoin (BTC) - Bitcoin network", AppConstants.BtcAddress, "ms-appx:///Assets/Donation/bitcoin-qr.png"),
            "ETH" => new DonationOption("Ethereum (ETH) - Ethereum mainnet", AppConstants.EthAddress, "ms-appx:///Assets/Donation/ethereum-qr.png"),
            "SOL" => new DonationOption("Solana (SOL) - Solana network", AppConstants.SolAddress, "ms-appx:///Assets/Donation/solana-qr.png"),
            "USDC_ARB" => new DonationOption("USD Coin (USDC) - Arbitrum One", AppConstants.UsdcArbAddress, "ms-appx:///Assets/Donation/usdc-arbitrum-qr.png"),
            "USDC_BSC" => new DonationOption("USD Coin (USDC) - BNB Smart Chain (BSC)", AppConstants.UsdcBscAddress, "ms-appx:///Assets/Donation/usdc-bsc-qr.png"),
            _ => null
        };

        if (option is null)
            return;

        _selectedDonationOption = option;
        DonationDetailsPanel.Visibility = Visibility.Visible;
        SelectedCurrencyText.Text = option.Name;

        var address = option.Address?.Trim() ?? string.Empty;
        var isConfigured = IsConfiguredAddress(address);

        DonationAddressTextBox.Text = isConfigured ? address : string.Empty;
        CopyAddressButton.IsEnabled = isConfigured;
        DonationQrImage.Visibility = isConfigured ? Visibility.Visible : Visibility.Collapsed;
        DonationQrImage.Source = isConfigured ? new BitmapImage(new Uri(option.QrUri)) : null;
        CopyStatusText.Text = isConfigured ? string.Empty : "Donation details for this option have not been configured.";

        DonationScrollViewer.UpdateLayout();
        DonationScrollViewer.ChangeView(null, DonationScrollViewer.ScrollableHeight, null, true);

    }

    private void CopyAddress_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedDonationOption is not { } option || !IsConfiguredAddress(option.Address))
        {
            CopyStatusText.Text = "This donation address is not configured.";
            return;
        }

        var dataPackage = new DataPackage();
        dataPackage.SetText(option.Address.Trim());
        Clipboard.SetContent(dataPackage);

        CopyStatusText.Text = $"{option.Name} address copied to clipboard.";
        Result = true;
    }

    private static bool IsConfiguredAddress(string? address)
    {
        return !string.IsNullOrWhiteSpace(address) &&
               !address.StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase);
    }

    private void SetDialogTitleAndButtons()
    {
        Title = string.Empty;
        PrimaryButtonText = loc.GetLocalizedString("Common_CloseButton");
        IsPrimaryButtonEnabled = true;
    }

    private sealed record DonationOption(string Name, string Address, string QrUri);

}