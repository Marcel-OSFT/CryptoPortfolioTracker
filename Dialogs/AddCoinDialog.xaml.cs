using CommunityToolkit.Mvvm.Messaging;
using CryptoPortfolioTracker.Infrastructure.Response.Coins;
using LanguageExt.Common;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.UI.Popups;

namespace CryptoPortfolioTracker.Dialogs;

//[ObservableRecipient]
public partial class AddCoinDialog : BaseDialog, IDialog<Coin>, IRecipient<ShowBePatienceMessage>
{
    public Coin? selectedCoin;

    private readonly DialogAction _dialogAction;

    private readonly ILibraryService _libraryService;

    private CoinFullDataById? coinFullDataById;

    public static AddCoinDialog? Current { get; private set; }

    // WinUI 3 AOT (Ahead Of Time) requires ObservableObject inheritance so CsWinRT can generate
    // the necessary WinRT marshalling code; [ObservableObject] on the dialog is not compatible.
    public AddCoinDialogViewModel AddCoinViewModel { get; }

    public Coin? Result { get; private set; }

    public AddCoinDialog(ILibraryService libraryService, IMessenger messenger, AddCoinDialogParameters parameters)
    {
        _libraryService = libraryService;
        Current = this;
        _dialogAction = parameters.dialogAction;
        AddCoinViewModel = new AddCoinDialogViewModel(parameters);
        InitializeComponent();
        Loaded += (_, _) =>
        {
            // use dispatcher to ensure the dialog is fully loaded
            DispatcherQueue.TryEnqueue(() =>
            {
                ASBox.FocusSearchBox();
            });
        };

        SetDialogTitleAndButtons();
        messenger.Register<ShowBePatienceMessage>(this);
    }

    public async Task<CoinFullDataById> GetCoinDetails(string coinId)
    {
        IsPrimaryButtonEnabled = false;
        CoinFullDataById coinDetails = new();
        var result = new Result<CoinFullDataById>();

        try
        {
            var coinFullDataByIdResult = await _libraryService.GetCoinDetails(coinId);
            await coinFullDataByIdResult.Match(async details =>
            {
                DisplayCoinInfo(details);
                ForceNarrativeToStableCoinIfNeeded(details.Categories);

                if (await IsCoinAlreadyInLibrary(details.Id))
                {
                    PrimaryButtonText = loc.GetLocalizedString("CoinDialog_PrimaryButton_CoinExists");
                    IsPrimaryButtonEnabled = false;
                    ASBox.MyText = string.Empty;
                }
                else
                {
                    PrimaryButtonText = loc.GetLocalizedString("CoinDialog_PrimaryButton");
                    IsPrimaryButtonEnabled = true;
                }
                coinDetails = details;
            },
            err =>
            {
                result = new Result<CoinFullDataById>(err);
                return Task.CompletedTask;
            });
        }
        catch (Exception)
        {
            var run = new Run
            {
                Text = loc.GetLocalizedString("CoinDialog_GetDetails_Failed")
            };
            parId.Inlines.Clear();
            parId.Inlines.Add(run);
        }
        return coinDetails;
    }

    public async Task<bool> IsCoinAlreadyInLibrary(string coinId)
    {
        var getCoinResult = await _libraryService.GetCoin(coinId);
        return getCoinResult.Match(Succ: s => true, Fail: f => false);
    }

    public void Receive(ShowBePatienceMessage message)
    {
        MainPage.Current.DispatcherQueue.TryEnqueue(() =>
        {
            AddCoinViewModel.BePatientVisibility = Visibility.Visible;
        });
    }

    private async void AutoSuggestBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter && (sender is AutoSuggestBoxWithValidation asBox) && asBox.IsEntryMatched)
        {
            VisualStateRequestBusy(true);
            coinFullDataById = await GetCoinDetails(asBox.MyText.Split(",")[2].Trim());
            VisualStateRequestBusy(false);
        }
    }

    /// <summary>
    /// Handle user selecting an item, in our case just output the selected item.
    /// </summary>
    /// <param name="sender"></param>
    private async void AutoSuggestBox_SuggestionChosen(object sender, AutoSuggestBoxSuggestionChosenEventArgs args)
    {
        if (sender is AutoSuggestBoxWithValidation asBox && asBox.IsEntryMatched)
        {
            VisualStateRequestBusy(true);
            var selectedText = args.SelectedItem.ToString();
            coinFullDataById = selectedText is not null
                ? await GetCoinDetails(selectedText.Split(",")[2].Trim())
                : null;
            VisualStateRequestBusy(false);
        }
    }

    private void Button_Click_AddCoin(ContentDialog sender, ContentDialogButtonClickEventArgs e)
    {
        try
        {
            var loc = Localizer.Get();
            if (coinFullDataById is not null)
            {
                selectedCoin = null;
                var coin = CoinBuilder.Create()
                    .WithApiId(coinFullDataById.Id.Length > 0 ? coinFullDataById.Id : string.Empty)
                    .WithName(coinFullDataById.Name.Length > 0 ? coinFullDataById.Name : string.Empty)
                    .WithSymbol(coinFullDataById.Symbol.Length > 0 ? coinFullDataById.Symbol.ToUpper() : string.Empty)
                    .WithImage(coinFullDataById.Image.Small.AbsoluteUri.Length > 0 ? coinFullDataById.Image.Small.AbsoluteUri : string.Empty)
                    .CurrentPriceAt(coinFullDataById.MarketData.CurrentPrice.SingleOrDefault(x => x.Key == "usd").Value ?? 0)
                    .AllTimeHighAt(coinFullDataById.MarketData.Ath.SingleOrDefault(x => x.Key == "usd").Value ?? 0)
                    .YearlyChangeAt(coinFullDataById.MarketData.PriceChangePercentage1YInCurrency.SingleOrDefault(x => x.Key == "usd").Value)
                    .MonthlyChangeAt(coinFullDataById.MarketData.PriceChangePercentage30DInCurrency.SingleOrDefault(x => x.Key == "usd").Value)
                    .DailyChangeAt(coinFullDataById.MarketData.PriceChangePercentage24HInCurrency.SingleOrDefault(x => x.Key == "usd").Value)
                    .WithAbout(coinFullDataById.Description.SingleOrDefault(x => x.Key == "en").Value)
                    .MarketCapRankAt(coinFullDataById.MarketCapRank ?? 99999)
                    .MarketCapAt(coinFullDataById.MarketData.MarketCap.SingleOrDefault(x => x.Key == "usd").Value ?? 0)
                    .WithPriceLevel(priceLevel => priceLevel
                        .OfType(PriceLevelType.TakeProfit))
                    .WithPriceLevel(priceLevel => priceLevel
                        .OfType(PriceLevelType.Buy))
                    .WithPriceLevel(priceLevel => priceLevel
                        .OfType(PriceLevelType.Stop))
                    .WithPriceLevel(priceLevel => priceLevel
                        .OfType(PriceLevelType.Ema))
                    .OfNarrative(cbNarratives.SelectedItem as Narrative)
                    .Build();

                if (coin.ApiId != string.Empty && coin.Name != string.Empty && coin.Symbol != string.Empty)
                {
                    selectedCoin = coin;
                }
                else
                {
                    _ = new MessageDialog(loc.GetLocalizedString("Messages_CoinDataMissing"));
                }
            }
            else
            {
                _ = new MessageDialog(loc.GetLocalizedString("Messages_AddingCoinFailed"));
            }
        }
        catch (Exception ex)
        {
            _ = new MessageDialog(loc.GetLocalizedString("Messages_AddingCoinFailed" + ex.Message));
        }
        finally
        {
            Current = null!;
            Result = selectedCoin;
        }
    }

    private void DisplayCoinInfo(CoinFullDataById details)
    {
        var image = details.Image.Small.AbsoluteUri != null ? new BitmapImage(new Uri(base.BaseUri, details.Image.Small.AbsoluteUri)) : null;
        CoinImage.Source = image;

        var run = new Run
        {
            Text = details.Id
        };
        parId.Inlines.Clear();
        parId.Inlines.Add(run);

        run = new Run
        {
            Text = details.Name
        };
        parName.Inlines.Clear();
        parName.Inlines.Add(run);

        run = new Run
        {
            Text = details.Symbol.ToUpper()
        };
        parSymbol.Inlines.Clear();
        parSymbol.Inlines.Add(run);

        run = new Run
        {
            Text = details.MarketCapRank.ToString()
        };
        parRank.Inlines.Clear();
        parRank.Inlines.Add(run);

        double? price = details.MarketData.CurrentPrice.SingleOrDefault(x => x.Key == "usd").Value;
        run = new Run
        {
            Text = price?.ToString("0.########")
        };
        parPrice.Inlines.Clear();
        parPrice.Inlines.Add(run);
    }

    private void ForceNarrativeToStableCoinIfNeeded(string[] categories)
    {
        // Check if the coin is a stablecoin based on its categories
        // if it is set InitialNarrative to the StableCoin narrative and disable the ComboBox
        if (categories.Any(c => c.ToLower().Contains("stablecoin")))
        {
            var stableCoinNarrative = AddCoinViewModel.Narratives.FirstOrDefault(n => n.Name.ToLower() == "stablecoin");
            if (stableCoinNarrative != null)
            {
                cbNarratives.SelectedItem = stableCoinNarrative;
                cbNarratives.IsEnabled = false;
            }
        }
        else
        {
            cbNarratives.SelectedItem = AddCoinViewModel.InitialNarrative;
            cbNarratives.IsEnabled = true;
        }
    }

    private void SetDialogTitleAndButtons()
    {
        PrimaryButtonText = loc.GetLocalizedString("Common_AcceptButton");
        CloseButtonText = loc.GetLocalizedString("Common_CancelButton");
        IsPrimaryButtonEnabled = false;

        if (_dialogAction == DialogAction.Add)
        {
            Title = loc.GetLocalizedString("CoinDialog_Title");
        }
        else //merge
        {
            Title = loc.GetLocalizedString("CoinDialog_MergeTitle");
        }
    }

    private void VisualStateRequestBusy(bool busy)
    {
        if (busy)
        {
            DetailsContent.Opacity = 0.1;
            TheProgressRing.IsActive = true;
        }
        else
        {
            TheProgressRing.IsActive = false;
            DetailsContent.Opacity = 1;
            AddCoinViewModel.BePatientVisibility = Visibility.Collapsed;
        }
    }
}