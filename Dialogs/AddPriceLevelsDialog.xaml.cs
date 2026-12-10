namespace CryptoPortfolioTracker.Dialogs;

public sealed partial class AddPriceLevelsDialog : BaseDialog, IDialog<ICollection<PriceLevel>>
{
    // WinUI 3 AOT (Ahead Of Time) requires ObservableObject inheritance so CsWinRT can generate
    // the necessary WinRT marshalling code; [ObservableObject] on the dialog is not compatible.
    public AddPriceLevelsDialogViewModel AddPriceLevelsViewModel { get; }

    public ICollection<PriceLevel> newPriceLevels { get; set; }
    public ICollection<PriceLevel> Result { get; private set; } = [];

    public AddPriceLevelsDialog(Settings appSettings, AddPriceLevelsDialogParameters parameters)
    {
        AddPriceLevelsViewModel = new AddPriceLevelsDialogViewModel(appSettings, parameters);
        InitializeComponent();
        newPriceLevels = new List<PriceLevel>();
        SetDialogTitleAndButtons(parameters.coin);
    }

    private void Button_Click_Accept(ContentDialog sender, ContentDialogButtonClickEventArgs e)
    {
        newPriceLevels = new List<PriceLevel>
        {
            new PriceLevel
            {
                Type = PriceLevelType.TakeProfit,

                Value = AddPriceLevelsViewModel.TpValue,
                Note = AddPriceLevelsViewModel.TpNote
            },
            new PriceLevel
            {
                Type = PriceLevelType.Buy,
                Value = AddPriceLevelsViewModel.BuyValue,
                Note = AddPriceLevelsViewModel.BuyNote
            },
            new PriceLevel
            {
                Type = PriceLevelType.Stop,
                Value = AddPriceLevelsViewModel.StopValue,
                Note = AddPriceLevelsViewModel.StopNote
            }
        };

        Result = newPriceLevels;
    }

    private void SetDialogTitleAndButtons(Coin coin)
    {
        Title = loc.GetLocalizedString("PriceLevelsDialog_Title") + " " + coin.Name;
        PrimaryButtonText = loc.GetLocalizedString("PriceLevelsDialog_PrimaryButton");
        CloseButtonText = loc.GetLocalizedString("PriceLevelsDialog_CloseButton");
    }
}