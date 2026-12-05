using CryptoPortfolioTracker.Infrastructure.Response.Coins;
using System.Collections.ObjectModel;
using System.Text.Json;
using Windows.Storage.Pickers;
using WinRT.CryptoPortfolioTrackerGenericHelpers;
using WinRT.Interop;

namespace CryptoPortfolioTracker.Dialogs;

public sealed partial class MarketChartMergeDialog : BaseDialog, IDialog<bool>
{
    private readonly ObservableCollection<ChartFileItem> _items = [];

    private string? _source1Path;
    private string? _source2Path;
    private string? _destinationPath;



    public bool Result { get; private set; }

    public MarketChartMergeDialog()
    {
        InitializeComponent();
        ChartsList.ItemsSource = _items;
    }

    private async void BrowseSource1_Click(object sender, RoutedEventArgs e)
    {
        await BrowseFolderAsync(path => { _source1Path = path; Source1Text.Text = path; });
    }

    private async void BrowseSource2_Click(object sender, RoutedEventArgs e)
    {
        await BrowseFolderAsync(path => { _source2Path = path; Source2Text.Text = path; });
    }

    private async void BrowseDestination_Click(object sender, RoutedEventArgs e)
    {
        await BrowseFolderAsync(path => { _destinationPath = path; DestinationText.Text = path; });
    }

    private async Task BrowseFolderAsync(Action<string> setPath)
    {
        try
        {
            var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.Desktop };
            picker.FileTypeFilter.Add("*");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.Window));

            var folder = await picker.PickSingleFolderAsync();
            if (folder is null) return;

            setPath(folder.Path);
            RefreshFiles();
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Folder selection failed: {ex.Message}";
        }
    }

    private void RefreshFiles()
    {
        var itemsByName = new Dictionary<string, ChartFileItem>(StringComparer.OrdinalIgnoreCase);

        AddFiles(_source1Path, isSource1: true);
        AddFiles(_source2Path, isSource1: false);
       

        _items.Clear();
        foreach (var item in itemsByName.Values.OrderBy(x => x.FileName))
            _items.Add(item);

        StatusText.Text = $"{_items.Count} chart file(s) found. Merge requires a matching file in both source folders.";

        void AddFiles(string? folder, bool isSource1)
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return;

            foreach (var path in Directory.EnumerateFiles(folder, "MarketChart_*.json", SearchOption.TopDirectoryOnly))
            {
                var fileName = Path.GetFileName(path);
                if (!itemsByName.TryGetValue(fileName, out var item))
                {
                    ChartFileItem chartItem = new ChartFileItem(fileName);
                    itemsByName.Add(fileName, chartItem);
                }

                if (isSource1)
                    item.Source1Path = path;
                else
                    item.Source2Path = path;
            }
        }
    }

    private async void Merge_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as MenuFlyoutItem)?.Tag is not ChartFileItem item ||
            item.Source1Path is null || item.Source2Path is null)
            return;

        try
        {
            if (string.IsNullOrWhiteSpace(_destinationPath) || !Directory.Exists(_destinationPath))
                throw new InvalidOperationException("Select an existing destination folder first.");

            if (SameFolder(_destinationPath, _source1Path!) || SameFolder(_destinationPath, _source2Path!))
                throw new InvalidOperationException("The destination must be different from both source folders.");

            var chart1 = await LoadChartAsync(item.Source1Path);
            var chart2 = await LoadChartAsync(item.Source2Path);
            var mergedPrices = new SortedDictionary<decimal, decimal>();

            AddPrices(chart1.Prices, mergedPrices);
            AddPrices(chart2.Prices, mergedPrices);

            if (mergedPrices.Count == 0)
                throw new InvalidDataException("Neither source file contains datapoints.");

            var mergedChart = new MarketChartById
            {
                Prices = mergedPrices.Select(point => new decimal?[] { point.Key, point.Value }).ToArray()
            };

            var outputPath = Path.Combine(_destinationPath, item.FileName);
            await using var output = new FileStream(outputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await JsonSerializer.SerializeAsync(output, mergedChart.Prices);

            Result = true;
            StatusText.Text = $"Merge complete: {item.FileName}\n" +
                $"Chart 1: {GetDateRange(chart1.Prices)}\n" +
                $"Chart 2: {GetDateRange(chart2.Prices)}\n" +
                $"Merged chart: {GetDateRange(mergedChart.Prices)}\n" +
                $"Datapoints: {chart1.Prices.Length} + {chart2.Prices.Length} sources; {mergedPrices.Count} unique timestamps.";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Merge failed: {ex.Message}";
        }
    }

    private async void Analyze_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as MenuFlyoutItem)?.Tag is not ChartFileItem item)
            return;

        try
        {
            MarketChartById? chart1 = item.Source1Path is null ? null : await LoadChartAsync(item.Source1Path);
            MarketChartById? chart2 = item.Source2Path is null ? null : await LoadChartAsync(item.Source2Path);

            var combinedPrices = new SortedDictionary<decimal, decimal>();
            if (chart1 is not null) AddPrices(chart1.Prices, combinedPrices);
            if (chart2 is not null) AddPrices(chart2.Prices, combinedPrices);

            StatusText.Text = $"Analysis: {item.FileName}\n" +
                $"Chart 1: {(chart1 is null ? "Not available" : GetDateRange(chart1.Prices))}\n" +
                $"Chart 2: {(chart2 is null ? "Not available" : GetDateRange(chart2.Prices))}\n" +
                $"Combined range: {GetDateRange(combinedPrices.Select(point => new decimal?[] { point.Key, point.Value }).ToArray())}";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Analysis failed: {ex.Message}";
        }
    }


    private static string GetDateRange(decimal?[][] prices)
    {
        var timestamps = prices
            .Where(point => point is { Length: 2 } && point[0].HasValue)
            .Select(point => point[0]!.Value)
            .ToArray();

        if (timestamps.Length == 0)
            return "No datapoints";

        var start = DateOnly.FromDateTime(DateTime.UnixEpoch.AddMilliseconds((double)timestamps.Min()));
        var end = DateOnly.FromDateTime(DateTime.UnixEpoch.AddMilliseconds((double)timestamps.Max()));

        return $"{start:yyyy-MM-dd} to {end:yyyy-MM-dd}";
    }

    private static async Task<MarketChartById> LoadChartAsync(string path)
    {
        await using var input = File.OpenRead(path);
        var prices = await JsonSerializer.DeserializeAsync<decimal?[][]>(input);

        if (prices is null)
            throw new InvalidDataException($"Could not read chart data from {Path.GetFileName(path)}.");

        return new MarketChartById { Prices = prices };
    }

    private static void AddPrices(decimal?[][] prices, SortedDictionary<decimal, decimal> merged)
    {
        foreach (var point in prices)
        {
            if (point is null || point.Length != 2 || !point[0].HasValue || !point[1].HasValue)
                throw new InvalidDataException("A chart contains a datapoint without both a timestamp and price.");

            merged[point[0].Value] = point[1].Value;
        }
    }

    private static bool SameFolder(string folder1, string folder2) => string.Equals(Path.GetFullPath(folder1), Path.GetFullPath(folder2), StringComparison.OrdinalIgnoreCase);


private async void CheckGaps_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as MenuFlyoutItem)?.Tag is not ChartFileItem item)
            return;

        try
        {
            MarketChartById? chart1 = item.Source1Path is null ? null : await LoadChartAsync(item.Source1Path);
            MarketChartById? chart2 = item.Source2Path is null ? null : await LoadChartAsync(item.Source2Path);

            StatusText.Text = $"Gap check: {item.FileName}\n" +
                $"Chart 1: {(chart1 is null ? "Not available" : GetMissingDateRanges(chart1.Prices))}\n" +
                $"Chart 2: {(chart2 is null ? "Not available" : GetMissingDateRanges(chart2.Prices))}";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Gap check failed: {ex.Message}";
        }
    }

    private static string GetMissingDateRanges(decimal?[][] prices)
    {
        var dates = prices.Select(point =>
        {
            if (point is not { Length: 2 } || !point[0].HasValue || !point[1].HasValue)
                throw new InvalidDataException("A datapoint is missing its timestamp or price.");

            return DateOnly.FromDateTime(DateTime.UnixEpoch.AddMilliseconds((double)point[0].Value));
        })
        .Distinct()
        .OrderBy(date => date)
        .ToArray();

        if (dates.Length == 0)
            return "No datapoints.";

        var gaps = new List<string>();
        var totalMissingDays = 0;

        for (var i = 1; i < dates.Length; i++)
        {
            var missingDays = dates[i].DayNumber - dates[i - 1].DayNumber - 1;
            if (missingDays <= 0)
                continue;

            totalMissingDays += missingDays;
            gaps.Add($"{dates[i - 1].AddDays(1):yyyy-MM-dd} to {dates[i].AddDays(-1):yyyy-MM-dd} ({missingDays} day(s))");
        }

        return gaps.Count == 0
            ? $"No gaps between {dates[0]:yyyy-MM-dd} and {dates[^1]:yyyy-MM-dd}."
            : $"{totalMissingDays} missing day(s): {string.Join("; ", gaps)}";
    }

}

public sealed partial class ChartFileItem(string fileName) : ObservableObject
{
    public string FileName { get; } = fileName;
    public string? Source1Path { get; set; }
    public string? Source2Path { get; set; }
    public bool HasBothSources => Source1Path is not null && Source2Path is not null;
    public string AvailableIn
    {
        get
        {
            string availableSource = Source1Path is not null ? "Source 1" : "Source 2";
            return HasBothSources ? "Source 1 + Source 2" : availableSource;
        }
    }
    public bool HasAnySource => Source1Path is not null || Source2Path is not null;
}