using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.Drawing;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using SkiaSharp;

namespace CryptoPortfolioTracker.Controls;

public sealed partial class AssetChartControl : UserControl
{
    public static readonly DependencyProperty CurrencyProperty = DependencyProperty.Register(nameof(Currency), typeof(string), typeof(AssetChartControl), new PropertyMetadata("usd", OnChartInputChanged));
    public static readonly DependencyProperty DataPointsProperty = DependencyProperty.Register(nameof(DataPoints), typeof(List<DataPoint>), typeof(AssetChartControl), new PropertyMetadata(null, OnChartInputChanged));

    public static readonly DependencyProperty InComingTransactionsDataPointsProperty =
    DependencyProperty.Register(nameof(InComingTransactionsDataPoints), typeof(List<TransactionDateTimePoint>), typeof(AssetChartControl), new PropertyMetadata(null, OnChartInputChanged));

    public static readonly DependencyProperty OutGoingTransactionsDataPointsProperty =
        DependencyProperty.Register(nameof(OutGoingTransactionsDataPoints), typeof(List<TransactionDateTimePoint>), typeof(AssetChartControl), new PropertyMetadata(null, OnChartInputChanged));

    private const double XAxisHoverHeight = 36;
    private const double YAxisHoverWidth = 70;
    private DateTimeAxis? dateAxis;
    private string selectedTimeRange = "All";
    private Axis? valueAxis;

    public string Currency
    {
        get => (string)GetValue(CurrencyProperty);
        set => SetValue(CurrencyProperty, value);
    }

    public List<DataPoint>? DataPoints
    {
        get => (List<DataPoint>?)GetValue(DataPointsProperty);
        set => SetValue(DataPointsProperty, value);
    }

    public List<TransactionDateTimePoint>? InComingTransactionsDataPoints
    {
        get => (List<TransactionDateTimePoint>?)GetValue(InComingTransactionsDataPointsProperty);
        set => SetValue(InComingTransactionsDataPointsProperty, value);
    }

    public List<TransactionDateTimePoint>? OutGoingTransactionsDataPoints
    {
        get => (List<TransactionDateTimePoint>?)GetValue(OutGoingTransactionsDataPointsProperty);
        set => SetValue(OutGoingTransactionsDataPointsProperty, value);
    }

    public AssetChartControl()
    {
        InitializeComponent();
        UpdateChart();
    }

    private static string FormatCurrencyAxisLabel(double value, string currency, CultureInfo culture)
    {
        string format = Math.Abs(value) switch
        {
            >= 100000d => "0",
            >= 10000d => "0.#",
            >= 10d => "0.##",
            >= 1d => "0.###",
            >= 0.1d => "0.####",
            >= 0.01d => "0.#####",
            >= 0.001d => "0.######",
            >= 0.0001d => "0.#######",
            _ => "0.########"
        };

        string symbol = currency.Equals("eur", StringComparison.OrdinalIgnoreCase) ? "€" : "$";
        string formattedValue = Math.Abs(value).ToString(format, culture);

        return value < 0 ? $"-{symbol}{formattedValue}" : $"{symbol}{formattedValue}";
    }

    private static void OnChartInputChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        ((AssetChartControl)sender).UpdateChart();
    }

    private void ApplyTimeRange(List<DataPoint> points)
    {
        if (dateAxis is null || valueAxis is null || points.Count == 0)
        {
            return;
        }

        DateOnly oldestDate = points.Min(point => point.Date);
        DateOnly latestDate = points.Max(point => point.Date);
        DateOnly rangeStart = selectedTimeRange switch
        {
            "1M" => latestDate.AddMonths(-1),
            "3M" => latestDate.AddMonths(-3),
            "6M" => latestDate.AddMonths(-6),
            "1Y" => latestDate.AddYears(-1),
            _ => oldestDate
        };

        if (rangeStart < oldestDate)
        {
            rangeStart = oldestDate;
        }

        if (selectedTimeRange == "All")
        {
            dateAxis.MinLimit = null;
            dateAxis.MaxLimit = null;
        }
        else
        {
            dateAxis.MinLimit = rangeStart.ToDateTime(TimeOnly.MinValue).Ticks;
            dateAxis.MaxLimit = latestDate.AddDays(1).ToDateTime(TimeOnly.MinValue).Ticks;
        }

        string currency = Currency.ToLowerInvariant();
        double maxValue = points
            .Where(point => point.Date >= rangeStart && point.Date <= latestDate)
            .Select(point => point.GetValue(currency))
            .DefaultIfEmpty(0)
            .Max();

        valueAxis.MinLimit = 0;
        valueAxis.MaxLimit = maxValue > 0 ? maxValue * 1.05 : 1;
    }

    private void Chart_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        Chart.ZoomMode = ZoomAndPanMode.Both;
    }

    private void Chart_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        var position = e.GetCurrentPoint(Chart).Position;

        if (position.X <= YAxisHoverWidth)
        {
            Chart.ZoomMode = ZoomAndPanMode.Y;
        }
        else if (position.Y >= Chart.ActualHeight - XAxisHoverHeight)
        {
            Chart.ZoomMode = ZoomAndPanMode.X;
        }
        else
        {
            Chart.ZoomMode = ZoomAndPanMode.Both;
        }
    }

    private void TimeRangeButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton button || button.Tag is not string range)
        {
            return;
        }

        selectedTimeRange = range;
        OneMonthButton.IsChecked = range == "1M";
        ThreeMonthButton.IsChecked = range == "3M";
        SixMonthButton.IsChecked = range == "6M";
        OneYearButton.IsChecked = range == "1Y";
        AllButton.IsChecked = range == "All";

        if (DataPoints is { Count: > 0 } points)
        {
            ApplyTimeRange(points);
        }
    }

    private void UpdateChart()
    {
        var points = DataPoints;

        if (points is null || points.Count == 0)
        {
            Chart.Series = [];
            EmptyMessage.Visibility = Visibility.Visible;
            return;
        }

        var culture = CultureInfo.CurrentCulture;
        var currency = Currency.ToLowerInvariant();
        var values = points
            .OrderBy(point => point.Date)
            .Select(point => new DateTimePoint(
                point.Date.ToDateTime(TimeOnly.MinValue),
                point.GetValue(currency)))
            .ToArray();

        Chart.Series = new ISeries[]
         {
            new LineSeries<DateTimePoint>
            {
                Values = values,
                Name = currency.ToUpperInvariant(),
                LineSmoothness = 0.2,
                GeometrySize = 0,
                DataPadding = new LvcPoint(0.1f, 0.1f),
                Stroke = new SolidColorPaint(SKColors.DarkGoldenrod) { StrokeThickness = 1 }
            },
            new ScatterSeries<TransactionDateTimePoint>
            {
                Values = InComingTransactionsDataPoints,
                Name = "Incoming",
                GeometrySize = 10,
                Fill = new SolidColorPaint(SKColors.LimeGreen),
                Stroke = new SolidColorPaint(SKColors.DarkGreen) { StrokeThickness = 1 },
                YToolTipLabelFormatter = point => point.Model?.ToolTipContent ?? string.Empty
            },
            new ScatterSeries<TransactionDateTimePoint>
            {
                Values = OutGoingTransactionsDataPoints,
                Name = "Outgoing",
                GeometrySize = 10,
                Fill = new SolidColorPaint(SKColors.IndianRed),
                Stroke = new SolidColorPaint(SKColors.DarkRed) { StrokeThickness = 1 },
                YToolTipLabelFormatter = point => point.Model?.ToolTipContent ?? string.Empty
            }
 };

        valueAxis = new Axis
        {
            MinLimit = 0,
            TextSize = 12,
            Labeler = value => FormatCurrencyAxisLabel(value, currency, culture),
            SeparatorsPaint = new SolidColorPaint(SKColors.Gray.WithAlpha(128))
            {
                StrokeThickness = 1
            }
        };

        Chart.YAxes = new Axis[] { valueAxis };

        dateAxis = new DateTimeAxis(TimeSpan.FromDays(1), date => date.ToString("d", culture))
        {
            TextSize = 12
        };

        Chart.XAxes = new Axis[] { dateAxis };
        ApplyTimeRange(points);

        EmptyMessage.Visibility = Visibility.Collapsed;
    }
}