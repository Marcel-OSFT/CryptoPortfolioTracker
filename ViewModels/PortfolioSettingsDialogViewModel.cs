namespace CryptoPortfolioTracker.ViewModels
{
    public partial class PortfolioSettingsDialogViewModel : ObservableObject
    {
        private readonly Settings _appSettings;

        [ObservableProperty] public partial bool IsCardExpanded { get; set; }
        [ObservableProperty] public partial bool IsCardEnabled { get; set; }
        [ObservableProperty] public partial bool IsScrollBarsExpanded { get; set; }
        [ObservableProperty] public partial bool IsHidingZeroBalances { get; set; }
        [ObservableProperty] public partial bool IsHidingCapitalFlow { get; set; }
        partial void OnIsHidingZeroBalancesChanged(bool value) => _appSettings.IsHidingZeroBalances = value;
        partial void OnIsScrollBarsExpandedChanged(bool value) => _appSettings.IsScrollBarsExpanded = value;
        partial void OnIsHidingCapitalFlowChanged(bool value) => _appSettings.IsHidingCapitalFlow = value;

        public PortfolioSettingsDialogViewModel(Settings appSettings)
        {
            _appSettings = appSettings;
            IsCardExpanded = true;
            IsCardEnabled = true;
            InitializeFields();
        }

        private void InitializeFields()
        {
            IsHidingZeroBalances = _appSettings.IsHidingZeroBalances;
            IsHidingCapitalFlow = _appSettings.IsHidingCapitalFlow;
        }
    }
}
