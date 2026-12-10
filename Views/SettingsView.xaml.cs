namespace CryptoPortfolioTracker.Views;

public partial class SettingsView : Page
{
    public readonly SettingsViewModel _viewModel;
    public static SettingsView? Current;

    public SettingsView(SettingsViewModel viewModel)
    {
        Current = this;
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = _viewModel;
        VersionNumber.Text = AppConstants.ProductVersion;
    }
}