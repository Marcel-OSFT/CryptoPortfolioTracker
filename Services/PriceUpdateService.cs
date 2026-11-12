using CommunityToolkit.Mvvm.Messaging;
using CryptoPortfolioTracker.Infrastructure;
using CryptoPortfolioTracker.Infrastructure.Response.Coins;
using CryptoPortfolioTracker.Models;
using CryptoPortfolioTracker.ViewModels;
using Flurl.Http;
using LanguageExt;
using LanguageExt.Common;
using LanguageExt.Pipes;
using LanguageExt.Pretty;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using Polly;
using Polly.Retry;
using Serilog;
using Serilog.Core;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using CoinGeckoClient = CoinGeckoFluentApi.Client.CoinGeckoClient;
using HttpClient = System.Net.Http.HttpClient;

namespace CryptoPortfolioTracker.Services;

public interface IPriceUpdateService
{
    public bool IsUpdating { get; }
    public void Start();
    public void Pause(bool isDisconnecting = false);
    public void Resume();
    public void Stop();
}

public class PriceUpdateService : IPriceUpdateService
{
    private readonly PeriodicTimer timer;
    private readonly CancellationTokenSource cts = new();
    private readonly IIndicatorService _indicatorService;
    private readonly Settings _appSettings;
    private readonly IPriceLevelService _priceLevelService;
    private readonly IExchangeRateService _exchangeRateService;
    private readonly IAssetService _assetService;
    private readonly IAppState _appState;
    private readonly IMessenger _messenger;

    private UpdateContext currentContext;
    private PortfolioContext MainContext => _appState.Context;
    private UpdateContext UpdateContext => _appState.UpdateContext;
    private static ILogger Logger { get; set; } = Log.Logger.ForContext(Constants.SourceContextPropertyName, typeof(PriceUpdateService).Name.PadRight(22));
    public bool IsPauseRequested { get; private set; }
    public bool IsUpdating { get; private set; }

    private Task? timerTask;
    private Task? resumeTask;

    public PriceUpdateService(IAssetService assetService, 
                                IPriceLevelService priceLevelService,
                                IExchangeRateService exchangeRateService,
                                IAppState appState,
                                IMessenger messenger,
                                Settings appSettings,
                                IIndicatorService indicatorService)
    {
        _indicatorService = indicatorService;
        _appSettings = appSettings;
        _appState = appState;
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
        IsPauseRequested = false;

#if DEBUG
        timer = new(System.TimeSpan.FromMinutes(2));
#else
        timer = new(System.TimeSpan.FromMinutes(_appSettings.PriceUpdateIntervalMinutes));
#endif
    }

    public void Start()
    {
        Logger.Information("PriceUpdateService started");
        currentContext = UpdateContext;
        IsUpdating = false;
        timerTask = DoWorkAsync();
    }

    private async Task DoWorkAsync()
    {
        try
        {
            await UpdateExchangeRate();
            await UpdatePricesAllCoins();
            while (await timer.WaitForNextTickAsync(cts.Token))
            {
                if (!IsPauseRequested)
                {
                    if (resumeTask == null || resumeTask.IsCompleted)
                    {
                        resumeTask = null;
                        Logger.Information("NextTick received");
                        await UpdateExchangeRate();
                        await UpdatePricesAllCoins();
                    }
                    else
                    {
                        Logger.Information("NextTick received => service waiting for resume");
                    }
                }
                else
                {
                    Logger.Information("NextTick received => service paused");
                }
            }
        }
        catch (OperationCanceledException)
        {
            Logger.Information("PriceUpdateService cancelled");
        }
        catch (System.Exception ex)
        {
            Logger.Error(ex, "PriceUpdateService stopped unexpected");
        }
    }

    public void Stop()
    {
        if (timerTask is null)
        {
            return;
        }
        cts.Cancel();
        cts.Dispose();
        Logger.Information("PriceUpdateService stopped");
    }

    public void Pause(bool isDisconnecting = false)
    {
        IsPauseRequested = true;
        Logger.Information("PriceUpdateService Paused");
    }

    public void Resume()
    {
        IsPauseRequested = false;
        if (currentContext != UpdateContext)
        {
            if (timerTask is null)
            {
                Logger.Information("PriceUpdateService re-started at Resume");
                currentContext = UpdateContext;
                IsUpdating = false;
                timerTask = DoWorkAsync();
            }
            else
            {
                resumeTask = Task.Run(async () =>
                {
                    Logger.Information("PriceUpdateService continued with new context");
                    currentContext = UpdateContext;
                    await UpdateExchangeRate();
                    await UpdatePricesAllCoins();
                });
            }
        }
        else
        {
            Logger.Information("PriceUpdateService continued with existing context");
        }
    }

    private async Task UpdateExchangeRate()
    {
        await _exchangeRateService.RefreshAsync();
        Logger.Information("Refreshed exchange rate {0}", _exchangeRateService.EurUsdRate);
    }

    private async Task UpdatePricesAllCoins()
    {
        IsUpdating = true;
        await Task.Delay(100);
        await App.UpdateSemaphore.WaitAsync();
        bool isReleased = false;
        var context = UpdateContext;
        
        try
        {
            var coinIdsTemp = await context.Coins
                .Where(x => x.Name.Length <= 12 || (x.Name.Length > 12 && x.Name.Substring(x.Name.Length - 12) != "_pre-listing"))
                .Include(x => x.PriceLevels)
                .Select(x => x.ApiId)
                .ToListAsync();

            isReleased = App.UpdateSemaphore.Release() == 0;

            if (!coinIdsTemp.Any())
            {
                return;
            }
            var coinIds = ShiftCoinIdsRandom(coinIdsTemp);

            var dataPerPage = 100;
            var nrOfPages = (int)Math.Ceiling((double)coinIds.Count / dataPerPage);
            var result = new Result<bool>();

            var coinIdsPerPage = SplitCoinIdsPerPageAndJoin(coinIds, dataPerPage, nrOfPages);

            for (var pageNr = 1; pageNr <= nrOfPages; pageNr++)
            {
                if (cts.IsCancellationRequested || IsPauseRequested)
                {
                    return;
                }
                var requestedIds = coinIdsPerPage[pageNr - 1];
                var coinMarketsResult = await GetMarketDataFromGecko(requestedIds, dataPerPage);
                // Await the result of IfSucc to ensure it completes before proceeding
                await coinMarketsResult.Match(
                    async updateList =>
                    {
                        result = await UpdatePricesWithMarketData(updateList);
                        await CheckForMissingUpdates(requestedIds, updateList);
                    },
                    err =>
                    {
                        result = new Result<bool>(err);
                        return Task.CompletedTask;
                    }
                    );

                if (nrOfPages > 1)
                {
                    await Task.Delay(TimeSpan.FromSeconds(30));
                }

                MainPage.Current.DispatcherQueue.TryEnqueue(async () =>
                { //*** due to price changes , we need to recalculate the total values of the assets and sort the list again, so that the UI is updated correctly
                    //_assetService.SortList();
                    await _assetService.CalculateAssetsTotalValues();
                });
            }
            Logger.Information($"All coins are updated.");

            MainPage.Current.DispatcherQueue.TryEnqueue(() =>
            {
                _messenger.Send(new UpdateDashboardMessage());
            });

        }
        catch (Exception ex)
        {
            Logger.Warning(ex, $"UpdatePricesAllCoins failed.");
        }
        finally
        {
            if (!isReleased)
            {
                App.UpdateSemaphore.Release();
            };
            IsUpdating = false;
        }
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
        var coinsToMarkMissing = await context.Coins
                                    .Where(x => missing.Contains(x.ApiId))
                                    .ToListAsync();

        foreach(var coin in coinsToMarkMissing)
        {
            coin.IsMissingFromSource = true;
        }
    }

    private async Task SetMissingFlagOnMainContext()
    {
        var coins = await MainContext.Coins
                        .Where(x => x.Name.Length <= 12 || (x.Name.Length > 12 && x.Name.Substring(x.Name.Length - 12) != "_pre-listing"))
                        .Include(x => x.PriceLevels)
                        .ToListAsync();

        //*** set IsMissingFromSource to true. This will reset to false if the coin data is available
        foreach (var coin in coins)
        {
            coin.IsMissingFromSource = true;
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

    private async Task<Result<List<CoinMarkets>>> GetMarketDataFromGecko(string coinIds, int dataPerPage)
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

    private async Task<Result<Coin>> UpdatePriceCoin(CoinMarkets coinData)
    {
        await App.UpdateSemaphore.WaitAsync();
        await Task.Delay(10);
        var context = UpdateContext;
        context.ChangeTracker?.Clear();

        try
        {
            var coin = await context.Coins
                .Include(x => x.PriceLevels)
                .SingleAsync(c => c.ApiId.ToLower() == coinData.Id.ToLower());

            var oldPrice = coin.Price;
            var newPrice = coinData.CurrentPrice ?? 0;

            if (oldPrice != newPrice)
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

                await context.SaveChangesAsync();

                //// Reflect the changes in the Coin entity also in the PortfolioContext
                var entity = await MainContext.Coins.FindAsync(coin.Id);
                if (entity != null)
                {
                    entity.IsMissingFromSource = false;
                    await MainContext.Entry(entity).ReloadAsync();
                }

                if (coin.Narrative.Name != "Stablecoin" && !coin.Name.EndsWith("pre-listing"))
                {
                    // run indicator calculations (async where needed)
                    await _indicatorService.CalculateRsiAsync(coin);
                    await _indicatorService.CalculateMaAsync(coin);
                    await _priceLevelService.EvaluatePriceLevelsAsync(coin);
                }

                // notify UI of derived changes
                //coin.NotifyDerivedValuesChanged();
            }
            else //*** price didn't change but coin data is available so reset flag to false
            {
                //// Reflect the changes in the Coin entity also in the PortfolioContext
                var entity = await MainContext.Coins.FindAsync(coin.Id);
                if (entity != null)
                {
                    entity.IsMissingFromSource = false;
                    //await MainContext.Entry(entity).ReloadAsync();
                }
            }
            return coin;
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

    


    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

}


