using CommunityToolkit.Mvvm.ComponentModel;
using CryptoPortfolioTracker.Helpers;
using CryptoPortfolioTracker.Models;
using CryptoPortfolioTracker.Services;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.Drawing;
using LiveChartsCore.Kernel.Sketches;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Drawing;
using LiveChartsCore.SkiaSharpView.Painting;
using LiveChartsCore.SkiaSharpView.SKCharts;
using LiveChartsCore.SkiaSharpView.WinUI;
using Microsoft.UI.Xaml;
using SkiaSharp;
using System;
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
    private ObservableCollection<DateTimePoint> valuesPortfolio = [];
    private ObservableCollection<DateTimePoint> valuesInFlow = [];
    private ObservableCollection<DateTimePoint> valuesOutFlow = [];

    [ObservableProperty] public partial ObservableCollection<ISeries> SeriesGraph { get; set; } = new();
    public Axis[] XAxesGraph { get; set; } = [];
    public Axis[] YAxesGraph { get; set; } = [];

    [ObservableProperty] public partial int ProgressValueGraph { get; set; }
    [ObservableProperty] public partial bool IsUpdatingGraph { get; set; }

    [ObservableProperty] public partial bool IsLoadingFromJsonGraph { get; set; }

    public SolidColorPaint LegendTextPaintGraph { get; set; } = new()
    {
        Color = SKColors.DarkGoldenrod,
        SKTypeface = SKTypeface.FromFamilyName("Times New Roman")
    };

    //public DrawMarginFrame DrawMarginFrame => new DrawMarginFrame
    //{
    //    Fill = new SolidColorPaint(SKColors.AliceBlue),
    //    Stroke = new SolidColorPaint(SKColors.Black, 3)
    //};

    [ObservableProperty] public partial double LegendTextSizeGraph { get; set; } = 12;

    private readonly static Func<double, string> labelerGraph = value => string.Format("$ {0:N0}", value);

    partial void OnIsUpdatingGraphChanged(bool value)
    {
        if (!IsUpdatingGraph) // && !_isInitializing)
        {
            SetValuesGraph();
        }
    }

    public void ConstructGraph()
    {
        SetYAxesGraph();
        SetXAxesGraph();
    }

    /// <summary>   
    /// This method is called by the GraphControl_Loaded event.  
    /// </summary>
    public async Task GraphControlLoaded()
    {
        var loc = Localizer.Get();
        var ci = new CultureInfo(loc.GetCurrentLanguage());
        try
        {
            //*** check if graph needs initialisation or
            //*** check if portfolio has switched and has a new graph data loaded.
            if (string.IsNullOrEmpty(currentGraphSignature) || currentGraphSignature != _graphService.GetSignature())
            {
                await WaitForJsonToLoad();
            
                if (_graphService.HasDataPoints())
                {
                    SetSeriesGraph();
                }
                // re-set the labels because language settings might have changed
                // XAxesGraph[0].Labeler = value => value.AsDate().ToString(loc.GetLocalizedString("GraphicView_DateFormat"), ci);

                XAxesGraph[0].Labeler = (value) =>
                {
                    //var date = new DateTime((long)value);

                    return value.AsDate().ToString(loc.GetLocalizedString("GraphicView_DateFormat"), ci);
                   // return value.AsDate().Day == 15 ? value.AsDate().ToString(loc.GetLocalizedString("GraphicView_DateFormat"), ci) : string.Empty;
                };

                YAxesGraph[0].Name = loc.GetLocalizedString("GraphicView_PortfolioSeriesTitle");
                Logger.Information("Graph data populated");
                currentGraphSignature = _graphService.GetSignature();
                
            }
        }
        catch (Exception ex)
        {
            Logger.Error("error while populating graph data");
        }
    }

    private async Task WaitForJsonToLoad()
    {
        while (_graphService.IsLoadingFromJson)
        {
            IsLoadingFromJsonGraph = true;
            await Task.Delay(100);
        }
        IsLoadingFromJsonGraph = false;
    }


    private void UpdateSeriesValues()
    {
        GetValuesGraph();

        SeriesGraph[0].Values = valuesPortfolio;
        SeriesGraph[1].Values = valuesInFlow;
        SeriesGraph[2].Values = valuesOutFlow;
    }

    private void SetSeriesGraph()
    {
        var loc = Localizer.Get();

        GetValuesGraph();

        SeriesGraph =
        [
            new LineSeries<DateTimePoint>
            {   Tag = "Portfolio",
                LineSmoothness=0.2,
                MiniatureShapeSize=2,
                Values = valuesPortfolio,
                DataPadding = new LvcPoint(0.1f, 0.1f),
                GeometrySize = 0,
                Stroke = new SolidColorPaint(SKColors.DarkGoldenrod) { StrokeThickness = 1 },
                Name = loc.GetLocalizedString("GraphicView_PortfolioSeriesTitle"), //"Portfolio Value",
            },
            new ColumnSeries<DateTimePoint>
            {
                Tag = "Inflow",
                MiniatureShapeSize=2,
                Values = valuesInFlow,
                Stroke = new SolidColorPaint(SKColors.Yellow) { StrokeThickness = 2 },
                Fill = new SolidColorPaint(SKColors.Yellow),
                Name = loc.GetLocalizedString("GraphicView_InFlowSeriesTitle"), //"Inflow",
            },
            new ColumnSeries<DateTimePoint>
            {
                Tag = "Outflow",
                MiniatureShapeSize=2,
                Values = valuesOutFlow,
                Stroke = new SolidColorPaint(SKColors.Green) { StrokeThickness = 2 },
                Fill = new SolidColorPaint(SKColors.Green),
                Name = loc.GetLocalizedString("GraphicView_OutFlowSeriesTitle"), //"Outflow",
            }
        ];
        
    }

    private void GetValuesGraph()
    {
        valuesPortfolio = [with(_graphService.GetPortfolioValues())];
        valuesInFlow = [with(_graphService.GetInFlowValues())];
        valuesOutFlow = [with(_graphService.GetOutFlowValues())];
        
    }

    private void SetValuesGraph()
    {
        if (!SeriesGraph.Any())
        {
            SetSeriesGraph();
        }
        else
        {
            UpdateSeriesValues();
        }
    }

    private void SetXAxesGraph()
    {
        var loc = Localizer.Get();
        var ci = new CultureInfo(AppSettings.AppCultureLanguage);   // App.Localizer.GetCurrentLanguage());

        if (XAxesGraph is not null)
        {
            XAxesGraph = [];
        }
        XAxesGraph =
        [
            new DateTimeAxis(TimeSpan.FromDays(1), date => date.ToString(loc.GetLocalizedString("GraphicView_DateFormat"), ci))
            {
                LabelsPaint = new SolidColorPaint
                {
                    Color = SKColors.DarkGoldenrod,
                    FontFamily = "Times New Roman",
                    SKFontStyle = new SKFontStyle(SKFontStyleWeight.Normal, SKFontStyleWidth.Normal, SKFontStyleSlant.Italic)
                },
                TextSize=12,
                Padding = new LiveChartsCore.Drawing.Padding(10,10),
                
            }
        ];
    }

  
    private void SetYAxesGraph()
    {
        YAxesGraph =
        [
            new Axis
            {
                MinLimit = 0,
                NamePadding = new LiveChartsCore.Drawing.Padding(0, 0),
                NameTextSize = 0,
                TextSize = 12,
                NamePaint = CreateSolidColorPaint(SKColors.White),
                LabelsPaint = CreateSolidColorPaint(SKColors.DarkGoldenrod),
                Labeler = labelerYAxis,
                SeparatorsPaint = new SolidColorPaint(SKColors.Gray.WithAlpha(128)) { StrokeThickness = 1 }
            }
        ];
    }

    private static SolidColorPaint CreateSolidColorPaint(SKColor color)
    {
        return new SolidColorPaint
        {
            Color = color,
            FontFamily = "Times New Roman",
            SKFontStyle = new SKFontStyle(SKFontStyleWeight.Normal, SKFontStyleWidth.Normal, SKFontStyleSlant.Italic)
        };
    }

    public void ChangeLabelSizeGraph(SizeChangedEventArgs e)
    {
        LegendTextSizeGraph = Math.Round(Math.Min(Math.Max(e.NewSize.Width / 50, 11), 14),1);

        var miniatureSize = Math.Round(Math.Min(Math.Max(e.NewSize.Width / 140, 4), 8));
        var FontSizeAxis = Math.Round(Math.Min(Math.Max(e.NewSize.Width / 50, 10), 14),1);

        foreach (var series in SeriesGraph)
        {
            series.MiniatureShapeSize = miniatureSize;
        }

        if (YAxesGraph?.FirstOrDefault() is Axis yAxis)
        {
            yAxis.TextSize = FontSizeAxis;
        }
        if (XAxesGraph?.FirstOrDefault() is Axis xAxis)
        {
            xAxis.TextSize = FontSizeAxis;
        }

    }

    private void ReloadGraph()
    {
        if (YAxesGraph is null) return;

        foreach (var axis in YAxesGraph)
        {
            axis.Labeler = labelerYAxis;
        }
        OnPropertyChanged("YAxisGraph");

    }

}
