using CommunityToolkit.Mvvm.Messaging;
using LanguageExt;
using System.Collections.ObjectModel;

namespace CryptoPortfolioTracker.ViewModels;

public partial class BaseViewModel : ObservableObject, IRecipient<FontSizeChangedMessage>
{
    protected readonly IDialogService _dialogService;
    protected readonly Settings _appSettings;
    protected static ILogger? Logger { get; set; }
    protected readonly ILocalizer loc = Localizer.Get();
    [ObservableProperty] public partial double? FontLevel1 { get; set; }
    [ObservableProperty] public partial double? FontLevel2 { get; set; }
    [ObservableProperty] public partial double? FontLevel3 { get; set; }
    [ObservableProperty] public partial bool IsScrollBarsExpanded { get; set; }

    public BaseViewModel(Settings appSettings, IDialogService dialogService, IMessenger messenger)
    {
        _dialogService = dialogService;
        _appSettings = appSettings ?? throw new ArgumentNullException(nameof(appSettings));
        IsScrollBarsExpanded = _appSettings.IsScrollBarsExpanded;
        messenger.Register<FontSizeChangedMessage>(this);
        SetFontLevels();
    }

    public void Receive(FontSizeChangedMessage message)
    {
        SetFontLevels();
    }

    protected void SetFontLevels()
    {
        switch (_appSettings.FontSize.ToString())
        {
            case "Small":
                {
                    FontLevel1 = 14;
                    FontLevel2 = 12;
                    FontLevel3 = 10;
                    break;
                }
            case "Normal":
                {
                    FontLevel1 = 16;
                    FontLevel2 = 14;
                    FontLevel3 = 12;
                    break;
                }
            case "Large":
                {
                    FontLevel1 = 18;
                    FontLevel2 = 16;
                    FontLevel3 = 14;
                    break;
                }
            default: break;
        }
    }

    protected static async Task ReplaceOrAddUpdatedItems<T>(ObservableCollection<T> collection, IEnumerable<T> updatedItems, Func<T, int> keySelector)
    {
        var updatedList = updatedItems.ToList();

        foreach (var updated in updatedList)
        {
            var key = keySelector(updated);

            var existingIndex = collection
                .Select((item, index) => new { item, index })
                .FirstOrDefault(x => keySelector(x.item) == key)?.index;

            if (existingIndex.HasValue)
            {
                collection[existingIndex.Value] = updated;
            }
            else
            {
                collection.Add(updated);
            }
        }
        await Task.Delay(5);
    }
}