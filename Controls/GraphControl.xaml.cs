using CryptoPortfolioTracker.ViewModels;
using LiveChartsCore;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView.SKCharts;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using System;
using System.ComponentModel;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;

namespace CryptoPortfolioTracker.Controls;

public partial class GraphControl : UserControl, INotifyPropertyChanged
{
    public readonly DashboardViewModel _viewModel;
    private const double YAxisHoverWidth = 70;
    private const double XAxisHoverHeight = 36;
    //***********************************************//
    //** All databound fields are in the viewModel**//
    //*********************************************//

    public event EventHandler<RoutedEventArgs>? ToggleButtonClick;

    public GraphControl()
    {
        _viewModel = DashboardViewModel.Current ?? throw new InvalidOperationException("DashboardViewModel.Current is null");
        DataContext = _viewModel;
        InitializeComponent();
        _viewModel.ConstructGraph();
    }

    private void Graph_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        _viewModel.ChangeLabelSizeGraph(e);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private void Control_Loaded(object sender, RoutedEventArgs e)
    {
        _viewModel.GraphControlLoaded();
    }

    private void ToggleButton_Click(object sender, RoutedEventArgs e)
    {
        ToggleButtonClick?.Invoke(this, e);
    }

    private void Chart_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        var position = e.GetCurrentPoint(thisChart).Position;

        if (position.X <= YAxisHoverWidth)
        {
            thisChart.ZoomMode = ZoomAndPanMode.Y;
        }
        else if (position.Y >= thisChart.ActualHeight - XAxisHoverHeight)
        {
            thisChart.ZoomMode = ZoomAndPanMode.X;
        }
        else
        {
            thisChart.ZoomMode = ZoomAndPanMode.Both;
        }
    }

    private void Chart_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        thisChart.ZoomMode = ZoomAndPanMode.Both;
    }
}
