using LanguageExt;
using LanguageExt.Common;
using Microsoft.EntityFrameworkCore;
using System.Collections.ObjectModel;
using static WinUI3Localizer.LanguageDictionary;

namespace CryptoPortfolioTracker.Services;

public interface IAssetService
{
    bool IsHidingZeroBalances { get; set; }
   
    Task<ObservableCollection<AssetTotals>> PopulateAssetTotalsList();
    Task<ObservableCollection<AssetTotals>> PopulateAssetTotalsByAccountList(Account account);
    Task<ObservableCollection<AssetTotals>> PopulateAssetTotalsByNarrativeList(Narrative narrative);
    Task UpdateListAssetTotals(Transaction transaction);
    Task CalculateAssetsTotalValues();
    Task CalculateYearlyCapitalFlow();
    double GetTotalsAssetsValue();
    double GetTotalsAssetsCostBase();
    double GetTotalsAssetsPnLPerc();
    long GetVisibleAssetsCount();
    List<Asset> GetAffectedAssetsFromContext(System.Collections.Generic.HashSet<int> coinIds);
    Task<Result<AssetTotals>> GetAssetTotalsByCoinFromContext(Coin coin);
}

public partial class AssetService : ObservableObject, IAssetService
{
    private readonly Settings _appSettings;
    private readonly IAppState _appState;
    private readonly IExchangeRateService _exchangeRateService;
    private readonly ICapitalFlowService _capitalFlowService;
    private ObservableCollection<AssetTotals>? ListAssetTotals { get; set; } = new();
    private double TotalAssetsValue { get; set; }
    private double TotalAssetsCostBase { get; set; }
    private double TotalAssetsPnLPerc { get; set; }
    private long VisibleAssetsCount { get; set; }
    private PortfolioContext Context => _appState.Context;

    public bool IsHidingZeroBalances { get; set;} = false;

    public AssetService(IAppState appState, Settings appSettings, IExchangeRateService exchangeRateService, ICapitalFlowService capitalFlowService)
    {
        _appSettings = appSettings;
        _appState = appState;
        _appState.ContextChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(Context));
        };
        _exchangeRateService = exchangeRateService;
        _capitalFlowService = capitalFlowService;
        IsHidingZeroBalances = false;
    }

    public async Task<ObservableCollection<AssetTotals>> PopulateAssetTotalsList()
    {
        var getResult = await GetAssetTotalsFromContext(IsHidingZeroBalances);
        ListAssetTotals = getResult.Match(
           list => new ObservableCollection<AssetTotals>(list),
           err => new());
        VisibleAssetsCount = ListAssetTotals.Count();

        return ListAssetTotals;
    }

    public async Task<ObservableCollection<AssetTotals>> PopulateAssetTotalsByAccountList(Account account)
    {
        if (account == null) return new ObservableCollection<AssetTotals>();

        var getResult = await GetAssetsByAccountFromContext(account.Id);
        ListAssetTotals = getResult.Match(
            list => new ObservableCollection<AssetTotals>(list),
            err => new());
        VisibleAssetsCount = ListAssetTotals.Count();
        
        return ListAssetTotals;
    }
    public async Task<ObservableCollection<AssetTotals>> PopulateAssetTotalsByNarrativeList(Narrative narrative)
    {
        if (narrative == null) return new ObservableCollection<AssetTotals>();

        var getResult = await GetAssetsByNarrativeFromContext(narrative.Id);
        ListAssetTotals = getResult.Match(
            list => new ObservableCollection<AssetTotals>(list),
            err => new());
        VisibleAssetsCount = ListAssetTotals.Count();

        return ListAssetTotals;
    }

    public double GetTotalsAssetsValue()
    {
        if (ListAssetTotals != null && ListAssetTotals.Any())
        {
            TotalAssetsValue = ListAssetTotals.Sum(x => x.MarketValue);
            TotalAssetsPnLPerc = TotalAssetsCostBase > 0
                ? 100 * (TotalAssetsValue - TotalAssetsCostBase) / TotalAssetsCostBase
                : 0;
        }
        else
        {
            TotalAssetsValue = 0;
        }

        return TotalAssetsValue;
    }
    public double GetTotalsAssetsCostBase()
    {
        if (ListAssetTotals != null && ListAssetTotals.Any())
        {
            TotalAssetsCostBase = ListAssetTotals.Sum(x => x.CostBase);
            TotalAssetsPnLPerc = TotalAssetsCostBase > 0 
                ? 100 * (TotalAssetsValue - TotalAssetsCostBase) / TotalAssetsCostBase 
                : 0;
        }
        else
        {
            TotalAssetsCostBase = 0;
        }
        return TotalAssetsCostBase;
    }
    public double GetTotalsAssetsPnLPerc()
    {
        TotalAssetsPnLPerc = 0; // force view update
        TotalAssetsPnLPerc = TotalAssetsCostBase > 0
            ? 100 * (TotalAssetsValue - TotalAssetsCostBase) / TotalAssetsCostBase
            : 0;
        
        return TotalAssetsPnLPerc;
    }
    
    public long GetVisibleAssetsCount()
    {
        return VisibleAssetsCount;
    }

    public async Task CalculateAssetsTotalValues()
    {
        try
        {
            if (ListAssetTotals != null && ListAssetTotals.Count > 0 && ListAssetTotals[0].Coin.Symbol != "EXCEPTIONAL ERROR")
            {
                TotalAssetsValue = ListAssetTotals.Sum(x => x.MarketValue);
                TotalAssetsCostBase = ListAssetTotals.Sum(x => x.CostBase);
                TotalAssetsPnLPerc = 100 * (TotalAssetsValue - TotalAssetsCostBase) / TotalAssetsCostBase;
                await CalculateYearlyCapitalFlow();
            }
            else
            {
                TotalAssetsValue = 0;
                TotalAssetsCostBase = 0;
                TotalAssetsPnLPerc = 0;
                _capitalFlowService.CapitalFlow = new();
            }

        }
        catch (Exception ex)  
        {
            Debug.WriteLine(ex);
        }
    }
     

    public async Task UpdateListAssetTotals(Transaction transaction)
    {
        if (transaction is null) { return; }

        if (ListAssetTotals is null) { ListAssetTotals = new ObservableCollection<AssetTotals>(); }

        (Coin assetToRemove, AssetTotals assetToAdd, List<AssetTotals> assetsToUpdate) = await ResolveAffectedAssets(transaction);

        if (assetToRemove is not null)
        {
            var item = ListAssetTotals.SingleOrDefault(x => x.Coin.Id == assetToRemove.Id);
            if (item is not null)
            {
                ListAssetTotals.Remove(item);
            }
        }

        if (assetToAdd is not null)
        {
            var item = (await GetAssetTotalsByCoinFromContext(assetToAdd.Coin)).IfSucc(x => ListAssetTotals.Add(x));
        }

        if (assetsToUpdate is not null && assetsToUpdate.Any())
        {
            foreach (var asset in assetsToUpdate)
            {
                var _assetTotals = ListAssetTotals.SingleOrDefault(x => x.Coin.Id == asset.Coin.Id);
                var index = ListAssetTotals.IndexOf(asset);
                if (index >= 0)
                {
                    AssetTotals coinAssetTotals = (await GetAssetTotalsByCoinFromContext(asset.Coin)).IfFail(_ => new());
                    ListAssetTotals[index] = coinAssetTotals;
                }

            }
        }
        return;
    }

    private async Task<(Coin? Remove, AssetTotals? Add, List<AssetTotals> Update)> ResolveAffectedAssets(Transaction transaction)
    {
        var affectedCoins = transaction.Mutations
            .Select(x => x.Asset.Coin)
            .DistinctBy(x => x.Id)
            .ToList();

        var affectedIds = affectedCoins.Select(x => x.Id).ToHashSet();
        var existingAssets = ListAssetTotals
            .Where(x => affectedIds.Contains(x.Coin.Id))
            .ToList();

        var existingIds = existingAssets.Select(x => x.Coin.Id).ToHashSet();
        var contextAssets = GetAffectedAssetsFromContext(affectedIds);
        var contextIds = contextAssets.Select(x => x.Coin.Id).ToHashSet();

        var assetToRemove = affectedCoins.FirstOrDefault(x => !contextIds.Contains(x.Id));

        AssetTotals? assetToAdd = null;
        var assetToCreate = contextAssets.FirstOrDefault(x => !existingIds.Contains(x.Coin.Id));

        if (assetToCreate is not null)
        {
            var result = await GetAssetTotalsByCoinFromContext(assetToCreate.Coin);
            assetToAdd = result.IfFail(_ => new());
        }

        var assetsToUpdate = new List<AssetTotals>();
        foreach (var asset in existingAssets.Where(x => contextIds.Contains(x.Coin.Id)))
        {
            var result = await GetAssetTotalsByCoinFromContext(asset.Coin);
            assetsToUpdate.Add(result.IfFail(_ => new()));
        }

        return (assetToRemove, assetToAdd, assetsToUpdate);
    }

    
    public List<Asset> GetAffectedAssetsFromContext(System.Collections.Generic.HashSet<int> coinIds)
    {
        var context = Context;
        return context.Assets
            .Include(x => x.Coin)
            .Where(x => coinIds.Contains(x.Coin.Id))
            .ToList();

    }


    public async Task CalculateYearlyCapitalFlow()
    {
        var (depositUsd, depositEur) = await GetYearlyFlowsAsync(TransactionKind.Deposit);
        var (withdrawUsd, withdrawEur) = await GetYearlyFlowsAsync(TransactionKind.Withdraw);

        _capitalFlowService.CapitalFlow.InFlowUsdYearly = depositUsd;
        _capitalFlowService.CapitalFlow.InFlowEurYearly = depositEur;

        _capitalFlowService.CapitalFlow.OutFlowUsdYearly = withdrawUsd;
        _capitalFlowService.CapitalFlow.OutFlowEurYearly = withdrawEur;
    }

    private async Task<(List<YearlyFlow> Usd, List<YearlyFlow> Eur)> GetYearlyFlowsAsync(TransactionKind kind)
    {
        var context = Context;

        var rows = await context.Mutations
            .AsNoTracking()
            .Where(x => x.Type == kind)
            .Include(t => t.Transaction)
            .Select(m => new
            {
                Date = m.Transaction.TimeStamp.Date,
                Qty = m.Qty,
                Price = m.Price
            })
            .ToListAsync();

        var grouped = rows
            .GroupBy(x => x.Date.Year)
            .OrderBy(g => g.Key)
            .Select(g => new
            {
                Year = g.Key,
                ValueUsd = g.Sum(x => x.Qty * x.Price),
                ValueEur = g.Sum(x =>
                {
                    var rate = _exchangeRateService.TryGetDailyRate(
                        DateOnly.FromDateTime(x.Date),
                        out var dailyRate)
                        ? dailyRate
                        : 1;

                    return (x.Qty * x.Price) / rate;
                })
            })
            .ToList();

        var usd = grouped
            .Select(x => new YearlyFlow { Year = x.Year, Value = x.ValueUsd })
            .ToList();

        var eur = grouped
            .Select(x => new YearlyFlow { Year = x.Year, Value = x.ValueEur })
            .ToList();

        return (usd, eur);
    }


    private async Task<Result<List<AssetTotals>>> GetAssetsByAccountFromContext(int accountId)
    {
        var context = Context;
        List<AssetTotals> assetsTotals;
        if (accountId <= 0) { return new List<AssetTotals>(); }
        try
        {
            if (IsHidingZeroBalances)
            {
                assetsTotals = await context.Assets
                    .AsNoTracking()
                    .Where(c => c.Account.Id == accountId)
                    .Include(x => x.Coin)
                    .GroupBy(asset => asset.Coin)
                    .Select(assetGroup => new AssetTotals
                    {
                        Qty = assetGroup.Sum(x => x.Qty),
                        CostBase = assetGroup.Sum(x => x.AverageCostPrice * x.Qty),
                        Coin = assetGroup.Key
                    })
                    .Where( x => x.Qty > 0)
                    .ToListAsync();
            }
            else
            {
                assetsTotals = await context.Assets
                    .AsNoTracking()
                    .Where(c => c.Account.Id == accountId)
                    .Include(x => x.Coin)
                    .GroupBy(asset => asset.Coin)
                    .Select(assetGroup => new AssetTotals
                    {
                        Qty = assetGroup.Sum(x => x.Qty),
                        CostBase = assetGroup.Sum(x => x.AverageCostPrice * x.Qty),
                        Coin = assetGroup.Key
                    })
                    .ToListAsync();
            }

            await CalculateNetInvestmentsByAccountAsync(assetsTotals, accountId);
        }
        catch (Exception ex)
        {
            return new Result<List<AssetTotals>>(ex);
        }
        return assetsTotals;
    }

    private async Task<Result<List<AssetTotals>>> GetAssetsByNarrativeFromContext(int narrativeId)
    {
        var context = Context;
        List<AssetTotals> assetsTotals = null;
        if (narrativeId <= 0) { return new List<AssetTotals>(); }
        try
        {
            if (IsHidingZeroBalances)
            {
                assetsTotals = await context.Narratives
                    .AsNoTracking()
                    .Where(n => n.Id == narrativeId)
                    .SelectMany(n => n.Coins)
                    .Where(c => c.IsAsset)
                    .Select(c => new AssetTotals
                    {
                        Coin = c,
                        Qty = c.Assets.Sum(a => a.Qty),
                        CostBase = c.Assets.Sum(a => a.AverageCostPrice * a.Qty)
                    })
                    .Where(x => x.Qty > 0)
                    .ToListAsync();
            }
            else
            {
                assetsTotals = await context.Narratives
                .AsNoTracking()
                .Where(n => n.Id == narrativeId)
                .SelectMany(n => n.Coins)
                .Where(c => c.IsAsset)
                .Select(c => new AssetTotals
                {
                    Coin = c,
                    Qty = c.Assets.Sum(a => a.Qty),
                    CostBase = c.Assets.Sum(a => a.AverageCostPrice * a.Qty)
                })
                .ToListAsync();
            }
        }
        catch (Exception ex)
        {
            return new Result<List<AssetTotals>>(ex);
        }
        return assetsTotals;
    }

    
    private async Task<Result<List<AssetTotals>>> GetAssetTotalsFromContext(bool excludeZeroBalance)
    {
        var context = Context;
        List<AssetTotals> assetsTotals = null;
        try
        {
            // Select clause after a GroupBy is seen as a 2nd projection causing in 
            //the 'ThenInclude' to be ignored'/lost. For that reason the query is in 2 steps.
            var groupedAssets = await context.Assets
                .Include(x => x.Coin)
                    .ThenInclude(y => y.PriceLevels)
                .GroupBy(asset => asset.Coin)
                .ToListAsync();

            if (IsHidingZeroBalances)
            {
                assetsTotals = groupedAssets
                    .Select(groupedAsset => new AssetTotals
                    {
                        Coin = groupedAsset.Key,
                        Qty = groupedAsset.Sum(x => x.Qty),
                        CostBase = groupedAsset.Sum(x => x.AverageCostPrice * x.Qty)
                    })
                    .Where(x => x.Qty > 0)
                    .ToList();
            }
            else
            {
                assetsTotals = groupedAssets
                    .Select(groupedAsset => new AssetTotals
                    {
                        Coin = groupedAsset.Key,
                        Qty = groupedAsset.Sum(x => x.Qty),
                        CostBase = groupedAsset.Sum(x => x.AverageCostPrice * x.Qty)
                    })
                    .ToList();
            }

            await CalculateNetInvestmentsAsync(assetsTotals);

            VisibleAssetsCount = assetsTotals is not null ? assetsTotals.Count : 0;
            
        }
       
        catch (Exception ex)
        {
            return new Result<List<AssetTotals>>(ex);
        }
        assetsTotals ??= new List<AssetTotals>();

        return assetsTotals;
    }

    
    
    public async Task<Result<AssetTotals>> GetAssetTotalsByCoinFromContext(Coin coin)
    {
        var context = Context;
        if (coin == null) { return new Result<AssetTotals>(new Exception("Coin equals null")); }
        AssetTotals assetTotal = null;
        try
        {
            var groupedAssets = await context.Assets
                .Where(c => c.Coin.Id == coin.Id)
               .Include(x => x.Coin)
               .ThenInclude(y => y.PriceLevels)
               .GroupBy(asset => asset.Coin)
               .ToListAsync();

            assetTotal = groupedAssets.Select(assetGroup => new AssetTotals
            {
                Qty = assetGroup.Sum(x => x.Qty),
                CostBase = assetGroup.Sum(x => x.AverageCostPrice * x.Qty),
                Coin = assetGroup.Key
            }).Single();

            await CalculateNetInvestmentAsync(assetTotal);
        }
        catch (Exception ex)
        {
            return new Result<AssetTotals>(ex);
        }
        if (assetTotal == null) { new Result<AssetTotals>(new Exception("assetTotals equals null")); }
        return assetTotal;
    }

   
    private async Task CalculateNetInvestmentAsync(AssetTotals assetTotal)
    {
        var exchangeRate = _appSettings.Currency == "eur"
            ? _capitalFlowService.CapitalFlowExchangeRateEurUsd
            : 1;

        var result = await Context.Mutations
            .AsNoTracking()
            .Where(m => m.Asset.Coin.Id == assetTotal.Coin.Id)
            .GroupBy(m => m.Asset.Coin.Id)
            .Select(g => new
            {
                Buy = g
                    .Where(m => m.Direction == MutationDirection.In)
                    .Sum(m => m.Qty * m.Price),
                Sell = g
                    .Where(m => m.Direction == MutationDirection.Out)
                    .Sum(m => m.Qty * m.Price)
            })
            .SingleOrDefaultAsync();

        assetTotal.NetInvestment = result is null
            ? 0
            : (result.Buy - result.Sell) / exchangeRate;
    }

    private async Task CalculateNetInvestmentsAsync(List<AssetTotals> assetsTotals)
    {
        var exchangeRate = _appSettings.Currency == "eur"
            ? _capitalFlowService.CapitalFlowExchangeRateEurUsd
            : 1;

        var netByCoin = await Context.Mutations
            .AsNoTracking()
            .GroupBy(m => m.Asset.Coin.Id)
            .Select(g => new
            {
                CoinId = g.Key,
                Buy = g
                    .Where(m => m.Direction == MutationDirection.In)
                    .Sum(m => m.Qty * m.Price),
                Sell = g
                    .Where(m => m.Direction == MutationDirection.Out)
                    .Sum(m => m.Qty * m.Price)
            })
            .ToDictionaryAsync(x => x.CoinId);

        foreach (var assetTotal in assetsTotals)
        {
            if (netByCoin.TryGetValue(assetTotal.Coin.Id, out var totals))
            {
                assetTotal.NetInvestment = (totals.Buy - totals.Sell) / exchangeRate;
            }
            else
            {
                assetTotal.NetInvestment = 0;
            }
        }
    }
    
    private async Task CalculateNetInvestmentsByAccountAsync(List<AssetTotals> assetsTotals, int accountId)
    {
        var exchangeRate = _appSettings.Currency == "eur"
            ? _capitalFlowService.CapitalFlowExchangeRateEurUsd
            : 1;

        var netByCoin = await Context.Mutations
            .AsNoTracking()
            .Where(m => m.Asset.Account.Id == accountId)
            .GroupBy(m => m.Asset.Coin.Id)
            .Select(g => new
            {
                CoinId = g.Key,
                Buy = g
                    .Where(m => m.Direction == MutationDirection.In)
                    .Sum(m => m.Qty * m.Price),
                Sell = g
                    .Where(m => m.Direction == MutationDirection.Out)
                    .Sum(m => m.Qty * m.Price)
            })
            .ToDictionaryAsync(x => x.CoinId);

        foreach (var assetTotal in assetsTotals)
        {
            if (netByCoin.TryGetValue(assetTotal.Coin.Id, out var totals))
            {
                assetTotal.NetInvestment = (totals.Buy - totals.Sell) / exchangeRate;
            }
            else
            {
                assetTotal.NetInvestment = 0;
            }
        }
    }

}