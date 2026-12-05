using Microsoft.UI.Dispatching;
using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;

namespace CryptoPortfolioTracker.Controls;

public partial class AssetsListViewControl : UserControl, INotifyPropertyChanged
{
    public static readonly DependencyProperty IsAssetsExtendedViewProperty =
            DependencyProperty.Register(nameof(IsAssetsExtendedView), typeof(bool), typeof(AssetsListViewControl), new PropertyMetadata(false));

    public static readonly DependencyProperty IsShowingNetInvestmentProperty =
            DependencyProperty.Register(nameof(IsShowingNetInvestment), typeof(bool), typeof(AssetsListViewControl), new PropertyMetadata(false));

    private IAssetOrderViewModel? assetsViewModel;

    private string coinName = string.Empty;
    private List<string> listAssetNames = [];

    private object? subscribedViewModel;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string CoinName
    {
        get => coinName;
        set
        {
            if (ReferenceEquals(coinName, value))
                return;

            coinName = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CoinName)));
        }
    }

    public bool IsAssetsExtendedView
    {
        get => (bool)GetValue(IsAssetsExtendedViewProperty);
        set => SetValue(IsAssetsExtendedViewProperty, value);
    }

    public bool IsShowingNetInvestment
    {
        get => (bool)GetValue(IsShowingNetInvestmentProperty);
        set => SetValue(IsShowingNetInvestmentProperty, value);
    }

    public List<string> ListAssetNames
    {
        get => listAssetNames;
        set
        {
            if (ReferenceEquals(listAssetNames, value))
                return;

            listAssetNames = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ListAssetNames)));
        }
    }

    public AssetsListViewControl()
    {
        InitializeComponent();
    }

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private void AssetsListView_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var listView = sender as ListView;
        //*** if smaller height (= ExtendedView) then KeepIntoView
        if (listView != null && e.NewSize.Height < e.PreviousSize.Height)
        {
            KeepSelectedAssetIntoView(listView);
        }
    }

    private void AutoSuggestBox_SuggestionChosen(object sender, AutoSuggestBoxSuggestionChosenEventArgs e)
    {
        if (e is null || e.SelectedItem == null) { return; }

        if (e.SelectedItem.ToString() is string selectedItem)
        {
            BringSearchedItemIntoView(selectedItem);
        }
        ClearSearchBox();
    }

    private void AutoSuggestBox_SuggestionChosenOnEnter(object sender, SuggestionChosenOnEnterEventArgs e)
    {
        BringSearchedItemIntoView(e.Text);
        ClearSearchBox();
    }

    private void BringSearchedItemIntoView(string e)
    {
        if (AssetsListView.ItemsSource is ObservableCollection<AssetTotalsDisplay> collection)
        {
            var chosenItem = collection.FirstOrDefault(x => x.Coin.Name == e);
            AssetsListView.SelectedItem = chosenItem;
            AssetsListView.ScrollIntoView(chosenItem, ScrollIntoViewAlignment.Leading);
        }
    }

    private void ClearSearchBox()
    {
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Normal, async () =>
        {
            FocusTarget.Focus(FocusState.Programmatic);
            await Task.Delay(500);
            CoinName = string.Empty;
        });
    }

    //*** Event that will be raised when the dataContext of the control is changed
    private void Control_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
    {
        if (ReferenceEquals(args.NewValue, subscribedViewModel))
        {
            return;
        }

        assetsViewModel?.AssetOrderChanged -= OnAssetOrderChanged;
        subscribedViewModel = args.NewValue as IAssetOrderViewModel;
        assetsViewModel = null;
        SubscribeToViewModel();
    }

    private void KeepSelectedAssetIntoView(ListView listView)
    {
        if (assetsViewModel is AssetsViewModel vm && listView != null && vm != null)
        {
            if (vm.SelectedAsset != null && listView.SelectedItem != vm.SelectedAsset)
            {
                listView.SelectedItem = vm.SelectedAsset;
            }
            listView.ScrollIntoView(listView.SelectedItem, ScrollIntoViewAlignment.Leading);
        }
    }

    //*** Event that will be raised when the Order of the collection has changed
    private void OnAssetOrderChanged(object? sender, EventArgs e)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            AssetsListView.UpdateLayout();
            if (AssetsListView.SelectedItem is not null)
            {
                if (AssetsListView.SelectedItem is AssetTotalsDisplay item)
                    Debug.WriteLine($"scroll Into View {item.Coin.Name}");

                AssetsListView.ScrollIntoView(AssetsListView.SelectedItem, ScrollIntoViewAlignment.Leading);
            }
        });
    }

    private void SubscribeToViewModel()
    {
        if (DataContext is IAssetOrderViewModel vm)
        {
            SearchToggle.Visibility = Visibility.Visible;
            assetsViewModel = vm;
            vm.AssetOrderChanged += OnAssetOrderChanged;

            if (vm is AssetsViewModel _vm)
            {
                _vm.PropertyChanged += ViewModel_PropertyChanged;
            }
        }
        else
        {
            //*** only show on AssetsView (not on Accounts- or NarrativesView).
            SearchToggle.Visibility = Visibility.Collapsed;
            SearchToggle.IsChecked = false;
        }
    }

    private void UpdateAssetNames(object itemsSource)
    {
        if (itemsSource is ObservableCollection<AssetTotalsDisplay> assetsList)
        {
            ListAssetNames = [.. assetsList.Select(x => x.Coin.Name).Distinct().ToList()];
            AssetsListView.SelectedIndex = 0;
        }
    }

    //*** Event that will be raised when the property changes on the ViewModel
    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AssetsViewModel.ListAssetTotals))
        {
            UpdateAssetNames(AssetsListView.ItemsSource);
        }
    }
}