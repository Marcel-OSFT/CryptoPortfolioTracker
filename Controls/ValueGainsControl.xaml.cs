using CryptoPortfolioTracker.Models;
using CryptoPortfolioTracker.ViewModels;
using LiveChartsCore.SkiaSharpView.Painting;
using LiveChartsCore.SkiaSharpView;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using SkiaSharp;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System;

namespace CryptoPortfolioTracker.Controls;

public partial class ValueGainsControl : UserControl, INotifyPropertyChanged
{
    public readonly DashboardViewModel _viewModel;

    public event PropertyChangedEventHandler? PropertyChanged;

    public ValueGainsControl()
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
        await _viewModel.ValueGainsControlLoaded();
    }

    private void Graph_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        _viewModel.ChangeLabelSizeCapitalFlow(e);
    }
}