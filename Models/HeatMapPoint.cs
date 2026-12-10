using LiveChartsCore.Defaults;

namespace CryptoPortfolioTracker.Models;

public class HeatMapPoint : WeightedPoint
{
    public HeatMapPoint()
    {
        Label = string.Empty;
        RealYValue = 0;
    }

    public string Label { get; set; }
    public double RealYValue { get; set; }
}

public class PiePoint : ObservableValue
{
    public PiePoint()
    {
        Label = string.Empty;
    }

    public string Label { get; set; }
}

public class TransactionDateTimePoint : DateTimePoint
{
    public TransactionDateTimePoint()
    {
        ToolTipContent = string.Empty;
    }

    public string ToolTipContent { get; set; }
}