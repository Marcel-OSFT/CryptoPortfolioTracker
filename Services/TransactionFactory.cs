using LanguageExt.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CryptoPortfolioTracker.Services
{
    public sealed class TransactionFactory
    {
        private readonly ITransactionService _transactionService;

        public TransactionFactory(ITransactionService transactionService)
        {
            _transactionService = transactionService;
        }


        public async Task<Transaction> WrapUpAsync(TransactionDetails details, DateTimeOffset timeStamp, string note, Asset requestedAsset, int id)
        {
            var newMutations = new List<Mutation>();

            Mutation mutationToAdd;

            var transactionType = details.TransactionType;
            var coinAName = details.CoinAName;
            var coinASymbol = details.CoinASymbol;
            var coinBName = details.CoinBName;
            var coinBSymbol = details.CoinBSymbol;
            var qtyA = details.QtyA;
            var qtyB = details.QtyB;
            var priceA = details.PriceA;
            var priceB = details.PriceB;
            var accountFrom = details.AccountFrom;
            var accountTo = details.AccountTo;
            var feeQty = details.FeeQty;
            var feeCoinName = details.FeeCoinName;
            var feeCoinSymbol = details.FeeCoinSymbol;


            switch (details.TransactionType)
            {
                case TransactionKind.Deposit:
                    //** IN portion
                    mutationToAdd = (await GetMutationAsync(transactionType, MutationDirection.In, coinAName, coinASymbol, qtyA, priceA, accountFrom))
                        .Match(Succ: mutation => mutation, Fail: err => throw err);
                    newMutations.Add(mutationToAdd);
                    break;
                case TransactionKind.Withdraw:
                    //** OUT portion
                    mutationToAdd = (await GetMutationAsync(transactionType, MutationDirection.Out, coinAName, coinASymbol, qtyA, priceA, accountFrom))
                        .Match(Succ: mutation => mutation, Fail: err => throw err);
                    newMutations.Add(mutationToAdd);
                    break;
                case TransactionKind.Transfer:
                    //** OUT portion
                    mutationToAdd = (await GetMutationAsync(transactionType, MutationDirection.Out, coinAName, coinASymbol, qtyA, priceA, accountFrom))
                        .Match(Succ: mutation => mutation, Fail: err => throw err);
                    newMutations.Add(mutationToAdd);
                    //** IN portion
                    mutationToAdd = (await GetMutationAsync(transactionType, MutationDirection.In, coinAName, coinASymbol, qtyA, priceA, accountTo))
                        .Match(Succ: mutation => mutation, Fail: err => throw err);
                    newMutations.Add(mutationToAdd);

                    //** OUT portion in case of paid FEE
                    if (feeQty > 0)
                    {
                        mutationToAdd = (await GetMutationAsync(TransactionKind.Fee, MutationDirection.Out, feeCoinName, feeCoinSymbol, feeQty, 0, accountFrom))
                        .Match(Succ: mutation => mutation, Fail: err => throw err);
                        newMutations.Add(mutationToAdd);
                    }
                    break;
                case TransactionKind.Convert:
                case TransactionKind.Buy:
                case TransactionKind.Sell:
                    //Do we have a Tx combined with Transfer
                    if (accountFrom == accountTo) // Not combined with transfer
                    {
                        //** OUT portion
                        mutationToAdd = (await GetMutationAsync(transactionType, MutationDirection.Out, coinAName, coinASymbol, qtyA, priceA, accountFrom))
                            .Match(Succ: mutation => mutation, Fail: err => throw err);
                        newMutations.Add(mutationToAdd);
                        //** IN portion
                        mutationToAdd = (await GetMutationAsync(transactionType, MutationDirection.In, coinBName, coinBSymbol, qtyB, priceB, accountFrom))
                            .Match(Succ: mutation => mutation, Fail: err => throw err);
                        newMutations.Add(mutationToAdd);
                    }
                    else // combined with Transfer
                    {
                        //** OUT portion
                        mutationToAdd = (await GetMutationAsync(transactionType, MutationDirection.Out, coinAName, coinASymbol, qtyA, priceA, accountFrom))
                            .Match(Succ: mutation => mutation, Fail: err => throw err);
                        newMutations.Add(mutationToAdd);
                        //** IN portion
                        mutationToAdd = (await GetMutationAsync(TransactionKind.Transfer, MutationDirection.In, coinBName, coinBSymbol, qtyB, priceB, accountTo))
                            .Match(Succ: mutation => mutation, Fail: err => throw err);
                        newMutations.Add(mutationToAdd);
                    }
                    //** OUT portion in case of paid FEE
                    if (feeQty > 0)
                    {
                        mutationToAdd = (await GetMutationAsync(TransactionKind.Fee, MutationDirection.Out, feeCoinName, feeCoinSymbol, feeQty, 0, accountFrom))
                        .Match(Succ: mutation => mutation, Fail: err => throw err);
                        newMutations.Add(mutationToAdd);
                    }
                    break;
            }


            var transaction = TransactionBuilder.Create()
                .ExecutedOn(timeStamp.DateTime)
                .WithNote(note)
                .WithMutations(newMutations)
                .WithId(id)
                .ForAsset(requestedAsset)
                .WithDetails(builder => builder
                    .OfTransactionType(details.TransactionType)
                    .FromCoinSymbol(details.CoinASymbol)
                    .FromCoinName(details.CoinAName)
                    .ToCoinSymbol(details.CoinBSymbol)
                    .ToCoinName(details.CoinBName)
                    .FromAccount(details.AccountFrom)
                    .ToAccount(details.AccountTo)
                    .FromQty(details.QtyA)
                    .ToQty(details.QtyB)
                    .FromPrice(details.PriceA)
                    .ToPrice(details.PriceB)
                    .FeeCoinSymbol(details.FeeCoinSymbol)
                    .FeeCoinName(details.FeeCoinName)
                    .FeeQty(details.FeeQty))
                .Build();

            return transaction;
        }

        private async Task<Result<Mutation>> GetMutationAsync(TransactionKind type,MutationDirection direction, string coinName, string coinSymbol, double quantity,double price, string accountName)
        {
            var coinResult = await _transactionService.GetCoinBySymbol(coinName, coinSymbol);

            return await coinResult.Match(
                async coin =>
                {
                    var accountResult = await _transactionService.GetAccountByName(accountName);

                    return await accountResult.Match(
                        async account =>
                        {
                            var assetIdResult = await _transactionService.GetAssetIdByCoinAndAccount(coin, account);
                            var assetId = assetIdResult.IfFail(err => throw err);

                            var mutation =  new Result<Mutation>(
                                MutationBuilder.Create()
                                    .OfType(type)
                                    .QtyOf(quantity)
                                    .PriceOf(price)
                                    .Direction(direction)
                                    .WithAsset(asset => asset
                                        .WithId(assetId)
                                        .WithCoin(coin)
                                        .WithAccount(account))
                                    .Build());
                             return mutation;
                        },
                        error => Task.FromResult(new Result<Mutation>(error)));
                },
                error => Task.FromResult(new Result<Mutation>(error)));
        }
    }
}
