using CommunityToolkit.Common;
using LiveChartsCore;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView.Extensions;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;
using System.Collections.ObjectModel;

namespace CryptoPortfolioTracker.ViewModels;

public partial class DashboardViewModel : BaseViewModel
{
    public List<PieChartControl> PieChartControls { get; set; } = new();
    [ObservableProperty] public partial bool HasPieData { get; set; } = false;

    /// <summary>
    /// This method is called by the PieChartControl_Loaded event.
    /// </summary>
    public async Task PieControlLoaded(PieChartControl pieChart)
    {
        var headerTag = pieChart.pieHeader.Tag;

        pieChart.pieHeader.Text = loc.GetLocalizedString("PieChartView_" + headerTag);

        await SetSeriesPie(pieChart);
    }

    public async Task SetSeriesPie(PieChartControl pieChart)
    {
        var points = new ObservableCollection<PiePoint>(await _dashboardService.GetPiePoints(pieChart.Name));
        double sumValue = points.Sum(p => p.Value) ?? 0.0; // Assuming PiePoint has a property 'Value'

        if (points.Count > 0)         
        {
            HasPieData = true;
        }
        

        double sumSlice = 0;

        pieChart.SeriesPie = new ObservableCollection<ISeries>(points.AsPieSeries((value, series) =>
            {
                series.Name = value.Label;
                series.DataLabelsPosition = PolarLabelsPosition.Middle;
                series.DataLabelsRotation = GetLabelAngle(value.Value ?? 0.0, sumValue, ref sumSlice);
                series.DataLabelsSize = 12; //initial labelsize
                series.DataLabelsPaint = new SolidColorPaint(SKColors.Black);
                series.DataLabelsFormatter = point => $"{value.Label.Truncate(9)}"; //initial truncate
                series.DataLabelsMaxWidth = 300;
                series.ToolTipLabelFormatter = point => $"{point.StackedValue!.Share:P2}";
            })
        );

        pieChart.isFillSet = false;
    }

    private static double GetLabelAngle(double sliceValue, double totalValue, ref double sumSlice)
    {
        var thisSliceAngle = (sliceValue / totalValue) * 360.0;

        //// negative angles do not work properly, so force them to be positive
        var angle = (360.0 - sumSlice) - (0.5 * thisSliceAngle) - 90.0;

        //// for readability prevent labels to be rotated more then 90 degrees, flip 180 degrees if they do
        if (angle < 0)
        {
            angle += 360;
        }
        else if (angle > 90) angle += 180;
        sumSlice += thisSliceAngle;
        return angle;
    }
}