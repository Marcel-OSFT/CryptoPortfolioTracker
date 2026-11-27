using CommunityToolkit.Mvvm.ComponentModel;
using CryptoPortfolioTracker.Controls;
using CryptoPortfolioTracker.Enums;
using CryptoPortfolioTracker.Infrastructure;
using CryptoPortfolioTracker.Models;
using CryptoPortfolioTracker.Views;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.Drawing;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using Microsoft.UI.Xaml;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection.Emit;
using System.Threading.Tasks;
using WinUI3Localizer;

namespace CryptoPortfolioTracker.ViewModels;

public partial class DashboardViewModel : BaseViewModel
{
    [ObservableProperty] double totalValue;
    [ObservableProperty] double dayPerc;
    [ObservableProperty] double weekPerc;
    [ObservableProperty] double monthPerc;
    [ObservableProperty] double yearPerc;
    [ObservableProperty] double yearToDatePerc;
    [ObservableProperty] double costBase;
    [ObservableProperty] double costBasePerc;
    [ObservableProperty] double netCapitalFlow;


    [ObservableProperty] public ObservableCollection<ISeries> seriesCapFlow = new();
    [ObservableProperty] Axis[] xAxesCapitalFlow = Array.Empty<Axis>();
    [ObservableProperty] public double legendTextSizeCapitalFlow = 12;
    [ObservableProperty] public double fontSizeValueGains = 12;



    [ObservableProperty]
    Axis[] yAxesCapitalFlow = new Axis[]
        {
            new Axis
            {
                MinLimit = 0,
                NamePadding = new LiveChartsCore.Drawing.Padding(0, 0),
                NameTextSize = 0,
                TextSize = 12,
                NamePaint = new SolidColorPaint
                {
                    Color = SKColors.White,
                    FontFamily = "Times New Roman",
                    SKFontStyle = new SKFontStyle(SKFontStyleWeight.Normal, SKFontStyleWidth.Normal, SKFontStyleSlant.Italic)
                },
                LabelsPaint = new SolidColorPaint
                {
                    Color = SKColors.DarkGoldenrod,
                    FontFamily = "Times New Roman",
                    SKFontStyle = new SKFontStyle(SKFontStyleWeight.Normal, SKFontStyleWidth.Normal, SKFontStyleSlant.Italic)
                },
                
                SeparatorsPaint = new SolidColorPaint(SKColors.Gray.WithAlpha(128)) { StrokeThickness = 1 }

                //Labeler = labelerYAxis,
            }
        };


    public SolidColorPaint LegendTextPaintCapitalFlow { get; set; } =
        new SolidColorPaint
        {
            Color = SKColors.DarkGoldenrod,
            SKTypeface = SKTypeface.FromFamilyName("Times New Roman")
        };

    public void SetLabelerYAxisCapitalFlow(Func<double, string> labeler)
    {
        if (YAxesCapitalFlow?.FirstOrDefault() is Axis yAxis)
        {
            yAxis.Labeler = labeler;
        }
    }


    /// <summary>   
    /// This method is called by the ValueGainsControl_Loaded event.  
    /// </summary>
    public async Task ValueGainsControlLoaded()
    {
        GetValueGains();
        await GetYearlyCapitalFlowData();
    }


    private async Task ForceUiUpdateAsync()
    {
        OnPropertyChanged(nameof(TotalValue));
        OnPropertyChanged(nameof(CostBase));
        OnPropertyChanged(nameof(DayPerc));
        OnPropertyChanged(nameof(WeekPerc));
        OnPropertyChanged(nameof(MonthPerc));
        OnPropertyChanged(nameof(YearPerc));
        OnPropertyChanged(nameof(YearToDatePerc));
        OnPropertyChanged(nameof(CostBasePerc));
        NetCapitalFlow = _capitalFlowService.GetNetFlowForCurrency();
        await GetYearlyCapitalFlowData();
    }

    public void GetValueGains()
    {
        try
        {
            TotalValue = _dashboardService.GetPortfolioValue();

            CostBase = _dashboardService.GetCostBase();

            var dataPoints = _graphService.GetPortfolioValues();

            var currentDate = new DateTimePoint(DateTime.UtcNow,0);
            var previousDay = new DateTimePoint(currentDate.DateTime.AddDays(-1), 0);
            var previousWeek = new DateTimePoint(currentDate.DateTime.AddDays(-7), 0);
            var previousMonth = new DateTimePoint(currentDate.DateTime.AddDays(-30), 0);
            var previousYear = new DateTimePoint(currentDate.DateTime.AddYears(-1), 0);
            var yearToDate = new DateTimePoint(new DateTime(currentDate.DateTime.Year, 1, 1), 0);

            //var dayDataPoint = dataPoints.FirstOrDefault(dp => dp.DateTime.Date == previousDay.DateTime.Date);
            var dayDataPoint = dataPoints.LastOrDefault(); //take last available dataPoint
            var weekDataPoint = dataPoints.FirstOrDefault(dp => dp.DateTime.Date == previousWeek.DateTime.Date);
            var monthDataPoint = dataPoints.FirstOrDefault(dp => dp.DateTime.Date == previousMonth.DateTime.Date);
            var yearDataPoint = dataPoints.FirstOrDefault(dp => dp.DateTime.Date == previousYear.DateTime.Date);
            var yearToDateDataPoint = dataPoints.FirstOrDefault(dp => dp.DateTime.Date == yearToDate.DateTime.Date);

            DayPerc = dayDataPoint != null && dayDataPoint.Value.HasValue ? 100 * (TotalValue - dayDataPoint.Value.Value) / dayDataPoint.Value.Value : double.NegativeInfinity;
            WeekPerc = weekDataPoint != null && weekDataPoint.Value.HasValue ? 100 * (TotalValue - weekDataPoint.Value.Value) / weekDataPoint.Value.Value : double.NegativeInfinity;
            MonthPerc = monthDataPoint != null && monthDataPoint.Value.HasValue ? 100 * (TotalValue - monthDataPoint.Value.Value) / monthDataPoint.Value.Value : double.NegativeInfinity;
            YearPerc = yearDataPoint != null && yearDataPoint.Value.HasValue ? 100 * (TotalValue - yearDataPoint.Value.Value) / yearDataPoint.Value.Value : double.NegativeInfinity;
            YearToDatePerc = yearToDateDataPoint != null && yearToDateDataPoint.Value.HasValue ? 100 * (TotalValue - yearToDateDataPoint.Value.Value) / yearToDateDataPoint.Value.Value : double.NegativeInfinity;

            CostBasePerc = 100 * (TotalValue - CostBase) / CostBase;
            NetCapitalFlow = _capitalFlowService.GetNetFlowForCurrency();

            
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "An error occurred while calculating value gains.");
        }
    }

    public async Task GetYearlyCapitalFlowData()
    {
        
        ObservableCollection<YearlyFlow> deposits = new ObservableCollection<YearlyFlow>(_capitalFlowService.GetYearlyInFlowForCurrency());

        ObservableCollection<YearlyFlow> withdrawals = new ObservableCollection<YearlyFlow>(_capitalFlowService.GetYearlyOutFlowForCurrency());

        List<string> years = deposits
            .Select(point => point.Year.ToString())
            .Concat(withdrawals.Select(point => point.Year.ToString()))
            .Distinct()
            .OrderBy(year => year)
            .ToList();

        ObservableCollection<double> depositValues = new(
            years.Select(year =>
                deposits.FirstOrDefault(point => point.Year.ToString() == year)?.Value ?? 0));

        ObservableCollection<double> withdrawalValues = new(
            years.Select(year =>
                withdrawals.FirstOrDefault(point => point.Year.ToString() == year)?.Value ?? 0));

        XAxesCapitalFlow =
        [
            new Axis
        {
            Labels = years,
            LabelsPaint = new SolidColorPaint
            {
                Color = SKColors.DarkGoldenrod,
                FontFamily = "Times New Roman",
                SKFontStyle = new SKFontStyle(
                    SKFontStyleWeight.Normal,
                    SKFontStyleWidth.Normal,
                    SKFontStyleSlant.Italic)
            },
            TextSize = 12,
            Padding = new LiveChartsCore.Drawing.Padding(0, 0),
            LabelsRotation = 0
        }
        ];

        SeriesCapFlow =
        [
            new ColumnSeries<double>
        {
            MiniatureShapeSize = 2,
            Values = depositValues,
            Stroke = new SolidColorPaint(SKColors.Yellow)
            {
                StrokeThickness = 2
            },
            Fill = new SolidColorPaint(SKColors.Yellow.WithAlpha(220)),
            DataPadding = new LvcPoint(0.1f, 0.1f),
            Name = loc.GetLocalizedString("GraphicView_InFlowSeriesTitle")
        },

        new ColumnSeries<double>
        {
            MiniatureShapeSize = 2,
            Values = withdrawalValues,
            Stroke = new SolidColorPaint(SKColors.Green)
            {
                StrokeThickness = 2
            },
            Fill = new SolidColorPaint(SKColors.Green.WithAlpha(220)),
            DataPadding = new LvcPoint(0.1f, 0.1f),
            Name = loc.GetLocalizedString("GraphicView_OutFlowSeriesTitle")
        }
        ];
    }

    public void ChangeLabelSizeCapitalFlow(SizeChangedEventArgs e)
    {
        LegendTextSizeCapitalFlow = Math.Round(Math.Min(Math.Max(e.NewSize.Width / 19.75, 10), 14),1);
        FontSizeValueGains = Math.Round(Math.Min(Math.Max(e.NewSize.Width / 18.3, 12), 14),1);

        var miniatureSize = Math.Round(Math.Min(Math.Max(e.NewSize.Width / 40, 4), 8));
        var FontSizeAxis = Math.Round(Math.Min(Math.Max(e.NewSize.Width / 19.75, 10), 14),1);

        foreach (var series in SeriesCapFlow)
        {
            series.MiniatureShapeSize = miniatureSize;
        }

        if (YAxesCapitalFlow?.FirstOrDefault() is Axis yAxis)
        {
            yAxis.TextSize = FontSizeAxis;
        }
        if (XAxesCapitalFlow?.FirstOrDefault() is Axis xAxis)
        {
            xAxis.TextSize = FontSizeAxis;
        }
       

    }


    private void ReloadValueGains()
    {
        OnPropertyChanged("TotalValue");
        OnPropertyChanged("CostBase");
        OnPropertyChanged("NetCapitalFlow");

        if (YAxesCapitalFlow is null) return;
        foreach (var axis in YAxesCapitalFlow)
        {
            //axis.Labeler = labelerYAxis;
            axis.Labeler = labelerYAxis;    
        }
        OnPropertyChanged("YAxisCapitalFlow");
        
    }
    
    

}
