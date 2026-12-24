using CryptoPortfolioTracker.Models.Legacy;
using Microsoft.EntityFrameworkCore;
using System.Data.Common;
using System.Text.Json;

namespace CryptoPortfolioTracker.Services
{
    public interface IMigrationService
    {
        #region Public Methods

        Task AddPriceLevelsEmaToDatabase(PortfolioContext context);

        Task ApplyDatabaseMigrations(PortfolioContext context);

        Task CheckAvailableStablecoins(PortfolioContext context);

        Task MigrateGraphIfNeeded(string signature);

        Task RenameNarrative(PortfolioContext context, string oldName, string newName);

        Task RepairCoinIsAssetStatus(PortfolioContext context);

        #endregion Public Methods
    }

    public class MigrationService(IExchangeRateService exchangeRateService) : IMigrationService
    {
        #region Private Fields
        private const string InitialMigration = "20240402080313_initdb";
        private const string InitialProductVersion = "7.0.15";
        private readonly IExchangeRateService _exchangeRateService = exchangeRateService;

        #endregion Private Fields

        #region Private Properties

        private static ILogger Logger { get; set; } = Log.Logger.ForContext(Constants.SourceContextPropertyName, typeof(MigrationService).Name.PadRight(22));

        #endregion Private Properties

        #region Public Methods

        public static async Task<Graph> MigrateGraphDataV2ToV3(GraphV2 source, string signature)
        {
            ArgumentNullException.ThrowIfNull(source);

            var target = new Graph
            {
                Version = 3,
                GraphStatus = source.GraphStatus,
                IsModificationRequested = source.IsModificationRequested,
                ModifyFromDate = source.ModifyFromDate,
                Signature = signature,
                DataPointsPortfolio = source.DataPointsPortfolio?
                    .Select(x => new DataPoint
                    {
                        Date = x.Date,
                        ValueUsd = Math.Round(x.ValueUsd, 2, MidpointRounding.AwayFromZero),
                        ValueEur = Math.Round(x.ValueEur, 2, MidpointRounding.AwayFromZero)
                    })
                    .ToList() ?? [],

                DataPointsInFlow = source.DataPointsInFlow?
                    .Select(x => new DataPoint
                    {
                        Date = x.Date,
                        ValueUsd = Math.Round(x.ValueUsd, 2, MidpointRounding.AwayFromZero),
                        ValueEur = Math.Round(x.ValueEur, 2, MidpointRounding.AwayFromZero)
                    })
                    .ToList() ?? [],

                DataPointsOutFlow = source.DataPointsOutFlow?
                    .Select(x => new DataPoint
                    {
                        Date = x.Date,
                        ValueUsd = Math.Round(x.ValueUsd, 2, MidpointRounding.AwayFromZero),
                        ValueEur = Math.Round(x.ValueEur, 2, MidpointRounding.AwayFromZero)
                    })
                    .ToList() ?? []
            };

            return target;
        }

        public async Task AddPriceLevelsEmaToDatabase(PortfolioContext context)
        {
            if (context == null) return;
            context.ChangeTracker.Clear();

            try
            {
                var coinsWithoutEma = await context.Coins
                    .Where(coin => !coin.PriceLevels.Any(pl => pl.Type == PriceLevelType.Ema))
                    .ToListAsync();

                if (coinsWithoutEma.Count == 0) return;

                foreach (var coin in coinsWithoutEma)
                {
                    var priceLevel = new PriceLevel
                    {
                        Coin = coin,
                        Type = PriceLevelType.Ema,
                        Value = 0,
                        Note = string.Empty,
                        Status = PriceLevelStatus.NotWithinRange
                    };
                    coin.PriceLevels.Add(priceLevel);
                    context.Coins.Update(coin);
                }
                await context.SaveChangesAsync();
            }
            finally
            {
                context.ChangeTracker.Clear();
            }
        }

        public async Task ApplyDatabaseMigrations(PortfolioContext context)
        {
            // Repair legacy migration history before running EF migrations.
            await RepairInitialMigrationHistory(context);

            var pendingMigrations = await context.Database.GetPendingMigrationsAsync();

            if (pendingMigrations.Any())
            {
                await context.Database.MigrateAsync();

                var appliedMigrations = await context.Database.GetAppliedMigrationsAsync();
                var newlyApplied = appliedMigrations
                    .Where(m => pendingMigrations.Contains(m))
                    .ToList();
                foreach (var migration in newlyApplied)
                {
                    Logger?.Information("Applied Migrations {0}", migration);
                }
            }
            else
            {
                Logger?.Information("Database already up to date. No new migrations applied.");
            }
        }

        public async Task CheckAvailableStablecoins(PortfolioContext context)
        {
            var stablecoins = new[]
            {
                new { Name = "Tether", Symbol = "USDT", ApiId = "tether", ImageUri = "https://coin-images.coingecko.com/coins/images/325/small/Tether.png?1696501661",
                    About = "Tether (USDT) is a cryptocurrency with a value meant to mirror the value of the U.S. dollar. The idea was to create a stable cryptocurrency that can be used like digital dollars. Coins that serve this purpose of being a stable dollar substitute are called “stable coins.” Tether is the most popular stable coin and even acts as a dollar replacement on many popular exchanges! According to their site, Tether converts cash into digital currency, to anchor or “tether” the value of the coin to the price of national currencies like the US dollar, the Euro, and the Yen. Like other cryptos it uses blockchain. Unlike other cryptos, it is [according to the official Tether site] “100% backed by USD” (USD is held in reserve). The primary use of Tether is that it offers some stability to the otherwise volatile crypto space and offers liquidity to exchanges who can’t deal in dollars and with banks (for example to the sometimes controversial but leading exchange <a href=\"https://www.coingecko.com/en/exchanges/bitfinex\">Bitfinex</a>).\r\n\r\nThe digital coins are issued by a company called Tether Limited that is governed by the laws of the British Virgin Islands, according to the legal part of its website. It is incorporated in Hong Kong. It has emerged that Jan Ludovicus van der Velde is the CEO of cryptocurrency exchange Bitfinex, which has been accused of being involved in the price manipulation of bitcoin, as well as tether. Many people trading on exchanges, including Bitfinex, will use tether to buy other cryptocurrencies like bitcoin. Tether Limited argues that using this method to buy virtual currencies allows users to move fiat in and out of an exchange more quickly and cheaply. Also, exchanges typically have rocky relationships with banks, and using Tether is a way to circumvent that.\r\n\r\nUSDT is fairly simple to use. Once on exchanges like <a href=\"https://www.coingecko.com/en/exchanges/poloniex\">Poloniex</a> or Bittrex, it can be used to purchase Bitcoin and other cryptocurrencies. It can be easily transferred from an exchange to any Omni Layer enabled wallet. Tether has no transaction fees, although external wallets and exchanges may charge one. In order to convert USDT to USD and vise versa through the Tether.to Platform, users must pay a small fee. Buying and selling Tether for Bitcoin can be done through a variety of exchanges like the ones mentioned previously or through the Tether.to platform, which also allows the conversion between USD to and from your bank account." },
                new { Name = "USD Coin", Symbol = "USDC", ApiId = "usd-coin", ImageUri = "https://coin-images.coingecko.com/coins/images/6319/small/USDC.png?1769615602",
                    About = "USDC is a fully collateralized US dollar stablecoin. USDC is the bridge between dollars and trading on cryptocurrency exchanges. The technology behind CENTRE makes it possible to exchange value between people, businesses and financial institutions just like email between mail services and texts between SMS providers. We believe by removing artificial economic borders, we can create a more inclusive global economy." },
                new { Name = "Euro Coin", Symbol = "EURC", ApiId = "euro-coin", ImageUri = "https://coin-images.coingecko.com/coins/images/26045/small/EURC.png?1769615705" ,
                    About = "Euro Coin is a stablecoin issued by Circle under the same reserve model as USD Coin (USDC). It is designed to be stable and 100% backed by euros held in euro denominated banking accounts. An Euro Coin (EUROC) will be redeemable 1:1 for the euro currency." },
                new { Name = "Euro CoinVertible", Symbol = "EURCV", ApiId = "societe-generale-forge-eurcv", ImageUri = "https://coin-images.coingecko.com/coins/images/33415/small/eurcv_%281%29.png?1701752017",
                    About = "EUR CoinVertible (EURCV) is a euro-pegged stablecoin issued by Société Générale–FORGE, designed to maintain a 1:1 value with the euro. It is a MiCA-compliant e-money token backed by segregated euro-denominated reserves."},
                new { Name = "EURI", Symbol = "EURI", ApiId = "euri", ImageUri = "https://example.com/euri.png",
                    About = "" },
                new { Name = "EURE", Symbol = "EURE", ApiId = "eure", ImageUri = "https://example.com/eure.png",
                    About = "" },
                new { Name = "EUROP", Symbol = "EUROP", ApiId = "europ", ImageUri = "https://example.com/europ.png",
                    About = "" }
            };

            if (context == null) return;

            var scNarrative = await context.Narratives.FirstOrDefaultAsync(n => n.Name == "Stablecoin");

            foreach (var sc in stablecoins)
            {
                var coin = await context.Coins.FirstOrDefaultAsync(c => c.Symbol == sc.Symbol);
                if (coin == null)
                {
                    // Only add required stablecoins
                    if (sc.Symbol == "USDT" || sc.Symbol == "USDC" || sc.Symbol == "EURC" || sc.Symbol == "EURCV")
                    {
                        coin = new Coin
                        {
                            Name = sc.Name,
                            Symbol = sc.Symbol,
                            ApiId = sc.ApiId,
                            IsAsset = false,
                            Narrative = scNarrative,
                            About = sc.About
                        };
                        context.Coins.Add(coin);
                    }
                }
                else
                {
                    if (coin.Narrative != scNarrative)
                    {
                        coin.Narrative = scNarrative;
                        context.Coins.Update(coin);
                    }
                }
            }
            await context.SaveChangesAsync();
        }

        public async Task<Graph> MigrateGraphDataV1ToV3(GraphV1 source, string signature)
        {
            ArgumentNullException.ThrowIfNull(source);

            DateOnly startDate = source.DataPointsPortfolio.MinBy(x => x.Date)?.Date ?? DateOnly.MinValue;
            await _exchangeRateService.LoadDailyExchangeRates(startDate.ToDateTime(TimeOnly.MinValue));

            var target = new Graph
            {
                Version = 2,
                GraphStatus = source.GraphStatus,
                IsModificationRequested = source.IsModificationRequested,
                ModifyFromDate = source.ModifyFromDate,
                Signature = signature,
                DataPointsPortfolio = source.DataPointsPortfolio?
                    .Select(x => new DataPoint
                    {
                        Date = x.Date,
                        ValueUsd = Math.Round(x.Value, 2, MidpointRounding.AwayFromZero),
                        ValueEur = Math.Round(x.Value / (_exchangeRateService.TryGetDailyRate(x.Date, out var rate) ? rate : 1), 2, MidpointRounding.AwayFromZero)
                    })
                    .ToList() ?? [],

                DataPointsInFlow = source.DataPointsInFlow?
                    .Select(x => new DataPoint
                    {
                        Date = x.Date,
                        ValueUsd = Math.Round(x.Value, 2, MidpointRounding.AwayFromZero),
                        ValueEur = Math.Round(x.Value / (_exchangeRateService.TryGetDailyRate(x.Date, out var rate) ? rate : 1), 2, MidpointRounding.AwayFromZero)
                    })
                    .ToList() ?? [],

                DataPointsOutFlow = source.DataPointsOutFlow?
                    .Select(x => new DataPoint
                    {
                        Date = x.Date,
                        ValueUsd = Math.Round(x.Value, 2, MidpointRounding.AwayFromZero),
                        ValueEur = Math.Round(x.Value / (_exchangeRateService.TryGetDailyRate(x.Date, out var rate) ? rate : 1), 2, MidpointRounding.AwayFromZero)
                    })
                    .ToList() ?? []
            };

            return target;
        }

        public async Task MigrateGraphIfNeeded(string signature)
        {
            //*** check/read only Version to see if migration is needed.
            var fileName = System.IO.Path.Combine(AppConstants.PortfoliosPath, signature, "graph.json");

            if (!File.Exists(fileName)) { return; }

            try
            {
                var json = await File.ReadAllTextAsync(fileName);
                using var doc = JsonDocument.Parse(json);

                if (doc.RootElement.TryGetProperty("Version", out var version))
                {
                    switch (version.GetInt32())
                    {
                        case < 2:
                            await MigrateGraphV1ToV3(fileName, signature);
                            break;

                        case 2:
                            // Already up to date
                            await MigrateGraphV2ToV3(fileName, signature);
                            break;

                        case 3:
                            // Already up to date
                            break;
                    }
                }
                else //*** Version field not found at all
                {
                    await MigrateGraphV1ToV3(fileName, signature);
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Failed to migrate Graph data to version 2");
            }
        }

        public async Task RenameNarrative(PortfolioContext context, string oldName, string newName)
        {
            if (context == null) return;

            var narrative = await context.Narratives.FirstOrDefaultAsync(n => n.Name == oldName);
            if (narrative != null)
            {
                narrative.Name = newName;
                await context.SaveChangesAsync();
            }
        }

        public async Task RepairCoinIsAssetStatus(PortfolioContext context)
        {
            if (context == null) return;
            context.ChangeTracker.Clear();

            try
            {
                var coins = await context.Coins.ToListAsync();

                foreach (var coin in coins)
                {
                    var isAsset = await context.Assets.AnyAsync(a => a.Coin.ApiId == coin.ApiId);
                    if (coin.IsAsset != isAsset)
                    {
                        coin.IsAsset = isAsset;
                        context.Update(coin);
                    }
                }
                await context.SaveChangesAsync();
            }
            finally
            {
                context.ChangeTracker.Clear();
            }
        }

        #endregion Public Methods

        #region Private Methods

        private static async Task LoadGraphDataFromJson(string fileName, Func<FileStream, Task> processStream)
        {
            if (File.Exists(fileName))
            {
                try
                {
                    using FileStream openStream = File.OpenRead(fileName);
                    await processStream(openStream);
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, "Failed to de-serialize data from {0}", fileName);
                }
            }
        }

        private static async Task MigrateGraphV2ToV3(string fileName, string signature)
        {
            var graphV2 = new GraphV2();

            await LoadGraphDataFromJson(fileName, async stream =>
            {
                graphV2 = await System.Text.Json.JsonSerializer.DeserializeAsync<GraphV2>(stream);
                Logger.Information("Graph data de-serialized successfully ({0} data points)", graphV2?.DataPointsPortfolio.Count);
            });

            if (graphV2 != null)
            {
                var graphV3 = await MigrateGraphDataV2ToV3(graphV2, signature);
                await SaveGraphDataToJson(graphV3, fileName);
                Logger.Information("Graph data successfully migrated to version 3");
            }
        }

        private static async Task SaveGraphDataToJson(Graph graph, string fileName)
        {
            try
            {
                //*** make a copy of the original file to V1 file
                if (File.Exists(fileName))
                {
                    File.Copy(fileName, fileName.Replace("graph", "graphV1"), true);
                }

                //*** Serialize new graph class (with new DataPoint definition)
                await using FileStream createStream = File.Create(fileName);
                await System.Text.Json.JsonSerializer.SerializeAsync(createStream, graph);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Failed to serialize Graph data");
            }
        }

        private async Task MigrateGraphV1ToV3(string fileName, string signature)
        {
            var graphV1 = new GraphV1();

            await LoadGraphDataFromJson(fileName, async stream =>
            {
                graphV1 = await System.Text.Json.JsonSerializer.DeserializeAsync<GraphV1>(stream);
                Logger.Information("Graph data de-serialized successfully ({0} data points)", graphV1?.DataPointsPortfolio.Count);
            });

            if (graphV1 != null)
            {
                var graphV2 = await MigrateGraphDataV1ToV3(graphV1, signature);
                await SaveGraphDataToJson(graphV2, fileName);
                Logger.Information("Graph data successfully migrated to version 3");
            }
        }


        

        //private async Task RepairInitialMigrationHistory(PortfolioContext context)
        //{
        //    var appliedMigrations = await context.Database
        //        .GetAppliedMigrationsAsync();

        //    if (appliedMigrations.Contains(InitialMigration))
        //        return;

        //    var connection = context.Database.GetDbConnection();

        //    await connection.OpenAsync();

        //    try
        //    {
        //        var requiredTables = new[]
        //        {
        //            "Accounts",
        //            "Coins",
        //            "Transactions",
        //            "Assets",
        //            "Mutations"
        //        };

        //        var existingTables = new List<string>();

        //        foreach (var table in requiredTables)
        //        {
        //            await using var command = connection.CreateCommand();

        //            command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=$table;";

        //            var parameter = command.CreateParameter();
        //            parameter.ParameterName = "$table";
        //            parameter.Value = table;
        //            command.Parameters.Add(parameter);

        //            var result = await command.ExecuteScalarAsync();

        //            if (Convert.ToInt32(result) > 0)
        //                existingTables.Add(table);
        //        }

        //        if (existingTables.Count == 0)
        //            return;

        //        if (existingTables.Count != requiredTables.Length)
        //        {
        //            throw new InvalidOperationException(
        //                "The database contains an incomplete initial schema. " +
        //                "Automatic migration was stopped to protect existing data.");
        //        }

        //        // Register initdb as already applied.
        //        await using var insertCommand = connection.CreateCommand();

        //        insertCommand.CommandText = """
        //                                    INSERT INTO "__EFMigrationsHistory"
        //                                        ("MigrationId", "ProductVersion")
        //                                    VALUES
        //                                        ($migrationId, '10.0.15');
        //                                    """;

        //        var migrationParameter = insertCommand.CreateParameter();
        //        migrationParameter.ParameterName = "$migrationId";
        //        migrationParameter.Value = InitialMigration;
        //        insertCommand.Parameters.Add(migrationParameter);

        //        await insertCommand.ExecuteNonQueryAsync();
        //    }
        //    finally
        //    {
        //        await connection.CloseAsync();
        //    }
        //}

      

        private static readonly Dictionary<string, string[]> InitialSchema =
            new()
            {
                ["Accounts"] =
                [
                    "Id", "Name", "About"
                ],
                ["Coins"] =
                [
                    "Id", "ApiId", "Name", "Symbol", "Rank", "ImageUri", "Price", "Ath", "Change52Week", "Change1Month", "MarketCap", "About", "Change24Hr", "Note", "IsAsset"
                ],
                ["Transactions"] =
                [
                    "TransactionId", "TimeStamp", "Note"
                ],
                ["Assets"] =
                [
                    "Id", "Qty", "AverageCostPrice", "RealizedPnL", "CoinId", "AccountId"
                ],
                ["Mutations"] =
                [
                    "Id", "Type", "Qty", "Price", "Direction", "AssetId", "TransactionId"
                ]
            };

        private async Task RepairInitialMigrationHistory(PortfolioContext context)
        {
            var connection = context.Database.GetDbConnection();

            await context.Database.OpenConnectionAsync();

            try
            {
                // Check whether the EF migration history table exists.
                bool historyExists = await TableExists(connection, "__EFMigrationsHistory");

                var appliedMigrations = new HashSet<string>();

                if (historyExists)
                {
                    await using var command = connection.CreateCommand();

                    command.CommandText = """SELECT "MigrationId" FROM "__EFMigrationsHistory";""";

                    await using var reader = await command.ExecuteReaderAsync();

                    while (await reader.ReadAsync())
                        appliedMigrations.Add(reader.GetString(0));
                }

                // Initial migration is already registered.
                if (appliedMigrations.Contains(InitialMigration))
                    return;

                // Check the original database tables.
                var existingTables = new HashSet<string>();

                foreach (var table in InitialSchema.Keys)
                {
                    if (await TableExists(connection, table))
                        existingTables.Add(table);
                }

                // No original tables exist.
                if (existingTables.Count == 0)
                {
                    if (appliedMigrations.Count > 0)
                    {
                        throw new InvalidOperationException("Migration history exists, but the original database tables are missing.");
                    }

                    return;
                }

                // Some, but not all, original tables exist.
                if (existingTables.Count != InitialSchema.Count)
                {
                    throw new InvalidOperationException("The database contains an incomplete initial schema. " + "Automatic migration was stopped to protect existing data.");
                }

                // Verify that all expected columns exist.
                foreach (var (table, expectedColumns) in InitialSchema)
                {
                    var actualColumns = await GetTableColumns(connection, table);

                    var missingColumns = expectedColumns
                        .Except(actualColumns)
                        .ToArray();

                    if (missingColumns.Length > 0)
                    {
                        throw new InvalidOperationException(
                            $"Table '{table}' is missing expected columns: " + $"{string.Join(", ", missingColumns)}");
                    }
                }

                // The original schema exists, but initdb is not registered.
                // Register it as applied without executing its Up() method.
                await using var transaction = await connection.BeginTransactionAsync();

                try
                {
                    if (!historyExists)
                    {
                        await using var createCommand = connection.CreateCommand();
                        createCommand.Transaction = transaction;

                        createCommand.CommandText = """
                                                        CREATE TABLE "__EFMigrationsHistory" (
                                                            "MigrationId" TEXT NOT NULL
                                                                CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY,
                                                            "ProductVersion" TEXT NOT NULL
                                                        );
                                                        """;

                        await createCommand.ExecuteNonQueryAsync();
                    }

                    await using var insertCommand = connection.CreateCommand();
                    insertCommand.Transaction = transaction;

                    insertCommand.CommandText = """
                                                INSERT INTO "__EFMigrationsHistory"
                                                    ("MigrationId", "ProductVersion")
                                                VALUES
                                                    ($migrationId, $productVersion);
                                                """;

                    var migrationParameter = insertCommand.CreateParameter();
                    migrationParameter.ParameterName = "$migrationId";
                    migrationParameter.Value = InitialMigration;
                    insertCommand.Parameters.Add(migrationParameter);

                    var versionParameter = insertCommand.CreateParameter();
                    versionParameter.ParameterName = "$productVersion";
                    versionParameter.Value = InitialProductVersion;
                    insertCommand.Parameters.Add(versionParameter);

                    await insertCommand.ExecuteNonQueryAsync();

                    await transaction.CommitAsync();

                    Logger?.Information(
                        "Repaired migration history: registered {0} as applied.",
                        InitialMigration);
                }
                catch
                {
                    await transaction.RollbackAsync();
                    throw;
                }
            }
            finally
            {
                await context.Database.CloseConnectionAsync();
            }
        }

        private static async Task<bool> TableExists( DbConnection connection, string tableName)
        {
            await using var command = connection.CreateCommand();

            command.CommandText = """
                                    SELECT COUNT(*)
                                    FROM sqlite_master
                                    WHERE type = 'table' AND name = $tableName;
                                    """;

            var parameter = command.CreateParameter();
            parameter.ParameterName = "$tableName";
            parameter.Value = tableName;
            command.Parameters.Add(parameter);

            var result = await command.ExecuteScalarAsync();

            return Convert.ToInt32(result) > 0;
        }

        private static async Task<HashSet<string>> GetTableColumns( DbConnection connection, string tableName)
        {
            await using var command = connection.CreateCommand();

            // tableName comes exclusively from our static InitialSchema dictionary.
            command.CommandText = $"PRAGMA table_info(\"{tableName}\");";

            var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            await using var reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
                columns.Add(reader.GetString(1));

            return columns;
        }


        #endregion Private Methods
    }
}