using Microsoft.Win32.TaskScheduler;

namespace CryptoPortfolioTracker.Services
{
    internal class ScheduledTaskService
    {
        private readonly string _exePath;
        private readonly Func<string, string> _getLocalizedString;
        private readonly string _scheduledTaskName;
        private readonly string _taskDescription;
        private bool _taskNeedsUpdatedSettings;

        public ScheduledTaskService(string scheduledTaskName, string exePath, string triggerTime, string taskDescription, Func<string, string> getLocalizedString)
        {
            _scheduledTaskName = scheduledTaskName;
            _exePath = exePath;
            _taskDescription = taskDescription;
            _getLocalizedString = getLocalizedString;
        }

        public async System.Threading.Tasks.Task SetupScheduledTaskAsync(Window? splash)
        {
            var registered = await IsTaskProperlyRegisteredAsync();
            if (!registered)
            {
                if (!AdminCheck.IsRunAsAdmin())
                {
                    var explainer = _taskNeedsUpdatedSettings
                                        ? _getLocalizedString("Messages_ScheduledTaskMod_Explainer")
                                        : _getLocalizedString("Messages_ScheduledTask_Explainer");

                    var dialog = new ContentDialog
                    {
                        Title = _getLocalizedString("Messages_ScheduledTask_Title"),
                        Content = new ScrollViewer
                        {
                            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                            VerticalScrollMode = ScrollMode.Auto,
                            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                            Content = new TextBlock
                            {
                                Text = explainer,
                                TextWrapping = TextWrapping.Wrap
                            }
                        },
                        XamlRoot = splash?.Content.XamlRoot,
                        CloseButtonText = "OK"
                    };
                    await dialog.ShowAsync();
                    await RestartAsAdmin();
                }
                else
                {
                    RegisterScheduledTask();
                }
            }
        }

        private System.Threading.Tasks.Task<bool> IsTaskProperlyRegisteredAsync()
        {
            using TaskService ts = new TaskService();
            TaskFolder folder = ts.GetFolder(@"\");
            var task = folder.Tasks.FirstOrDefault(t => t.Name == _scheduledTaskName);

            if (task is null)
            {
                _taskNeedsUpdatedSettings = false;
                return System.Threading.Tasks.Task.FromResult(false);
            }

            _taskNeedsUpdatedSettings = !HasExpectedSettings(task);
            return System.Threading.Tasks.Task.FromResult(!_taskNeedsUpdatedSettings);
        }

        private bool HasExpectedSettings(Microsoft.Win32.TaskScheduler.Task task)
        {
            var definition = task.Definition;
            var action = definition.Actions.OfType<ExecAction>().SingleOrDefault();
            var trigger = definition.Triggers.OfType<DailyTrigger>().SingleOrDefault();

            return definition.RegistrationInfo.Description == _taskDescription
                && definition.Principal.LogonType == TaskLogonType.InteractiveToken
                && System.Security.Principal.WindowsIdentity.GetCurrent().Name.Contains(definition.Principal.UserId, StringComparison.OrdinalIgnoreCase)
                && definition.Principal.RunLevel == TaskRunLevel.Highest
                && definition.Actions.Count == 1
                && action is not null
#if !DEBUG
                && string.Equals(Path.GetFullPath(action.Path), Path.GetFullPath(_exePath), StringComparison.OrdinalIgnoreCase)
#endif
                && definition.Triggers.Count == 1
                && trigger is not null
                && trigger.DaysInterval == 1
                && trigger.StartBoundary.TimeOfDay == TimeSpan.FromHours(3)
                && trigger.Repetition.Interval == TimeSpan.FromHours(1)
                && trigger.Repetition.Duration == TimeSpan.FromHours(20)
                && !definition.Settings.DisallowStartIfOnBatteries
                && !definition.Settings.StopIfGoingOnBatteries
                && !definition.Settings.RunOnlyIfIdle
                && !definition.Settings.IdleSettings.StopOnIdleEnd
                && definition.Settings.StartWhenAvailable;
        }

        private void RegisterScheduledTask()
        {
            using (TaskService ts = new TaskService())
            {
                TaskDefinition td = ts.NewTask();
                td.RegistrationInfo.Description = _taskDescription;
                td.Principal.LogonType = TaskLogonType.InteractiveToken;
                td.Principal.UserId = System.Security.Principal.WindowsIdentity.GetCurrent().Name;
                td.Principal.RunLevel = TaskRunLevel.Highest;

                var repetition = new RepetitionPattern(TimeSpan.FromHours(1), TimeSpan.FromHours(20));
                var dailyTrigger = new DailyTrigger { Repetition = repetition, StartBoundary = DateTime.Today.AddHours(3) };
                td.Triggers.Add(dailyTrigger);

                td.Actions.Add(new ExecAction(_exePath, null, null));
                td.Settings.DisallowStartIfOnBatteries = false;
                td.Settings.StopIfGoingOnBatteries = false;
                td.Settings.RunOnlyIfIdle = false;
                td.Settings.IdleSettings.StopOnIdleEnd = false;
                td.Settings.StartWhenAvailable = true;

                ts.RootFolder.RegisterTaskDefinition(_scheduledTaskName, td);
            }
        }

        private async System.Threading.Tasks.Task RestartAsAdmin()
        {
            var exeName = Environment.ProcessPath;
            var startInfo = new ProcessStartInfo(exeName)
            {
                UseShellExecute = true,
                Verb = "runas"
            };
            try
            {
                Process.Start(startInfo);
                Application.Current.Exit();
            }
            catch (Exception ex)
            {
                var dialog = new ContentDialog
                {
                    Title = "Error",
                    Content = $"Failed to restart application as administrator: {ex.Message}",
                    CloseButtonText = "OK"
                };
                await dialog.ShowAsync();
            }
        }
    }
}