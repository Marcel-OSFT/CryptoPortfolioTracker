using CryptoPortfolioTracker.Controls;
using CryptoPortfolioTracker.ViewModels;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using System;

namespace CryptoPortfolioTracker.Views;

public partial class NarrativesView : Page, IDisposable
{
    public readonly NarrativesViewModel _viewModel;

    public NarrativesView(NarrativesViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = _viewModel;
    }
   
    private void InitAssetsListView()
    {
        // When assets are shown for an account, the general assets listview is used.
        MyNarrativesListViewControl.NarrativesListView.SelectedIndex = 0;
        MyAssetsListViewControl.AssetsListView.IsItemClickEnabled = false;
    }

    private async void View_Loaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        MyAssetsListViewControl.AssetsListView.DataContext = _viewModel;
        await _viewModel.ViewLoading();
        InitAssetsListView();
    }
    

    private void View_Unloaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        _viewModel.Terminate();
        MyAssetsListViewControl.AssetsListView.DataContext = null;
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
            _viewModel?.Terminate();
        }
    }

    private bool isResizingAssets;
    private double resizeStartY;
    private double resizeStartListHeight;
    private double resizeTotalHeight;

    private void Splitter_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        resizeTotalHeight = AssetListRow.ActualHeight + DetailsRow.ActualHeight;
        if (resizeTotalHeight <= 0)
        {
            return;
        }

        resizeStartY = e.GetCurrentPoint(NarrativesContent).Position.Y;
        resizeStartListHeight = AssetListRow.ActualHeight;
        isResizingAssets = true;

        if (sender is UIElement element)
        {
            element.CapturePointer(e.Pointer);
        }

        e.Handled = true;
    }

    private void Splitter_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!isResizingAssets || resizeTotalHeight <= 0)
        {
            return;
        }

        double deltaY = e.GetCurrentPoint(NarrativesContent).Position.Y - resizeStartY;
        double minListHeight = Math.Min(140, resizeTotalHeight * 0.35);
        double minDetailsHeight = Math.Min(220, resizeTotalHeight * 0.45);
        double listHeight = Math.Clamp(resizeStartListHeight + deltaY, minListHeight, resizeTotalHeight - minDetailsHeight);
        double detailsHeight = resizeTotalHeight - listHeight;

        AssetListRow.Height = new GridLength(listHeight / resizeTotalHeight, GridUnitType.Star);
        DetailsRow.Height = new GridLength(detailsHeight / resizeTotalHeight, GridUnitType.Star);

        e.Handled = true;
    }

    private void Splitter_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        StopResizingAssets(sender, e);
    }

    private void Splitter_PointerCanceled(object sender, PointerRoutedEventArgs e)
    {
        StopResizingAssets(sender, e);
    }

    private void Splitter_PointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        isResizingAssets = false;
    }

    private void StopResizingAssets(object sender, PointerRoutedEventArgs e)
    {
        isResizingAssets = false;

        if (sender is UIElement element)
        {
            element.ReleasePointerCapture(e.Pointer);
        }

        e.Handled = true;
    }


}
