using CommunityToolkit.Mvvm.Messaging;
using CryptoPortfolioTracker.Infrastructure.Response.Coins;
using Flurl.Http;
using LanguageExt;
using LanguageExt.Common;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using Polly;
using Polly.Retry;
using System.Collections.ObjectModel;
using CoinGeckoClient = CoinGeckoFluentApi.Client.CoinGeckoClient;
using Exception = System.Exception;

namespace CryptoPortfolioTracker.Services;

public interface ILibraryService
{
    #region Public Properties

    ObservableCollection<Coin> ListCoins { get; set; }

    #endregion Public Properties

    #region Public Methods

    Task<bool> AddToCoinsList(Coin coin);

    void ClearCoinsList();

    public Task<Result<bool>> CreateCoin(Coin? newCoin);

    public Task<Result<Coin>> GetCoin(string coinId);

    public Task<Result<CoinFullDataById>> GetCoinDetails(string coinId);

    public Task<Result<List<CoinList>>> GetCoinListFromGecko();

    public Task<Result<List<Coin>>> GetCoinsFromContext();

    bool IsCoinsListEmpty();

    public bool IsNotAsset(Coin coin);

    public Task<Result<bool>> MergeCoin(Coin prelistingCoin, Coin? newCoin);

    Task<ObservableCollection<Coin>> PopulateCoinsList();

    public Task<Result<bool>> RemoveCoin(Coin coin);

    Task<bool> RemoveFromCoinsList(Coin coin);

    Task<ObservableCollection<Coin>> UpdateCoinsList(int coinId);

    public Task<Result<bool>> UpdateNote(Coin coin, string note);

    #endregion Public Methods
}

public partial class LibraryService : ObservableObject, ILibraryService
{
    #region Private Fields

    private readonly IAppState _appState;
    private readonly IMessenger _messenger;

    #endregion Private Fields

    #region Public Properties

    public ObservableCollection<Coin> ListCoins { get; set; } = new();

    #endregion Public Properties

    #region Private Properties

    private static ILogger Logger { get; set; } = Log.Logger.ForContext(Constants.SourceContextPropertyName, typeof(LibraryService).Name.PadRight(22));
    private PortfolioContext Context => _appState.Context;

    #endregion Private Properties

    #region Public Constructors

    public LibraryService(IAppState appState, IMessenger messenger)
    {
        _messenger = messenger;
        _appState = appState;
        _appState.ContextChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(Context));
        };
    }

    #endregion Public Constructors

    #region Public Methods

    public Task<bool> AddToCoinsList(Coin coin)
    {
        if (coin == null || ListCoins?.Count == 0) { return Task.FromResult(false); }
        try
        {
            ListCoins?.Add(coin);
        }
        catch (Exception) { return Task.FromResult(false); }

        return Task.FromResult(true);
    }

    public void ClearCoinsList()
    {
        ListCoins = null;
        OnPropertyChanged(nameof(ListCoins));
    }

    public async Task<Result<bool>> CreateCoin(Coin? newCoin)
    {
        var context = Context;
        context.ChangeTracker?.Clear();
        var _result = false;

        if (newCoin == null) { return _result; }
        try
        {
            //ensure that the Narrative is tracked before adding the Coin.
            // Using 'Find' will result in adding it to the tracked entities.
            var trackedNarrative = await context.Narratives.FirstOrDefaultAsync(x => x.Id == newCoin.Narrative.Id);
            newCoin.Narrative = trackedNarrative;
            context.Coins.Add(newCoin);

            _result = await context.SaveChangesAsync() > 0;
        }
        catch (Exception ex)
        {
            RejectChanges();
            return new Result<bool>(ex);
        }
        finally
        {
            context.ChangeTracker?.Clear();
        }
        return _result;
    }

    public async Task<Result<Coin>> GetCoin(string coinId)
    {
        var context = Context;
        Coin coin;
        if (coinId == null || coinId == "") { return new Coin(); }
        try
        {
            coin = await context.Coins
                .AsNoTracking()
                .Where(x => EF.Functions.Collate(x.ApiId, "NOCASE") == coinId.ToLower())
                .SingleAsync();
        }
        catch (Exception ex)
        {
            return new Result<Coin>(ex);
        }
        return coin;
    }

    public async Task<Result<CoinFullDataById>> GetCoinDetails(string coinId)
    {
        if (string.IsNullOrWhiteSpace(coinId))
        {
            return new Result<CoinFullDataById>();
        }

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
                MaxRetryAttempts = 8,
                Delay = TimeSpan.FromSeconds(15),
                UseJitter = true,
                BackoffType = DelayBackoffType.Constant,
                OnRetry = args =>
                {
                    var exception = args.Outcome.Exception!;
                    retries++;

                    if (retries > 0)
                    {
                        MainPage.Current.DispatcherQueue.TryEnqueue(() =>
                        {
                            _messenger.Send(new ShowBePatienceMessage());
                        });
                    }

                    Logger.Warning(exception,
                        "Getting Coin Details; retry {RetryAttempt}",
                        retries);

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

            var coinFullDataById = await strategy.ExecuteAsync(async token =>
            {
                return await coinsClient.Coins[coinId]
                    .GetAsync<CoinFullDataById>(token);
            }, cts.Token);

            return new Result<CoinFullDataById>(coinFullDataById);
        }
        catch (FlurlHttpException ex) when (ex.StatusCode == 404)
        {
            Logger.Warning(ex, "Coin details request returned 404 for coinId {CoinId}", coinId);
            return new Result<CoinFullDataById>(ex);
        }
        catch (Exception ex)
        {
            Logger.Warning(ex, "Getting Coin Details failed after retries ({0})", coinId);
            return new Result<CoinFullDataById>(ex);
        }
    }

    public async Task<Result<List<CoinList>>> GetCoinListFromGecko()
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
                MaxRetryAttempts = 8,
                Delay = TimeSpan.FromSeconds(15),
                UseJitter = true,
                BackoffType = DelayBackoffType.Constant,
                OnRetry = args =>
                {
                    var exception = args.Outcome.Exception!;
                    retries++;
                    Logger.Warning(exception, "Getting Coin List; retry {RetryAttempt}",
                        retries);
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

            var coinList = await strategy.ExecuteAsync(async token =>
            {
                return await coinsClient.Coins.List
                    .GetAsync<List<CoinList>>(token);
            }, cts.Token);

            return new Result<List<CoinList>>(coinList);
        }
        catch (FlurlHttpException ex) when (ex.StatusCode == 404)
        {
            Logger.Warning(ex, "Coin list request returned 404");
            return new Result<List<CoinList>>(ex);
        }
        catch (Exception ex)
        {
            Logger.Warning(ex, "Getting Coin List failed after retries");
            return new Result<List<CoinList>>(ex);
        }
    }

    public async Task<Result<List<Coin>>> GetCoinsFromContext()
    {
        var context = Context;
        List<Coin>? coinList = null;
        try
        {
            coinList = await context.Coins
                //.AsNoTracking()
                .Include(x => x.PriceLevels)
                .Include(x => x.Narrative)
                .OrderBy(x => x.Rank)
                .ToListAsync();
        }
        catch (Exception ex)
        {
            return new Result<List<Coin>>(ex);
        }
        return coinList is not null ? coinList : new List<Coin>();
    }

    public bool IsCoinsListEmpty()
    {
        return !ListCoins.Any();
    }

    public bool IsNotAsset(Coin coin)
    {
        var context = Context;
        List<Asset> assets;

        if (coin == null || coin.ApiId == "") { return false; }
        try
        {
            assets = context.Assets
                .AsNoTracking()
                .Where(x => EF.Functions.Collate(x.Coin.ApiId, "NOCASE") == coin.ApiId.ToLower())
                .ToList();
        }
        catch (Exception)
        {
            return false;
        }
        return !assets.Any();
    }

    public async Task<Result<bool>> MergeCoin(Coin prelistingCoin, Coin? newCoin)
    {
        var context = Context;
        context.ChangeTracker?.Clear();
        var _result = false;

        if (newCoin == null || prelistingCoin == null) { return _result; }
        try
        {
            //*** to prevent tracking issues first get the narrative
            var narrative = await context.Narratives.SingleOrDefaultAsync(x => x.Id == newCoin.Narrative.Id);
            var plCoin = await context.Coins.SingleAsync(x => EF.Functions.Collate(x.ApiId, "NOCASE") == prelistingCoin.ApiId);
            plCoin.ApiId = newCoin.ApiId;
            plCoin.Name = newCoin.Name;
            plCoin.Symbol = newCoin.Symbol;
            plCoin.About = newCoin.About;
            plCoin.ImageUri = newCoin.ImageUri;
            plCoin.Price = newCoin.Price;
            plCoin.Narrative = narrative;

            context.Coins.Update(plCoin);
            _result = await context.SaveChangesAsync() > 0;
        }
        catch (Exception ex)
        {
            RejectChanges();
            return new Result<bool>(ex);
        }
        finally
        {
            context.ChangeTracker?.Clear();
        }
        return _result;
    }

    public async Task<ObservableCollection<Coin>> PopulateCoinsList()
    {
        var getResult = await GetCoinsFromContext();
        ListCoins = getResult.Match(
            list => new ObservableCollection<Coin>(list),
            err => new());

        return ListCoins;
    }

    /// <summary>
    /// this function without parameters will sort the list using the last used settings.
    /// </summary>
    public async Task<Result<bool>> RemoveCoin(Coin coin)
    {
        var context = Context;
        context.ChangeTracker?.Clear();
        bool _result;
        if (coin == null) { return false; }
        try
        {
            var coinToRemove = await context.Coins
                .Where(x => x.ApiId == coin.ApiId)
                .Include(x => x.PriceLevels)
                .SingleAsync();

            context.Coins.Remove(coinToRemove);
            _result = await context.SaveChangesAsync() > 0;
        }
        catch (Exception ex)
        {
            RejectChanges();
            return new Result<bool>(ex);
        }
        finally
        {
            context.ChangeTracker?.Clear();
        }
        return _result;
    }

    public Task<bool> RemoveFromCoinsList(Coin coin)
    {
        if (ListCoins is null || !ListCoins.Any()) { return Task.FromResult(false); }
        try
        {
            ListCoins.Remove(coin);
        }
        catch (Exception)
        {
            return Task.FromResult(false);
        }
        return Task.FromResult(true);
    }

    public async Task<ObservableCollection<Coin>> UpdateCoinsList(int coinId)
    {
        ObservableCollection<Coin> updated = new();

        if (ListCoins is null || !ListCoins.Any()) { return updated; }
        try
        {
            var context = Context;

            var coinToUpdate = ListCoins.Single(x => x.Id == coinId);
            var updatedCoin = await context.Coins.AsNoTracking()
                .Include(x => x.PriceLevels)
                .Include(x => x.Narrative)
                .SingleOrDefaultAsync(x => x.Id == coinId);

            var index = ListCoins.IndexOf(coinToUpdate);
            ListCoins[index] = updatedCoin;

            updated.Add(updatedCoin);
        }
        catch (Exception) { return new ObservableCollection<Coin>(); }

        return updated;
    }

    public async Task<Result<bool>> UpdateNote(Coin coin, string note)
    {
        var context = Context;
        context.ChangeTracker?.Clear();
        bool result;
        if (coin.Note == note) { return false; }
        try
        {
            var coinToUpdate = await context.Coins
                .Where(x => x.ApiId == coin.ApiId)
                .Include(x => x.PriceLevels)
                .SingleAsync();

            coinToUpdate.Note = note;
            context.Coins.Update(coinToUpdate);
            result = await context.SaveChangesAsync() > 0;
        }
        catch (Exception ex)
        {
            RejectChanges();
            return new Result<bool>(ex);
        }
        finally
        {
            context.ChangeTracker?.Clear();
        }
        return result;
    }

    #endregion Public Methods

    #region Private Methods

    private void RejectChanges()
    {
        var context = Context;
        foreach (var entry in context.ChangeTracker.Entries())
        {
            switch (entry.State)
            {
                case EntityState.Modified:
                case EntityState.Deleted:
                    entry.State = EntityState.Modified; //Revert changes made to deleted entity.
                    entry.State = EntityState.Unchanged;
                    break;

                case EntityState.Added:
                    entry.State = EntityState.Detached;
                    break;
            }
        }
    }

    #endregion Private Methods
}