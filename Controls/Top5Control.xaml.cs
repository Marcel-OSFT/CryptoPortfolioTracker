using CryptoPortfolioTracker.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.ComponentModel;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace CryptoPortfolioTracker.Controls;

public partial class Top5Control : UserControl, INotifyPropertyChanged
{
    public readonly DashboardViewModel _viewModel;

    public event PropertyChangedEventHandler? PropertyChanged;

    public Top5Control()
    {
        InitializeComponent();
        _viewModel = DashboardViewModel.Current ?? throw new InvalidOperationException("DashboardViewModel.Current is null");
        DataContext = _viewModel;
    }

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private async void Control_Loaded(object sender, RoutedEventArgs e)
    {
        await _viewModel.Top5ControlLoaded();
    }
}