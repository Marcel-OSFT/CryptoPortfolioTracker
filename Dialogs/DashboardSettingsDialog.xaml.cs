using CommunityToolkit.Mvvm.Messaging;

namespace CryptoPortfolioTracker.Dialogs;

public partial class DashboardSettingsDialog : BaseDialog, IDialog<bool>
{
    private readonly IMessenger _messenger;

    private readonly Settings _settings;

    private readonly DashboardSettingsSnapshot originalSettings;

    // WinUI 3 AOT (Ahead Of Time) requires ObservableObject inheritance so CsWinRT can generate
    // the necessary WinRT marshalling code; [ObservableObject] on the dialog is not compatible.
    public DashboardSettingsDialogViewModel DashboardSettingsViewModel { get; }

    public record DashboardSettingsSnapshot
    {
        public int RsiPeriod { get; init; }
        public int MaPeriod { get; init; }
        public required string MaType { get; init; }
        public int WithinRangePerc { get; init; }
        public int CloseToPerc { get; init; }

        public int MaxPieCoins { get; init; }
        public bool IsScrollBarsExpanded { get; init; }
    }

    public bool Result { get; private set; }

    public DashboardSettingsDialog(IMessenger messenger, Settings settings)
    {
        _messenger = messenger;
        _settings = settings;
        originalSettings = new DashboardSettingsSnapshot
        {
            WithinRangePerc = settings.WithinRangePerc,
            MaxPieCoins = settings.MaxPieCoins,
            RsiPeriod = settings.RsiPeriod,
            MaPeriod = settings.MaPeriod,
            MaType = settings.MaType,
        };
        DashboardSettingsViewModel = new DashboardSettingsDialogViewModel(settings);
        InitializeComponent();
        DataContext = this;
        SetDialogTitleAndButtons();
    }

    private static string GetMaTypeByIndex(int index)
    {
        return index switch
        {
            0 => "SMA",
            1 => "EMA",
            2 => "WMA",
            3 => "VWMA",
            _ => "SMA",
        };
    }

    private void Dialog_Unloaded(object sender, RoutedEventArgs e)
    {
        var changed = new List<string>();

        if (DashboardSettingsViewModel.RsiPeriod != originalSettings.RsiPeriod) // placeholder: compare with original copy
        {
            _settings.RsiPeriod = DashboardSettingsViewModel.RsiPeriod;
            changed.Add(nameof(Settings.RsiPeriod));
        }

        if (DashboardSettingsViewModel.MaPeriod != originalSettings.MaPeriod)
        {
            _settings.MaPeriod = DashboardSettingsViewModel.MaPeriod;
            changed.Add(nameof(Settings.MaPeriod));
        }

        var maType = GetMaTypeByIndex(DashboardSettingsViewModel.MaTypeIndex);
        if (maType != originalSettings.MaType)
        {
            _settings.MaType = maType;
            changed.Add(nameof(Settings.MaType));
        }

        if (DashboardSettingsViewModel.WithinRangePerc != originalSettings.WithinRangePerc)
        {
            _settings.WithinRangePerc = DashboardSettingsViewModel.WithinRangePerc;
            changed.Add(nameof(Settings.WithinRangePerc));
        }

        if (DashboardSettingsViewModel.MaxPieCoins != originalSettings.MaxPieCoins)
        {
            _settings.MaxPieCoins = DashboardSettingsViewModel.MaxPieCoins;
            changed.Add(nameof(Settings.MaxPieCoins));
        }

        _messenger.Send(new DashboardSettingsChangedMessage(changed));
    }

    private void SetDialogTitleAndButtons()
    {
        Title = loc.GetLocalizedString("DashboardSettingsDialog_Title");
        PrimaryButtonText = loc.GetLocalizedString("Common_CloseButton");
        IsPrimaryButtonEnabled = true;
        Result = true;
    }
}