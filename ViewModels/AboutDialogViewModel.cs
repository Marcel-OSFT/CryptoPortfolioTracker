namespace CryptoPortfolioTracker.ViewModels
{
    // WinUI 3 AOT (Ahead Of Time) requires ObservableObject inheritance so CsWinRT can generate
    // the necessary WinRT marshalling code; [ObservableObject] on the dialog is not compatible.
    public partial class AboutDialogViewModel : ObservableObject
    {
        [ObservableProperty] public partial string BtcAddress { get; set; } = AppConstants.BtcAddress;
        [ObservableProperty] public partial string BtcImage { get; set; } = AppConstants.AppPath + "\\Assets\\bitcoin.png";
        [ObservableProperty] public partial string EthAddress { get; set; } = AppConstants.EthAddress;
        [ObservableProperty] public partial string EthImage { get; set; } = AppConstants.AppPath + "\\Assets\\ethereum.png";
        [ObservableProperty] public partial string ImageCPT { get; set; } = AppConstants.AppPath + "\\Assets\\AppIcons\\CPT_multi.ico";
        //[ObservableProperty] public partial string UsdcArbAddress { get; set; } = AppConstants.UsdcArbAddress;
        [ObservableProperty] public partial string UsdcBscAddress { get; set; } = AppConstants.UsdcBscAddress;
        [ObservableProperty] public partial string UsdcImage { get; set; } = AppConstants.AppPath + "\\Assets\\usdc.png";
        [ObservableProperty] public partial string Version { get; set; } = AppConstants.ProductVersion;
    }
}