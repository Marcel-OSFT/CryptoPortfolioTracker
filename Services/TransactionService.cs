using LanguageExt;
using LanguageExt.Common;
using Microsoft.EntityFrameworkCore;
using System.Collections.ObjectModel;
using System.Data.Entity.Infrastructure;
using System.Reflection;

namespace CryptoPortfolioTracker.Services;

public interface ITransactionLookupService
{
    #region Public Methods

    Task<Result<Account>> GetAccountByName(string name);

    Task<Result<int>> GetAssetIdByCoinAndAccount(Coin coin, Account account);

    Task<Result<Coin>> GetCoinBySymbol(string coinName, string coinSymbol);

    #endregion Public Methods
}

public interface ITransactionService : ITransactionLookupService
{
    #region Public Properties

    ObservableCollection<Transaction>? ListAssetTransactions { get; }

    #endregion Public Properties

    #region Public Methods

    public Task<Result<int>> AddTransaction(Transaction transaction);

    void ClearAssetTransactionsList();

    public Task<Result<int>> DeleteTransaction(Transaction transactionToDelete);

    public Task<Result<int>> EditTransaction(Transaction transactionNew, Transaction transactionOld);

    public Task<Result<Account>> GetAccountByName(string name);

    public Task<Result<List<string>>> GetAccountNames(string? symbolName, bool needLiquidity);

    public Task<Result<List<string>>> GetAccountNamesExcluding(string excludedAccountName);

    public Task<Result<int>> GetAssetIdByCoinAndAccount(Coin coin, Account account);

    public Task<Result<Coin>> GetCoinBySymbol(string coinName, string coinSymbol);

    public Task<Result<List<string>>> GetCoinSymbolsExcludingStablecoinsFromAssets();

    public Task<Result<List<string>>> GetCoinSymbolsExcludingStablecoinsFromLibrary();

    public Task<Result<List<string>>> GetCoinSymbolsExcludingStablecoinsFromLibraryExcluding(string symbolName);

    public Task<Result<List<string>>> GetCoinSymbolsFromAssets();

    public Task<Result<List<string>>> GetCoinSymbolsFromLibrary();

    Task<Result<List<string>>> GetCoinSymbolsWithBalanceByAccount(string accountName);

    public Task<Result<double[]>> GetPrice(string symbolName, string accountName);

    public Task<Result<double>> GetPriceFromLibrary(string symbolName);

    Task<Result<double>> GetQuantity(string symbolName, string accountName);

    public Task<Result<List<string>>> GetStablecoinsFromAssets();

    public Task<Result<List<string>>> GetStablecoinsFromLibrary();

    public Task<Result<List<string>>> GetStablecoinsFromLibraryExcluding(string symbolName);

    Task<List<Transaction>> GetTransactionsByAsset(int assetId);

    Task<List<Transaction>> GetTransactionsByCoin(int coinId);

    Task<Result<bool>> IsCoinStablecoin(string symbolName);

    void ReloadValues();

    Task<bool> RemoveFromListAssetTransactions(Transaction deletedTransaction);

    Task<ObservableCollection<Transaction>> UpdateListAssetTransactions(Transaction modifiedTransaction);

    #endregion Public Methods
}

public partial class TransactionService : ObservableObject, ITransactionService
{
    #region Private Fields

    private readonly IAppConstants _appConstants;
    private readonly IAppState _appState;

    #endregion Private Fields

    #region Public Properties

    public ObservableCollection<Transaction>? ListAssetTransactions { get; private set; } = [];

    #endregion Public Properties

    #region Private Properties

    private PortfolioContext Context => _appState.Context;

    #endregion Private Properties

    #region Public Constructors

    public TransactionService(IAppState appState, IAppConstants appConstants)
    {
        _appConstants = appConstants;
        _appState = appState;
        _appState.ContextChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(Context));
        };
    }

    #endregion Public Constructors

    #region Public Methods

    public static bool AreApproximatelyEqual(double left, double right)
    {
        const double QuantityTolerance = 1e-12;
        return Math.Abs(left - right) <= QuantityTolerance;
    }

    public static double SubtractQuantity(double left, double right)
    {
        //*** double calculations could give very small values where you expect 0
        //*** e.g. 0.02 - 0.015 -> 0.0050000000000000001 or 0.02 - 0.02 -> 0.0000000000000000001
        //*** not worth to migrate all to decimal instead of double
        const double QuantityTolerance = 1e-12;
        var result = left - right;
        return Math.Abs(result) < QuantityTolerance ? 0 : result;
    }

    public async Task<Result<int>> AddTransaction(Transaction transaction)
    {
        var validation = ValidateTransaction(transaction);
        if (!validation.IsSuccess)
        {
            return validation.Map(_ => 0);
        }

        try
        {
            await EnsureTransactionDateIsCoveredByMarketChartsAsync(transaction);
        }
        catch (Exception ex)
        {
            return new Result<int>(ex);
        }

        var mutations = transaction.Mutations
            .OrderBy(x => x.Type)
            .ThenByDescending(x => x.Direction);

        try
        {
            var context = Context;
            context.ChangeTracker?.Clear();

            foreach (var mutation in mutations)
            {
                await ProcessMutationAsync(context, mutation);
            }

            var transactionNew = TransactionBuilder.Create()
                .WithMutations(transaction.Mutations)
                .ExecutedOn(transaction.TimeStamp)
                .WithNote(transaction.Note)
                .Build();

            context.Transactions.Add(transactionNew);
            await context.SaveChangesAsync();
            context.ChangeTracker?.Clear();
            return transactionNew.Id;
        }
        catch (Exception ex)
        {
            RejectChanges();
            return new Result<int>(ex);
        }
    }

    public void ClearAssetTransactionsList()
    {
        if (ListAssetTransactions is not null)
        {
            ListAssetTransactions = [];
        }
    }

    public async Task<Result<int>> DeleteTransaction(Transaction transactionToDelete)
    {
        var context = Context;
        context.ChangeTracker?.Clear();
        try
        {
            var transaction = await context.Transactions
                .Include(m => m.Mutations)
                .ThenInclude(m => m.Asset)
                .SingleAsync(x => x.Id == transactionToDelete.Id);

            foreach (var mutation in transaction.Mutations.OrderBy(x => x.Type))
            {
                mutation.Asset = (await ReverseAndRecalculateAsset(mutation))
                    .Match(Succ: asset => asset, Fail: err => throw new Exception(err.Message, err));
                context.Mutations.Remove(mutation);
            }
            context.Transactions.Remove(transaction);
            await context.SaveChangesAsync();
            context.ChangeTracker?.Clear();
            await RemoveAssetsWithoutMutations();
        }
        catch (Exception ex)
        {
            RejectChanges();
            return new Result<int>(ex);
        }
        finally
        {
            context.ChangeTracker?.Clear();
        }
        return transactionToDelete.Id;
    }

    public async Task<Result<int>> EditTransaction(Transaction transactionNew, Transaction transactionOld)
    {
        if (transactionNew is null)
        {
            return new Result<int>(new ArgumentNullException(nameof(transactionNew)));
        }
        if (transactionOld is null)
        {
            return new Result<int>(new ArgumentNullException(nameof(transactionOld)));
        }
        var context = Context;

        var validation = ValidateTransaction(transactionNew, transactionOld);
        if (!validation.IsSuccess)
        {
            return validation.Map(_ => 0);
        }

        var comparison = CompareTransactions(transactionOld, transactionNew);

        if (!comparison.HasChanges)
        {
            return transactionOld.Id;
        }

        try
        {
            await EnsureTransactionDateIsCoveredByMarketChartsAsync(transactionNew);
        }
        catch (Exception ex)
        {
            return new Result<int>(ex);
        }

        if (!comparison.MutationsChanged)
        {
            try
            {
                await UpdateTransactionMetadataAsync(transactionNew, transactionOld, context);
                return transactionOld.Id;
            }
            catch (Exception ex)
            {
                RejectChanges();
                return new Result<int>(ex);
            }
            finally
            {
                context.ChangeTracker?.Clear();
            }
        }

        //*** Normal Edit flow -> proccess the modified mutations
        context.ChangeTracker?.Clear();
        try
        {
            var transactionToEdit = await context.Transactions
                .Include(x => x.Mutations)
                    .ThenInclude(x => x.Asset)
                    .ThenInclude(a => a.Coin)
                .Include(x => x.Mutations)
                    .ThenInclude(x => x.Asset)
                    .ThenInclude(a => a.Account)
                .SingleAsync(x => x.Id == transactionOld.Id);

            var mutationsNew = transactionNew.Mutations.OrderBy(x => x.Type).ToList();

            var mutationsToEdit = transactionToEdit.Mutations.OrderBy(x => x.Type).ToList();

            //*** In case of an edit related to a FEE (added or deleted),
            //*** the count of both mutations will NOT be equal which will give an issue when going through
            //*** the mutations side-by-side.
            //*** Adding a dummy FEE mutation with qty 0 will equalize this
            if (mutationsNew.Count != mutationsToEdit.Count)
            {
                NormalizeMutationsForFee(mutationsNew, mutationsToEdit);
            }

            var numberOfMutations = mutationsNew.Count;
            //Go through mutations side by side
            for (var i = 0; i < numberOfMutations; i++)
            {
                var mutationNew = mutationsNew[i];
                var mutationToEdit = mutationsToEdit[i];

                if (IsMutationModified(mutationNew, mutationToEdit))
                {
                    await UpdateMutationAndRecalculateAsset(mutationNew, mutationToEdit);
                    var mutationToRemove = GetZeroFeeMutation(mutationsToEdit);
                    if (mutationToRemove != null)
                    {
                        mutationsToEdit.Remove(mutationToRemove);
                    }
                }
            } // *** end of all mutations

            //*** update Notes and TimeStamp in case that might have changed
            transactionToEdit.Note = transactionNew.Note;
            transactionToEdit.TimeStamp = transactionNew.TimeStamp;
            transactionToEdit.Mutations = mutationsToEdit;

            context.Transactions.Update(transactionToEdit);
            await context.SaveChangesAsync();

            //*** reflect type 'Transaction' also to 'Transaction' for Binding purpose
            transactionOld.Mutations = transactionToEdit.Mutations;
        }
        catch (Exception ex)
        {
            RejectChanges();
            return new Result<int>(ex);
        }
        finally
        {
            context.ChangeTracker?.Clear();
        }
        return transactionOld.Id;
    }

    public async Task<Result<Account>> GetAccountByName(string name)
    {
        var context = Context;
        Account account;
        try
        {
            account = await context.Accounts
                .AsNoTracking()
                .SingleAsync(x => EF.Functions.Collate(x.Name, "NOCASE") == name);
        }
        catch (Exception ex)
        {
            return new Result<Account>(ex);
        }
        return account;
    }

    public async Task<Result<List<string>>> GetAccountNames(string? symbolName, bool needLiquidity)
    {
        var context = Context;
        List<string> _result;

        try
        {
            if (symbolName == null || symbolName == "")
            {
                _result = await context.Accounts.Select(x => x.Name).ToListAsync();
            }
            else
            {
                var _symbol = symbolName.Split(' ', 2);

                _result = await context.Assets
                    .AsNoTracking()
                    .Where(x =>
                        EF.Functions.Collate(x.Coin.Symbol, "NOCASE") == _symbol[0]
                        && EF.Functions.Collate(x.Coin.Name, "NOCASE") == _symbol[1]
                        && (!needLiquidity || x.Qty > 0))
                    .Select(x => x.Account.Name)
                    .ToListAsync();
            }
        }
        catch (Exception ex)
        {
            return new Result<List<string>>(ex);
        }
        return _result.OrderBy(x => x).ToList() ?? [];
    }

    public async Task<Result<List<string>>> GetAccountNamesExcluding(string excludedAccountName)
    {
        var context = Context;
        List<string> _result;
        if (excludedAccountName == null || excludedAccountName == "")
        {
            return new List<string>();
        }

        try
        {
            _result = await context.Accounts
                .AsNoTracking()
                .Where(x => x.Name.ToLower() != excludedAccountName.ToLower())
                .Select(x => x.Name)
                .ToListAsync();
        }
        catch (Exception ex)
        {
            return new Result<List<string>>(ex);
        }
        return _result.OrderBy(x => x).ToList() ?? [];
    }

    public async Task<Result<int>> GetAssetIdByCoinAndAccount(Coin coin, Account account)
    {
        var context = Context;
        Asset? asset;
        try
        {
            asset = await context.Assets
                .AsNoTracking()
                .Include(x => x.Coin)
                .Include(y => y.Account)
                .SingleOrDefaultAsync(x => x.Coin == coin && x.Account == account);
        }
        catch (Exception ex)
        {
            return new Result<int>(ex);
        }
        return asset != null ? asset.Id : 0;
    }

    public async Task<Result<Coin>> GetCoinBySymbol(string coinName, string coinSymbol)
    {
        var context = Context;
        Coin coin;

        try
        {
            coin = await context.Coins
                .AsNoTracking()
                .Include(x => x.Narrative)
                .Include(x => x.PriceLevels)
                .SingleAsync(x => EF.Functions.Collate(x.Symbol, "NOCASE") == coinSymbol && EF.Functions.Collate(x.Name, "NOCASE") == coinName);
        }
        catch (Exception ex)
        {
            return new Result<Coin>(ex);
        }
        return coin;
    }

    public async Task<Result<List<string>>> GetCoinSymbolsExcludingStablecoinsFromAssets()
    {
        var context = Context;
        List<string> _result;
        try
        {
            var _scNarrative = await context.Narratives
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Name == "Stablecoin");

            _result = await context.Assets
                .AsNoTracking()
                .Where(s => s.Coin.Narrative != _scNarrative && s.Qty > 0)
                .Include(x => x.Coin)
                .GroupBy(asset => asset.Coin)
                .Select(assetGroup => assetGroup.Key.Symbol.ToUpper() + " " + assetGroup.Key.Name)
                .ToListAsync();
        }
        catch (Exception ex)
        {
            return new Result<List<string>>(ex);
        }
        return _result.OrderBy(x => x).ToList() ?? [];
    }

    public async Task<Result<List<string>>> GetCoinSymbolsExcludingStablecoinsFromLibrary()
    {
        var context = Context;
        List<string> _result;
        try
        {
            var _scNarrative = await context.Narratives
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Name == "Stablecoin");

            _result = await context.Coins
                .AsNoTracking()
                .Where(s => s.Narrative != _scNarrative)
                .Select(x => x.Symbol.ToUpper() + " " + x.Name)
                .ToListAsync();
        }
        catch (Exception ex)
        {
            return new Result<List<string>>(ex);
        }
        return _result.OrderBy(x => x).ToList() ?? [];
    }

    public async Task<Result<List<string>>> GetCoinSymbolsExcludingStablecoinsFromLibraryExcluding(string symbolName)
    {
        var context = Context;
        List<string> _result;
        var _symbol = symbolName.Split(' ', 2);
        if (symbolName == null || symbolName == "") { return new List<string>(); }

        try
        {
            var _scNarrative = await context.Narratives
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Name == "Stablecoin");

            _result = await context.Coins
                .AsNoTracking()
                .Where(x =>
                     !(EF.Functions.Collate(x.Symbol, "NOCASE") == _symbol[0]
                     && EF.Functions.Collate(x.Name, "NOCASE") == _symbol[1])
                    && x.Narrative != _scNarrative)
                .Select(x => x.Symbol.ToUpper() + " " + x.Name)
                .ToListAsync();
        }
        catch (Exception ex)
        {
            return new Result<List<string>>(ex);
        }
        return _result.OrderBy(x => x).ToList() ?? [];
    }

    public async Task<Result<List<string>>> GetCoinSymbolsFromAssets()
    {
        var context = Context;
        List<string> _result;
        try
        {
            _result = await context.Assets
                .AsNoTracking()
                .Where(x => x.Qty > 0)
                .Include(x => x.Coin)
                .GroupBy(asset => asset.Coin)
                .Select(assetGroup => assetGroup.Key.Symbol.ToUpper() + " " + assetGroup.Key.Name)
                .ToListAsync();
        }
        catch (Exception ex)
        {
            return new Result<List<string>>(ex);
        }
        return _result.OrderBy(x => x).ToList() ?? [];
    }

    public async Task<Result<List<string>>> GetCoinSymbolsFromLibrary()
    {
        var context = Context;
        List<string> _result;
        try
        {
            _result = await context.Coins
                 .AsNoTracking()
                 .Select(x => x.Symbol.ToUpper() + " " + x.Name)
                 .ToListAsync();
        }
        catch (Exception ex)
        {
            return new Result<List<string>>(ex);
        }
        return _result.OrderBy(x => x).ToList() ?? [];
    }

    public async Task<Result<List<string>>> GetCoinSymbolsWithBalanceByAccount(string accountName)
    {
        var context = Context;
        List<string> _result;
        try
        {
            _result = await context.Assets
                .AsNoTracking()
                .Where(x => x.Account.Name == accountName)
                .Where(x => x.Qty > 0)
                .Select(c => c.Coin.Symbol.ToUpper() + " " + c.Coin.Name)
                .ToListAsync();
        }
        catch (Exception ex)
        {
            return new Result<List<string>>(ex);
        }
        return _result.OrderBy(x => x).ToList() ?? [];
    }

    public async Task<Result<double[]>> GetPrice(string symbolName, string accountName)
    {
        var context = Context;
        double[] _result;
        var _symbol = symbolName.Split(' ', 2);

        if (symbolName == null || symbolName == "" || accountName == null || accountName == "") { return new double[] { 0, 0 }; }

        try
        {
            _result = await context.Assets
                .AsNoTracking()
                .Where(x =>
                    EF.Functions.Collate(x.Coin.Symbol, "NOCASE") == _symbol[0]
                    && EF.Functions.Collate(x.Coin.Name, "NOCASE") == _symbol[1]
                    && EF.Functions.Collate(x.Account.Name, "NOCASE") == accountName)
                .Select(i => new double[] { i.Coin.Price, i.AverageCostPrice })
                .SingleAsync();
        }
        catch (Exception ex)
        {
            return new Result<double[]>(ex);
        }
        return _result ?? ([0, 0]);
    }

    public async Task<Result<double>> GetPriceFromLibrary(string symbolName)
    {
        var context = Context;
        double _result;
        var _symbol = symbolName.Split(' ', 2);

        if (symbolName == null || symbolName == "") { return 0; }
        try
        {
            _result = await context.Coins
                .AsNoTracking()
                .Where(x =>
                    EF.Functions.Collate(x.Symbol, "NOCASE") == _symbol[0]
                    && EF.Functions.Collate(x.Name, "NOCASE") == _symbol[1])
                .Select(i => i.Price)
                .SingleAsync();
        }
        catch (Exception ex)
        {
            return new Result<double>(ex);
        }
        return _result;
    }

    public async Task<Result<double>> GetQuantity(string symbolName, string accountName)
    {
        var context = Context;
        double _result;
        var _symbol = symbolName.Split(' ', 2);

        if (symbolName == null || symbolName == "" || accountName == null || accountName == "") { return 0.0; }

        try
        {
            _result = await context.Assets
                .AsNoTracking()
                .Where(x =>
                    EF.Functions.Collate(x.Coin.Symbol, "NOCASE") == _symbol[0]
                    && EF.Functions.Collate(x.Coin.Name, "NOCASE") == _symbol[1]
                    && EF.Functions.Collate(x.Account.Name, "NOCASE") == accountName)
                .Select(i => i.Qty)
                .SingleAsync();
        }
        catch (Exception ex)
        {
            return new Result<double>(ex);
        }
        return _result;
    }

    public async Task<Result<List<string>>> GetStablecoinsFromAssets()
    {
        var context = Context;
        List<string> _result;
        try
        {
            var _scNarrative = await context.Narratives
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Name == "Stablecoin");

            _result = await context.Assets
                .AsNoTracking()
               .Where(s => s.Coin.Narrative == _scNarrative)
               .Include(x => x.Coin)
               .GroupBy(asset => asset.Coin)
               .Select(assetGroup => assetGroup.Key.Symbol.ToUpper() + " " + assetGroup.Key.Name)
               .ToListAsync();
        }
        catch (Exception ex)
        {
            return new Result<List<string>>(ex);
        }
        return _result.OrderBy(x => x).ToList() ?? [];
    }

    public async Task<Result<List<string>>> GetStablecoinsFromLibrary()
    {
        var context = Context;
        List<string> _result;
        try
        {
            var _scNarrative = await context.Narratives
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Name == "Stablecoin");

            _result = await context.Coins
                .AsNoTracking()
                .Where(x => x.Narrative == _scNarrative)
                .Select(x => x.Symbol.ToUpper() + " " + x.Name)
                .ToListAsync();
        }
        catch (Exception ex)
        {
            return new Result<List<string>>(ex);
        }
        return _result.OrderBy(x => x).ToList() ?? [];
    }

    public async Task<Result<List<string>>> GetStablecoinsFromLibraryExcluding(string symbolName)
    {
        var context = Context;
        List<string> _result;
        var _symbol = symbolName.Split(' ', 2);
        if (symbolName == null || symbolName == "") { return new List<string>(); }

        try
        {
            var _scNarrative = await context.Narratives
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Name == "Stablecoin");

            _result = await context.Coins
                .AsNoTracking()
                .Where(x =>
                     !(EF.Functions.Collate(x.Symbol, "NOCASE") == _symbol[0]
                     && EF.Functions.Collate(x.Name, "NOCASE") == _symbol[1])
                    && x.Narrative == _scNarrative)
                .Select(x => x.Symbol.ToUpper() + " " + x.Name)
                .ToListAsync();
        }
        catch (Exception ex)
        {
            return new Result<List<string>>(ex);
        }
        return _result.OrderBy(x => x).ToList() ?? [];
    }

    public async Task<List<Transaction>> GetTransactionsByAsset(int assetId)
    {
        if (assetId <= 0) { return []; }

        var assetTransactions = await Context.Transactions
            .Where(transaction => transaction.Mutations.Any(mutation => mutation.Asset.Id == assetId))
            .Include(transaction => transaction.Mutations)
                .ThenInclude(mutation => mutation.Asset)
                    .ThenInclude(asset => asset.Coin)
            .Include(transaction => transaction.Mutations)
                .ThenInclude(mutation => mutation.Asset)
                    .ThenInclude(asset => asset.Account)
            .OrderByDescending(transaction => transaction.Id)
            .ToListAsync();

        foreach (var item in assetTransactions)
        {
            item.RequestedAsset = item.Mutations
                .FirstOrDefault(mutation => mutation.Asset.Id == assetId)?.Asset ?? new Asset();

            item.ExtractDetailsFromMutations();
        }

        return assetTransactions;
    }

    //public async Task<List<Transaction>> GetTransactionsByAsset(int assetId)
    //{
    //    var context = Context;
    //    if (assetId <= 0) { return new List<Transaction>(); }
    //    //try
    //    //{
    //        var assetTransactions = await context.Mutations
    //            .Where(c => c.Asset.Id == assetId)
    //            .Include(t => t.Transaction)
    //            .ThenInclude(m => m.Mutations)
    //            .ThenInclude(a => a.Asset)
    //            .ThenInclude(ac => ac.Account)
    //            .GroupBy(g => g.Transaction.Id)

    //            .Select(grouped => new Transaction
    //            {
    //                Id = grouped.Key,
    //                RequestedAsset = grouped.Select(a => a.Asset).SingleOrDefault(w => w.Id == assetId) ?? new Asset(),
    //                TimeStamp = grouped.Select(t => t.Transaction.TimeStamp).SingleOrDefault(),
    //                Note = grouped.Select(t => t.Transaction.Note).SingleOrDefault() ?? string.Empty,
    //                Mutations = grouped.Select(t => t.Transaction.Mutations).SingleOrDefault() ?? new List<Mutation>(),
    //            })
    //            .OrderByDescending(o => o.Id)
    //            .ToListAsync();

    //        foreach (var item in assetTransactions)
    //        {
    //            item.ExtractDetailsFromMutations();
    //        }
    //        assetTransactions ??= [];

    //        return assetTransactions;
    //    //}
    //    //catch (Exception)
    //    //{
    //    //    return new List<Transaction>();
    //    //}
    //}

    public async Task<List<Transaction>> GetTransactionsByCoin(int coinId)
    {
        if (coinId <= 0) { return []; }

        var coinTransactions = await Context.Transactions
            .Where(transaction => transaction.Mutations.Any(mutation => mutation.Asset.Coin.Id == coinId))
            .Include(transaction => transaction.Mutations)
                .ThenInclude(mutation => mutation.Asset)
                    .ThenInclude(asset => asset.Coin)
            .Include(transaction => transaction.Mutations)
                .ThenInclude(mutation => mutation.Asset)
                    .ThenInclude(asset => asset.Account)
            .OrderByDescending(transaction => transaction.Id)
            .ToListAsync();

        foreach (var item in coinTransactions)
        {
            item.RequestedAsset = item.Mutations
                .Where(mutation => mutation.Asset.Coin.Id == coinId)
                .Select(mutation => mutation.Asset)
                .FirstOrDefault() ?? new Asset();

            item.ExtractDetailsFromMutations();
        }

        return coinTransactions;
    }

    //public async Task<List<Transaction>> GetTransactionsByCoin(int coinId)
    //{
    //    var context = Context;
    //    if (coinId <= 0) { return []; }
    //    //try
    //    //{
    //        var coinTransactions = await context.Mutations
    //            .Where(c => c.Asset.Coin.Id == coinId)
    //            .Include(t => t.Transaction)
    //            .ThenInclude(m => m.Mutations)
    //            .ThenInclude(a => a.Asset)
    //            .ThenInclude(ac => ac.Account)
    //            .GroupBy(g => g.Transaction.Id)

    //            .Select(grouped => new Transaction
    //            {
    //                Id = grouped.Key,
    //                RequestedAsset = grouped.Select(a => a.Asset).SingleOrDefault(w => w.Coin.Id == coinId) ?? new Asset(),
    //                TimeStamp = grouped.Select(t => t.Transaction.TimeStamp).SingleOrDefault(),
    //                Note = grouped.Select(t => t.Transaction.Note).SingleOrDefault() ?? string.Empty,
    //                Mutations = grouped.Select(t => t.Transaction.Mutations).SingleOrDefault() ?? new List<Mutation>(),
    //            })
    //            .OrderByDescending(o => o.Id)
    //            .ToListAsync();

    //        foreach (var item in coinTransactions)
    //        {
    //            item.ExtractDetailsFromMutations();
    //        }
    //        coinTransactions ??= [];
    //        return coinTransactions;
    //    //}
    //    //catch (Exception ex)
    //    //{
    //    //    return new List<Transaction>();
    //    //}
    //}

    public async Task<Result<bool>> IsCoinStablecoin(string symbolName)
    {
        var context = Context;
        List<string> _query;
        bool isStablecoin = false;
        var _symbol = symbolName.Split(' ', 2);
        if (symbolName == null || symbolName == "") { return new Result<bool>(false); }

        try
        {
            var _scNarrative = await context.Narratives
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Name == "Stablecoin");

            _query = await context.Coins
                .AsNoTracking()
                .Where(x => EF.Functions.Collate(x.Symbol, "NOCASE") == _symbol[0] && x.Narrative == _scNarrative)
                .Select(x => x.Symbol)
                .ToListAsync();

            if (_query != null && _query.Count > 0)
            {
                isStablecoin = true;
            }
        }
        catch (Exception ex)
        {
            return new Result<bool>(ex);
        }
        return new Result<bool>(isStablecoin);
    }

    public void ReloadValues()
    {
        var tempList = ListAssetTransactions;
        ListAssetTransactions = null;
        ListAssetTransactions = tempList;
    }

    public Task<bool> RemoveFromListAssetTransactions(Transaction deletedTransaction)
    {
        if (ListAssetTransactions is null || !ListAssetTransactions.Any()) { return Task.FromResult(false); }
        var transactionToDelete = ListAssetTransactions.Single(x => x.Id == deletedTransaction.Id);
        ListAssetTransactions.Remove(transactionToDelete);
        return Task.FromResult(true);
    }

    public async Task<ObservableCollection<Transaction>> UpdateListAssetTransactions(Transaction modifiedTransaction)
    {
        ObservableCollection<Transaction> updated = [];

        if (ListAssetTransactions is null || !ListAssetTransactions.Any()) { return updated; }

        var transaction = ListAssetTransactions.Single(x => x.Id == modifiedTransaction.Id);
        var index = ListAssetTransactions.IndexOf(transaction);

        if (index >= 0)
        {
            modifiedTransaction.ExtractDetailsFromMutations();
            ListAssetTransactions[index] = modifiedTransaction;
            updated.Add(modifiedTransaction);
        }
        return updated;
    }

    #endregion Public Methods

    #region Private Methods

    private static void ApplyIncomingMutation(Asset asset, Mutation mutationNew)
    {
        if (asset.Qty + mutationNew.Qty != 0)
        {
            asset.AverageCostPrice = ((asset.Qty * asset.AverageCostPrice) + (mutationNew.Qty * mutationNew.Price)) / (asset.Qty + mutationNew.Qty);
            asset.Qty += mutationNew.Qty;
            return;
        }

        asset.AverageCostPrice = 0;
        asset.Qty = 0;
    }

    private static object CloneMutation(Mutation mut)
    {
        var cloneMut = new Mutation();
        var properties = mut.GetType().GetProperties();
        foreach (var property in properties)
        {
            var value = property.GetValue(mut);
            if (cloneMut.GetType().GetProperty(property.Name) is PropertyInfo prop)
            {
                prop.SetValue(cloneMut, value);
            }
        }
        return cloneMut;
    }

    private static TransactionEditComparison CompareTransactions(Transaction oldTransaction, Transaction newTransaction)
    {
        if (oldTransaction is null || newTransaction is null)
        {
            throw new ArgumentException("Old and new transactions are required.");
        }

        var mutationsChanged = !MutationsAreEqual(oldTransaction.Mutations, newTransaction.Mutations);

        return new TransactionEditComparison(
            MutationsChanged: mutationsChanged,
            NoteChanged: oldTransaction.Note != newTransaction.Note,
            TimeStampChanged: oldTransaction.TimeStamp != newTransaction.TimeStamp);
    }

    private static Result<Asset> CreateNewAsset(PortfolioContext? context, Mutation mutation)
    {
        if (context is null || mutation is null) { return new Result<Asset>(new ArgumentNullException(nameof(context))); }
        Asset asset;
        try
        {
            var coin = context.Coins.Single(x => x.Id == mutation.Asset.Coin.Id);
            var account = context.Accounts.Single(x => x.Id == mutation.Asset.Account.Id);

            if (mutation.Direction == MutationDirection.In) // && currentAsset == NULL
            {
                mutation.Asset.Coin = coin;
                mutation.Asset.Account = account;
                mutation.Asset.AverageCostPrice = mutation.Price;
                mutation.Asset.Qty = mutation.Qty;
                mutation.Asset.Coin.IsAsset = true;
                //*** keep track of newly added asset, because this asset is not yet to be found in the dbcontext
                asset = mutation.Asset;
            }
            else //*** in case something went wrong... MutationDirection.OUT WHICH CAN'T BE
            {
                return new Result<Asset>(new InvalidOperationException());
            }
            return asset;
        }
        catch (Exception ex)
        {
            return new Result<Asset>(ex);
        }
    }

    private static Result<bool> EnsureMutationsHavePersistedAssets(Mutation mutationNew, Mutation mutationToEdit)
    {
        if (mutationToEdit.Asset?.Id <= 0)
        {
            return new Result<bool>(new InvalidOperationException("The edited mutation has no persisted asset."));
        }

        if (mutationNew.Asset?.Id <= 0)
        {
            return new Result<bool>(new InvalidOperationException("The new mutation has no persisted asset."));
        }

        return true;
    }

    private static Asset? FindExistingAsset(PortfolioContext context, Mutation mutation)
    {
        if (mutation.Asset is null)
        {
            return null;
        }

        return context.Assets
            .Include(x => x.Coin)
            .Include(x => x.Account)
            .SingleOrDefault(x => EF.Functions.Collate(x.Coin.Symbol, "NOCASE") == mutation.Asset.Coin.Symbol
                && EF.Functions.Collate(x.Account.Name, "NOCASE") == mutation.Asset.Account.Name);
    }

    private static Mutation GetZeroFeeMutation(List<Mutation> mutationsToEdit)
    {
        return mutationsToEdit.SingleOrDefault(x => x.Type == TransactionKind.Fee && x.Qty == 0);
    }

    private static Result<Asset> InsufficientQuantityResult(Asset asset)
    {
        return new Result<Asset>(new InvalidOperationException(
            $"Transaction reversed! \r\nInsufficient quantity remains for {asset.Coin.Symbol} in {asset.Account.Name}."));
    }

    private static bool IsMutationModified(Mutation mutationNew, Mutation mutationToEdit)
    {
        return !(Math.Abs(mutationToEdit.Price - mutationNew.Price) < 1e-9 && Math.Abs(mutationToEdit.Qty - mutationNew.Qty) < 1e-9);
    }

    private static bool MutationsAreEqual(
    ICollection<Mutation> oldMutations,
    ICollection<Mutation> newMutations)
    {
        if (oldMutations is null
            || newMutations is null
            || oldMutations.Count != newMutations.Count)
        {
            return false;
        }

        var oldOrdered = oldMutations
            .OrderBy(x => x.Type)
            .ThenBy(x => x.Direction)
            .ThenBy(x => x.Asset.Coin.Id)
            .ThenBy(x => x.Asset.Account.Id)
            .ToList();

        var newOrdered = newMutations
            .OrderBy(x => x.Type)
            .ThenBy(x => x.Direction)
            .ThenBy(x => x.Asset.Coin.Id)
            .ThenBy(x => x.Asset.Account.Id)
            .ToList();

        for (var i = 0; i < oldOrdered.Count; i++)
        {
            var oldMutation = oldOrdered[i];
            var newMutation = newOrdered[i];

            if (oldMutation.Type != newMutation.Type
                || oldMutation.Direction != newMutation.Direction
                || Math.Abs(oldMutation.Qty - newMutation.Qty) > 1e-9
                || Math.Abs(oldMutation.Price - newMutation.Price) > 1e-9
                || oldMutation.Asset.Coin.Id != newMutation.Asset.Coin.Id
                || oldMutation.Asset.Account.Id != newMutation.Asset.Account.Id)
            {
                return false;
            }
        }

        return true;
    }

    private static void NormalizeMutationsForFee(List<Mutation> mutsNew, List<Mutation> mutsToEdit)
    {
        var feeNew = mutsNew.SingleOrDefault(x => x.Type == TransactionKind.Fee);
        var feeToEdit = mutsToEdit.SingleOrDefault(x => x.Type == TransactionKind.Fee);

        Mutation dummyMutation;
        if (feeNew != null && feeToEdit == null)
        {
            dummyMutation = (Mutation)CloneMutation(feeNew);
            dummyMutation.Qty = 0;
            mutsToEdit.Add(dummyMutation);
        }
        else if (feeNew == null && feeToEdit != null)
        {
            dummyMutation = (Mutation)CloneMutation(feeToEdit);
            dummyMutation.Qty = 0;
            mutsNew.Add(dummyMutation);
        }
    }

    private static void NormalizeSmallQuantity(Asset asset)
    {
        if (Math.Abs(asset.Qty) < 0.0001
            && asset.Coin is not null
            && asset.Coin.Price > 0
            && (asset.Coin.Price * Math.Abs(asset.Qty)) < 0.01)
        {
            asset.Qty = 0;
            asset.AverageCostPrice = 0;
        }
    }

    private static Result<Asset> RecalculateAsset(Mutation mutation, Asset asset)
    {
        try
        {
            switch (mutation.Direction.ToString())
            {
                case "In":
                    if ((asset.Qty + mutation.Qty) != 0) //** prevent divide by zero
                    {
                        asset.AverageCostPrice = ((asset.Qty * asset.AverageCostPrice) + (mutation.Qty * mutation.Price)) / (asset.Qty + mutation.Qty);
                        asset.Qty += mutation.Qty;
                    }
                    else
                    {
                        asset.AverageCostPrice = 0;
                        asset.Qty = 0;
                    }
                    break;

                case "Out":
                    //*** OUT flow does not affect the averageCostPrice of the remaining qty. So no calculation needed for this.
                    asset.Qty = SubtractQuantity(asset.Qty, mutation.Qty);

                    //*** if very small amount remains then set it to zero. Might be a precision failure
                    if (Math.Abs(asset.Qty) < 0.0001
                        && asset.Coin is not null
                        && asset.Coin.Price > 0
                        && (asset.Coin.Price * Math.Abs(asset.Qty)) < 0.01)
                    {
                        asset.Qty = 0;
                        asset.AverageCostPrice = 0;
                    }
                    if (asset.Qty < 0)
                    {
                        return new Result<Asset>(new InvalidOperationException($"Insufficient quantity for {asset.Coin.Symbol}."));
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            return new Result<Asset>(ex);
        }
        return asset;
    }

    private static Result<Asset> RecalculateEditedAsset(Asset asset, Mutation mutationNew, Mutation mutationToEdit)
    {
        switch (mutationNew.Direction)
        {
            case MutationDirection.In:
                ReverseIncomingMutation(asset, mutationToEdit);
                ApplyIncomingMutation(asset, mutationNew);
                break;

            case MutationDirection.Out:
                asset.Qty += mutationToEdit.Qty;
                asset.Qty = SubtractQuantity(asset.Qty, mutationNew.Qty);
                NormalizeSmallQuantity(asset);
                break;

            default:
                return asset;
        }

        return asset.Qty < 0
            ? InsufficientQuantityResult(asset)
            : asset;
    }

    private static void ReverseDeletedMutation(Asset asset, Mutation mutationToDelete)
    {
        switch (mutationToDelete.Direction)
        {
            case MutationDirection.In:
                ReverseIncomingMutationForDeletion(asset, mutationToDelete);
                break;

            case MutationDirection.Out:
                asset.Qty += mutationToDelete.Qty;
                break;
        }
    }

    private static void ReverseIncomingMutation(Asset asset, Mutation mutationToEdit)
    {
        if (SubtractQuantity(asset.Qty, mutationToEdit.Qty) != 0)
        {
            asset.AverageCostPrice = ((asset.Qty * asset.AverageCostPrice) - (mutationToEdit.Qty * mutationToEdit.Price)) / (asset.Qty - mutationToEdit.Qty);
            asset.Qty -= mutationToEdit.Qty;
            NormalizeSmallQuantity(asset);
            return;
        }

        asset.AverageCostPrice = 0;
        asset.Qty = 0;
    }

    private static void ReverseIncomingMutationForDeletion(Asset asset, Mutation mutationToDelete)
    {
        if (asset.Qty - mutationToDelete.Qty != 0)
        {
            asset.AverageCostPrice = ((asset.Qty * asset.AverageCostPrice) - (mutationToDelete.Qty * mutationToDelete.Price)) / (asset.Qty - mutationToDelete.Qty);
            asset.Qty = SubtractQuantity(asset.Qty, mutationToDelete.Qty);
            NormalizeSmallQuantity(asset);
            return;
        }

        asset.AverageCostPrice = 0;
        asset.Qty = 0;
    }

    private static async Task UpdateTransactionMetadataAsync(Transaction transactionNew, Transaction _transactionToEdit, PortfolioContext context)
    {
        //*** proccess only transaction info, no mutations
       
        var transactionToEdit = await context.Transactions
            .Include(x => x.Mutations)
            .SingleAsync(x => x.Id == _transactionToEdit.Id);

        transactionToEdit.Note = transactionNew.Note;
        transactionToEdit.TimeStamp = transactionNew.TimeStamp;

        context.Transactions.Update(transactionToEdit);
        await context.SaveChangesAsync();

        _transactionToEdit.Note = transactionNew.Note;
        _transactionToEdit.TimeStamp = transactionNew.TimeStamp;
    }

    private static Result<bool> ValidateDepositOrWithdrawal(List<Mutation> mutations, TransactionKind type)
    {
        if (mutations.Count != 1)
        {
            return new Result<bool>(new ArgumentException($"{type} must contain exactly one mutation."));
        }

        var expectedDirection = type == TransactionKind.Deposit
            ? MutationDirection.In
            : MutationDirection.Out;

        return mutations[0].Direction != expectedDirection
            ? new Result<bool>(new ArgumentException($"{type} has an invalid mutation direction."))
            : new Result<bool>(true);
    }

    private static Result<bool> ValidateFees(List<Mutation> mutations)
    {
        var fees = mutations.Where(x => x.Type == TransactionKind.Fee).ToList();

        if (fees.Count > 1)
        {
            return new Result<bool>(new ArgumentException("A transaction cannot contain more than one fee mutation."));
        }

        if (fees.Count == 0)
        {
            return new Result<bool>(true);
        }

        var fee = fees[0];

        if (fee.Direction != MutationDirection.Out)
        {
            return new Result<bool>(new ArgumentException("A fee mutation must have OUT direction."));
        }

        return fee.Qty <= 0
            ? new Result<bool>(new ArgumentException("A fee quantity must be greater than zero."))
            : new Result<bool>(true);
    }

    private static Result<bool> ValidateImmutableFields(Transaction transaction, Transaction original)
    {
        original.ExtractDetailsFromMutations();
        transaction.ExtractDetailsFromMutations();

        var originalDetails = original.Details;
        var editedDetails = transaction.Details;

        if (editedDetails is null)
        {
            return new Result<bool>(new ArgumentException("Edited transaction details are missing."));
        }

        if (originalDetails.TransactionType != editedDetails.TransactionType
            || originalDetails.CoinASymbol != editedDetails.CoinASymbol
            || originalDetails.CoinAName != editedDetails.CoinAName
            || originalDetails.CoinBSymbol != editedDetails.CoinBSymbol
            || originalDetails.CoinBName != editedDetails.CoinBName
            || originalDetails.AccountFrom != editedDetails.AccountFrom
            || originalDetails.AccountTo != editedDetails.AccountTo)
        {
            return new Result<bool>(new InvalidOperationException("Immutable transaction fields cannot be modified."));
        }

        return new Result<bool>(true);
    }

    private static Result<bool> ValidateMutationType(List<Mutation> mutations, TransactionKind type)
    {
        if (mutations.Any(x => x.Type == TransactionKind.Fee)
            && type != TransactionKind.Fee
            && type is not (TransactionKind.Buy or TransactionKind.Sell or TransactionKind.Convert or TransactionKind.Transfer))
        {
            return new Result<bool>(new ArgumentException("Fee is only valid on buy, sell, convert, or transfer transactions."));
        }

        switch (type)
        {
            case TransactionKind.Deposit:
            case TransactionKind.Withdraw:
                return ValidateDepositOrWithdrawal(mutations, type);

            case TransactionKind.Transfer:
                return ValidateTransfer(mutations);

            case TransactionKind.Buy:
            case TransactionKind.Sell:
            case TransactionKind.Convert:
                return ValidateTrade(mutations, type);

            case TransactionKind.Fee:
                return new Result<bool>(new ArgumentException("A transaction cannot contain only a fee mutation."));

            default:
                return new Result<bool>(true);
        }
    }

    private static Result<bool> ValidateTrade(List<Mutation> mutations, TransactionKind type)
    {
        var regularMutations = mutations.Where(x => x.Type != TransactionKind.Fee).ToList();
        var hasOneInAndOneOut = regularMutations.Count(x => x.Direction == MutationDirection.In) == 1
            && regularMutations.Count(x => x.Direction == MutationDirection.Out) == 1;

        if (regularMutations.Count != 2 || !hasOneInAndOneOut)
        {
            return new Result<bool>(new ArgumentException($"{type} must contain exactly one IN and one OUT mutation."));
        }

        return new Result<bool>(true);
    }

    private static Result<bool> ValidateTransaction(Transaction transaction, Transaction? original = null)
    {
        if (transaction is null || transaction.Mutations is null || transaction.Mutations.Count == 0)
        {
            return new Result<bool>(new ArgumentException("Transaction must contain at least one mutation."));
        }

        var mutations = transaction.Mutations.ToList();

        if (mutations.Any(x => x.Qty < 0))
        {
            return new Result<bool>(new ArgumentException("Mutation quantities cannot be negative."));
        }

        if (original is not null)
        {
            var immutableFieldsResult = ValidateImmutableFields(transaction, original);
            if (!immutableFieldsResult.IsSuccess)
            {
                return immutableFieldsResult;
            }
        }

        var type = mutations[0].Type;
        var typeResult = ValidateMutationType(mutations, type);
        if (!typeResult.IsSuccess)
        {
            return typeResult;
        }

        var feeResult = ValidateFees(mutations);
        if (!feeResult.IsSuccess)
        {
            return feeResult;
        }

        if (mutations.Any(x => x.Type != TransactionKind.Fee && x.Qty <= 0))
        {
            return new Result<bool>(new ArgumentException("Transaction mutation quantities must be greater than zero."));
        }

        return new Result<bool>(true);
    }

    private static Result<bool> ValidateTransfer(List<Mutation> mutations)
    {
        if (mutations.Count is < 2 or > 3)
        {
            return new Result<bool>(new ArgumentException("Transfer must contain two mutations and may contain one fee."));
        }

        var directions = mutations
            .Where(x => x.Type == TransactionKind.Transfer)
            .Select(x => x.Direction)
            .OrderBy(x => x);

        return !directions.SequenceEqual([MutationDirection.In, MutationDirection.Out])
            ? new Result<bool>(new ArgumentException("Transfer must contain one IN and one OUT mutation."))
            : new Result<bool>(true);
    }

    private async Task CreateMarketChartIfMissingAsync(Asset asset)
    {
        var suffix = asset.Coin.Name.Contains("_pre-listing") ? "-prelisting" : "";
        var fileName = Path.Combine(_appConstants.ChartsFolder, $"MarketChart_{asset.Coin.ApiId}{suffix}.json");

        if (!File.Exists(fileName))
        {
            await using FileStream createStream = File.Create(fileName);
        }
    }

    private async Task ProcessMutationAsync(PortfolioContext context, Mutation mutation)
    {
        var currentAsset = FindExistingAsset(context, mutation);

        if (currentAsset is not null)
        {
            mutation.Asset = RecalculateAsset(mutation, currentAsset)
                .Match(Succ: asset => asset, Fail: err => throw new Exception(err.Message, err));
            return;
        }

        mutation.Asset = CreateNewAsset(context, mutation)
            .Match(Succ: asset => asset, Fail: err => throw new Exception(err.Message, err));

        if (mutation.Asset is null)
        {
            return;
        }

        context.Assets.Add(mutation.Asset);
        await CreateMarketChartIfMissingAsync(mutation.Asset);
    }

    private readonly record struct TransactionEditComparison(bool MutationsChanged, bool NoteChanged, bool TimeStampChanged)
    {
        public bool HasChanges => MutationsChanged || NoteChanged || TimeStampChanged;
    }

    private void RejectChanges()
    {
        var context = Context;
        foreach (var entry in context.ChangeTracker.Entries())
        {
            switch (entry.State)
            {
                case EntityState.Modified:
                case EntityState.Deleted:
                    entry.State = EntityState.Modified; //Revert changes made to deleted entity.
                    entry.State = EntityState.Unchanged;
                    break;

                case EntityState.Added:
                    entry.State = EntityState.Detached;
                    break;
            }
        }
    }

    private async Task<Result<bool>> RemoveAssetsWithoutMutations()
    {
        var context = Context;
        context.ChangeTracker?.Clear();
        var result = 0;
        //*** Due to deletion of a transaction it could be that an asset (coin/account combi) doesn't have any mutations left.
        //*** In that case the qty for this coin in that specific account will also be zero and the asset can be removed as well
        try
        {
            var assetsWithoutMutations = await context.Assets
                .Include(m => m.Mutations)
                .Include(c => c.Coin)
                .Where(x => x.Mutations.Count == 0)
                .ToListAsync();
            if (assetsWithoutMutations != null)
            {
                foreach (var asset in assetsWithoutMutations)
                {
                    context.Assets.Remove(asset);
                    //*** if this assets coin does not exists in any other Asset having mutations, then set 'IsAsset' to false
                    var assetCoin = await context.Assets
                        .Where(x => x.Coin.Id == asset.Coin.Id && x.Mutations.Count > 0)
                        .ToListAsync();

                    if (assetCoin is null || assetCoin.Count == 0)
                    {
                        var coin = await context.Coins
                            .SingleAsync(x => x.Id == asset.Coin.Id);

                        coin.IsAsset = false;
                        context.Coins.Update(coin);
                    }
                }
                result = await context.SaveChangesAsync();
            }
        }
        catch (Exception ex)
        {
            RejectChanges();
            return new Result<bool>(ex);
        }
        finally
        {
            context.ChangeTracker?.Clear();
        }

        return result > 0;
    }

    private async Task<Result<Asset>> ReverseAndRecalculateAsset(Mutation mutationToDelete)
    {
        try
        {
            var asset = await Context.Assets
                .SingleAsync(x => x.Id == mutationToDelete.Asset.Id);

            ReverseDeletedMutation(asset, mutationToDelete);

            return asset.Qty < 0
                ? InsufficientQuantityResult(asset)
                : asset;
        }
        catch (Exception ex)
        {
            return new Result<Asset>(ex);
        }
    }

    private async Task<Result<Asset>> ReverseAndRecalculateAsset(Mutation mutationNew, Mutation mutationToEdit)
    {
        if (!EnsureMutationsHavePersistedAssets(mutationNew, mutationToEdit).IfFail(false))
        {
            return new Result<Asset>(new InvalidOperationException("Mutations cannot have non-persisted assets"));
        }

        try
        {
            var asset = await Context.Assets
                .SingleAsync(x => x.Id == mutationToEdit.Asset.Id);

            return RecalculateEditedAsset(asset, mutationNew, mutationToEdit);
        }
        catch (Exception ex)
        {
            return new Result<Asset>(ex);
        }
    }

    private async Task<Result<Asset>> ReverseAndRecalculateFee(Mutation mutationNew, Mutation mutationToEdit)
    {
        var hasPersistedAssets = EnsureMutationsHavePersistedAssets(mutationNew, mutationToEdit).IfFail(false);
        if (!hasPersistedAssets)
        {
            return new Result<Asset>(new InvalidOperationException($"Mutations cannot have non-persisted assets"));
        }

        var context = Context;
        Asset assetNew;
        try
        {
            if (mutationToEdit.Asset.Id != mutationNew.Asset.Id || Math.Abs(mutationToEdit.Qty - mutationNew.Qty) > 1e-9)
            {
                //*** FEE is always "OUT":
                //*** revert old
                var assetOld = await context.Assets
                    .SingleAsync(x => x.Id == mutationToEdit.Asset.Id);

                assetOld.Qty += mutationToEdit.Qty;
                //*** apply new

                assetNew = await context.Assets
                    .SingleAsync(x => EF.Functions.Collate(x.Coin.Symbol, "NOCASE") == mutationNew.Asset.Coin.Symbol 
                        && EF.Functions.Collate(x.Account.Name, "NOCASE") == mutationNew.Asset.Account.Name);

                assetNew.Qty = SubtractQuantity(assetNew.Qty, mutationNew.Qty);
                //*** if very small amount remains then set it to zero. Might be a precision failure
                if (Math.Abs(assetNew.Qty) < 0.0001 && assetNew.Coin is not null && assetNew.Coin.Price > 0 && (assetNew.Coin.Price * Math.Abs(assetNew.Qty)) < 0.01)
                {
                    assetNew.Qty = 0;
                    assetNew.AverageCostPrice = 0;
                }
                if (assetNew.Qty < 0)
                {
                    return new Result<Asset>(new InvalidOperationException($"Transaction reversed! \r\nInsufficient quantity remains for {assetNew.Coin.Symbol} in {assetNew.Account.Name}."));
                }
            }
            else //*** if nothing has changed then assure that 'assetNew' is set to its actual value instead of returning null
            {
                assetNew = await context.Assets
                    .SingleAsync(x => x.Id == mutationToEdit.Asset.Id);
            }
        }
        catch (Exception ex)
        {
            return new Result<Asset>(ex);
        }
        return assetNew;
    }

    private async Task UpdateMutationAndRecalculateAsset(Mutation mutationNew, Mutation mutationToEdit)
    {
        if (mutationToEdit.Type != TransactionKind.Fee)
        {
            mutationToEdit.Asset = (await ReverseAndRecalculateAsset(mutationNew, mutationToEdit))
                .Match(
                    Succ: asset => asset,
                    Fail: err => throw new Exception(err.Message, err)
                    );

            mutationToEdit.Qty = mutationNew.Qty;
            mutationToEdit.Price = mutationNew.Price;
        }
        else // if 'Fee'
        {
            mutationToEdit.Asset = (await ReverseAndRecalculateFee(mutationNew, mutationToEdit))
                .Match(Succ: asset => asset, Fail: err => throw new Exception(err.Message, err));
            mutationToEdit.Qty = mutationNew.Qty;
        }
    }


    private async Task EnsureTransactionDateIsCoveredByMarketChartsAsync(Transaction transaction)
    {
        var transactionDate = DateOnly.FromDateTime(transaction.TimeStamp);
        var earliestBackfillableDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-364);
        var context = Context;

        var charts = transaction.Mutations
            .Select(mutation =>
            {
                var coin = mutation.Asset.Coin;
                if (string.IsNullOrWhiteSpace(coin.ApiId))
                {
                    throw new InvalidOperationException($"Coin '{coin.Name}' has no CoinGecko API id.");
                }

                var suffix = coin.Name.Contains("_pre-listing") ? "-prelisting" : "";
                return new
                {
                    Coin = coin,
                    ChartId = coin.ApiId + suffix,
                    IsNewAsset = mutation.Direction == MutationDirection.In && FindExistingAsset(context, mutation) is null
                };
            })
            .GroupBy(item => item.ChartId, StringComparer.OrdinalIgnoreCase)
            .Select(group => new
            {
                Coin = group.First().Coin,
                ChartId = group.Key,
                IsNewAsset = group.All(item => item.IsNewAsset)
            });

        foreach (var item in charts)
        {
            var fileName = Path.Combine(_appConstants.ChartsFolder, $"MarketChart_{item.ChartId}.json");

            if (!File.Exists(fileName) && !item.IsNewAsset)
            {
                throw new FileNotFoundException($"MarketChart for {item.Coin.Name} was not found.", fileName);
            }

            decimal?[][]? prices = null;
            if (File.Exists(fileName) && new FileInfo(fileName).Length > 0)
            {
                await using var stream = File.OpenRead(fileName);
                prices = await System.Text.Json.JsonSerializer.DeserializeAsync<decimal?[][]>(stream);
            }

            if (prices is null || prices.Length == 0)
            {
                if (transactionDate < earliestBackfillableDate)
                {
                    throw new InvalidOperationException(
                        $"Transaction date {transactionDate:yyyy-MM-dd} is outside the 365-day history window that can be populated for {item.Coin.Name}.");
                }

                continue;
            }

            var firstAvailableDate = prices
                .Where(row => row is { Length: >= 2 } && row[0].HasValue && row[1].HasValue)
                .Select(row => DateOnly.FromDateTime(DateTime.UnixEpoch.AddMilliseconds((double)row[0]!.Value)))
                .DefaultIfEmpty(DateOnly.MinValue)
                .Min();

            if (firstAvailableDate == DateOnly.MinValue)
            {
                throw new InvalidDataException($"MarketChart for {item.Coin.Name} contains no usable price data.");
            }

            if (transactionDate < firstAvailableDate)
            {
                throw new InvalidOperationException(
                    $"Transaction date {transactionDate:yyyy-MM-dd} is before the first available " +
                    $"MarketChart date for {item.Coin.Name} ({firstAvailableDate:yyyy-MM-dd}). Anti-dating a transaction this far back in time is not allowed due to the limited historical data available.");
            }
        }
    }

    #endregion Private Methods
}