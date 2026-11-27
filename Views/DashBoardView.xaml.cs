using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using CryptoPortfolioTracker.ViewModels;
using CryptoPortfolioTracker.Controls;
using CryptoPortfolioTracker.Enums;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;
using System;

namespace CryptoPortfolioTracker.Views;
[ObservableObject]
public partial class DashboardView : Page, IDisposable
{
   private readonly DashboardViewModel _viewModel;
    public static DashboardView? Current;


    private FullScreenMode toggleFsMode = FullScreenMode.None;

    private readonly List<ColumnDefinition> _defaultColumns = new()
    {
        new ColumnDefinition { Width = new GridLength(67, GridUnitType.Star) },
        new ColumnDefinition { Width = new GridLength(33, GridUnitType.Star), MaxWidth = 300 }
    };

    private readonly List<ColumnDefinition> _extendedColumns = new()
    {
        new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
        new ColumnDefinition { Width = new GridLength(0) },
    };

    private readonly List<RowDefinition> _defaultRows = new()
    {
        new RowDefinition { Height = new GridLength(1, GridUnitType.Auto) },
        new RowDefinition { Height = new GridLength(33, GridUnitType.Star) },
        new RowDefinition { Height = new GridLength(33, GridUnitType.Star) },
        new RowDefinition { Height = new GridLength(33, GridUnitType.Star) },
    };

    private readonly List<RowDefinition> _extendedRowsAllPies = new()
    {
        new RowDefinition { Height = new GridLength(1, GridUnitType.Auto) },
        new RowDefinition { Height = new GridLength(0) },
        new RowDefinition { Height = new GridLength(0) },
        new RowDefinition { Height = new GridLength(33, GridUnitType.Star) },
    };
    private readonly List<RowDefinition> _extendedRowsGraph = new()
    {
        new RowDefinition { Height = new GridLength(1, GridUnitType.Auto) },
        new RowDefinition { Height = new GridLength(33, GridUnitType.Star) },
        new RowDefinition { Height = new GridLength(0) },
        new RowDefinition { Height = new GridLength(0) },
    };
    private readonly List<RowDefinition> _extendedRowsHeatMap = new()
    {
        new RowDefinition { Height = new GridLength(1, GridUnitType.Auto) },
        new RowDefinition { Height = new GridLength(0) },
        new RowDefinition { Height = new GridLength(33, GridUnitType.Star) },
        new RowDefinition { Height = new GridLength(0) },
    };



    public DashboardView(DashboardViewModel dashboardVm)
    {
        Current = this;
        InitializeComponent();
        _viewModel = dashboardVm;
        DataContext = _viewModel;
        PortfolioPie.pieHeader.Tag = "Portfolio";
        AccountsPie.pieHeader.Tag = "Accounts";
        NarrativesPie.pieHeader.Tag = "Narratives";
    }

    private async void View_Loaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        _viewModel.ViewLoading();
    }

    private void View_Loading(Microsoft.UI.Xaml.FrameworkElement sender, object args)
    {
        //_viewModel.ViewLoading();
    }
    
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_viewModel != null)
            {
                _viewModel.Terminate();
                //_viewModel = null;
            }
        }
    }


    private void ToggleFullScreenMode(object mode)
    {
        if (Enum.IsDefined(typeof(FullScreenMode), mode))
        {
            var requestedMode = (FullScreenMode)mode;
            //ToggleFsMode = ToggleFsMode == requestedMode ? FullScreenMode.None : requestedMode;

            if (toggleFsMode != requestedMode)
            {
                ApplyColumnsToMainGrid(_extendedColumns);
                toggleFsMode = requestedMode;

                switch (requestedMode)
                {
                    case FullScreenMode.AllPies:
                        {
                            ApplyRowsToMainGridLeft(_extendedRowsAllPies);
                            return;
                        }
                    case FullScreenMode.Graph:
                        {
                            ApplyRowsToMainGridLeft(_extendedRowsGraph);
                            return;
                        }
                    case FullScreenMode.HeatMap:
                        {
                            ApplyRowsToMainGridLeft(_extendedRowsHeatMap);
                            return;
                        }
                }
            }
            else
            {
                ApplyColumnsToMainGrid(_defaultColumns);
                ApplyRowsToMainGridLeft(_defaultRows);
                toggleFsMode = FullScreenMode.None;
            }
        }
    }

   

    private void ApplyColumnsToMainGrid(List<ColumnDefinition> columns)
    { 
        mainGrid.ColumnDefinitions.Clear();
        foreach (var column in columns)
        {
            mainGrid.ColumnDefinitions.Add(column);
        }
    }

    private void ApplyRowsToMainGridLeft(List<RowDefinition> rows)
    {
        mainGridLeft.RowDefinitions.Clear();
        foreach (var row in rows)
        {
            mainGridLeft.RowDefinitions.Add(row);
        }
    }

    private void ToggleFSPie_Click(object sender, RoutedEventArgs e)
    {
        ToggleFullScreenMode(FullScreenMode.AllPies);
    }

    private void HeatMapControl_ToggleButtonClick(object sender, RoutedEventArgs e)
    {
        ToggleFullScreenMode(FullScreenMode.HeatMap);
    }

    private void GraphControl_ToggleButtonClick(object sender, RoutedEventArgs e)
    {
        ToggleFullScreenMode(FullScreenMode.Graph);
    }
}
