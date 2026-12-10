using LanguageExt;

namespace CryptoPortfolioTracker.ViewModels;

public partial class DashboardViewModel : BaseViewModel
{
    [ObservableProperty] public partial List<CoinDisplay> TopLosers { get; set; } = new();
    [ObservableProperty] public partial List<CoinDisplay> TopWinners { get; set; } = new();

    public async Task GetTop5()
    {
        var winners = (await _dashboardService.GetTopWinners())
            .Select(ModelMapper.MapToDisplay)
            .ToList();

        TopWinners = new List<CoinDisplay>(winners);

        var losers = (await _dashboardService.GetTopLosers())
            .Select(ModelMapper.MapToDisplay)
            .ToList();

        TopLosers = new List<CoinDisplay>(losers);
    }

    /// <summary>
    /// This method is called by the Top5Control_Loaded event.
    /// </summary>
    public async Task Top5ControlLoaded()
    {
        await GetTop5();
    }
}