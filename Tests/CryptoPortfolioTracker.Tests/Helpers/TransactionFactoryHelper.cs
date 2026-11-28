using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CryptoPortfolioTracker.Enums;
using CryptoPortfolioTracker.Models;
using CryptoPortfolioTracker.Services;
using Moq;

namespace CryptoPortfolioTracker.Tests.Helpers;

public sealed class TransactionFactoryHelper
{
    public static Mock<ITransactionService> CreateService() => new Mock<ITransactionService>();

    public static Coin CreateCoin(int id, string name, string symbol)
        => new()
        {
            Id = id,
            Name = name,
            Symbol = symbol
        };

    public static Account CreateAccount(int id, string name)
        => new(name)
        {
            Id = id
        };

    public static TransactionDetails CreateDetails(TransactionKind type, string coinASymbol, string coinAName, double qtyA, double priceA, string accountFrom, string accountTo,
                                                    string? coinBSymbol = null, string? coinBName = null, double qtyB = 0, double priceB = 0, string feeCoinName = "", string feeCoinSymbol = "", double feeQty = 0)
    {
        return new TransactionDetails
        {
            TransactionType = type,
            CoinASymbol = coinASymbol,
            CoinAName = coinAName,
            CoinBSymbol = coinBSymbol ?? string.Empty,
            CoinBName = coinBName ?? string.Empty,
            AccountFrom = accountFrom,
            AccountTo = accountTo,
            QtyA = qtyA,
            QtyB = qtyB,
            PriceA = priceA,
            PriceB = priceB,
            FeeCoinName = feeCoinName,
            FeeCoinSymbol = feeCoinSymbol,
            FeeQty = feeQty
        };
    }

}
