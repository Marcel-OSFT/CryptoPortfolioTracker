using LanguageExt;
using Microsoft.EntityFrameworkCore;
using System.Collections.ObjectModel;

namespace CryptoPortfolioTracker.Services;

public interface IDashboardService
{
    double GetCostBase();

    public Task<ObservableCollection<PiePoint>> GetPiePoints(string pieChartName);

    Portfolio GetPortfolio();

    double GetPortfolioValue();

    public Coin GetPriceLevelsFromContext(Coin coin);

    Task<List<Coin>> GetTopLosers();

    Task<List<Coin>> GetTopWinners();

    Task<List<CapitalFlowPoint>> GetYearlyMutationsByTransactionKind(TransactionKind transactionKind);

    Task RecalculateMaAllCoins();

    Task RecalculateRsiAllCoins();
}

public partial class DashboardService : ObservableObject, IDashboardService
{
    private readonly IAccountService _accountService;
    private readonly Settings _appSettings;
    private readonly IAppState _appState;
    private readonly IAssetService _assetService;
    private readonly IIndicatorService _indicatorService;
    private readonly INarrativeService _narrativeService;

    private static ILogger Logger { get; set; } = Log.Logger.ForContext(Constants.SourceContextPropertyName, typeof(DashboardService).Name.PadRight(22));
    private PortfolioContext Context => _appState.Context;

    private Portfolio CurrentPortfolio => _appState.CurrentPortfolio;

    public DashboardService(IAppState appState,
                        IAssetService assetService,
                        INarrativeService narrativeService,
                        IAccountService accountService,
                        Settings appSettings,
                        IIndicatorService indicatorService,
                        IPriceLevelService priceLevelService)
    {
        _indicatorService = indicatorService;
        _appSettings = appSettings;
        _assetService = assetService;
        _accountService = accountService;
        _narrativeService = narrativeService;
        _appState = appState;
        _appState.ContextChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(Context));
        };

        _appState.CurrentPortfolioChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(CurrentPortfolio));
        };
    }

    public double GetCostBase()
    {
        return _assetService.GetTotalsAssetsCostBase();
    }

    public async Task<ObservableCollection<PiePoint>> GetPiePoints(string pieChartName)
    {
        var piePoints = new ObservableCollection<PiePoint>();
        var portfolioValue = _assetService.GetTotalsAssetsValue();
        var threshold = Math.Ceiling(0.0001 * portfolioValue);

        switch (pieChartName)
        {
            case "PortfolioPie":
                {
                    var assets = (await _assetService.PopulateAssetTotalsList())
                        .Where(asset => asset.MarketValue > threshold)
                        .OrderBy(asset => asset.Coin.Rank)
                        .Take(_appSettings.MaxPieCoins)
                        .ToList();

                    AddPiePoints(assets, portfolioValue, asset => asset.MarketValue, asset => asset.Coin.Symbol, piePoints);

                    var othersPercentage = 100 * (portfolioValue - assets.Sum(asset => asset.MarketValue)) / portfolioValue;
                    if (othersPercentage > threshold)
                    {
                        piePoints.Add(new PiePoint { Value = othersPercentage, Label = "OTHERS" });
                    }

                    break;
                }
            case "AccountsPie":
                {
                    var accounts = (await _accountService.PopulateAccountsList())
                        .Where(account => account.TotalValue > threshold)
                        .OrderBy(account => account.TotalValue)
                        .ToList();

                    AddPiePoints(accounts, portfolioValue, account => account.TotalValue, account => account.Name, piePoints);
                    break;
                }
            case "NarrativesPie":
                {
                    var narratives = (await _narrativeService.PopulateNarrativesList())
                        .Where(narrative => narrative.TotalValue > threshold)
                        .OrderBy(narrative => narrative.TotalValue)
                        .ToList();

                    AddPiePoints(narratives, portfolioValue, narrative => narrative.TotalValue, narrative => narrative.Name, piePoints);
                    break;
                }
        }

        return piePoints;
    }

    public Portfolio GetPortfolio()
    {
        return CurrentPortfolio;
    }

    public double GetPortfolioValue()
    {
        return _assetService.GetTotalsAssetsValue();
    }

    public Coin GetPriceLevelsFromContext(Coin coin)
    {
        return coin;
    }

    public async Task<List<Coin>> GetTopLosers()
    {
        try
        {
            var context = Context;

            var coins = await context.Assets
                .AsNoTracking()
                .Where(x => x.Qty > 0 && x.Coin.Change24Hr < 0 && x.Coin.Narrative.Name.ToLower() != "stablecoin")
                .Include(x => x.Coin)
                .GroupBy(x => x.Coin) // Group by Coin
                .ToListAsync();

            List<Coin> topLosers = coins
                .Select(g => g.First().Coin) // Select the first Coin from each group's asset
                .OrderBy(x => x.Change24Hr)
                .Take(5)
                .ToList();

            return topLosers ?? new();
        }
        catch (Exception)
        {
            return new();
        }
    }

    public async Task<List<Coin>> GetTopWinners()
    {
        try
        {
            var context = Context;

            var coins = await context.Assets
                .AsNoTracking()
                .Where(x => x.Qty > 0 && x.Coin.Change24Hr > 0 && x.Coin.Narrative.Name.ToLower() != "stablecoin")
                .Include(x => x.Coin)
                .GroupBy(x => x.Coin) // Group by Coin
                .ToListAsync();

            List<Coin> topWinners = coins
                .Select(g => g.First().Coin) // Select the first Coin from each group's asset
                .OrderByDescending(x => x.Change24Hr) // Order by Change24Hr descending
                .Take(5) // Take the first 5
                .ToList();

            return topWinners ?? new();
        }
        catch (Exception)
        {
            return new();
        }
    }

    public async Task<List<CapitalFlowPoint>> GetYearlyMutationsByTransactionKind(TransactionKind transactionKind)
    {
        var context = Context;
        var dataPoints = new List<CapitalFlowPoint>();

        var mutations = await context.Mutations
            .AsNoTracking()
            .Where(x => x.Type == transactionKind)
            .Include(t => t.Transaction)
            .GroupBy(g => g.Transaction.TimeStamp.Year)
            .Select(grouped => new
            {
                Year = grouped.Key.ToString(),
                Value = grouped.Sum(m => m.Qty * m.Price),
            })
            .OrderBy(t => t.Year)
            .ToListAsync();

        foreach (var mutation in mutations)
        {
            var dataPoint = new CapitalFlowPoint();
            dataPoint.Year = mutation.Year;
            dataPoint.Value = mutation.Value;
            dataPoints.Add(dataPoint);
        }

        return dataPoints;
    }

    public async Task RecalculateMaAllCoins()
    {
        var coins = await Context.Coins.ToListAsync();

        foreach (var coin in coins)
        {
            await _indicatorService.CalculateMaAsync(coin);
            await Task.Delay(10);
        }
    }

    public async Task RecalculateRsiAllCoins()
    {
        var coins = await Context.Coins.ToListAsync();

        foreach (var coin in coins)
        {
            await _indicatorService.CalculateRsiAsync(coin);
            await Task.Delay(10);
        }
    }

    private static void AddPiePoints<T>(IEnumerable<T> items, double portfolioValue, Func<T, double> getValue, Func<T, string> getLabel, ObservableCollection<PiePoint> piePoints)
    {
        if (portfolioValue == 0)
        {
            return;
        }

        foreach (var item in items)
        {
            if (item is null)
            {
                continue;
            }

            var percentage = 100 * getValue(item) / portfolioValue;
            if (!double.IsInfinity(percentage))
            {
                piePoints.Add(new PiePoint { Value = percentage, Label = getLabel(item) });
            }
        }
    }
}