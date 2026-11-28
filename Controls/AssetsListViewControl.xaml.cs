using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.WinUI.Helpers;
using CryptoPortfolioTracker.Models;
using CryptoPortfolioTracker.ViewModels;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
//using Microsoft.VisualStudio.TestTools.UnitTesting;
using Polly;
using System;
using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Windows.Media.Devices;
using WinRT;
using WinUI3Localizer;
using static WinUI3Localizer.LanguageDictionary;

namespace CryptoPortfolioTracker.Controls;

public partial class AssetsListViewControl : UserControl, INotifyPropertyChanged
{
    private IAssetOrderViewModel? assetsViewModel;

    private List<string> listAssetNames = [];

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

    private object? subscribedViewModel;

    private string coinName = string.Empty;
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

    public static readonly DependencyProperty IsShowingNetInvestmentProperty =
            DependencyProperty.Register(nameof(IsShowingNetInvestment), typeof(bool), typeof(AssetsListViewControl), new PropertyMetadata(false));

    public bool IsShowingNetInvestment
    {
        get => (bool)GetValue(IsShowingNetInvestmentProperty);
        set => SetValue(IsShowingNetInvestmentProperty, value);
    }

    public static readonly DependencyProperty IsAssetsExtendedViewProperty =
            DependencyProperty.Register(nameof(IsAssetsExtendedView), typeof(bool), typeof(AssetsListViewControl), new PropertyMetadata(false));

    public bool IsAssetsExtendedView
    {
        get => (bool)GetValue(IsAssetsExtendedViewProperty);
        set => SetValue(IsAssetsExtendedViewProperty, value);
    }


    //***********************************************//
    //** All databound fields are in the viewModel **//
    //** EXCEPT the binding for the Search Option  **//
    //***********************************************//
    public AssetsListViewControl()
    {
        InitializeComponent();
        //CoinName = "";
    }

    private void SubscribeToViewModel()
    {
        if (DataContext is IAssetOrderViewModel vm)
        {
            SearchToggle.Visibility = Visibility.Visible;
            assetsViewModel = vm;
            vm.AssetOrderChanged += OnAssetOrderChanged;

            if (vm is AssetsViewModel _vm && _vm.ListAssetTotals is INotifyCollectionChanged collection)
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

    //*** Event that will be raised when the property changes on the ViewModel
    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AssetsViewModel.ListAssetTotals))
        {
            UpdateAssetNames(AssetsListView.ItemsSource);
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

    private void AssetsListView_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var listView = sender as ListView;
        //*** if smaller height (= ExtendedView) then KeepIntoView
        if (listView != null && e.NewSize.Height < e.PreviousSize.Height)
        {
            KeepSelectedAssetIntoView(listView);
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

    private void AutoSuggestBox_SuggestionChosenOnEnter(object sender, string e)
    {
        BringSearchedItemIntoView(e);
        ClearSearchBox();
    }
    private void AutoSuggestBox_SuggestionChosen(object sender, AutoSuggestBoxSuggestionChosenEventArgs e)
    {
        if (e is null || e.SelectedItem == null) { return;  }
        
        if (e.SelectedItem.ToString() is string selectedItem )
        {
            BringSearchedItemIntoView(selectedItem);
        }
        ClearSearchBox();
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

    private void BringSearchedItemIntoView(string e)
    {
        if (AssetsListView.ItemsSource is ObservableCollection<AssetTotalsDisplay> collection)
        {
            var chosenItem = collection.FirstOrDefault(x => x.Coin.Name == e);
            AssetsListView.SelectedItem = chosenItem;
            AssetsListView.ScrollIntoView(chosenItem, ScrollIntoViewAlignment.Leading);
        }
    }

    private void KeepSelectedAssetIntoView(ListView listView)
    {
        if (assetsViewModel is AssetsViewModel vm)
        {
            if (listView != null && vm != null)
            {
                if (vm.SelectedAsset != null && listView.SelectedItem != vm.SelectedAsset)
                {
                    listView.SelectedItem = vm.SelectedAsset;
                }
                listView.ScrollIntoView(listView.SelectedItem, ScrollIntoViewAlignment.Leading);
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    
}