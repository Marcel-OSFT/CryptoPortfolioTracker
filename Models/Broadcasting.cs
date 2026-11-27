
namespace CryptoPortfolioTracker.Models;

public class ExchangeRateMissingMessage(DateOnly date, string reason)
{
    public DateOnly Date { get; } = date;
    public string Reason { get; } = reason;
}

public class DashboardSettingsChangedMessage(IEnumerable<string> changedSettings)
{
    public IReadOnlyCollection<string> ChangedSettings { get; } = changedSettings?.ToList() ?? [];
}
public class UpdateProgressValueMessage(int value)
{
    public int ProgressValue { get; } = value;
}

public class UpdatePricesMessage
{
    
}

public class UpdateDashboardMessage
{

}


public class GraphUpdatedMessage
{

}
public class CurrencyChangedMessage
{

}
public class FontSizeChangedMessage
{

}

public class PortfolioConnectionChangedMessage
{

}
public class ShowBePatienceMessage
{

}
