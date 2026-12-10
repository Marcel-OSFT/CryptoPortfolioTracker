using CryptoPortfolioTracker.Infrastructure.Response.Coins;
using LanguageExt.Common;
using LiveChartsCore.Defaults;
using System.Collections.ObjectModel;
using System.Text.Json;

namespace CryptoPortfolioTracker.Services;

public interface IGraphService
{
    #region Public Properties

    bool IsLoadingFromJson { get; set; }

    #endregion Public Properties

    #region Public Methods

    public void AddDataPointInFlow(DataPoint dataPoint);

    public void AddDataPointOutFlow(DataPoint dataPoint);

    public void AddDataPointPortfolio(DataPoint dataPoint);

    public void AddHistoricalDataToBuffer(HistoricalDataByIdRev historicalData);

    public Task ApplyModification(string portfolioSignature);

    public void ClearHistoricalDataBuffer();

    Task<List<DataPoint>> GetChartDataForAsset(string assetApiId, string currency);

    List<HistoricalDataByIdRev> GetHistoricalDataBuffer();

    int GetHistoricalDataBufferDatesCount();

    DateOnly GetHistoricalDataBufferLatestDate();

    public ObservableCollection<DateTimePoint> GetInFlowValues();

    DateOnly GetLatestDataPointDate();

    DataPoint GetLatestDataPointInFlow();

    DataPoint GetLatestDataPointOutFlow();

    public DateOnly GetModifyFromDate();

    public ObservableCollection<DateTimePoint> GetOutFlowValues();

    public ObservableCollection<DateTimePoint> GetPortfolioValues();

    string GetSignature();

    bool HasDataPoints();

    bool HasHistoricalDataBuffer();

    public bool IsModificationRequested();

    public Task LoadGraphFromJson(string portfolioSignature);

    public Task RegisterModification(Transaction transactionA, Transaction? transactionB = null);

    public Task SaveGraphToJson(string portfolioSignature);

    #endregion Public Methods
}

public partial class GraphService : ObservableObject, IGraphService
{
    #region Private Fields

    private readonly IAppState _appState;

    private readonly IExchangeRateService _exchangeRateService;

    #endregion Private Fields

    #region Public Properties

    [ObservableProperty] public partial bool IsLoadingFromJson { get; set; }

    #endregion Public Properties

    #region Private Properties

    private static ILogger Logger { get; set; } = Log.Logger.ForContext(Constants.SourceContextPropertyName, typeof(GraphService).Name.PadRight(22));
    private string? Currency => _appState.Currency;
    private List<HistoricalDataByIdRev> HistoricalDataByIdsBufferList { get; set; } = [];
    private Graph PortfolioGraph { get; set; } = new();

    #endregion Private Properties

    #region Public Constructors

    public GraphService(IExchangeRateService exchangeRateService, IAppState appState)
    {
        _appState = appState;
        _appState.CurrencyChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(Currency));
        };
        _exchangeRateService = exchangeRateService;
    }

    #endregion Public Constructors

    #region Public Methods

    public void AddDataPointInFlow(DataPoint dataPoint)
    {
        if (dataPoint != null)
        {
            PortfolioGraph.DataPointsInFlow.Add(dataPoint);
        }
    }

    public void AddDataPointOutFlow(DataPoint dataPoint)
    {
        if (dataPoint != null)
        {
            PortfolioGraph.DataPointsOutFlow.Add(dataPoint);
        }
    }

    public void AddDataPointPortfolio(DataPoint dataPoint)
    {
        if (dataPoint != null)
        {
            PortfolioGraph.DataPointsPortfolio.Add(dataPoint);
        }
    }

    public void AddHistoricalDataToBuffer(HistoricalDataByIdRev historicalData)
    {
        if (historicalData?.DataPoints?.Count > 0)
        {
            HistoricalDataByIdsBufferList.Add(historicalData);
        }
    }

    public async Task ApplyModification(string portfolioSignature)
    {
        try
        {
            PortfolioGraph.GraphStatus = GraphStatus.Modifying;
            var modDate = PortfolioGraph.ModifyFromDate;

            RemoveDataPointsFromDate(PortfolioGraph.DataPointsPortfolio, modDate);
            RemoveDataPointsFromDate(PortfolioGraph.DataPointsInFlow, modDate);
            RemoveDataPointsFromDate(PortfolioGraph.DataPointsOutFlow, modDate);

            await SaveGraphToJson(portfolioSignature);

            PortfolioGraph.ModifyFromDate = DateOnly.MinValue;
            PortfolioGraph.IsModificationRequested = false;
            PortfolioGraph.GraphStatus = GraphStatus.Idle;
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Failed to apply modification");
        }
    }

    public void ClearHistoricalDataBuffer()
    {
        HistoricalDataByIdsBufferList = [];
    }

    public async Task<List<DataPoint>> GetChartDataForAsset(string assetApiId, string currency)
    {
        MarketChartById assetChart = new();
        await assetChart.LoadMarketChartJson(assetApiId);

        if (assetChart.Prices.Length > 0)
        {
            var assetChartData = assetChart.GetPriceList();
            if (currency.Equals("EUR", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var dataPoint in assetChartData)
                {
                    if (_exchangeRateService.TryGetDailyRate(dataPoint.Date, out var rate))
                    {
                        dataPoint.ValueEur = dataPoint.ValueUsd / rate;
                    }
                    else
                    {
                        dataPoint.ValueEur = dataPoint.ValueUsd; // fallback to USD if no exchange rate is available
                    }
                }
            }

            return assetChartData;
        }
        else
        {
            return [];
        }
    }

    public List<HistoricalDataByIdRev> GetHistoricalDataBuffer()
    {
        return HistoricalDataByIdsBufferList;
    }

    public int GetHistoricalDataBufferDatesCount()
    {
        return HistoricalDataByIdsBufferList.FirstOrDefault()?.DataPoints.Count ?? 0;
    }

    public DateOnly GetHistoricalDataBufferLatestDate()
    {
        return HistoricalDataByIdsBufferList.FirstOrDefault()?.DataPoints.MaxBy(x => x.Date)?.Date ?? DateOnly.MinValue;
    }

    public DateOnly GetHistoricalDataBufferOldestDate()
    {
        return HistoricalDataByIdsBufferList.FirstOrDefault()?.DataPoints.MinBy(x => x.Date)?.Date ?? DateOnly.MinValue;
    }

    public ObservableCollection<DateTimePoint> GetInFlowValues()
    {
        var values = new ObservableCollection<DateTimePoint>();
        if (PortfolioGraph == null)
        {
            return values;
        }

        foreach (var dataPoint in PortfolioGraph.DataPointsInFlow)
        {
            var dateTimePoint = new DateTimePoint(dataPoint.Date.ToDateTime(TimeOnly.Parse("01:00 AM", CultureInfo.InvariantCulture)), dataPoint.GetValue(_appState.Currency));
            values.Add(dateTimePoint);
        }
        return values;
    }

    public DateOnly GetLatestDataPointDate()
    {
        return PortfolioGraph.DataPointsPortfolio.MaxBy(x => x.Date)?.Date ?? DateOnly.MinValue;
    }

    public DataPoint GetLatestDataPointInFlow()
    {
        return PortfolioGraph.DataPointsInFlow.MaxBy(x => x.Date);
    }

    public DataPoint GetLatestDataPointOutFlow()
    {
        return PortfolioGraph.DataPointsOutFlow.MaxBy(x => x.Date);
    }

    public DateOnly GetModifyFromDate()
    {
        return PortfolioGraph?.ModifyFromDate ?? DateOnly.MinValue;
    }

    public ObservableCollection<DateTimePoint> GetOutFlowValues()
    {
        var values = new ObservableCollection<DateTimePoint>();
        if (PortfolioGraph is null)
        {
            return values;
        }

        foreach (var dataPoint in PortfolioGraph.DataPointsOutFlow)
        {
            var dateTimePoint = new DateTimePoint(dataPoint.Date.ToDateTime(TimeOnly.Parse("01:00 AM", CultureInfo.InvariantCulture)), dataPoint.GetValue(_appState.Currency));
            values.Add(dateTimePoint);
        }
        return values;
    }

    public ObservableCollection<DateTimePoint> GetPortfolioValues()
    {
        var values = new ObservableCollection<DateTimePoint>();

        if (PortfolioGraph == null)
        {
            return values;
        }

        foreach (var dataPoint in PortfolioGraph.DataPointsPortfolio)
        {
            var dateTimePoint = new DateTimePoint(dataPoint.Date.ToDateTime(TimeOnly.Parse("01:00 AM", CultureInfo.InvariantCulture)), dataPoint.GetValue(_appState.Currency));
            values.Add(dateTimePoint);
        }
        return values;
    }

    public string GetSignature()
    {
        return PortfolioGraph != null ? PortfolioGraph.Signature : string.Empty;
    }

    public bool HasDataPoints()
    {
        return PortfolioGraph?.DataPointsPortfolio.Count > 0;
    }

    public bool HasHistoricalDataBuffer()
    {
        return HistoricalDataByIdsBufferList.Count > 0;
    }

    public bool IsModificationRequested()
    {
        return PortfolioGraph?.IsModificationRequested ?? false;
    }

    public async Task LoadGraphFromJson(string portfolioSignature)
    {
        try
        {
            PortfolioGraph = new();
            IsLoadingFromJson = true;
            var graphPath = Path.Combine(AppConstants.PortfoliosPath, portfolioSignature);

            Directory.CreateDirectory(graphPath); // if not exists
            await LoadGraphDataAsync(Path.Combine(graphPath, "graph.json"), async stream =>
            {
                PortfolioGraph = await JsonSerializer.DeserializeAsync<Graph>(stream);
                Logger.Information("Graph data de-serialized successfully ({0} data points)", PortfolioGraph?.DataPointsPortfolio.Count);
            });

            HistoricalDataByIdsBufferList = [];

            if (PortfolioGraph == null)
            {
                PortfolioGraph = new();
            }
            else
            {
                await CleanUpGraph(portfolioSignature);
            }
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Failed to de-serialize Graph data");
            var restoreResult = await RestoreAndLoadBackupGraph(portfolioSignature);
            restoreResult.IfFail(ex => PortfolioGraph = new());
        }
        finally
        {
            IsLoadingFromJson = false;
        }
    }

    public async Task RegisterModification(Transaction transactionA, Transaction? transactionB = null)
    {
        try
        {
            DateOnly modDate = PortfolioGraph.ModifyFromDate;

            while (PortfolioGraph.GraphStatus == GraphStatus.Modifying)
            {
                await Task.Delay(1000);
            }

            var dateA = DateOnly.FromDateTime(transactionA.TimeStamp);
            var dateB = transactionB is not null
                ? DateOnly.FromDateTime(transactionB.TimeStamp)
                : DateOnly.FromDateTime(DateTime.Now);

            var earliestDate = dateB.CompareTo(dateA) <= 0 ? dateB : dateA;

            if (earliestDate.CompareTo(modDate) <= 0)
            {
                modDate = earliestDate;
            }

            PortfolioGraph.ModifyFromDate = modDate;
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Failed to register modification");
        }
    }

    public async Task SaveGraphToJson(string portfolioSignature)
    {
        try
        {
            var fileName = Path.Combine(AppConstants.PortfoliosPath, portfolioSignature, "graph.json");
            var backupFileName = fileName + ".bak";

            if (File.Exists(fileName))
            {
                File.Copy(fileName, backupFileName, true);
            }

            await using FileStream createStream = File.Create(fileName);
            await JsonSerializer.SerializeAsync(createStream, PortfolioGraph);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Failed to serialize Graph data");
        }
    }

    #endregion Public Methods

    #region Private Methods

    private static async Task LoadGraphDataAsync(string fileName, Func<FileStream, Task> processStream)
    {
        if (File.Exists(fileName))
        {
            try
            {
                using FileStream openStream = File.OpenRead(fileName);
                await processStream(openStream);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Failed to de-serialize data from {0}", fileName);
            }
        }
    }

    private static void RemoveDataPointsFromDate(List<DataPoint> dataPoints, DateOnly date)
    {
        dataPoints.RemoveAll(x => x.Date >= date);
    }

    private static List<DataPoint> RemoveDuplicates(List<DataPoint> dataPoints)
    {
        return [.. dataPoints
            .GroupBy(x => new { x.Date, x.ValueUsd })
            .Select(g => g.First())];
    }

    private async Task CleanUpGraph(string portfolioSignature)
    {
        // Remove duplicate entries
        PortfolioGraph.DataPointsInFlow = RemoveDuplicates(PortfolioGraph.DataPointsInFlow);
        PortfolioGraph.DataPointsOutFlow = RemoveDuplicates(PortfolioGraph.DataPointsOutFlow);
        PortfolioGraph.DataPointsPortfolio = RemoveDuplicates(PortfolioGraph.DataPointsPortfolio);

        // Remove leading zeros
        var firstValuePoint = PortfolioGraph.DataPointsPortfolio.FirstOrDefault(x => x.ValueUsd > 0);

        if (firstValuePoint != null)
        {
            var date = firstValuePoint.Date;
            var sumInFlow = PortfolioGraph.DataPointsInFlow.Where(x => x.Date < date).Sum(x => x.ValueUsd);
            var sumOutFlow = PortfolioGraph.DataPointsOutFlow.Where(x => x.Date < date).Sum(x => x.ValueUsd);

            PortfolioGraph.DataPointsPortfolio = RemoveLeadingZeros(PortfolioGraph.DataPointsPortfolio, date, sumInFlow - sumOutFlow);
            PortfolioGraph.DataPointsInFlow = RemoveLeadingZeros(PortfolioGraph.DataPointsInFlow, date, sumInFlow);
            PortfolioGraph.DataPointsOutFlow = RemoveLeadingZeros(PortfolioGraph.DataPointsOutFlow, date, sumOutFlow);

            await SaveGraphToJson(portfolioSignature);
        }
    }

    private List<DataPoint> RemoveLeadingZeros(List<DataPoint> dataPoints, DateOnly date, double initialValue)
    {
        var filteredDataPoints = dataPoints.Where(x => x.Date >= date).ToList();
        filteredDataPoints.Add(new DataPoint { Date = date.AddDays(-1), ValueUsd = initialValue, ValueEur = initialValue / (_exchangeRateService.TryGetDailyRate(date, out var rate) ? rate : 1) });
        return [.. filteredDataPoints.OrderBy(x => x.Date)];
    }

    private async Task<Result<bool>> RestoreAndLoadBackupGraph(string portfolioSignature)
    {
        var graphPath = Path.Combine(AppConstants.PortfoliosPath, portfolioSignature);
        var backupFileName = Path.Combine(graphPath, "graph.json.bak");
        if (File.Exists(backupFileName))
        {
            try
            {
                File.Copy(backupFileName, Path.Combine(graphPath, "graph.json"), true);
                Logger.Information("Restored backup graph.json file");
                await LoadGraphDataAsync(Path.Combine(graphPath, "graph.json"), async stream =>
                {
                    PortfolioGraph = await JsonSerializer.DeserializeAsync<Graph>(stream);
                    Logger.Information("Graph data de-serialized successfully ({0} data points)", PortfolioGraph?.DataPointsPortfolio.Count);
                });
            }
            catch (Exception)
            {
                Logger.Error("Restoring and de-serializing backup graph failed");
                return new Result<bool>(false);
            }
            return new Result<bool>(true);
        }
        Logger.Error("No backup graph available");
        return new Result<bool>(false);
    }

    #endregion Private Methods
}