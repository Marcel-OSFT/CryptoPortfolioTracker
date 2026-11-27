using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;
using CryptoPortfolioTracker.Enums;
using CryptoPortfolioTracker.Helpers;
using CryptoPortfolioTracker.Infrastructure;
using CryptoPortfolioTracker.Models;
using CryptoPortfolioTracker.ViewModels;
using LanguageExt;
using LanguageExt.ClassInstances.Const;
using LanguageExt.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Serilog.Core;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace CryptoPortfolioTracker.Services
{
    /// <summary>
    /// Invoked when the application is launched.
    /// Needs to call InitializeAsync to get the portfolios and connect to the database.
    /// </summary>
    public partial class PortfolioService : ObservableObject
    {

        private static ILogger Logger { get; set; } = Log.Logger.ForContext(Constants.SourceContextPropertyName, typeof(PortfolioService).Name.PadRight(22));
        private IPriceUpdateService _priceUpdateService;
        private IGraphUpdateService _graphUpdateService;
        private readonly Settings _appSettings;
        public readonly IPortfolioContextFactory _contextFactory;
        public readonly IUpdateContextFactory _updateContextFactory;
        [ObservableProperty] private PortfolioContext? context;
        [ObservableProperty] private UpdateContext? updateContext;
        private IMessenger _messenger;
        private readonly IAppState _appState;
        private readonly IMigrationService _migrationService;
        [ObservableProperty] private Portfolio? currentPortfolio;
        private ObservableCollection<Portfolio> Portfolios = new();

        partial void OnCurrentPortfolioChanged(Portfolio value)
        {
            CurrentPortfolio.LastAccess = DateTime.Now;
            _appState.CurrentPortfolio = CurrentPortfolio;
        }
        partial void OnContextChanged(PortfolioContext value)
        {
            _appState.Context = Context;
        }
        partial void OnUpdateContextChanged(UpdateContext value)
        {
            _appState.UpdateContext = UpdateContext;
        }

        public bool IsInitialPortfolioLoaded { get; private set; } = false;

        public PortfolioService(IPortfolioContextFactory contextFactory, IUpdateContextFactory updateContextFactory, IMigrationService migrationService, IMessenger messenger, Settings appSettings, IAppState appState)
        {
            _appSettings =  appSettings;
            _contextFactory = contextFactory;
            _updateContextFactory = updateContextFactory;
            _messenger = messenger;
            _appState = appState;
            _migrationService = migrationService;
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
                Portfolios = new ObservableCollection<Portfolio>();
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
                    return new Result<bool>(err); ;

                });
        }

        private async Task LoadPortfolios()
        {
            var loadResult = await LoadPortfoliosFromJson();
            loadResult.Match(
                Right: succes =>
                {
                    return;
                },
                Left: async error => {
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
                    return;
                });
        }

        public Task<ObservableCollection<Portfolio>> GetPortfolios()
        {
            return Task.FromResult(Portfolios);
        }

        public Portfolio? GetCurrentPortfolio()
        {
            return CurrentPortfolio;
        }

        private async Task<bool> LoadInitialPortfolio()
        {
            try
            {
                var portfolio = new Portfolio();    
                if (!App.IsDuressMode)
                {
                    portfolio = _appSettings.LastPortfolio ?? Portfolios.FirstOrDefault();
                }
                else
                {
                    portfolio = await GetDuressPortfolio();
                }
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

        private async Task<Result<bool>> ConnectPortfolioDatabase(Portfolio portfolio)
        {
            var previousContext = Context;
            try
            {
                var connectResult = Connect(portfolio);
                if (connectResult.IsFaulted) return new Result<bool>(connectResult.Exception);

                CurrentPortfolio = Portfolios.Where(x => x.Signature == portfolio.Signature).FirstOrDefault();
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

        public async Task<Either<Error,bool>> Connect(Portfolio portfolio)
        {
            try
            {
                var relativePath = Path.GetRelativePath(AppConstants.AppDataPath, Path.Combine(AppConstants.PortfoliosPath, portfolio.Signature, AppConstants.DbName));
                Context = _contextFactory.Create($"Data Source=|DataDirectory|{relativePath}");
                UpdateContext = _updateContextFactory.Create($"Data Source=|DataDirectory|{relativePath}");
                
                await CheckDatabase(portfolio.Signature);
                ////*** here is the location to add migrations
                ////*** database related migrations goes inside CheckDatabase()
                //AddSuffixToMarketChartsIfNeeded();
                //await _migrationService.MigrateGraphIfNeeded(portfolio.Signature);
                return true;
            }
            catch (Exception ex)
            {
                return Error.New(ex);
            }
        }

        

        private void AddSuffixToMarketChartsIfNeeded()
        {
            var context = Context;
            List<string> prelistingApiIds = context.Coins
                .AsNoTracking()
                .Where(c => c.Name.Contains("_pre-listing"))
                .Select(c => c.ApiId)
                .ToList();

            foreach(var apiId in prelistingApiIds)
            {
                var file = Directory.GetFiles(AppConstants.ChartsFolder, "MarketChart_" + apiId + ".json").FirstOrDefault();
                if (string.IsNullOrWhiteSpace(file)) continue;

                var newFile = file.Replace(apiId, apiId + "-prelisting");
                File.Move(file, newFile);
            }
        }

        public Either<Error,bool> Disconnect()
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
                GC.Collect();
                GC.WaitForPendingFinalizers();
                Logger.Information("Disconnected from the database.");
                return true;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Failed to disconnect from the database.");
                return Error.New(ex);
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

            CreateRestorePoint(portfolioSignature);

            await _migrationService.ApplyDatabaseMigrations(Context);


            //*** location to implement a kind of HealthCheck/Cleanup for the database
            //*** The IsAsset status is not used properly for a while causing faulty settings. For the Narratives Overview it is important to be correct.
            await _migrationService.RepairCoinIsAssetStatus(Context);
            // await _migrationService.AddPriceLevelsEmaToDatabase();
            // from version 1.4.1 -> 1.4.2 the narrative "Stablecoins" was renamed to "Stablecoin" and is a reserved name. This is a one-time migration to rename it in the database if it exists.
            await _migrationService.RenameNarrative(Context, "Stablecoins", "Stablecoin");
            await _migrationService.CheckAvailableStablecoins(Context);

        }


        private static void CreateRestorePoint(string portfolioSignature)
        {
            string backupName;

            var backupFolder = Path.Combine(AppConstants.PortfoliosPath, portfolioSignature, AppConstants.BackupFolder);

            var searchPatternVersion = $"*{AppConstants.ProductVersion.Replace(".", "-")}*";

            try
            {
                //Check if RestorePoint for this version already exists
                Directory.CreateDirectory(backupFolder); //ensure directory exists

                var files = Directory.GetFiles(backupFolder, searchPatternVersion);

                if (files.Any())
                {
                    var standardBackupFiles = Directory.GetFiles(backupFolder, "*_s_*");

                    // Sort the files by LastWriteTime
                    var sortedFiles = standardBackupFiles
                        .Select(file => new FileInfo(file))
                        .OrderBy(fileInfo => fileInfo.LastWriteTime)
                        .ToArray();

                    if (sortedFiles.Length > 0)
                    {
                        var timeSpan = DateTime.Now - sortedFiles[sortedFiles.Length - 1].LastWriteTime;

                        // do not create a new restore point if the last one was created less than 2 days ago
                        if (timeSpan.Days < 2) return;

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
            catch (Exception ex)
            {
                Logger?.Error(ex, "BackUp CPT files failed!");
            }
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
               // var pidFile = Path.Combine(AppConstants.PortfoliosPath, portfolioSignature, "pid.json");
               // var preferencesFile = Path.Combine(AppConstants.AppDataPath, AppConstants.PrefFileName);
                var graphFile = Path.Combine(AppConstants.PortfoliosPath, portfolioSignature, "graph.json");
                var backupFolder = Path.Combine(AppConstants.PortfoliosPath, portfolioSignature, AppConstants.BackupFolder);

                MkOsft.DirectoryCreate(tempFolder, true);
                MkOsft.DirectoryCreate(tempWithSignatureFolder, true);

                MkOsft.FileCopy(dbFile, tempWithSignatureFolder);
               // MkOsft.FileCopy(preferencesFile, tempWithSignatureFolder);
                MkOsft.FileCopy(graphFile, tempWithSignatureFolder);
                //MkOsft.FileCopy(pidFile, tempWithSignatureFolder);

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
                // var preferencesFile = Path.Combine(AppConstants.AppDataPath, AppConstants.PrefFileName);
                var graphFile = Path.Combine(AppConstants.PortfoliosPath, portfolioSignature, "graph.json");
                var backupFolder = Path.Combine(AppConstants.PortfoliosPath, portfolioSignature, AppConstants.BackupFolder);

                MkOsft.DirectoryCreate(tempFolder, true);
                MkOsft.DirectoryCreate(tempWithSignatureFolder, true);

                MkOsft.FileCopy(dbFile, tempWithSignatureFolder);
                // MkOsft.FileCopy(preferencesFile, tempWithSignatureFolder);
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

        private static ObservableCollection<Portfolio> GetPortfoliosFromFolders()
        {
            var dirs = Directory.GetDirectories(AppConstants.PortfoliosPath);
            var portfolios = new ObservableCollection<Portfolio>();

            foreach (var dir in dirs)
            {
                var pidFilePath = Path.Combine(dir, "pid.json");
                string portfolioId = GetPidFromJson(pidFilePath); ;
                string signature = Path.GetRelativePath(AppConstants.PortfoliosPath, dir);

                if (signature == AppConstants.DefaultDuressPortfolioGuid) continue; //don't add the duress portfolio
                portfolios.Add(new Portfolio
                {
                    Name = portfolioId,
                    Signature = signature
                });
            }
            return portfolios;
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
                    MkOsft.FileMove(Path.Combine(AppConstants.AppDataPath ,"sqlCPT.db"), fullPortfolioPath);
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

        //private async Task SetupFolderStructure()
        //{
        //    var portfolio = new Portfolio
        //    {
        //        Name = "Default Portfolio",
        //        Signature = AppConstants.DefaultPortfolioGuid
        //    };
            
        //    await AddPortfolio(portfolio);
            

        //    return;
        //}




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

            string jsonString = JsonSerializer.Serialize(portfolioNameObject, new JsonSerializerOptions { WriteIndented = true });
            string filePath = Path.Combine(path, "pid.json");

            try
            {
                // ensure that the file is not hidden
                MkOsft.MakeFileHidden(filePath, true);
                File.WriteAllText(filePath, jsonString);
                if (isHidden) MkOsft.MakeFileHidden(filePath);
            }
            catch (Exception ex)
            {
                Logger?.Error(ex, "Failed to save pid.json file at {0}", filePath);
            }
        }

        private static bool IsBlankInstall()
        {
            var folders = Directory.GetDirectories(AppConstants.AppDataPath);
            var hasDatabase = File.Exists(Path.Combine(AppConstants.AppDataPath, "sqlCPT.db"));

            return folders.Count() == 1 && folders[0].Contains("MarketCharts") && !hasDatabase;
        }

        private static bool hasFolderStructureVersionTwo()
        {
            var folders = Directory.GetDirectories(AppConstants.AppDataPath);

            return folders.Count() >= 2 && folders.Where(x => x.Contains("Portfolios")) != null;
        }

        public static ObservableCollection<Backup> GetBackups(string portfolioSignature)
        {
            List<Backup> backups = new();
            var backupPath = Path.Combine(AppConstants.PortfoliosPath, portfolioSignature, AppConstants.BackupFolder);
            if (Directory.Exists(backupPath))
            {
                var files = Directory.GetFiles(backupPath, $"*.{AppConstants.ExtentionBackup}");
                foreach (var file in files)
                {
                    var backup = new Backup { FileName = Path.GetFileName(file), BackupDate = File.GetCreationTime(file) };
                    backups.Add(backup);
                }
                return new ObservableCollection<Backup>(backups.OrderByDescending(x => x.BackupDate).ToList());
            }
            else return new();
        }

        public bool DoesPortfolioNameExist(string name)
        {
            try
            {
                string normalizedName = MkOsft.NormalizeName(name);
                return Portfolios.Any(x => x.Name.ToLower() == normalizedName.ToLower());
            }
            catch (Exception)
            {
                return false;
            }
        }

        public async Task<Either<Error,bool>> RenamePortfolio(Portfolio oldPortfolio, Portfolio newPortfolio)
        {
            try
            {
                var portfolio = Portfolios.FirstOrDefault(p => p.Name.ToLower() == oldPortfolio.Name.ToLower());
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
                    if (CurrentPortfolio.Name == newPortfolio.Name)
                    {
                        OnPropertyChanged("CurrentPortfolio");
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
        private async Task SavePortfoliosToJson()
        {
            string portfoliosFile = Path.Combine(AppConstants.PortfoliosPath, AppConstants.PortfoliosFileName);
            await SavePortfoliosAsync(portfoliosFile, async stream =>
            {
                await JsonSerializer.SerializeAsync(stream, Portfolios);
                Logger.Information("Portfolios data serialized successfully. {0} portfolios)", Portfolios?.Count);
            });
        }

        private async Task<Either<Error,bool>> LoadPortfoliosFromJson()
        {
            try
            {
                string portfoliosFile = Path.Combine(AppConstants.PortfoliosPath, AppConstants.PortfoliosFileName);

                if (!File.Exists(portfoliosFile)) return Either<Error, bool>.Left(Error.New("File Not Exists"));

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

        internal async Task PauseUpdateServices(bool isDisconnecting = false)
        {
            _priceUpdateService.Pause(isDisconnecting);
            _graphUpdateService.Pause(isDisconnecting);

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

        public Result<bool> DeleteRestorePoint(string portfolioSignature, string fileName)
        {
            if (portfolioSignature == string.Empty || fileName == string.Empty) return new Result<bool>(false);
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

        public async Task<Either<Error, Portfolio>> AddDuressPortfolio()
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

        private void RemoveGraphJson(string destSignaturePath)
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

        private async Task RemoveAssetsFromPortfolio(UpdateContext context)
        {
            if (context == null) { return; };

            try
            {
                context.ChangeTracker?.Clear();

                context.Mutations.RemoveRange(context.Mutations);
                context.Transactions.RemoveRange(context.Transactions);
                context.Assets.RemoveRange(context.Assets);
                foreach(var coin in context.Coins)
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

        public Either<Error, bool> DisconnectUpdateContext()
        {
            try
            {
                UpdateContext?.Database.CloseConnection();
                UpdateContext?.Dispose();
                UpdateContext = null;

                GC.Collect();
                GC.WaitForPendingFinalizers();
                Logger.Information($"UpdateContext Disconnected");
                return true;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Failed to disconnect UpdateContext.");
                return Error.New(ex);
            }
        }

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

        internal Portfolio GetPortfolioBySignature(string signature)
        {
           return Portfolios.Where(x => x.Signature == signature).FirstOrDefault();
        }
    }
}