using System.ComponentModel.DataAnnotations.Schema;

namespace CryptoPortfolioTracker.Models;

public partial class Transaction : BaseModel
{
    public Transaction()
    {
        Mutations = [];
        Details = new TransactionDetails();
    }

    [NotMapped] public TransactionDetails Details { get; set; }

    // properties obtained from Context
    public int Id { get; set; }

    [ObservableProperty] public partial ICollection<Mutation> Mutations { get; set; }
    public string Note { get; set; } = string.Empty;
    [NotMapped] public Asset? RequestedAsset { get; set; } = null;
    public DateTime TimeStamp { get; set; }

    partial void OnMutationsChanged(ICollection<Mutation> value)
    {
        if (value != null && value.Count > 0) ExtractDetailsFromMutations();
    }

    public void ExtractDetailsFromMutations()
    {
        if (Mutations is null || Mutations.Count == 0)
        {
            return;
        }

        var transactionType = Mutations.First().Type;
        var mutations = Mutations
            .OrderBy(mutation => mutation.Type)
            .ThenByDescending(mutation => mutation.Direction)
            .ToList();

        SetDefaultFeeDetails(mutations, transactionType);

        foreach (var mutation in mutations)
        {
            ApplyMutationDetails(mutation, transactionType);
        }
    }

    private void SetDefaultFeeDetails(List<Mutation> mutations, TransactionKind transactionType)
    {
        if (mutations.Any(mutation => mutation.Type == TransactionKind.Fee))
        {
            return;
        }

        var outgoingMutation = mutations.FirstOrDefault(mutation => mutation.Direction == MutationDirection.Out);
        if (outgoingMutation is null)
        {
            return;
        }

        Details = new TransactionDetailsBuilder(Details)
            .OfTransactionType(transactionType)
            .FeeCoinSymbol(outgoingMutation.Asset.Coin.Symbol)
            .FeeCoinName(outgoingMutation.Asset.Coin.Name)
            .FeeQty(0)
            .Build();
    }

    private void ApplyMutationDetails(Mutation mutation, TransactionKind transactionType)
    {
        switch (mutation.Type)
        {
            case TransactionKind.Deposit:
                SetFromDetails(mutation, transactionType, MutationDirection.In);
                break;

            case TransactionKind.Withdraw:
                SetFromDetails(mutation, transactionType, MutationDirection.Out);
                break;

            case TransactionKind.Transfer:
                ApplyTransferDetails(mutation, transactionType);
                break;

            case TransactionKind.Convert:
            case TransactionKind.Buy:
            case TransactionKind.Sell:
                ApplyTradeDetails(mutation, transactionType);
                break;

            case TransactionKind.Fee:
                SetFeeDetails(mutation, transactionType);
                break;
        }
    }

    private void ApplyTransferDetails(Mutation mutation, TransactionKind transactionType)
    {
        if (transactionType == TransactionKind.Transfer)
        {
            if (mutation.Direction == MutationDirection.Out)
            {
                SetFromDetails(mutation, transactionType);
            }
            else
            {
                Details = new TransactionDetailsBuilder(Details)
                    .ToAccount(mutation.Asset.Account.Name)
                    .Build();
            }

            SetDirectionIfRequestedAssetMatches(mutation, compareAccount: true);
            return;
        }

        if (mutation.Direction == MutationDirection.In)
        {
            SetToDetails(mutation, transactionType);
            SetDirectionIfRequestedAssetMatches(mutation, compareAccount: true);
        }
    }

    private void ApplyTradeDetails(Mutation mutation, TransactionKind transactionType)
    {
        if (mutation.Direction == MutationDirection.In)
        {
            SetToDetails(mutation, transactionType);
        }
        else
        {
            SetFromDetails(mutation, transactionType);
        }

        SetDirectionIfRequestedAssetMatches(mutation, compareAccount: false);
    }

    private void SetFromDetails(Mutation mutation, TransactionKind transactionType, MutationDirection? direction = null)
    {
        var coin = mutation.Asset.Coin;
        var builder = new TransactionDetailsBuilder(Details)
            .OfTransactionType(transactionType)
            .FromCoinSymbol(coin.Symbol)
            .FromCoinName(coin.Name)
            .FromImage(coin.ImageUri)
            .FromQty(mutation.Qty)
            .FromPrice(mutation.Price)
            .FromValue(mutation.Qty * mutation.Price)
            .FromAccount(mutation.Asset.Account.Name);

        if (direction.HasValue)
        {
            builder.Direction(direction.Value);
        }

        Details = builder.Build();
    }

    private void SetToDetails(Mutation mutation, TransactionKind transactionType)
    {
        var coin = mutation.Asset.Coin;

        Details = new TransactionDetailsBuilder(Details)
            .OfTransactionType(transactionType)
            .ToCoinSymbol(coin.Symbol)
            .ToCoinName(coin.Name)
            .ToImage(coin.ImageUri)
            .ToQty(mutation.Qty)
            .ToPrice(mutation.Price)
            .ToValue(mutation.Qty * mutation.Price)
            .ToAccount(mutation.Asset.Account.Name)
            .Build();
    }

    private void SetFeeDetails(Mutation mutation, TransactionKind transactionType)
    {
        var coin = mutation.Asset.Coin;

        Details = new TransactionDetailsBuilder(Details)
            .OfTransactionType(transactionType)
            .FeeCoinSymbol(coin.Symbol)
            .FeeCoinName(coin.Name)
            .FeeImage(coin.ImageUri)
            .FeeQty(mutation.Qty)
            .Build();
    }

    private void SetDirectionIfRequestedAssetMatches(Mutation mutation, bool compareAccount)
    {
        var matchesRequestedAsset = compareAccount
            ? RequestedAsset?.Account.Id == mutation.Asset.Account.Id
            : RequestedAsset?.Coin.Id == mutation.Asset.Coin.Id;

        if (matchesRequestedAsset)
        {
            Details.TransactionDirection = mutation.Direction;
        }
    }
}