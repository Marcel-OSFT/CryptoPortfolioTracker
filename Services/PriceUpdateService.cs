using CommunityToolkit.Mvvm.Messaging;
using CryptoPortfolioTracker.Infrastructure.Response.Coins;
using Flurl.Http;
using LanguageExt;
using LanguageExt.Common;
using LanguageExt.Pipes;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using Polly;
using Polly.Retry;
using System.Runtime.CompilerServices;
using CoinGeckoClient = CoinGeckoFluentApi.Client.CoinGeckoClient;
using HttpClient = System.Net.Http.HttpClient;

namespace CryptoPortfolioTracker.Services;

public interface IPriceUpdateService
{
    #region Public Properties

    bool IsUpdating { get; }

    #endregion Public Properties

    #region Public Methods

    void Pause();

    Task PauseAsync();

    void Resume();

    void Start();

    Task StopAsync();

    #endregion Public Methods
}

public class PriceUpdateService : IPriceUpdateService
{
    #region Private Fields

    private readonly IAppState _appState;
    private readonly Settings _appSettings;
    private readonly IAssetService _assetService;
    private readonly IExchangeRateService _exchangeRateService;
    private readonly IIndicatorService _indicatorService;
    private readonly IMessenger _messenger;
    private readonly IPriceLevelService _priceLevelService;
    private readonly CancellationTokenSource cts = new();
    private readonly Lock lifecycleLock = new();
    private readonly PeriodicTimer timer;
    private readonly SemaphoreSlim updateCycleGate = new(1, 1);
    private UpdateContext currentContext;
    private volatile bool isPauseRequested;
    private volatile bool isUpdating;
    private Task? stopTask;
    private Task? timerTask;

    #endregion Private Fields

    #region Public Events

    public event PropertyChangedEventHandler? PropertyChanged;

    #endregion Public Events

    #region Public Properties

    public bool IsPauseRequested => isPauseRequested;
    public bool IsUpdating => isUpdating;

    #endregion Public Properties

    #region Private Properties

    private static ILogger Logger { get; set; } = Log.Logger.ForContext(Constants.SourceContextPropertyName, typeof(PriceUpdateService).Name.PadRight(22));
    private PortfolioContext MainContext => _appState.Context;
    private UpdateContext UpdateContext => _appState.UpdateContext;

    #endregion Private Properties

    #region Public Constructors

    public PriceUpdateService(IAssetService assetService,
                                IPriceLevelService priceLevelService,
                                IExchangeRateService exchangeRateService,
                                IAppState appState,
                                Settings appSettings,
                                IMessenger messenger,
                                IIndicatorService indicatorService)
    {
        _indicatorService = indicatorService;
        _appState = appState;
        _appSettings = appSettings;
        _appState.ContextChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(MainContext));
        };
        _appState.UpdateContextChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(UpdateContext));
        };
        _priceLevelService = priceLevelService;
        _exchangeRateService = exchangeRateService;
        _assetService = assetService;
        _messenger = messenger;
        currentContext = UpdateContext;

#if DEBUG
        timer = new(System.TimeSpan.FromMinutes(2));
#else
        timer = new(System.TimeSpan.FromMinutes(_appSettings.PriceUpdateIntervalMinutes));
#endif
    }

    #endregion Public Constructors

    #region Public Methods

    public void Pause()
    {
        isPauseRequested = true;
        Logger.Information("PriceUpdateService paused");
    }

    public async Task PauseAsync()
    {
        Pause();

        await updateCycleGate.WaitAsync(cts.Token);
        updateCycleGate.Release();
    }

    public void Resume()
    {
        var newContext = UpdateContext;
        var contextChanged = !ReferenceEquals(currentContext, newContext);

        currentContext = newContext;
        isPauseRequested = false;

        Logger.Information(
            contextChanged
                ? "PriceUpdateService resumed with new context"
                : "PriceUpdateService resumed with existing context");
    }

    public void Start()
    {
        lock (lifecycleLock)
        {
            if (timerTask is not null || stopTask is not null)
            {
                return;
            }

            Logger.Information("PriceUpdateService started");
            timerTask = DoWorkAsync();
        }
    }

    public Task StopAsync()
    {
        lock (lifecycleLock)
        {
            return stopTask ??= StopCoreAsync();
        }
    }

    #endregion Public Methods

    #region Protected Methods

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    #endregion Protected Methods

    #region Private Methods

    private static async Task<Result<List<CoinMarkets>>> GetMarketDataFromGecko(string coinIds, int dataPerPage)
    {
        var retries = 0;

        var strategy = new ResiliencePipelineBuilder()
            .AddRetry(new RetryStrategyOptions
            {
                ShouldHandle = new PredicateBuilder()
                    .Handle<FlurlHttpException>(ex =>
                        ex.StatusCode == 408 ||
                        ex.StatusCode == 429 ||
                        (ex.StatusCode >= 500))
                    .Handle<HttpRequestException>()
                    .Handle<TaskCanceledException>(),
                MaxRetryAttempts = 5,
                Delay = TimeSpan.FromSeconds(30),
                UseJitter = true,
                BackoffType = DelayBackoffType.Constant,
                OnRetry = args =>
                {
                    Logger.Debug(args.Outcome.Exception,
                        "Getting Market Data; OnRetry ({0})",
                        retries);
                    retries++;
                    return default;
                }
            })
            .Build();

        using var httpClient = new HttpClient();
        httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; AcmeInc/1.0)");

        var serializerSettings = new JsonSerializerSettings();
        var coinsClient = new CoinGeckoClient(httpClient, AppConstants.CoinGeckoApiKey, AppConstants.ApiPath, serializerSettings);

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));

            var coinMarketsPage = await strategy.ExecuteAsync(async token =>
            {
                Logger.Debug("Getting Market Data; (Retries: {0})", retries);

                var page = await coinsClient.Coins.Markets
                    .Ids(coinIds)
                    .VsCurrency("usd")
                    .Order("market_cap_desc")
                    .Page(1)
                    .PerPage(dataPerPage)
                    .IncludeSparkline(false)
                    .PriceChangePercentage("24h,30d,1y")
                    .GetAsync<List<CoinMarkets>>(token);

                return page;
            }, cts.Token);

            Logger.Information("Received Market Data; (Count: {0})", coinMarketsPage?.Count ?? 0);
            return new Result<List<CoinMarkets>>(coinMarketsPage);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (FlurlHttpException ex) when (ex.StatusCode == 404)
        {
            Logger.Warning(ex, "Getting Market Data failed with 404 for ids {CoinIds}", coinIds);
            return new Result<List<CoinMarkets>>(ex);
        }
        catch (Exception ex)
        {
            Logger.Warning(ex, "Getting Market Data failed after retries ({0})", coinIds);
            return new Result<List<CoinMarkets>>(ex);
        }
    }

    private static List<string> ShiftCoinIdsRandom(List<string> coinIds)
    {
        //*** shift the coins randomly to prevent that always the same url is requested and the local cache is used for the response
        //*** if this happens then the data is not updated for a longer period then expected.
        var startIndex = new Random().Next(0, coinIds.Count - 1);
        var shiftedCoinIds = new List<string>();

        for (var i = startIndex; i < coinIds.Count + startIndex; i++)
        {
            var j = i >= coinIds.Count ? i - coinIds.Count : i;
            shiftedCoinIds.Add(coinIds[j]);
        }
        return shiftedCoinIds;
    }

    private static string[] SplitCoinIdsPerPageAndJoin(List<string> coinIds, int dataPerPage, int nrOfPages)
    {
        var coinIdsPerPage = new string[nrOfPages];
        var dataToGo = coinIds.Count;

        for (var pageNr = 1; pageNr <= nrOfPages; pageNr++)
        {
            var dataToTake = dataToGo <= dataPerPage ? dataToGo : dataPerPage;
            coinIdsPerPage[pageNr - 1] = string.Join(",", coinIds.Skip((pageNr - 1) * dataPerPage).Take(dataToTake));
            dataToGo -= dataToTake;
        }
        return coinIdsPerPage;
    }

    private async Task CheckForMissingUpdates(string requestedIds, List<CoinMarkets> updateList)
    {
        if (string.IsNullOrWhiteSpace(requestedIds))
            return;

        var requested = requestedIds
            .Split(',')
            .Select(id => id.Trim())
            .Where(id => !string.IsNullOrEmpty(id))
            .ToHashSet();

        var returned = updateList
            .Select(item => item.Id)
            .Where(id => !string.IsNullOrEmpty(id))
            .ToHashSet();

        var missing = requested
            .Where(id => !returned.Contains(id))
            .ToList();

        var context = MainContext;

        List<Coin> coinsToMarkMissing;

        await App.UpdateSemaphore.WaitAsync(cts.Token);
        try
        {
            coinsToMarkMissing = await context.Coins
                        .Where(x => missing.Contains(x.ApiId))
                        .ToListAsync(cts.Token);
        }
        finally
        {
            App.UpdateSemaphore.Release();
        }

        foreach (var coin in coinsToMarkMissing)
        {
            coin.IsMissingFromSource = true;
        }
    }

    private async Task DoWorkAsync()
    {
        try
        {
            await RunUpdateCycleAsync(cts.Token);

            while (await timer.WaitForNextTickAsync(cts.Token))
            {
                await RunUpdateCycleAsync(cts.Token);
            }
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            Logger.Information("PriceUpdateService cancelled");
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "PriceUpdateService stopped unexpectedly");
        }
    }

    private async Task<List<string>> GetCoinIdsToUpdateAsync()
    {
        var context = UpdateContext;
        await App.UpdateSemaphore.WaitAsync(cts.Token);
        try
        {
            return await context.Coins
                .Where(x => x.Name.Length <= 12 || !x.Name.EndsWith("_pre-listing"))
                .Select(x => x.ApiId)
                .ToListAsync(cts.Token);
        }
        finally
        {
            App.UpdateSemaphore.Release();
        }
    }

    private void QueueAssetTotalsRecalculation()
    {
        MainPage.Current.DispatcherQueue.TryEnqueue(async () => await _assetService.CalculateAssetsTotalValues());
    }

    private async Task RunUpdateCycleAsync(CancellationToken cancellationToken)
    {
        await updateCycleGate.WaitAsync(cancellationToken);
        try
        {
            if (IsPauseRequested)
            {
                return;
            }

            isUpdating = true;
            await UpdateExchangeRate();
            await UpdatePricesAllCoins();
        }
        finally
        {
            isUpdating = false;
            updateCycleGate.Release();
        }
    }

    private async Task StopCoreAsync()
    {
        await cts.CancelAsync();

        if (timerTask is not null)
        {
            await timerTask;
        }

        timer.Dispose();
        cts.Dispose();
        updateCycleGate.Dispose();
        Logger.Information("PriceUpdateService stopped");
    }

    private async Task UpdateCoinPageAsync(string requestedIds, int dataPerPage)
    {
        var marketDataResult = await GetMarketDataFromGecko(requestedIds, dataPerPage);

        await marketDataResult.Match(
            async updateList =>
            {
                await UpdatePricesWithMarketData(updateList);
                await CheckForMissingUpdates(requestedIds, updateList);
            },
            err => Task.CompletedTask);
    }

    private async Task UpdateExchangeRate()
    {
        await _exchangeRateService.RefreshAsync();
        Logger.Information("Refreshed exchange rate {0}", _exchangeRateService.EurUsdRate);
    }

    private async Task<Result<Coin>> UpdatePriceCoin(CoinMarkets coinData)
    {
        await App.UpdateSemaphore.WaitAsync(cts.Token);
        await Task.Delay(10, cts.Token);
        var context = UpdateContext;
        context.ChangeTracker?.Clear();

        try
        {
            var coin = await context.Coins
                .Include(x => x.PriceLevels)
                .SingleAsync(c => c.ApiId == coinData.Id, cts.Token);

            var oldPrice = coin.Price;
            var newPrice = coinData.CurrentPrice ?? 0;

            var epsilon = 0.000000001d;
            if (Math.Abs(oldPrice - newPrice) > epsilon)
            {
                coin.Price = newPrice;
                coin.MarketCap = coinData.MarketCap ?? 0;
                coin.ImageUri = coinData.Image.AbsoluteUri?.Replace("large", "small") ?? string.Empty;
                coin.Rank = coinData.MarketCapRank ?? 999999;
                coin.Change24Hr = coinData.PriceChangePercentage24HInCurrency ?? 0;
                coin.Ath = coinData.Ath ?? 0;
                coin.Change1Month = coinData.PriceChangePercentage30DInCurrency ?? 0;
                coin.Change52Week = coinData.PriceChangePercentage1YInCurrency ?? 0;

                context.Coins.Update(coin);
                Logger.Information("Updating {0} {1} => {2}", coin.Name, oldPrice, newPrice);

                await context.SaveChangesAsync(cts.Token);

                //// Reflect the changes in the Coin entity also in the PortfolioContext
                var entity = await MainContext.Coins.FindAsync(coin.Id);
                if (entity != null)
                {
                    entity.IsMissingFromSource = false;
                    await MainContext.Entry(entity).ReloadAsync(cts.Token);
                }

                if (coin.Narrative.Name != "Stablecoin" && !coin.Name.EndsWith("pre-listing"))
                {
                    // run indicator calculations (async where needed)
                    await _indicatorService.CalculateRsiAsync(coin);
                    await _indicatorService.CalculateMaAsync(coin);
                    await _priceLevelService.EvaluatePriceLevelsAsync(coin);
                }
            }
            else //*** price didn't change but coin data is available so reset flag to false
            {
                //// Reflect the changes in the Coin entity also in the PortfolioContext
                var entity = await MainContext.Coins.FindAsync(coin.Id);
                entity?.IsMissingFromSource = false;
            }
            return coin;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (JsonException jsonEx)
        {
            Logger.Error(jsonEx, "JSON processing error for coin: {0}", coinData.Name);
            return new Result<Coin>(jsonEx);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, $"Updating Prices {coinData.Name} failed.");
            return new Result<Coin>(ex);
        }
        finally
        {
            context.ChangeTracker?.Clear();
            App.UpdateSemaphore.Release();
        }
    }

    private async Task UpdatePricesAllCoins()
    {
        try
        {
            await Task.Delay(100, cts.Token);

            var coinIds = await GetCoinIdsToUpdateAsync();
            if (coinIds.Count == 0)
            {
                return;
            }

            coinIds = ShiftCoinIdsRandom(coinIds);

            const int dataPerPage = 100;
            var pageCount = (int)Math.Ceiling((double)coinIds.Count / dataPerPage);
            var pages = SplitCoinIdsPerPageAndJoin(coinIds, dataPerPage, pageCount);

            for (var pageNumber = 1; pageNumber <= pageCount; pageNumber++)
            {
                if (cts.IsCancellationRequested || IsPauseRequested)
                {
                    return;
                }

                await UpdateCoinPageAsync(pages[pageNumber - 1], dataPerPage);

                if (pageNumber < pageCount)
                {
                    await Task.Delay(TimeSpan.FromSeconds(30), cts.Token);
                }

                QueueAssetTotalsRecalculation();
            }

            Logger.Information("All coins are updated.");
            MainPage.Current.DispatcherQueue.TryEnqueue(() => _messenger.Send(new UpdateDashboardMessage()));
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Warning(ex, "UpdatePricesAllCoins failed.");
        }
    }

    private async Task<Result<bool>> UpdatePricesWithMarketData(List<CoinMarkets> marketDataList)
    {
        if (marketDataList == null) return new Result<bool>(new ArgumentNullException(nameof(marketDataList)));

        Logger.Information($"Updating Market Data. {marketDataList.Count}");

        foreach (var coinData in marketDataList)
        {
            var coinResult = await UpdatePriceCoin(coinData);
            if (coinResult.IsFaulted)
            {
                return new Result<bool>(false);
            }
        }
        MainPage.Current.DispatcherQueue.TryEnqueue(() =>
        {
            _messenger.Send(new UpdatePricesMessage());
        });
        return true;
    }

    #endregion Private Methods
}