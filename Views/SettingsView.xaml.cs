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

    private async void ComboBoxAC_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        await _viewModel.ChangeAppCultureAsync(comboBoxAC.SelectedIndex);
    }
}