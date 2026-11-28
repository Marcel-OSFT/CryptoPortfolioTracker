using CommunityToolkit.WinUI.Behaviors;
using CryptoPortfolioTracker.ViewModels;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Runtime.CompilerServices;
using Windows.Media.MediaProperties;

namespace CryptoPortfolioTracker.Controls;

public partial class CoinLibraryListViewControl : UserControl, INotifyPropertyChanged
{
    public CoinLibraryViewModel _viewModel;
    
    private object? subscribedViewModel;

    private List<string> listCoinNames = new();

    public List<string> ListCoinNames
    {
        get => listCoinNames;
        set
        {
            if (ReferenceEquals(listCoinNames, value))
                return;

            listCoinNames = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ListCoinNames)));
        }
    }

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


    //***********************************************//
    //** All databound fields are in the viewModel**//
    //*********************************************//
    public CoinLibraryListViewControl()
    {
        InitializeComponent();
        _viewModel = CoinLibraryViewModel.Current;
        DataContext = _viewModel;
    }


    //*** Event that will be raised when the dataContext of the control is changed
    private void Control_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
    {
        if (ReferenceEquals(args.NewValue, subscribedViewModel)) { return; }
        
        subscribedViewModel = args.NewValue as CoinLibraryViewModel;
        _viewModel = null;
        SubscribeToViewModel();
    }

    private void SubscribeToViewModel()
    {
        if (DataContext is CoinLibraryViewModel vm)
        {
            _viewModel = vm;
            vm.PropertyChanged += ViewModel_PropertyChanged;
        }
    }

    //*** Event that will be raised when the property changes on the ViewModel
    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CoinLibraryViewModel.CoinsList))
        {
            UpdateCoinNames(CoinLibraryListView.ItemsSource);
        }
    }

    private void UpdateCoinNames(object itemsSource)
    {
        if (itemsSource is ObservableCollection<CoinDisplay> coinsList)
        {
            ListCoinNames = new List<string>(coinsList.Select(x => x.Name).Distinct().ToList());
        }
    }

    private void AutoSuggestBox_SuggestionChosenOnEnter(object sender, string e)
    {
        BringSearchedItemIntoView(e);
        ClearSearchBox();
    }
    private void AutoSuggestBox_SuggestionChosen(object sender, AutoSuggestBoxSuggestionChosenEventArgs e)
    {
        if (e.SelectedItem?.ToString() is { } selectedItem)
            BringSearchedItemIntoView(selectedItem);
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
        if (CoinLibraryListView.ItemsSource is ObservableCollection<CoinDisplay> collection)
        {
            var chosenItem = collection.FirstOrDefault(x => x.Name == e);
            CoinLibraryListView.SelectedItem = chosenItem;
            CoinLibraryListView.ScrollIntoView(chosenItem, ScrollIntoViewAlignment.Leading);
        }
    }




















    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }


}
