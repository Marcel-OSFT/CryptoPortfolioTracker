using CoinGeckoFluentApi.Client;
using CommunityToolkit.Mvvm.Messaging;
using CryptoPortfolioTracker.Infrastructure.Response.Coins;
using Flurl.Http;
using LanguageExt.Common;
using Newtonsoft.Json;
using Polly;
using Polly.Retry;
using WinRT.CryptoPortfolioTrackerVtableClasses;

namespace CryptoPortfolioTracker.Services
{
    public interface IExchangeRateService
    {
        event PropertyChangedEventHandler? PropertyChanged;

        IReadOnlyList<DailyExchangeRate> DailyExchangeRates { get; }
        double EurUsdRate { get; }
        DateTimeOffset LastUpdated { get; }
        string LastUpdatedDisplay { get; }

        Task CopyExchangeRatesMarketChartIfNeeded();

        Task LoadDailyExchangeRates(DateTime fromDate);

        Task<Result<double>> RefreshAsync();

        bool TryGetDailyRate(DateOnly date, out double rate);
    }

    public sealed class ExchangeRateService : IExchangeRateService, INotifyPropertyChanged
    {
        private readonly Dictionary<int, double> _dailyExchangeRateLookup = new();
        private readonly List<DailyExchangeRate> _dailyExchangeRates = new();
        private readonly IMessenger _messenger;
        private readonly Settings _appSettings;
        private double _eurUsdRate;
        private DateTime _lastMissingRateWarningUtc = DateTime.MinValue;
        private DateTimeOffset _lastUpdated;
        //private bool hasLoadRatesCalled = false;

        public event PropertyChangedEventHandler? PropertyChanged;

        public IReadOnlyList<DailyExchangeRate> DailyExchangeRates => _dailyExchangeRates;

        public double EurUsdRate
        {
            get => _eurUsdRate;
            private set
            {
                if (Math.Abs(_eurUsdRate - value) > 1e-9)
                {
                    _eurUsdRate = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(EurUsdRate)));
                }
            }
        }

        public DateTimeOffset LastUpdated
        {
            get => _lastUpdated;
            private set
            {
                if (_lastUpdated != value)
                {
                    _lastUpdated = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LastUpdated)));
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LastUpdatedDisplay)));
                }
            }
        }

        public string LastUpdatedDisplay => LastUpdated == default ? "Not updated yet" : LastUpdated.ToLocalTime().ToString("dd-MM-yyyy HH:mm:ss");

        private static ILogger Logger { get; set; } = Log.Logger.ForContext(Constants.SourceContextPropertyName, typeof(ExchangeRateService).Name.PadRight(22));

        public ExchangeRateService(IMessenger messenger, Settings appSettings)
        {
            _messenger = messenger;
            _appSettings = appSettings;
        }

        /// <summary>
        /// Copies the default provided exchange rates market chart if needed. one time operation.
        /// source: Assets\MarketChart_ExchangeRates.json
        /// destination: local_user\MarketCharts\MarketChart_ExchangeRates.json
        /// </summary>
        public async Task CopyExchangeRatesMarketChartIfNeeded()
        {
            var sourceFilePath = Path.Combine(AppConstants.AppPath + "\\Assets\\MarketChart_ExchangeRates.json");
            var destinationFilePath = Path.Combine(AppConstants.ChartsFolder, "MarketChart_ExchangeRates.json");
            Directory.CreateDirectory(AppConstants.ChartsFolder);
            if (File.Exists(sourceFilePath) && !File.Exists(destinationFilePath))
            {
                File.Copy(sourceFilePath, destinationFilePath);
            }
        }

        /// <summary>
        /// Loads the daily exchange rates for the period starting at the specified date.
        /// </summary>
        /// <param name="fromDate">The earliest date for which exchange rates should be loaded.</param>
        /// <returns>A task that represents the asynchronous operation.</returns>
        public async Task LoadDailyExchangeRates(DateTime fromDate)
        {
            var sourceFilePath = Path.Combine(AppConstants.ChartsFolder, "MarketChart_ExchangeRates.json");
            if (!File.Exists(sourceFilePath))
            {
                return;
            }

            var json = await File.ReadAllTextAsync(sourceFilePath);
            var rawDailyRates = JsonConvert.DeserializeObject<List<double[]>>(json);
            if (rawDailyRates == null)
            {
                return;
            }

            _dailyExchangeRates.Clear();
            _dailyExchangeRateLookup.Clear();

            var fromDateOnly = DateOnly.FromDateTime(fromDate.Date);

            foreach (var dataPoint in rawDailyRates)
            {
                if (dataPoint == null || dataPoint.Length < 2)
                {
                    continue;
                }

                var unixMilliseconds = (long)dataPoint[0];
                var date = DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeMilliseconds(unixMilliseconds).UtcDateTime);
                if (date < fromDateOnly)
                {
                    continue;
                }

                var rate = dataPoint[1];
                var dailyRate = new DailyExchangeRate(date, rate);

                _dailyExchangeRates.Add(dailyRate);
                _dailyExchangeRateLookup[date.DayNumber] = rate;
            }
        }

        public async Task<Result<double>> RefreshAsync()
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
                        Logger.Warning(exception,
                            "Getting Exchange Rates; retry {RetryAttempt}",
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

                var exchangeRates = await strategy.ExecuteAsync(async token =>
                {
                    return await coinsClient.ExchangeRates
                        .GetAsync<CoinGeckoExchangeRatesResponse>(token);
                }, cts.Token);

                var usdRate = exchangeRates.Rates["usd"].Value;
                var eurRate = exchangeRates.Rates["eur"].Value;

                EurUsdRate = usdRate / eurRate; // ~1.1204
                LastUpdated = DateTimeOffset.UtcNow;

                return new Result<double>(EurUsdRate);
            }
            catch (FlurlHttpException ex) when (ex.StatusCode == 404)
            {
                Logger.Warning(ex, "Exchange rate request returned 404");
                return new Result<double>(ex);
            }
            catch (Exception ex)
            {
                Logger.Warning(ex, "Getting Exchange Rates failed after retries");
                return new Result<double>(ex);
            }
        }

        /// <summary>
        /// Attempts to retrieve the daily exchange rate for the specified date.
        /// </summary>
        /// <param name="date">The date for which to retrieve the exchange rate.</param>
        /// <param name="rate">When this method succeeds, contains the exchange rate for the specified date.</param>
        /// <returns><see langword="true"/> if a rate was found; otherwise, <see langword="false"/>.</returns>
        public bool TryGetDailyRate(DateOnly date, out double rate)
        {
            if (_dailyExchangeRateLookup is not null && _dailyExchangeRateLookup.TryGetValue(date.DayNumber, out rate))
            {
                return true;
            }

            if (_dailyExchangeRates.Count == 0)
            {
                if (_lastMissingRateWarningUtc != default(DateTime))
                {
                    var now = DateTime.UtcNow;
                    if (now - _lastMissingRateWarningUtc > TimeSpan.FromMinutes(1))
                    {
                        _messenger.Send(new ExchangeRateMissingMessage(date, "No historical exchange rate data has been loaded."));
                        _lastMissingRateWarningUtc = now;
                    }
                }
                else
                {
                    _lastMissingRateWarningUtc = DateTime.UtcNow;
                }
                rate = 0;
                return false;
            }

            var closestRate = _dailyExchangeRates
                .OrderBy(x => Math.Abs((long)x.Date.DayNumber - date.DayNumber))
                .First();

            rate = closestRate.Rate;

            var warningTime = DateTime.UtcNow;
            if (_appSettings.Currency != "usd" && warningTime - _lastMissingRateWarningUtc > TimeSpan.FromMinutes(1))
            {
                _messenger.Send(new ExchangeRateMissingMessage(
                    date,
                    $"No exact daily exchange rate available for {date:dd-MM-yyyy}; using the closest available rate from {closestRate.Date:dd-MM-yyyy}."));
                _lastMissingRateWarningUtc = warningTime;
            }

            return true;
        }
    }
}