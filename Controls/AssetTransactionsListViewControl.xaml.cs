using CryptoPortfolioTracker.Converters;
using CryptoPortfolioTracker.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System;
using System.Collections.ObjectModel;

namespace CryptoPortfolioTracker.Controls;

public partial class AssetTransactionsListViewControl : UserControl
{
    //***********************************************//
    //** All databound fields are in the viewModel**//
    //*********************************************//

    public static readonly DependencyProperty ItemsSourceProperty = DependencyProperty
                .Register(nameof(ItemsSource), 
                typeof(ObservableCollection<TransactionDisplay>), 
                typeof(AssetTransactionsListViewControl), 
                new PropertyMetadata(null, OnItemsSourceChanged));
    public ObservableCollection<TransactionDisplay>? ItemsSource
    {     
        get => (ObservableCollection<TransactionDisplay>?)GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }


    public static readonly DependencyProperty IsHidingTransferDirectionProperty = DependencyProperty
                .Register(nameof(IsHidingTransferDirection),
                typeof(bool),
                typeof(AssetTransactionsListViewControl),
                new PropertyMetadata(null, OnIsHidingTransferDirectionChanged));
    public bool IsHidingTransferDirection
    {
        get => (bool)GetValue(IsHidingTransferDirectionProperty);
        set => SetValue(IsHidingTransferDirectionProperty, value);
    }






    public AssetTransactionsListViewControl()
    {
        InitializeComponent();
    }

    private static void OnItemsSourceChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var control = (AssetTransactionsListViewControl)sender;
        control.AssetTransactionListView.ItemsSource = e.NewValue as ObservableCollection<TransactionDisplay>;
    }
    private static void OnIsHidingTransferDirectionChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        //((AssetTransactionsListViewControl)sender).RefreshDirectionVisibility();
    }


    private void ImageDirection_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is Image image && image.DataContext is TransactionDisplay transaction)
        {
            image.Visibility = Functions.HideTransferDirectionIfNeeded(transaction.Details.TransactionType, IsHidingTransferDirection);
        }
    }

    //private void RefreshDirectionVisibility()
    //{
    //    RefreshDirectionVisibility(AssetTransactionListView, this);
    //}

    //private static void RefreshDirectionVisibility(DependencyObject parent, AssetTransactionsListViewControl control)
    //{
    //    for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
    //    {
    //        var child = VisualTreeHelper.GetChild(parent, i);

    //        if (child is Image { Name: "ImageDirection" } image && image.DataContext is TransactionDisplay transaction)
    //        {
    //            image.Visibility = Functions.HideTransferDirectionIfNeeded(transaction.Details.TransactionType, ((AssetTransactionsListViewControl)parent).IsHidingTransferDirection);
    //        }

    //        RefreshDirectionVisibility(child, control);
    //    }
    //}
    



    private void ListViewItem_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerDeviceType == Microsoft.UI.Input.PointerDeviceType.Mouse || e.Pointer.PointerDeviceType == Microsoft.UI.Input.PointerDeviceType.Pen)
        {
            VisualStateManager.GoToState(sender as Control, "ShowNote", true);
        }

    }
    private void ListViewItem_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerDeviceType == Microsoft.UI.Input.PointerDeviceType.Mouse || e.Pointer.PointerDeviceType == Microsoft.UI.Input.PointerDeviceType.Pen)
        {
            VisualStateManager.GoToState(sender as Control, "HideNote", true);
        }

    }
    
}