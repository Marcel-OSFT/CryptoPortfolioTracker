using CommunityToolkit.Mvvm.ComponentModel;
using CryptoPortfolioTracker.Models;
using CryptoPortfolioTracker.Services;
using Serilog;
using System.Threading.Tasks;
using System;
using Serilog.Core;
using Microsoft.UI.Xaml.Controls;
using CommunityToolkit.Mvvm.Input;
using CryptoPortfolioTracker.Dialogs;
using System.Linq;
using LanguageExt;
using Windows.Storage.Pickers;
using Windows.Storage;
using WinUI3Localizer;
using LanguageExt.Common;
using System.Collections.ObjectModel;
using System.IO.Compression;
using System.IO;
using CryptoPortfolioTracker.Helpers;
using CryptoPortfolioTracker.Enums;
using CommunityToolkit.Mvvm.Messaging;
using CryptoPortfolioTracker.Views;
using Microsoft.UI;
using Windows.UI;
using System.Collections.Generic;
using System.Diagnostics;

namespace CryptoPortfolioTracker.ViewModels
{
    public partial class AdminViewModel : BaseViewModel
    {
        #region Private Fields

        private readonly IMessenger _messenger;
        private readonly PortfolioService _portfolioService;

        #endregion Private Fields

        #region Public Properties

        public Settings AppSettings => base._appSettings; // expose AppSettings publicly so that it can be used in dialogs called by this ViewModel
        [ObservableProperty] public partial ObservableCollection<Backup> Backups { get; set; } = new();
        [ObservableProperty] public partial string ExplainerText { get; set; }
        [ObservableProperty] public partial ObservableCollection<Portfolio> ListPortfolios { get; set; } = new();
        public string PortfolioName => _portfolioService.CurrentPortfolio.Name;
        [ObservableProperty] public partial Backup? SelectedBackup { get; set; }
        [ObservableProperty] public partial string? SelectedBrowseFolder { get; set; }
        [ObservableProperty] public partial Portfolio? SelectedPortfolio { get; set; }
        [ObservableProperty] public partial string ViewTitle { get; set; }

        #endregion Public Properties

        #region Public Constructors

        public AdminViewModel(PortfolioService portfolioService, IMessenger messenger, Settings appSettings, IDialogService dialogService) : base(appSettings, dialogService, messenger)
        {
            Logger = Log.Logger.ForContext(Constants.SourceContextPropertyName, typeof(AdminViewModel).Name.PadRight(22));
            _portfolioService = portfolioService;
            _messenger = messenger;
        }

        #endregion Public Constructors

        #region Public Methods

        public static async Task<string> GetBackupFilenameAsync()
        {
            var savePicker = new FileSavePicker
            {
                SuggestedStartLocation = PickerLocationId.DocumentsLibrary
            };
            savePicker.FileTypeChoices.Add("Backup File", [".bak"]);
            savePicker.SuggestedFileName = "backup";

            // WinUI requires a window handle for the picker
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.Window);
            WinRT.Interop.InitializeWithWindow.Initialize(savePicker, hwnd);

            StorageFile file = await savePicker.PickSaveFileAsync();
            return file?.Path;
        }

        /// <summary>
        /// This method is called by the AdminPortfolioView_Loaded event.
        /// </summary>
        public async Task AdminViewLoading()
        {
            ExplainerText = loc.GetLocalizedString("PortfolioAdmin_Explainer");
            ViewTitle = loc.GetLocalizedString("PortfolioAdmin_Title");
            await PopulatePortfoliosList();
            SelectedPortfolio = _portfolioService.GetCurrentPortfolio();
        }

        #endregion Public Methods

        #region Private Methods

        [RelayCommand]
        private static void BrowseBackup()
        {
            // Implement browse logic to allow user to select a backup file
        }

        private static void CleanUpMarketChartsFolder()
        {
            if (!Directory.Exists(AppConstants.ChartsFolder))
            {
                return;
            }

            try
            {
                foreach (var file in Directory.EnumerateFiles(AppConstants.ChartsFolder))
                {
                    var fileName = Path.GetFileName(file);

                    if (!fileName.StartsWith("MarketChart", StringComparison.OrdinalIgnoreCase))
                    {
                        File.Delete(file);
                    }
                }
            }
            catch (IOException ex)
            {
                Logger.Warning(ex, "Could not clean up one or more market chart files in {ChartsFolder}", AppConstants.ChartsFolder);
            }
            catch (UnauthorizedAccessException ex)
            {
                Logger.Warning(ex, "Access denied while cleaning up market chart files in {ChartsFolder}", AppConstants.ChartsFolder);
            }
        }

        private static void CleanUpSignatureFolder(string signatureDestPath)
        {
            var filesToDelete = new[]
            {
                Path.Combine(signatureDestPath, "prefs.xml"),
                Path.Combine(signatureDestPath, "graph.json.bak")
            };

            try
            {
                foreach (var file in filesToDelete)
                {
                    if (File.Exists(file))
                    {
                        File.Delete(file);
                    }
                }
            }
            catch (IOException ex)
            {
                Logger.Warning(ex, "Could not clean up one or more files in {SignatureDestPath}", signatureDestPath);
            }
            catch (UnauthorizedAccessException ex)
            {
                Logger.Warning(ex, "Access denied while cleaning up files in {SignatureDestPath}", signatureDestPath);
            }
        }

        private static async Task<StorageFolder> PickFolderAsync()
        {
            var folderPicker = new FolderPicker
            {
                SuggestedStartLocation = PickerLocationId.Desktop
            };
            folderPicker.FileTypeFilter.Add("*");

            // WinUI 3 requires setting the window handle for the picker
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.Window);
            WinRT.Interop.InitializeWithWindow.Initialize(folderPicker, hwnd);

            StorageFolder folder = await folderPicker.PickSingleFolderAsync();
            return folder;
        }

        private static Either<Error, bool> RestoreNeededMarketCharts(string chartsTempPath, string chartsFolder)
        {
            //*** what are the conditions to restore market charts? ***
            //*** - restore if MarketChart does not exist
            //*** - restore if MarketChart exists but is older than the one in the backup
            try
            {
                if (!Directory.Exists(chartsTempPath)) return true;

                if (!Directory.Exists(chartsFolder))
                {
                    MkOsft.DirectoryMove(chartsTempPath, chartsFolder, true);
                }
                else
                {
                    var tempFiles = Directory.GetFiles(chartsTempPath, "MarketChart*");
                    var destFiles = Directory.GetFiles(chartsFolder, "MarketChart*");
                    foreach (var tempFile in tempFiles)
                    {
                        var destFile = destFiles.FirstOrDefault(x => Path.GetFileName(x) == Path.GetFileName(tempFile));
                        if (destFile == null)
                        {
                            File.Move(tempFile, Path.Combine(chartsFolder, Path.GetFileName(tempFile)));
                        }
                        else
                        {
                            var tempFileInfo = new FileInfo(tempFile);
                            var destFileInfo = new FileInfo(destFile);
                            if (tempFileInfo.LastWriteTime > destFileInfo.LastWriteTime)
                            {
                                File.Delete(destFile);
                                File.Move(tempFile, Path.Combine(chartsFolder, Path.GetFileName(tempFile)));
                            }
                        }
                    }
                }
                CleanUpMarketChartsFolder();
                return true;
            }
            catch (Exception ex)
            {
                return Error.New(ex.Message);
            }
        }

        private static void RevertRestore(Portfolio portfolio)
        {
            var signatureDestPath = Path.Combine(AppConstants.PortfoliosPath, portfolio.Signature);

            try
            {
                foreach (var securedFile in Directory.EnumerateFiles(signatureDestPath, "*.sec"))
                {
                    var destinationFile = Path.ChangeExtension(securedFile, null);

                    if (destinationFile is not null)
                    {
                        File.Move(securedFile, destinationFile, true);
                    }
                }
            }
            catch (IOException ex)
            {
                Logger.Warning(ex, "Could not revert restored files in {SignatureDestPath}", signatureDestPath);
            }
            catch (UnauthorizedAccessException ex)
            {
                Logger.Warning(ex, "Access denied while reverting restored files in {SignatureDestPath}", signatureDestPath);
            }
        }

        private static void SecureMandatoryFiles(string signatureDestPath)
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(signatureDestPath))
                {
                    if (!file.EndsWith("pid.json", StringComparison.OrdinalIgnoreCase))
                    {
                        var securedFile = file + ".sec";

                        if (!File.Exists(securedFile))
                        {
                            File.Move(file, securedFile);
                        }
                    }
                }
            }
            catch (IOException ex)
            {
                Logger.Warning(ex, "Could not secure one or more files in {SignatureDestPath}", signatureDestPath);
            }
            catch (UnauthorizedAccessException ex)
            {
                Logger.Warning(ex, "Access denied while securing files in {SignatureDestPath}", signatureDestPath);
            }
        }

        [RelayCommand]
        private async Task AddPortfolio()
        {
            var loc = Localizer.Get();

            var portfolio = await _dialogService.ShowAsync<PortfolioDialog, Portfolio>(new PortfolioDialogParameters(DialogAction.Add, null));

            if (portfolio is not null)
            {
                Logger.Information("Adding Portfolio ({0})", portfolio.Name);
                var renameResult = await _portfolioService.AddPortfolio(portfolio);
                renameResult.Match(
                    Right: _ =>
                    {
                        AddToPortfoliosList(portfolio);
                        Logger.Information("Adding Portfolio successful");
                    },
                    Left: async error =>
                    {
                        await _dialogService.ShowMessageAsync(
                        loc.GetLocalizedString("Messages_PortfolioAddFailed_Title"),
                        error.Message,
                        loc.GetLocalizedString("Common_CloseButton"));
                        Logger.Error(error, "Adding Portfolio failed");
                    });
            }
        }

        private void AddToPortfoliosList(Portfolio portfolio)
        {
            if (!string.IsNullOrWhiteSpace(portfolio.Signature))
            {
                ListPortfolios.Add(portfolio);
            }
        }

        [RelayCommand(CanExecute = nameof(CanBackupPortfolio))]
        private async Task BackupPortfolio(Portfolio portfolio) //****** to be implemented and checked
        {
            if (portfolio != null)
            {
                string backupFilename = await GetBackupFilenameAsync();
                if (!string.IsNullOrEmpty(backupFilename))
                {
                    var backupResult = PortfolioService.SaveBackup(portfolio.Signature, backupFilename);
                    backupResult.Match(
                        Right: succ =>
                        {
                            RefreshBackupList(portfolio.Signature);
                            Logger.Information("Backup of portfolio {PortfolioName} successful", portfolio.Name);
                        },
                        Left: err =>
                        {
                            Logger.Error("Backup of portfolio {PortfolioName} failed: {ErrorMessage}", portfolio.Name, err.Message);
                        }
                    );
                }
            }
        }

        [RelayCommand]
        private async Task BrowseAndRestorePortfolio()
        {
            var dialogResult = await _dialogService.ShowAsync<RestorePortfolioDialog, RestorePortfolioDialogResult>();

            if (dialogResult != null && dialogResult.Portfolio != null)
            {
                if (dialogResult.Portfolio == _portfolioService.CurrentPortfolio)
                {
                    var isSuccesfull = await PauseServicesAndDisconnect(dialogResult.Portfolio);
                    if (isSuccesfull)
                    {
                        var restoreResult = await DoRestore(dialogResult.Portfolio, dialogResult.FileName);
                        restoreResult.Match(
                            Right: succ =>
                            {
                                _messenger.Send(new ShowAnimationMessage(Colors.Green, true, dialogResult.Portfolio));
                            },
                            Left: err =>
                            {
                                _messenger.Send(new ShowAnimationMessage(Colors.Red, true, dialogResult.Portfolio));
                            });
                    }
                    await ResumeServicesAndConnect(dialogResult.Portfolio);
                }
                else
                {
                    var restoreResult = await DoRestore(dialogResult.Portfolio, dialogResult.FileName);
                    restoreResult.Match(
                        Right: succ =>
                        {
                            _messenger.Send(new ShowAnimationMessage(Colors.Green, true, dialogResult.Portfolio));
                        },
                        Left: err =>
                        {
                            _messenger.Send(new ShowAnimationMessage(Colors.Red, true, dialogResult.Portfolio));
                        });
                }
                RefreshPortfoliosList();
            }
        }

        private bool CanBackupPortfolio(Portfolio portfolio)
        {
            return SelectedPortfolio != null;
        }

        private bool CanDeletePortfolio(Portfolio portfolio)
        {
            return SelectedPortfolio != _portfolioService.CurrentPortfolio;
        }

        private bool CanDeleteRestorePoint(Backup backup)
        {
            return SelectedBackup != null;
        }

        private bool CanRestorePortfolioDummy(Portfolio portfolio)
        {
            return SelectedBackup != null;
        }

        [RelayCommand]
        private async Task CopyPortfolio(Portfolio portfolio)
        {
            if (portfolio != null)
            {
                var dialogResult = await _dialogService.ShowAsync<CopyPortfolioDialog, CopyPortfolioDialogResult>(new CopyPortfolioDialogParameters(portfolio));

                if (dialogResult != null)
                {
                    var newPortfolio = new Portfolio { Name = dialogResult.PortfolioName };
                    Logger.Information("Copying Portfolio ({0})", portfolio.Name);
                    var copyResult = await _portfolioService.CopyPortfolio(portfolio, newPortfolio, dialogResult.NeedPartialCopy);
                    copyResult.Match(
                        Right: _ =>
                        {
                            AddToPortfoliosList(newPortfolio);
                            Logger.Information("Copying Portfolio successful");
                        },
                        Left: async error =>
                        {
                            var loc = Localizer.Get();
                            await _dialogService.ShowMessageAsync(
                            loc.GetLocalizedString("Messages_PortfolioCopyFailed_Title"),
                            error.Message,
                            loc.GetLocalizedString("Common_CloseButton"));
                            Logger.Error(error, "Copying Portfolio failed");
                        });
                }
            }
        }

        [RelayCommand]
        private async Task DeletePortfolio(Portfolio portfolio)
        {
            //*** what are the conditions to allow deletion of a portfolio? ***
            //*** - no restrictions, except that active portfolio can't be deleted
            //*** - must have at least one portfolio to remain after deletion, which
            //***   will follow automaticcaly out previous point
            //*** - it is up to the user to make a backup prior to deletion. Option is available so don't have to take care of here

            if (portfolio is null) return;

            if (portfolio != _portfolioService.CurrentPortfolio)
            {
                var deleteResult = await _portfolioService.DeletePortfolio(portfolio);
                deleteResult.Match(
                    Right: _ =>
                    {
                        RemoveFromListPortfolios(portfolio);
                        SelectedPortfolio = _portfolioService.CurrentPortfolio;
                        Logger.Information("Succesfully deleted Portfolio ({0})", portfolio.Name);
                    },
                    Left: async error =>
                    {
                        var loc = Localizer.Get();
                        await _dialogService.ShowMessageAsync(
                        loc.GetLocalizedString("Messages_PortfolioDeleteFailed_Title"),
                        error.Message,
                        loc.GetLocalizedString("Common_CloseButton"));
                        Logger.Error(error, "Deleting Portfolio failed");
                    });
            }
        }

        [RelayCommand(CanExecute = nameof(CanDeletePortfolio))]
        private void DeletePortfolioDummy(Portfolio portfolio)
        {
            // this command is dummy because the final command is run through the Flyout that
            // shows when the user clicks on the delete button.
        }

        [RelayCommand(CanExecute = nameof(CanDeleteRestorePoint))]
        private void DeleteRestorePoint(Backup backup)
        {
            if (backup != null)
            {
                var deleteResult = PortfolioService.DeleteRestorePoint(SelectedPortfolio.Signature, backup.FileName);
                if (deleteResult.IsSuccess)
                {
                    Backups.Remove(backup);
                }
                if (Backups.Count != 0) SelectedBackup = Backups[0];
            }
        }

        private async Task<Either<Error, bool>> DoRestore(Portfolio portfolio, string backupFilePath)
        {
            var tempFolder = Path.Combine(AppConstants.AppDataPath, "temp");

            try
            {
                return await RestorePortfolio(portfolio, backupFilePath, tempFolder);
            }
            catch (Exception ex)
            {
                return Error.New(ex.Message);
            }
            finally
            {
                await RemoveTemporaryRestoreFolder(tempFolder);
            }
        }

        private static Either<Error, bool> MoveFilesToDestination(string tempFolder, string signatureDestPath, string signatureTempPath)
        {
            // Check if tempFolder contains the signature folder or single files (old style backup)
            var sourcePath = Directory.Exists(signatureTempPath) ? signatureTempPath : tempFolder;
            var files = Directory.GetFiles(sourcePath, "*.*");
            try
            {
                foreach (var file in files)
                {
                    //if pidFile exists at destination then skip moving it
                    if (file.Contains("pid.json"))
                    {
                        var destFile = Path.Combine(signatureDestPath, Path.GetFileName(file));
                        if (File.Exists(destFile))
                        {
                            continue;
                        }
                    }
                    MkOsft.FileMove(file, signatureDestPath);
                }
                CleanUpSignatureFolder(signatureDestPath);
                return true;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Error moving files to destination");

                return Error.New(ex.Message);
            }
        }

        private partial void OnSelectedPortfolioChanged(Portfolio? oldValue, Portfolio? newValue)
        {
            Backups = newValue != null ? PortfolioService.GetBackups(newValue.Signature) : new();
            SelectedBackup = Backups.FirstOrDefault();
        }

        [RelayCommand]
        private async Task OpenPickFolder()
        {
            StorageFolder selectedFolder = await PickFolderAsync();
            if (selectedFolder != null)
            {
                // Handle the selected folder
                SelectedBrowseFolder = selectedFolder.Path;
            }
            else
            {
                SelectedBrowseFolder = "No folder was selected.";
            }
        }

        private async Task<bool> PauseServicesAndDisconnect(Portfolio portfolio)
        {
            bool isSuccesfull = false;

            await _portfolioService.PauseUpdateServices(true);
            var disconnectResult = _portfolioService.Disconnect();

            disconnectResult.Match(
                Right: _ =>
                {
                    // Introduce a short delay to ensure the file handles are released
                    System.Threading.Thread.Sleep(100);
                    Logger.Information("Disconnected from portfolio {PortfolioName}", portfolio.Name);
                    isSuccesfull = true;
                },
                Left: async error =>
                {
                    var loc = Localizer.Get();
                    await _dialogService.ShowMessageAsync(
                        loc.GetLocalizedString("Messages_PortfolioRestoreDisconnectFailed_Title"),
                        error.Message,
                        loc.GetLocalizedString("Common_CloseButton"));
                    Logger.Error(error, $"Disconnecting from portfolio {portfolio.Name} failed. Restore cannot be applied.");
                    _messenger.Send(new ShowAnimationMessage(Colors.Red));
                    isSuccesfull = false;
                });
            return isSuccesfull;
        }

        private async Task PopulatePortfoliosList()
        {
            var list = await _portfolioService.GetPortfolios();

            ListPortfolios = [with([.. list])];
        }

        private void RefreshBackupList(string signature)
        {
            Backups = PortfolioService.GetBackups(signature);
        }

        private async Task RefreshPortfoliosList()
        {
            if (ListPortfolios == null || ListPortfolios.Count == 0) { return; }

            var refreshedList = await _portfolioService.GetPortfolios();

            foreach (var item in refreshedList)
            {
                // Find the corresponding item in the existing collection and update its properties
                var existingItem = ListPortfolios?.FirstOrDefault(x => x.Signature == item.Signature);
                if (existingItem != null)
                {
                    existingItem.Name = item.Name;
                    existingItem.Signature = item.Signature;
                    existingItem.LastAccess = item.LastAccess;
                }
                else
                {
                    ListPortfolios.Add(item);
                }
            }
        }

        private void RemoveFromListPortfolios(Portfolio portfolio)
        {
            var portfolioToRemove = ListPortfolios.FirstOrDefault(x => x.Signature == portfolio.Signature);
            if (portfolioToRemove != null)
            {
                ListPortfolios.Remove(portfolioToRemove);
            }
        }

        private static async Task RemoveTemporaryRestoreFolder(string tempFolder)
        {
            try
            {
                if (Directory.Exists(tempFolder))
                {
                    await Task.Run(() => Directory.Delete(tempFolder, true));
                }
            }
            catch (Exception ex)
            {
                Logger.Warning(ex, "Could not delete temporary restore folder {TempFolder}", tempFolder);
            }
        }

        [RelayCommand]
        private async Task RenamePortfolio(Portfolio portfolio)
        {
            var loc = Localizer.Get();
            if (SelectedPortfolio != null)
            {
                var newPortfolio = await _dialogService.ShowAsync<PortfolioDialog, Portfolio>(new PortfolioDialogParameters(DialogAction.Edit, portfolio));

                if (newPortfolio is not null)
                {
                    Logger.Information("Renaming Portfolio ({0})", portfolio.Name);
                    var renameResult = await _portfolioService.RenamePortfolio(portfolio, newPortfolio);
                    renameResult.Match(
                        Right: _ =>
                        {
                            UpdatePortfoliosList(newPortfolio);
                            SelectedPortfolio = portfolio;
                            Logger.Information("Renaming Portfolio successful");
                        },
                        Left: async error =>
                        {
                            await _dialogService.ShowMessageAsync(
                            loc.GetLocalizedString("Messages_PortfolioRenameFailed_Title"),
                            error.Message,
                            loc.GetLocalizedString("Common_CloseButton"));
                            Logger.Error(error, "Renaming Portfolio failed");
                        });
                }
            }
        }

        private async Task<Either<Error, bool>> RestoreMarketChartsAndReportResult(Portfolio portfolio, string tempFolder)
        {
            var restoreChartsResult = RestoreNeededMarketCharts(
                Path.Combine(tempFolder, "MarketCharts"),
                AppConstants.ChartsFolder);

            return await restoreChartsResult.Match(
                Right: async _ =>
                {
                    Logger.Information("Restore of portfolio {PortfolioName} successful", portfolio.Name);
                    return await Task.FromResult<Either<Error, bool>>(true);
                },
                Left: async err =>
                {
                    var loc = Localizer.Get();
                    await _dialogService.ShowMessageAsync(
                        loc.GetLocalizedString("Messages_PortfolioRestoreWarning_Title"),
                        loc.GetLocalizedString("Messages_PortfolioRestoreWarning_Message"),
                        loc.GetLocalizedString("Common_CloseButton"));
                    Logger.Error(err, "Restore of portfolio {PortfolioName} succeeded, but restoring MarketCharts produced a warning", portfolio.Name);
                    return await Task.FromResult<Either<Error, bool>>(true);
                });
        }

        [RelayCommand]
        private async Task RestorePortfolio(Portfolio portfolio)
        {
            if (portfolio == null || SelectedBackup == null) return;

            if (_portfolioService.CurrentPortfolio == portfolio)
            {
                var isSuccesfull = await PauseServicesAndDisconnect(portfolio);
                if (isSuccesfull)
                {
                    var sourcePathZip = Path.Combine(AppConstants.PortfoliosPath, portfolio.Signature, AppConstants.BackupFolder);
                    var backupFilePath = Path.Combine(sourcePathZip, SelectedBackup.FileName);

                    var restoreResult = await DoRestore(portfolio, backupFilePath);
                    restoreResult.Match(
                        Right: succ =>
                        {
                            _messenger.Send(new ShowAnimationMessage(Colors.Green));
                        },
                        Left: err =>
                        {
                            _messenger.Send(new ShowAnimationMessage(Colors.Red));
                        });
                }
                await ResumeServicesAndConnect(portfolio);
            }
            else
            {
                var sourcePathZip = Path.Combine(AppConstants.PortfoliosPath, portfolio.Signature, AppConstants.BackupFolder);
                var backupFilePath = Path.Combine(sourcePathZip, SelectedBackup.FileName);

                var restoreResult = await DoRestore(portfolio, backupFilePath);
                restoreResult.Match(
                    Right: succ =>
                    {
                        _messenger.Send(new ShowAnimationMessage(Colors.Green));
                    },
                    Left: err =>
                    {
                        _messenger.Send(new ShowAnimationMessage(Colors.Red));
                    });
            }
            RefreshPortfoliosList();
        }

        private async Task<Either<Error, bool>> RestorePortfolio(Portfolio portfolio, string backupFilePath, string tempFolder)
        {
            var restoreSignatureResult = await RestoreSignatureFolder(tempFolder, portfolio, backupFilePath);

            switch (restoreSignatureResult)
            {
                case RestoreResult.Succesfull:
                    return await RestoreMarketChartsAndReportResult(portfolio, tempFolder);

                case RestoreResult.ErrorNonCritical:
                case RestoreResult.None:
                case RestoreResult.ErrorCriticalCanContinue:
                    await ShowRestoreCriticalError();
                    Logger.Error("Restoring the Signature Folder was unsuccessful (ErrorCriticalCanContinue); continued with the existing portfolio");
                    Logger.Error("Restore of portfolio {PortfolioName} failed. No changes were made", portfolio.Name);
                    return true;

                case RestoreResult.ErrorCriticalNeedRecovery:
                    Logger.Error("Restoring the Signature Folder was unsuccessful (ErrorCriticalNeedRecovery); changes need to be reversed");
                    RevertRestore(portfolio);
                    await ShowRestoreCriticalError();
                    Logger.Error("Restore of portfolio {PortfolioName} failed. Changes are reverted", portfolio.Name);
                    return true;

                default:
                    return false;
            }
        }

        [RelayCommand(CanExecute = nameof(CanRestorePortfolioDummy))]
        private Task RestorePortfolioDummy(Portfolio portfolio)
        {
            // this command is dummy because the final command is run through the Flyout that
            // shows when the user clicks on the restore button.
            return Task.CompletedTask;
        }

        private async Task<RestoreResult> RestoreSignatureFolder(string tempFolder, Portfolio portfolio, string backupFilePath)
        {
            var signatureDestPath = Path.Combine(AppConstants.PortfoliosPath, portfolio.Signature);
            var signatureTempPath = Path.Combine(tempFolder, portfolio.Signature);

            RestoreResult result = RestoreResult.None;

            try
            {
                if (Directory.Exists(tempFolder))
                {
                    // ensure an empty Temp folder
                    Directory.Delete(tempFolder, true);
                }

                await ZipFile.ExtractToDirectoryAsync(backupFilePath, tempFolder);

                // Confirm existence of sqlCPT.db in tempFolder
                if (!File.Exists(Path.Combine(signatureTempPath, "sqlCPT.db")))
                {
                    Logger.Error("Database not found in backup");
                    return RestoreResult.ErrorCriticalCanContinue;
                }

                //Check if Destination folder exists. It might be a restore from a backup of a currently non-existing portfolio
                if (!Directory.Exists(signatureDestPath))
                {
                    //new portfolio so add it to the collection and create the signature folder
                    await _portfolioService.AddPortfolio(portfolio, false);
                }

                SecureMandatoryFiles(signatureDestPath);

                var moveResult = MoveFilesToDestination(tempFolder, signatureDestPath, signatureTempPath);
                moveResult.Match(
                    Right: _ =>
                    {
                        result = RestoreResult.Succesfull;
                    },
                    Left: err =>
                    {
                        result = RestoreResult.ErrorCriticalNeedRecovery;
                    });
                return result;
            }
            catch (Exception)
            {
                return RestoreResult.ErrorCriticalNeedRecovery;
            }
        }

        private async Task ResumeServicesAndConnect(Portfolio portfolio)
        {
            var connectResult = await _portfolioService.Connect(portfolio);
            connectResult.Match(
                Right: _ =>
                {
                    Logger.Information("Reconnected to portfolio {PortfolioName}", portfolio.Name);
                    _portfolioService.ResumeUpdateServices();
                    _messenger.Send(new ShowAnimationMessage(Colors.Green));
                },
                Left: async error =>
                {
                    var loc = Localizer.Get();
                    await _dialogService.ShowMessageAsync(
                        loc.GetLocalizedString("Messages_PortfolioRestoreConnectFailed_Title"),
                        error.Message,
                        loc.GetLocalizedString("Common_CloseButton"));
                    Logger.Error(error, "Reconnecting to portfolio {PortfolioName} failed, try to restore from another Restore Point", portfolio.Name);
                    _messenger.Send(new ShowAnimationMessage(Colors.Red));
                });
        }

        private async Task ShowRestoreCriticalError()
        {
            var loc = Localizer.Get();
            await _dialogService.ShowMessageAsync(
                loc.GetLocalizedString("Messages_PortfolioRestoreCriticalError_Title"),
                loc.GetLocalizedString("Messages_PortfolioRestoreCriticalError_Message"),
                loc.GetLocalizedString("Common_CloseButton"));
        }

        private void UpdatePortfoliosList(Portfolio portfolio)
        {
            if (portfolio == null || string.IsNullOrWhiteSpace(portfolio.Signature)) { return; }

            // Find the corresponding item in the existing collection and update its properties
            var existingItem = ListPortfolios?.FirstOrDefault(x => x.Signature == portfolio.Signature);
            if (existingItem != null)
            {
                existingItem.Name = portfolio.Name;
                existingItem.Signature = portfolio.Signature;
                existingItem.LastAccess = portfolio.LastAccess;
            }
        }

        #endregion Private Methods
    }

    public partial class Backup : ObservableObject
    {
        #region Public Properties

        public DateTime BackupDate { get; set; }
        [ObservableProperty] public partial string FileName { get; set; }

        #endregion Public Properties
    }
}