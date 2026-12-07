namespace CryptoPortfolioTracker.ViewModels
{
    // WinUI 3 AOT (Ahead Of Time) requires ObservableObject inheritance so CsWinRT can generate
    // the necessary WinRT marshalling code; [ObservableObject] on the dialog is not compatible.
    public partial class DashboardSettingsDialogViewModel : ObservableObject
    {
        private readonly Settings _appSettings;

        [ObservableProperty] public partial bool IsCardExpanded { get; set; }
        [ObservableProperty] public partial bool IsCardEnabled { get; set; }
        [ObservableProperty] public partial bool IsScrollBarsExpanded { get; set; }
        [ObservableProperty] public partial int CloseToPerc { get; set; }
        [ObservableProperty] public partial int WithinRangePerc { get; set; }
        [ObservableProperty] public partial int MaxPieCoins { get; set; }
        [ObservableProperty] public partial int RsiPeriod { get; set; }
        [ObservableProperty] public partial int MaPeriod { get; set; }
        [ObservableProperty] public partial int MaTypeIndex { get; set; }
        partial void OnIsScrollBarsExpandedChanged(bool value) => _appSettings.IsScrollBarsExpanded = value;
        partial void OnCloseToPercChanged(int value) => _appSettings.CloseToPerc = value;


        public DashboardSettingsDialogViewModel(Settings appSettings)
        {
            _appSettings = appSettings;
            IsCardExpanded = true;
            IsCardEnabled = true;
            InitializeFields();
        
        }

        private void InitializeFields()
        {
            WithinRangePerc = _appSettings.WithinRangePerc;
            CloseToPerc = _appSettings.CloseToPerc;
            MaxPieCoins = _appSettings.MaxPieCoins;
            RsiPeriod = _appSettings.RsiPeriod;
            MaPeriod = _appSettings.MaPeriod;
            MaTypeIndex = _appSettings.MaType switch
            {
                "SMA" => 0,
                "EMA" => 1,
                "WMA" => 2,
                "VWMA" => 3,
                _ => 0,
            };
        }


    }
}
