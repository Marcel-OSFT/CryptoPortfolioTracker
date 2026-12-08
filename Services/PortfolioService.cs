using CommunityToolkit.Mvvm.Messaging;
using LanguageExt;
using LanguageExt.Common;
using Microsoft.EntityFrameworkCore;
using System.Collections.ObjectModel;
using System.IO.Compression;
using System.Text.Json;

namespace CryptoPortfolioTracker.Services
{
    /// <summary>
    /// Invoked when the application is launched.
    /// Needs to call InitializeAsync to get the portfolios and connect to the database.
    /// </summary>
    public partial class PortfolioService(IPortfolioContextFactory contextFactory, IUpdateContextFactory updateContextFactory, IMigrationService migrationService, IMessenger messenger, Settings appSettings, IAppState appState) : ObservableObject
    {
        #region Private Fields

        private static readonly JsonSerializerOptions _jsonSerializerOptions = new() { WriteIndented = true };
        private readonly Settings _appSettings = appSettings;
        private readonly IAppState _appState = appState;
        private readonly IPortfolioContextFactory _contextFactory = contextFactory;
        private readonly IMessenger _messenger = messenger;
        private readonly IMigrationService _migrationService = migrationService;
        private readonly IUpdateContextFactory _updateContextFactory = updateContextFactory;
        private IGraphUpdateService _graphUpdateService = null;
        private IPriceUpdateService _priceUpdateService = null;
        [ObservableProperty] public partial PortfolioContext Context { get; set; }
        [ObservableProperty] public partial Portfolio CurrentPortfolio { get; set; }
        [ObservableProperty] public partial UpdateContext UpdateContext { get; set; }
        private ObservableCollection<Portfolio> Portfolios = [];

        #endregion Private Fields

        #region Public Properties

        public bool IsInitialPortfolioLoaded { get; private set; } = false;

        #endregion Public Properties

        #region Private Properties

        private static ILogger Logger { get; set; } = Log.Logger.ForContext(Constants.SourceContextPropertyName, typeof(PortfolioService).Name.PadRight(22));

        #endregion Private Properties

        #region Public Methods


        public static async Task<Either<Error, Portfolio>> AddDuressPortfolio()
        {
            try
            {
                var portfolio = new Portfolio
                {
                    Name = "Default Portfolio",
                    Signature = AppConstants.DefaultDuressPortfolioGuid
                };

                var path = Path.Combine(AppConstants.PortfoliosPath, portfolio.Signature);
                var backupPath = Path.Combine(path, AppConstants.BackupFolder);

                MkOsft.DirectoryCreate(backupPath);
                SavePidToJson(portfolio, true);
                return portfolio;
            }
            catch (Exception ex)
            {
                return Error.New(ex);
            }
        }

        public static Result<bool> DeleteRestorePoint(string portfolioSignature, string fileName)
        {
            if (portfolioSignature == string.Empty || fileName == string.Empty)
            {
                return new Result<bool>(false);
            }

            try
            {
                var backupPath = Path.Combine(AppConstants.PortfoliosPath, portfolioSignature, AppConstants.BackupFolder);
                var filePath = Path.Combine(backupPath, fileName);
                if (File.Exists(filePath))
                {
                    File.Delete(filePath);
                    return true;
                }
                return false;
            }
            catch (Exception ex)
            {
                Logger.Warning($"Failed to remove restore point {fileName} from portfolio {portfolioSignature}");
                return new Result<bool>(ex);
            }
        }

        public static ObservableCollection<Backup> GetBackups(string portfolioSignature)
        {
            List<Backup> backups = [];
            var backupPath = Path.Combine(AppConstants.PortfoliosPath, portfolioSignature, AppConstants.BackupFolder);
            if (Directory.Exists(backupPath))
            {
                var files = Directory.GetFiles(backupPath, $"*.{AppConstants.ExtentionBackup}");
                foreach (var file in files)
                {
                    var backup = new Backup { FileName = Path.GetFileName(file), BackupDate = File.GetCreationTime(file) };
                    backups.Add(backup);
                }
                return [with([.. backups.OrderByDescending(x => x.BackupDate)])];
            }
            else
            {
                return [];
            }
        }

        /// <summary>
        /// Creates a backup of the specified portfolio by copying its database and related files to a temporary folder,
        /// then compressing the folder into a zip file.
        /// </summary>
        /// <param name="portfolioSignature">The unique identifier of the portfolio to back up.</param>
        /// <param name="fileName">Full path and name of the backup file to create.</param>
        /// <returns>
        /// An Either type containing an Error if the operation fails, or a boolean value indicating success.
        /// </returns>
        public static Either<Error, bool> SaveBackup(string portfolioSignature, string fileName)
        {
            try
            {
                var tempWithSignatureFolder = Path.Combine(AppConstants.PortfoliosPath, "Temp", portfolioSignature);
                var tempFolder = Path.Combine(AppConstants.PortfoliosPath, "Temp");
                var dbFile = Path.Combine(AppConstants.PortfoliosPath, portfolioSignature, AppConstants.DbName);
                var pidFile = Path.Combine(AppConstants.PortfoliosPath, portfolioSignature, "pid.json");
                var graphFile = Path.Combine(AppConstants.PortfoliosPath, portfolioSignature, "graph.json");

                MkOsft.DirectoryCreate(tempFolder, true);
                MkOsft.DirectoryCreate(tempWithSignatureFolder, true);

                MkOsft.FileCopy(dbFile, tempWithSignatureFolder);
                MkOsft.FileCopy(graphFile, tempWithSignatureFolder);
                MkOsft.FileCopy(pidFile, tempWithSignatureFolder);

                Directory.CreateDirectory(AppConstants.ChartsFolder); //ensure folder is present
                MkOsft.DirectoryCopy(AppConstants.ChartsFolder, Path.Combine(tempFolder, "MarketCharts"), true);

                //first create tempZipFile to avoid the exception of the file already exists
                //then move it
                string tempZipPath = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".bak");
                ZipFile.CreateFromDirectory(tempFolder, tempZipPath);
                File.Move(tempZipPath, fileName, true);

                Directory.Delete(tempFolder, true);
            }
            catch (Exception ex)
            {
                return Error.New(ex);
            }
            return true;
        }

        /// <summary>
        /// Creates a restore point of the specified portfolio by copying its database and related files to a temporary folder,
        /// then compressing the folder into a zip file.
        /// </summary>
        /// <param name="portfolioSignature">The unique identifier of the portfolio to back up.</param>
        /// <param name="backupName">The name of the backup file to create, without the path.</param>
        /// <returns>
        /// An Either type containing an Error if the operation fails, or a boolean value indicating success.
        /// </returns>
        public static Either<Error, bool> SaveRestorePoint(string portfolioSignature, string backupName)
        {
            try
            {
                var tempWithSignatureFolder = Path.Combine(AppConstants.PortfoliosPath, "Temp", portfolioSignature);
                var tempFolder = Path.Combine(AppConstants.PortfoliosPath, "Temp");
                var dbFile = Path.Combine(AppConstants.PortfoliosPath, portfolioSignature, AppConstants.DbName);
                var graphFile = Path.Combine(AppConstants.PortfoliosPath, portfolioSignature, "graph.json");
                var backupFolder = Path.Combine(AppConstants.PortfoliosPath, portfolioSignature, AppConstants.BackupFolder);

                MkOsft.DirectoryCreate(tempFolder, true);
                MkOsft.DirectoryCreate(tempWithSignatureFolder, true);

                MkOsft.FileCopy(dbFile, tempWithSignatureFolder);
                MkOsft.FileCopy(graphFile, tempWithSignatureFolder);

                Directory.CreateDirectory(AppConstants.ChartsFolder); //ensure folder is present
                MkOsft.DirectoryCopy(AppConstants.ChartsFolder, Path.Combine(tempFolder, "MarketCharts"), true);

                //first create tempZipFile to avoid the exception of the file already exists
                //then move it
                string tempZipPath = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".cpt");
                ZipFile.CreateFromDirectory(tempFolder, tempZipPath);
                File.Move(tempZipPath, Path.Combine(backupFolder, backupName), true);

                Directory.Delete(tempFolder, true);
            }
            catch (Exception ex)
            {
                return Error.New(ex);
            }
            return true;
        }

        public async Task<Either<Error, bool>> AddPortfolio(Portfolio portfolio, bool needNewSignature = true)
        {
            try
            {
                if (portfolio != null)
                {
                    if (portfolio.Signature == string.Empty || needNewSignature)
                    {
                        portfolio.Signature = Guid.NewGuid().ToString();
                    }
                    var path = Path.Combine(AppConstants.PortfoliosPath, portfolio.Signature);
                    var backupPath = Path.Combine(path, AppConstants.BackupFolder);

                    MkOsft.DirectoryCreate(backupPath);
                    SavePidToJson(portfolio, true);

                    Portfolios.Add(portfolio);
                    await SavePortfoliosToJson();
                }
                return true;
            }
            catch (Exception ex)
            {
                return Error.New(ex);
            }
        }

        public async Task<Either<Error, bool>> Connect(Portfolio portfolio)
        {
            try
            {
                var relativePath = Path.GetRelativePath(AppConstants.AppDataPath, Path.Combine(AppConstants.PortfoliosPath, portfolio.Signature, AppConstants.DbName));
                Context = _contextFactory.Create($"Data Source=|DataDirectory|{relativePath}");
                UpdateContext = _updateContextFactory.Create($"Data Source=|DataDirectory|{relativePath}");

                await CheckDatabase(portfolio.Signature);
                ////*** here is the location to add migrations
                ////*** database related migrations goes inside CheckDatabase()
                return true;
            }
            catch (Exception ex)
            {
                return Error.New(ex);
            }
        }

        public Task<Either<Error, bool>> ConnectUpdateContext(Portfolio portfolio)
        {
            try
            {
                var relativePath = Path.GetRelativePath(AppConstants.AppDataPath, Path.Combine(AppConstants.PortfoliosPath, portfolio.Signature, AppConstants.DbName));
                UpdateContext = _updateContextFactory.Create($"Data Source=|DataDirectory|{relativePath}");
                Logger.Information($"UpdateContext Connected to {portfolio.Signature}");
                return Task.FromResult<Either<Error, bool>>(true);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"Failed to connect UpdateContext to {portfolio.Signature}");
                return Task.FromResult<Either<Error, bool>>(Error.New(ex));
            }
        }

        public async Task<Either<Error, bool>> DeletePortfolio(Portfolio portfolio)
        {
            try
            {
                if (portfolio != null)
                {
                    var path = Path.Combine(AppConstants.PortfoliosPath, portfolio.Signature);
                    MkOsft.DirectoryDelete(path, true);
                    Portfolios.Remove(portfolio);
                    await SavePortfoliosToJson();
                }
                return true;
            }
            catch (Exception ex)
            {
                return Error.New(ex);
            }
        }

        public Either<Error, bool> Disconnect()
        {
            try
            {
                Context?.Database.CloseConnection();
                Context?.Dispose();
                Context = null;

                UpdateContext?.Database.CloseConnection();
                UpdateContext?.Dispose();
                UpdateContext = null;

                // Force garbage collection to ensure all objects are released
#pragma warning disable S1215
                GC.Collect();
                GC.WaitForPendingFinalizers();
#pragma warning restore S1215
                Logger.Information("Disconnected from the database.");
                return true;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Failed to disconnect from the database.");
                return Error.New(ex);
            }
        }

        public Either<Error, bool> DisconnectUpdateContext()
        {
            try
            {
                UpdateContext?.Database.CloseConnection();
                UpdateContext?.Dispose();
                UpdateContext = null;

#pragma warning disable S1215
                GC.Collect();
                GC.WaitForPendingFinalizers();
#pragma warning restore S1215
                Logger.Information($"UpdateContext Disconnected");
                return true;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Failed to disconnect UpdateContext.");
                return Error.New(ex);
            }
        }

        public bool DoesPortfolioNameExist(string name)
        {
            try
            {
                string normalizedName = MkOsft.NormalizeName(name);
                return Portfolios.Any(x => x.Name.Equals(normalizedName, StringComparison.OrdinalIgnoreCase));
            }
            catch (Exception)
            {
                return false;
            }
        }

        public Portfolio? GetCurrentPortfolio()
        {
            return CurrentPortfolio;
        }

        public async Task<Portfolio> GetDuressPortfolio()
        {
            var duressPortfolio = new Portfolio
            {
                Name = "Default Portfolio",
                Signature = AppConstants.DefaultDuressPortfolioGuid
            };
            try
            {
                // Build the expected duress portfolio path
                var duressPath = Path.Combine(AppConstants.PortfoliosPath, AppConstants.DefaultDuressPortfolioGuid);

                // Check if the directory exists (i.e., the duress portfolio exists on disk)
                if (!Directory.Exists(duressPath))
                {
                    _ = await AddDuressPortfolio();
                }
                return duressPortfolio;
            }
            catch (Exception ex)
            {
                Logger?.Error(ex, "Failed to get or create duress portfolio.");
                // Return a default Portfolio object in case of error
                return duressPortfolio;
            }
            finally
            {
                Portfolios.Add(duressPortfolio);
            }
        }

        public Task<ObservableCollection<Portfolio>> GetPortfolios()
        {
            return Task.FromResult(Portfolios);
        }

        /// <summary>
        /// Gets the available Portfolios and connects to the Database
        /// </summary>
        public async Task InitializeAsync()
        {
            if (!App.IsDuressMode)
            {
                await LoadPortfolios();
                IsInitialPortfolioLoaded = await LoadInitialPortfolio();
            }
            else
            {
                Portfolios = [];
                IsInitialPortfolioLoaded = await LoadInitialPortfolio();
            }

            //*** here is the location to add migrations
            //*** database related migrations goes inside CheckDatabase()
            AddSuffixToMarketChartsIfNeeded();
            await _migrationService.MigrateGraphIfNeeded(CurrentPortfolio.Signature);

            //*** start services
            _graphUpdateService = App.Container.GetService<IGraphUpdateService>();

            _priceUpdateService = App.Container.GetService<IPriceUpdateService>();
        }

        public async Task<Either<Error, bool>> RenamePortfolio(Portfolio oldPortfolio, Portfolio newPortfolio)
        {
            try
            {
                var portfolio = Portfolios.FirstOrDefault(p => p.Name.Equals(oldPortfolio.Name, StringComparison.OrdinalIgnoreCase));
                if (portfolio != null)
                {
                    portfolio.Name = newPortfolio.Name;
                    await SavePortfoliosToJson();
                    SavePidToJson(portfolio, true);

                    // Notify the UI that the collection has changed
                    var index = Portfolios.IndexOf(portfolio);
                    Portfolios.RemoveAt(index);
                    Portfolios.Insert(index, portfolio);

                    //check if the name of the current portfolio was changed
                    if (CurrentPortfolio?.Name == newPortfolio.Name)
                    {
                        OnPropertyChanged(nameof(CurrentPortfolio));
                        _appSettings.LastPortfolio = CurrentPortfolio;
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                return Error.New(ex);
            }
        }

        public async Task<Result<bool>> SwitchPortfolio(Portfolio portfolio)
        {
            var result = await ConnectPortfolioDatabase(portfolio);
            return await result.Match(
                Succ: async succ =>
                {
                    Logger?.Information($"Switched to Database {portfolio.Signature}");
                    //*** here is the location to add migrations
                    //*** database related migrations goes inside CheckDatabase()
                    await _migrationService.MigrateGraphIfNeeded(CurrentPortfolio.Signature);
                    return new Result<bool>(true);
                },
                Fail: async err =>
                {
                    Logger?.Error(err, $"Failed to switch to Database {portfolio.Signature}");
                    return new Result<bool>(err);
                });
        }

        partial void OnContextChanged(PortfolioContext value)
        {
            _appState.Context = Context;
        }

        partial void OnCurrentPortfolioChanged(Portfolio value)
        {
            CurrentPortfolio.LastAccess = DateTime.Now;
            _appState.CurrentPortfolio = CurrentPortfolio;
        }

        partial void OnUpdateContextChanged(UpdateContext value)
        {
            _appState.UpdateContext = UpdateContext;
        }
        #endregion Public Methods

        #region Internal Methods

        internal static string GetPidFromJson(string? pidFile)
        {
            string pid = string.Empty;
            try
            {
                if (File.Exists(pidFile))
                {
                    var jsonString = File.ReadAllText(pidFile);
                    var jsonDoc = JsonDocument.Parse(jsonString);
                    if (jsonDoc.RootElement.TryGetProperty("PortfolioName", out var nameElement))
                    {
                        pid = nameElement.GetString() ?? pid;
                    }
                }
                return pid;
            }
            catch (Exception ex)
            {
                Logger?.Error(ex, "Failed to read or parse pid.json in file {0}", pidFile);
                return string.Empty;
            }
        }

        internal async Task<Either<Error, bool>> CopyPortfolio(Portfolio portfolio, Portfolio newPortfolio, bool needPartialCopy)
        {
            newPortfolio.Signature = Guid.NewGuid().ToString();
            var destSignaturePath = Path.Combine(AppConstants.PortfoliosPath, newPortfolio.Signature);
            var sourceSignaturePath = Path.Combine(AppConstants.PortfoliosPath, portfolio.Signature);

            try
            {
                MkOsft.DirectoryCopy(sourceSignaturePath, destSignaturePath, false);
                SavePidToJson(newPortfolio, true);
                Portfolios.Add(newPortfolio);
                await SavePortfoliosToJson();

                if (needPartialCopy)
                {
                    // use UpdateContext to temporarely connect with the new portfolio
                    // for that pause both UpdateServices
                    await PauseUpdateServices();
                    DisconnectUpdateContext();
                    await ConnectUpdateContext(newPortfolio);

                    await RemoveAssetsFromPortfolio(UpdateContext);
                    RemoveGraphJson(destSignaturePath);

                    DisconnectUpdateContext();
                    await ConnectUpdateContext(portfolio);
                    ResumeUpdateServices();
                }
                return true;
            }
            catch (Exception ex)
            {
                return Error.New(ex);
            }
        }

        internal Portfolio GetPortfolioBySignature(string signature)
        {
            return Portfolios.FirstOrDefault(x => x.Signature == signature);
        }

        internal async Task PauseUpdateServices(bool isDisconnecting = false)
        {
            await _priceUpdateService.PauseAsync();
            await _graphUpdateService.PauseAsync();

            while (_priceUpdateService.IsUpdating || _graphUpdateService.IsUpdating)
            {
                await Task.Delay(100);
            }
        }

        internal void ResumeUpdateServices()
        {
            _priceUpdateService.Resume();
            _graphUpdateService.Resume();
        }

        #endregion Internal Methods

        #region Private Methods

        private static async Task CreateRestorePoint(string portfolioSignature)
        {
            string backupName;
            bool needRestorePoint = true;
            var backupFolder = Path.Combine(AppConstants.PortfoliosPath, portfolioSignature, AppConstants.BackupFolder);

            var searchPatternVersion = $"*{AppConstants.ProductVersion.Replace(".", "-")}*";

            try
            {
                //Check if RestorePoint for this version already exists
                Directory.CreateDirectory(backupFolder); //ensure directory exists

                var files = Directory.GetFiles(backupFolder, searchPatternVersion);

                if (files.Length != 0)
                {
                    var standardBackupFiles = Directory.GetFiles(backupFolder, "*_s_*");

                    // Sort the files by LastWriteTime
                    var sortedFiles = standardBackupFiles
                        .Select(file => new FileInfo(file))
                        .OrderBy(fileInfo => fileInfo.LastWriteTime)
                        .ToArray();

                    if (sortedFiles.Length > 0)
                    {
                        var timeSpan = DateTime.UtcNow - sortedFiles[^1].LastWriteTime;

                        // do not create a new restore point if the last one was created less than 2 days ago
                        if (timeSpan.Days < 2)
                        {
                            needRestorePoint = false;
                        }

                        if (sortedFiles.Length > 5)
                        {
                            //delete the oldest one, to keep no more then 5 regular restore files
                            File.Delete(sortedFiles[0].FullName);
                        }
                    }
                    backupName = $"{AppConstants.PrefixBackupName}_s_{DateTime.Now:yyyyMMdd-HHmmss}.{AppConstants.ExtentionBackup}";
                }
                else
                {
                    backupName = $"{AppConstants.PrefixBackupName}_{AppConstants.ProductVersion.Replace(".", "-")}_{DateTime.Now:yyyyMMdd-HHmmss}.{AppConstants.ExtentionBackup}";
                }

                if (needRestorePoint)
                {
                    var saveResult = SaveRestorePoint(portfolioSignature, backupName);
                    saveResult.Match(
                        Right: succ =>
                        {
                            Logger.Information("Restore Point created successfully for {0}", portfolioSignature);
                        },
                        Left: err =>
                        {
                            Logger.Error("Failed to create Restore Point for {0}: {1}", portfolioSignature, err.Message);
                        });
                }
            }
            catch (Exception ex)
            {
                Logger?.Error(ex, "BackUp CPT files failed!");
            }
            
        }

        private static ObservableCollection<Portfolio> GetPortfoliosFromFolders()
        {
            var dirs = Directory.GetDirectories(AppConstants.PortfoliosPath);
            var portfolios = new ObservableCollection<Portfolio>();

            foreach (var dir in dirs)
            {
                var pidFilePath = Path.Combine(dir, "pid.json");
                string portfolioId = GetPidFromJson(pidFilePath);
                string signature = Path.GetRelativePath(AppConstants.PortfoliosPath, dir);

                if (signature == AppConstants.DefaultDuressPortfolioGuid)
                {
                    continue; //don't add the duress portfolio
                }

                portfolios.Add(new Portfolio
                {
                    Name = portfolioId,
                    Signature = signature
                });
            }
            return portfolios;
        }

        private static bool IsBlankInstall()
        {
            var folders = Directory.GetDirectories(AppConstants.AppDataPath);
            var hasDatabase = File.Exists(Path.Combine(AppConstants.AppDataPath, "sqlCPT.db"));

            return folders.Length == 1 && folders[0].Contains("MarketCharts") && !hasDatabase;
        }

        private static async Task<Either<Error, bool>> LoadPortfoliosAsync(string fileName, Func<FileStream, Task> processStream)
        {
            if (File.Exists(fileName))
            {
                try
                {
                    using FileStream openStream = File.OpenRead(fileName);
                    await processStream(openStream);
                    return Either<Error, bool>.Right(true);
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, "Failed to de-serialize data from {0}", fileName);
                    return Either<Error, bool>.Left(Error.New(ex));
                }
            }
            return Either<Error, bool>.Left(Error.New($"File {fileName} does not exist."));
        }

        private static async Task RemoveAssetsFromPortfolio(UpdateContext context)
        {
            if (context == null) { return; }

            try
            {
                context.ChangeTracker?.Clear();

                context.Mutations.RemoveRange(context.Mutations);
                context.Transactions.RemoveRange(context.Transactions);
                context.Assets.RemoveRange(context.Assets);
                foreach (var coin in context.Coins)
                {
                    coin.IsAsset = false;
                }
                await context.SaveChangesAsync();
            }
            finally
            {
                context.ChangeTracker?.Clear();
            }
        }

        private static void RemoveGraphJson(string destSignaturePath)
        {
            var graphJsonPath = Path.Combine(destSignaturePath, "graph.json");
            var graphJsonBakPath = Path.Combine(destSignaturePath, "graph.json.bak");

            if (File.Exists(graphJsonPath))
            {
                File.Delete(graphJsonPath);
            }
            if (File.Exists(graphJsonBakPath))
            {
                File.Delete(graphJsonBakPath);
            }
        }

        private static void RenameBackupFilesToRestorePoints(string newBackupPath)
        {
            var files = Directory.GetFiles(newBackupPath, $"*.{AppConstants.ExtentionBackup}");
            foreach (var file in files)
            {
                var newFileName = file.Replace("CPTbackup", "RestorePoint");
                File.Move(file, newFileName);
            }
        }

        private static void SavePidToJson(Portfolio portfolio, bool isHidden = false)
        {
            var portfolioNameObject = new { PortfolioName = portfolio.Name };

            var path = Path.Combine(AppConstants.PortfoliosPath, portfolio.Signature);

            string jsonString = JsonSerializer.Serialize(portfolioNameObject, _jsonSerializerOptions);
            string filePath = Path.Combine(path, "pid.json");

            try
            {
                // ensure that the file is not hidden
                MkOsft.MakeFileHidden(filePath, true);
                File.WriteAllText(filePath, jsonString);
                if (isHidden)
                {
                    MkOsft.MakeFileHidden(filePath);
                }
            }
            catch (Exception ex)
            {
                Logger?.Error(ex, "Failed to save pid.json file at {0}", filePath);
            }
        }

        private static async Task SavePortfoliosAsync(string fileName, Func<FileStream, Task> processStream)
        {
            try
            {
                using FileStream createStream = File.Create(fileName);
                await processStream(createStream);
                Logger.Information("Portfolios data serialized successfully.");
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Failed to serialize Portfolio data to {0}", fileName);
            }
        }

        private void AddSuffixToMarketChartsIfNeeded()
        {
            var ctx = Context;
            List<string> prelistingApiIds = [.. ctx.Coins
                .AsNoTracking()
                .Where(c => c.Name.Contains("_pre-listing"))
                .Select(c => c.ApiId)];

            foreach (var apiId in prelistingApiIds)
            {
                var file = Directory.GetFiles(AppConstants.ChartsFolder, "MarketChart_" + apiId + ".json").FirstOrDefault();
                if (string.IsNullOrWhiteSpace(file))
                {
                    continue;
                }

                var newFile = file.Replace(apiId, apiId + "-prelisting");
                File.Move(file, newFile);
            }
        }

        private async Task CheckDatabase(string portfolioSignature)
        {
            Logger?.Information($"Checking Database for portfolio {portfolioSignature}");

            if (Context == null)
            {
                Logger?.Error("Failed to retrieve PortfolioContext from the service container.");
                return;
            }

            await CreateRestorePoint(portfolioSignature);

            await _migrationService.ApplyDatabaseMigrations(Context);

            //*** location to implement a kind of HealthCheck/Cleanup for the database
            //*** The IsAsset status is not used properly for a while causing faulty settings. For the Narratives Overview it is important to be correct.
            await _migrationService.RepairCoinIsAssetStatus(Context);
            // from version 1.4.1 -> 1.4.2 the narrative "Stablecoins" was renamed to "Stablecoin" and is a reserved name. This is a one-time migration to rename it in the database if it exists.
            await _migrationService.RenameNarrative(Context, "Stablecoins", "Stablecoin");
            await _migrationService.CheckAvailableStablecoins(Context);
        }

        private async Task<Result<bool>> ConnectPortfolioDatabase(Portfolio portfolio)
        {
            var previousContext = Context;
            try
            {
                var connectResult = Connect(portfolio);
                if (connectResult.IsFaulted)
                {
                    return new Result<bool>(connectResult.Exception);
                }

                CurrentPortfolio = Portfolios.FirstOrDefault(x => x.Signature == portfolio.Signature);
                if (!App.IsDuressMode)
                {
                    _appSettings.LastPortfolio = CurrentPortfolio;
                    _messenger.Send(new PortfolioConnectionChangedMessage());

                    string portfoliosFile = Path.Combine(AppConstants.PortfoliosPath, AppConstants.PortfoliosFileName);
                    await SavePortfoliosAsync(portfoliosFile, async stream =>
                    {
                        await JsonSerializer.SerializeAsync(stream, Portfolios);
                        Logger.Information("Portfolios data serialized successfully. {0} portfolios)", Portfolios?.Count);
                    });
                }
            }
            catch (Exception ex)
            {
                Context = previousContext;
                return new Result<bool>(ex);
            }
            return true;
        }

        private async Task<bool> LoadInitialPortfolio()
        {
            try
            {
                var portfolio = !App.IsDuressMode ? _appSettings.LastPortfolio ?? Portfolios.FirstOrDefault() : await GetDuressPortfolio();
                if (portfolio == null)
                {
                    Logger?.Error("No portfolio found to load.");
                    return false;
                }

                var result = await ConnectPortfolioDatabase(portfolio);
                if (result.IsSuccess)
                {
                    Logger?.Information($"Connected to Database {portfolio.Signature}");
                    return true;
                }
                else
                {
                    Logger?.Error($"Failed to connect to Database {portfolio.Signature}");
                    return false;
                }
            }
            catch (Exception ex)
            {
                Logger?.Error(ex, "Failed to connect to Database");
                return false;
            }
        }

        private async Task LoadPortfolios()
        {
            var loadResult = await LoadPortfoliosFromJson();

            loadResult.IfLeft(async error =>
            {
                if (!IsBlankInstall())
                {
                    if (await MigrateFolderStructureIfNeeded())
                    {
                        Portfolios = GetPortfoliosFromFolders();
                        await SavePortfoliosToJson();
                    }
                }
                else
                {
                    var portfolio = new Portfolio
                    {
                        Name = "Default Portfolio",
                        Signature = AppConstants.DefaultPortfolioGuid
                    };
                    await AddPortfolio(portfolio);
                }
            });
        }

        private async Task<Either<Error, bool>> LoadPortfoliosFromJson()
        {
            try
            {
                string portfoliosFile = Path.Combine(AppConstants.PortfoliosPath, AppConstants.PortfoliosFileName);

                if (!File.Exists(portfoliosFile))
                {
                    return Either<Error, bool>.Left(Error.New("File Not Exists"));
                }

                await LoadPortfoliosAsync(portfoliosFile, async stream =>
                {
                    Portfolios = await JsonSerializer.DeserializeAsync<ObservableCollection<Portfolio>>(stream);
                    Logger.Information("Portfolios data de-serialized successfully. {0} portfolios)", Portfolios?.Count);
                });

                return Either<Error, bool>.Right(true);
            }
            catch (Exception ex)
            {
                return Either<Error, bool>.Left(Error.New(ex));
            }
        }

        private async Task<bool> MigrateFolderStructureIfNeeded()
        {
            bool alreadyMigrated = true;

            if (!Directory.Exists(AppConstants.PortfoliosPath))
            {
                string initialPortfolioFolder = AppConstants.DefaultPortfolioGuid;
                string fullPortfolioPath = Path.Combine(AppConstants.PortfoliosPath, initialPortfolioFolder);
                string oldBackupPath = Path.Combine(AppConstants.AppDataPath, AppConstants.BackupFolder);
                string newBackupPath = Path.Combine(fullPortfolioPath, "Backup");

                alreadyMigrated = false;

                Directory.CreateDirectory(fullPortfolioPath);
                Directory.CreateDirectory(AppConstants.ChartsFolder);
                Directory.CreateDirectory(newBackupPath);

                if (!IsBlankInstall())
                {
                    MkOsft.FileMove(Path.Combine(AppConstants.AppDataPath, "sqlCPT.db"), fullPortfolioPath);
                    MkOsft.FileMove(Path.Combine(AppConstants.ChartsFolder, "graph.json"), fullPortfolioPath);
                    MkOsft.FileMove(Path.Combine(AppConstants.ChartsFolder, "graph.json.bak"), fullPortfolioPath);
                    MkOsft.DirectoryMove(oldBackupPath, newBackupPath, true);
                    MkOsft.FilesDelete("*_backup_*", AppConstants.AppDataPath);
                    RenameBackupFilesToRestorePoints(newBackupPath);
                }

                var portfolio = new Portfolio
                {
                    Name = "Default Portfolio",
                    Signature = initialPortfolioFolder
                };
                Portfolios.Add(portfolio);

                SavePidToJson(portfolio, true);

                string portfoliosFile = Path.Combine(AppConstants.PortfoliosPath, AppConstants.PortfoliosFileName);
                await SavePortfoliosAsync(portfoliosFile, async stream =>
                {
                    await JsonSerializer.SerializeAsync(stream, Portfolios);
                });
            }
            return alreadyMigrated;
        }



        private async Task SavePortfoliosToJson()
        {
            string portfoliosFile = Path.Combine(AppConstants.PortfoliosPath, AppConstants.PortfoliosFileName);
            await SavePortfoliosAsync(portfoliosFile, async stream =>
            {
                await JsonSerializer.SerializeAsync(stream, Portfolios);
                Logger.Information("Portfolios data serialized successfully. {0} portfolios)", Portfolios?.Count);
            });
        }

        #endregion Private Methods
    }
}