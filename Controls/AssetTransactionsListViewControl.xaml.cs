using CryptoPortfolioTracker.Converters;
using Microsoft.UI.Xaml.Input;
using System.Collections.ObjectModel;

namespace CryptoPortfolioTracker.Controls;

public partial class AssetTransactionsListViewControl : UserControl
{
    public static readonly DependencyProperty IsHidingTransferDirectionProperty = DependencyProperty
                .Register(nameof(IsHidingTransferDirection),
                typeof(bool),
                typeof(AssetTransactionsListViewControl),
                null);

    public static readonly DependencyProperty ItemsSourceProperty = DependencyProperty
                    .Register(nameof(ItemsSource),
                typeof(ObservableCollection<TransactionDisplay>),
                typeof(AssetTransactionsListViewControl),
                new PropertyMetadata(null, OnItemsSourceChanged));

    public bool IsHidingTransferDirection
    {
        get => (bool)GetValue(IsHidingTransferDirectionProperty);
        set => SetValue(IsHidingTransferDirectionProperty, value);
    }

    public ObservableCollection<TransactionDisplay>? ItemsSource
    {
        get => (ObservableCollection<TransactionDisplay>?)GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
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

    private void ImageDirection_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is Image image && image.DataContext is TransactionDisplay transaction)
        {
            image.Visibility = Functions.HideTransferDirectionIfNeeded(transaction.Details.TransactionType, IsHidingTransferDirection);
        }
    }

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