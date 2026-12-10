namespace CryptoPortfolioTracker.Models;

public class AssetBuilder
{
    public ICollection<Mutation> Mutations = new List<Mutation>();

    private Account _account = new Account();

    private double _averageCostPrice;

    private Coin _coin = new Coin();

    private int _id;

    private double _qty;

    private double _realizedPnL;

    private AssetBuilder()
    {
    }

    public static AssetBuilder Create() => new AssetBuilder();

    public AssetBuilder AverageCostPriceOf(double averageCostPrice)
    {
        _averageCostPrice = averageCostPrice;
        return this;
    }

    public Asset Build()
    {
        return new Asset
        {
            Id = _id,
            Qty = _qty,
            AverageCostPrice = _averageCostPrice,
            RealizedPnL = _realizedPnL,
            Coin = _coin,
            Account = _account,
            Mutations = Mutations
        };
    }

    public AssetBuilder QtyOf(double qty)
    {
        _qty = qty;
        return this;
    }

    public AssetBuilder RealizedPnLOf(double realizedPnL)
    {
        _realizedPnL = realizedPnL;
        return this;
    }

    public AssetBuilder WithAccount(Account account)
    {
        _account = account;
        return this;
    }

    public AssetBuilder WithCoin(Coin coin)
    {
        _coin = coin;
        return this;
    }

    public AssetBuilder WithId(int id)
    {
        _id = id;
        return this;
    }

    public AssetBuilder WithMutations(ICollection<Mutation> mutations)
    {
        Mutations = mutations;
        return this;
    }
}