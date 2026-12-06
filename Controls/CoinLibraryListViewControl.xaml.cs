using Microsoft.UI.Dispatching;
using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;

namespace CryptoPortfolioTracker.Controls;

public partial class CoinLibraryListViewControl : UserControl, INotifyPropertyChanged
{
    public CoinLibraryViewModel? _viewModel;

    private string coinName = string.Empty;
    private List<string> listCoinNames = new();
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

    public CoinLibraryListViewControl()
    {
        InitializeComponent();
        _viewModel = CoinLibraryViewModel.Current;
        DataContext = _viewModel;
    }

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private void AutoSuggestBox_SuggestionChosen(object sender, AutoSuggestBoxSuggestionChosenEventArgs e)
    {
        if (e.SelectedItem?.ToString() is { } selectedItem)
            BringSearchedItemIntoView(selectedItem);
        ClearSearchBox();
    }

    private void AutoSuggestBox_SuggestionChosenOnEnter(object sender, SuggestionChosenOnEnterEventArgs e)
    {
        BringSearchedItemIntoView(e.Text);
        ClearSearchBox();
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

    private void ClearSearchBox()
    {
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Normal, async () =>
        {
            FocusTarget.Focus(FocusState.Programmatic);
            await Task.Delay(500);
            CoinName = string.Empty;
        });
    }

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

    private void UpdateCoinNames(object itemsSource)
    {
        if (itemsSource is ObservableCollection<CoinDisplay> coinsList)
        {
            ListCoinNames = new List<string>(coinsList.Select(x => x.Name).Distinct().ToList());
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
}