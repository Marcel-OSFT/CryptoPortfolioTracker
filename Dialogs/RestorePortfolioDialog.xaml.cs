using System.IO.Compression;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace CryptoPortfolioTracker.Dialogs;

public sealed partial class RestorePortfolioDialog : BaseDialog, IDialog<RestorePortfolioDialogResult>
{
    public Portfolio? Portfolio;

    private readonly PortfolioService _portfolioService;

    public RestorePortfolioDialogViewModel RestorePortfolioViewModel { get; }
    public RestorePortfolioDialogResult Result { get; private set; } = new RestorePortfolioDialogResult(null, string.Empty);

    public RestorePortfolioDialog(PortfolioService portfolioService)
    {
        RestorePortfolioViewModel = new RestorePortfolioDialogViewModel();
        InitializeComponent();
        _portfolioService = portfolioService;
        DataContext = this;
        SetDialogTitleAndButtons();
    }

    [RelayCommand]
    private async Task Browse()
    {
        var picker = new FileOpenPicker
        {
            ViewMode = PickerViewMode.Thumbnail,
            SuggestedStartLocation = PickerLocationId.Desktop
        };
        picker.FileTypeFilter.Add(".bak");

        // Get the handle of the current window
        var hwnd = WindowNative.GetWindowHandle(App.Window);
        InitializeWithWindow.Initialize(picker, hwnd);

        StorageFile file = await picker.PickSingleFileAsync();
        if (file != null)
        {
            RestorePortfolioViewModel.FileName = file.Path;
            var tempFolder = Path.Combine(AppConstants.AppDataPath, "Temp");

            // temporary extraction to get the signature
            if (Directory.Exists(tempFolder)) Directory.Delete(tempFolder, true);
            try
            {
                await ZipFile.ExtractToDirectoryAsync(RestorePortfolioViewModel.FileName, tempFolder);
            }
            catch (Exception)
            {
                RestorePortfolioViewModel.Explanation = loc.GetLocalizedString("RestorePortfolioDialog_ExplError");
                return;
            }

            var signature = Directory.GetDirectories(tempFolder, "*-*-*-*-*").FirstOrDefault();

            if (signature == string.Empty)
            {
                RestorePortfolioViewModel.Explanation = loc.GetLocalizedString("RestorePortfolioDialog_ExplNoSignature");
            }

            signature = Path.GetRelativePath(tempFolder, signature);

            //check if this backup belongs to an existing portfolio
            var portfolio = _portfolioService.GetPortfolioBySignature(signature);

            if (portfolio != null)
            {
                RestorePortfolioViewModel.PortfolioName = portfolio.Name;
                RestorePortfolioViewModel.FileName = file.Path;
                // show Expainer text that this backup belongs to an existing portfolio
                RestorePortfolioViewModel.Explanation = loc.GetLocalizedString("RestorePortfolioDialog_ExplPortfolioExist");
                txtName.Visibility = Visibility.Visible;
                Portfolio = portfolio;
            }
            else
            {
                // The backup is from a portfolio that is not in the actual list. So provide the oportunity to restore
                // it as a new Portfolio with the name that is stored in the pid.json file
                var pidFile = Directory.GetFiles(Path.Combine(tempFolder, signature), "*pid.json").FirstOrDefault();
                var pid = PortfolioService.GetPidFromJson(pidFile);

                RestorePortfolioViewModel.PortfolioName = pid;
                RestorePortfolioViewModel.FileName = file.Path;
                // show Explainer text that this backup is from a portfolio that is not in the actual list.
                RestorePortfolioViewModel.Explanation = loc.GetLocalizedString("RestorePortfolioDialog_ExplPortfolioNotExist");
                txtName.Visibility = Visibility.Visible;
                Portfolio = new Portfolio() { Name = pid, Signature = signature };
            }
            if (Directory.Exists(tempFolder)) Directory.Delete(tempFolder, true);
            IsPrimaryButtonEnabled = true;
        }
        else
        {
            // No file was selected
            Portfolio = null;
        }
    }

    private void Button_Click_Accept(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        Result = new RestorePortfolioDialogResult(Portfolio, RestorePortfolioViewModel.FileName);
    }

    private void SetDialogTitleAndButtons()
    {
        Title = loc.GetLocalizedString("PortfolioDialog_Title_Restore");
        PrimaryButtonText = loc.GetLocalizedString("PortfolioDialog_PrimaryButton_Restore");
        CloseButtonText = loc.GetLocalizedString("PortfolioDialog_CloseButton");
        IsPrimaryButtonEnabled = false;
        RestorePortfolioViewModel.Explanation = string.Empty;
        txtName.Visibility = Visibility.Collapsed;
        RestorePortfolioViewModel.FileName = loc.GetLocalizedString("RestorePortfolioDialog_FileNamePlaceholder");
    }
}