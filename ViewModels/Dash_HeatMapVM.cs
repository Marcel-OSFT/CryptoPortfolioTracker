using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;
using System.Collections.ObjectModel;

namespace CryptoPortfolioTracker.ViewModels;

public partial class DashboardViewModel : BaseViewModel
{
    #region Private Fields

    private const double BreakEvenMinimum = -1050;
    private double bubbleSizeMax = 100;
    private double bubbleSizeMin = 1;
    private ObservableCollection<HeatMapPoint> HeatMapPoints = [];

    #endregion Private Fields

    #region Public Properties

    public BubbleMap BreakEvenBubbleMap { get; } = new(
        3,
        BubbleMapType.BreakEven,
        "Break-Even Bubbles",
        "HeatMapView_BreakEven_YAxisTitle",
        -1100,
        100,
        SKColors.DarkOliveGreen);

    [ObservableProperty] public partial string BreakEvenRbContent { get; set; } = string.Empty;
    [ObservableProperty] public partial bool HasTargets { get; set; } = false;
    [ObservableProperty] public partial string HeatMapTitle { get; set; } = string.Empty;

    public BubbleMap MaBubbleMap { get; } = new(
        2,
        BubbleMapType.Ma,
        "MA Bubbles",
        "HeatMapView_Ema_YAxisTitle",
        -50,
        10,
        SKColors.DarkRed);

    [ObservableProperty] public partial string MaRbContent { get; set; } = string.Empty;

    public BubbleMap RsiBubbleMap { get; } = new(
        1,
        BubbleMapType.Rsi,
        "RSI Bubbles",
        "HeatMapView_Rsi_YAxisTitle",
        0,
        100,
        SKColors.DarkOliveGreen);

    [ObservableProperty] public partial string RsiRbContent { get; set; } = string.Empty;
    [ObservableProperty] public partial RectangularSection[] SectionsHeatMap { get; set; } = [];
    [ObservableProperty] public partial int SelectedHeatMapIndex { get; set; } = -1;
    [ObservableProperty] public partial ObservableCollection<ISeries> SeriesHeatMap { get; set; } = [];

    public BubbleMap TargetBubbleMap { get; } = new(
        0,
        BubbleMapType.Target,
        "Target Bubbles",
        "HeatMapView_Target_YAxisTitle",
        -100,
        10,
        SKColors.DarkOliveGreen);

    [ObservableProperty]
    public partial Axis[] XAxesHeatMap { get; set; } =
    [
        new Axis
        {
            Labeler = value => string.Empty,
        }
    ];

    [ObservableProperty] public partial Axis[] YAxesHeatMap { get; set; } = [];

    #endregion Public Properties

    #region Private Properties

    private BubbleMap ActiveBubbleMap =>
        SelectedHeatMapIndex switch
        {
            0 => TargetBubbleMap,
            1 => RsiBubbleMap,
            2 => MaBubbleMap,
            3 => BreakEvenBubbleMap,
            _ => TargetBubbleMap
        };

    #endregion Private Properties

    #region Public Methods

    public void ChangeBubbleSize(SizeChangedEventArgs e)
    {
        if (YAxesHeatMap.Length == 0) return;

        var bubbleScale = Math.Round(Math.Min(Math.Max(e.NewSize.Width / 317, 1), 6), 1);
        var labelSize = Math.Round(Math.Min(Math.Max(e.NewSize.Width / 70, 10), 12), 1);

        YAxesHeatMap[0].TextSize = labelSize;
        YAxesHeatMap[0].NameTextSize = labelSize;

        if (SeriesHeatMap != null)
        {
            foreach (var series in SeriesHeatMap)
            {
                if (series is ScatterSeries<HeatMapPoint> Series)
                {
                    Series.DataLabelsSize = labelSize;
                    Series.GeometrySize = bubbleSizeMax * bubbleScale;
                    Series.MinGeometrySize = bubbleSizeMin * bubbleScale;
                }
            }
        }
    }

    public async Task ChangeHeatMapType(int index)
    {
        AppSettings.HeatMapIndex = index;
        SelectedHeatMapIndex = index;

        var bubbleMap = ActiveBubbleMap;

        HeatMapTitle = bubbleMap.Title;
        SectionsHeatMap = bubbleMap.Sections;
        YAxesHeatMap = bubbleMap.YAxes;

        await SetSeriesHeatMap();
    }

    /// <summary>
    /// This method is called by the HeatMapControl_Loaded event.
    /// </summary>
    public async Task HeatMapControlLoaded()
    {
        bubbleSizeMax = 100;
        bubbleSizeMin = 10;
        SetCustomSeparatorsAll();
        RsiRbContent = $"1D RSI({AppSettings.RsiPeriod})";
        MaRbContent = $"1D {AppSettings.MaType}({AppSettings.MaPeriod})";
        BreakEvenRbContent = $"Break-even";
        SelectedHeatMapIndex = AppSettings.HeatMapIndex;

        await SetSeriesHeatMap();
    }

    #endregion Public Methods

    #region Private Methods

    async partial void OnSelectedHeatMapIndexChanged(int oldValue, int newValue)
    {
        if (newValue == -1) return;
        await ChangeHeatMapType(newValue);
    }

    private async Task RefreshHeatMapPoints()
    {
        BubbleMap bubbleMap = ActiveBubbleMap;

        SetMinMaxY(bubbleMap, out _);

        HeatMapPoints = [with(await _priceLevelService.GetHeatMapPoints(bubbleMap))];

        SeriesHeatMap[0].Values = HeatMapPoints;
    }

    private void SetCustomSeparatorsAll()
    {
        var withinRangePerc = AppSettings.WithinRangePerc;

        TargetBubbleMap.Configure(withinRangePerc);
        BreakEvenBubbleMap.Configure(withinRangePerc);
        RsiBubbleMap.Configure(withinRangePerc);
        MaBubbleMap.Configure(withinRangePerc);
    }

    // private void SetMinMaxY(BubbleMap bubbleMap)
    private void SetMinMaxY(BubbleMap bubbleMap, out ObservableCollection<HeatMapPoint> dummyPoints)
    {
        // Introduce dummy points for a second invisible series.
        // This forces bubble geometry interpolation between weight 1 and 100.
        double dummyY = bubbleMap.Type == BubbleMapType.BreakEven
            ? BreakEvenMinimum
            : -150;

        HeatMapPoint dummyMax = new()
        {
            X = 0,
            Y = dummyY,
            Weight = 100
        };

        HeatMapPoint dummyMin = new()
        {
            X = 0,
            Y = dummyY,
            Weight = 0.01
        };

        dummyPoints =
        [
            dummyMin,
        dummyMax
        ];

        if (HeatMapPoints is null || HeatMapPoints.Count == 0)
        {
            return;
        }

        Axis axis = bubbleMap.YAxes[0];

        if (bubbleMap.Type == BubbleMapType.Target)
        {
            HeatMapPoint? maxYValuePoint = HeatMapPoints
                .OrderByDescending(point => point.Y)
                .FirstOrDefault();

            double maxLimit = (double)(maxYValuePoint is not null && maxYValuePoint.Y > 10
                ? maxYValuePoint.Y + 10
                : 10);

            axis.MaxLimit = (Math.Floor(maxLimit / 10) + 1) * 10;

            double[] separators = [.. bubbleMap.Separators];
            separators[^1] = axis.MaxLimit.Value;
            axis.CustomSeparators = separators;
        }
        else if (bubbleMap.Type == BubbleMapType.Ma)
        {
            HeatMapPoint? maxYValuePoint = HeatMapPoints
                .OrderByDescending(point => point.Y)
                .FirstOrDefault();

            double maxLimit = (double)(maxYValuePoint is not null && maxYValuePoint.Y > 10
                ? maxYValuePoint.Y + 10
                : 10);

            axis.MaxLimit = (Math.Floor(maxLimit / 10) + 1) * 10;

            double[] separators = [.. bubbleMap.Separators];
            separators[^1] = axis.MaxLimit.Value;

            HeatMapPoint? minYValuePoint = HeatMapPoints
                .OrderBy(point => point.Y)
                .FirstOrDefault();

            double minLimit = (double)(minYValuePoint is not null && minYValuePoint.Y < -10
                ? minYValuePoint.Y - 10
                : -10);

            axis.MinLimit = Math.Floor(minLimit / 10) * 10;
            separators[0] = axis.MinLimit.Value;

            axis.CustomSeparators = separators;
        }
    }

    private async Task SetSeriesHeatMap()
    {
        BubbleMap bubbleMap = ActiveBubbleMap;

        SolidColorPaint labelColor = AppSettings.AppTheme == ElementTheme.Dark ? new SolidColorPaint(SKColors.White) : new SolidColorPaint(SKColors.Black);

        HeatMapPoints = [with(await _priceLevelService.GetHeatMapPoints(bubbleMap))];

        SetMinMaxY(bubbleMap, out ObservableCollection<HeatMapPoint> dummyPoints);

        HasTargets = HeatMapPoints.Count > 0;

        SeriesHeatMap =
        [
           new ScatterSeries<HeatMapPoint>
            {
                Values = HeatMapPoints,
                StackGroup = 1,
                DataLabelsSize = 10,
                DataLabelsPaint = labelColor,
                DataLabelsPosition = LiveChartsCore.Measure.DataLabelsPosition.Top,
                DataLabelsPadding = new LiveChartsCore.Drawing.Padding(2),
                DataLabelsFormatter = (point) => $"{point.Model!.Label}",
                GeometrySize = bubbleSizeMax,
                MinGeometrySize = bubbleSizeMin,
                Stroke = new SolidColorPaint(SKColors.Goldenrod) { StrokeThickness = 2 },
                Fill = null,
            },
           new ScatterSeries<HeatMapPoint>
            {
                Values = dummyPoints,
                StackGroup = 1,
                GeometrySize = bubbleSizeMax,
                MinGeometrySize = bubbleSizeMin,
                Stroke = null,
                Fill = null,
            },

        ];

        var serie = SeriesHeatMap[0] as ScatterSeries<HeatMapPoint>;

        serie?.YToolTipLabelFormatter = point => bubbleMap.FormatTooltip(point.Model!);

        return;
    }

    #endregion Private Methods
}