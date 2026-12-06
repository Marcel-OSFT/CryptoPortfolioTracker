using System.Runtime.CompilerServices;

namespace CryptoPortfolioTracker.Controls;

public partial class HeatMapControl : UserControl, INotifyPropertyChanged
{
    public readonly DashboardViewModel _viewModel;

    public event PropertyChangedEventHandler? PropertyChanged;

    public event EventHandler<RoutedEventArgs>? ToggleButtonClick;

    public HeatMapControl()
    {
        InitializeComponent();
        _viewModel = DashboardViewModel.Current ?? throw new InvalidOperationException("DashboardViewModel.Current is null");
        DataContext = _viewModel;
    }

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private void Control_Loaded(object sender, RoutedEventArgs e)
    {
        _viewModel.HeatMapControlLoaded();
    }

    private void HeatMap_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        _viewModel.ChangeBubbleSize(e);
    }

    private void ToggleButton_Click(object sender, RoutedEventArgs e)
    {
        ToggleButtonClick?.Invoke(this, e);
    }
}