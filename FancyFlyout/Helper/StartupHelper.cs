using Microsoft.Win32;
using System;

namespace FancyFlyout.Helper
{
    /// <summary>
    /// 自启动：
    /// 经典的 HKCU Run 键 和 一个带登录触发器的计划任务（用户级)
    /// 第二次启动会被重定向到第一个实例（单实例重定向）
    /// </summary>
    internal static class StartupHelper
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "FancyFlyout";
        private const string TaskName = "FancyFlyout";

        private const int TriggerLogon = 9;
        private const int ActionExec = 0;
        private const int CreateOrUpdate = 6;
        private const int LogonInteractiveToken = 3;

        public static bool IsEnabled()
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
            return key?.GetValue(ValueName) is not null || TaskExists();
        }

        public static void SetEnabled(bool enabled)
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            if (key is not null)
            {
                if (enabled)
                {
                    key.SetValue(ValueName, $"\"{Environment.ProcessPath}\"");
                }
                else
                {
                    key.DeleteValue(ValueName, throwOnMissingValue: false);
                }
            }

            // 登录任务是尽力而为：任何失败都让 Run 键保持为可用机制
            // 开关状态反映 Run 键 OR 计划任务
            if (enabled)
            {
                RegisterLogonTask();
            }
            else
            {
                UnregisterLogonTask();
            }
        }

        #region Task Scheduler (logon trigger, per current user)

        private static dynamic CreateScheduler()
        {
            var type = Type.GetTypeFromProgID("Schedule.Service")
                ?? throw new InvalidOperationException("Task Scheduler COM unavailable.");
            dynamic scheduler = Activator.CreateInstance(type)!;
            scheduler.Connect();
            return scheduler;
        }

        private static bool TaskExists()
        {
            try
            {
                dynamic scheduler = CreateScheduler();
                dynamic root = scheduler.GetFolder("\\");
                _ = root.GetTask(TaskName);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void RegisterLogonTask()
        {
            try
            {
                dynamic scheduler = CreateScheduler();
                dynamic root = scheduler.GetFolder("\\");
                dynamic definition = scheduler.NewTask(0);
                definition.RegistrationInfo.Description = "FancyFlyout (start at user logon)";

                // 后台应用：不受电池限制，且无执行时长限制
                definition.Settings.DisallowStartIfOnBatteries = false;
                definition.Settings.StopIfGoingOnBatteries = false;
                definition.Settings.ExecutionTimeLimit = "PT0S";

                // 按用户登录触发器：在 THIS 用户每次登录时触发
                dynamic trigger = definition.Triggers.Create(TriggerLogon);
                trigger.UserId = $"{Environment.UserDomainName}\\{Environment.UserName}";
                trigger.Enabled = true;

                dynamic action = definition.Actions.Create(ActionExec);
                action.Path = Environment.ProcessPath;

                root.RegisterTaskDefinition(
                    TaskName, definition, CreateOrUpdate, null, null, LogonInteractiveToken);
            }
            catch
            {
            }
        }

        private static void UnregisterLogonTask()
        {
            try
            {
                dynamic scheduler = CreateScheduler();
                dynamic root = scheduler.GetFolder("\\");
                root.DeleteTask(TaskName, 0);
            }
            catch
            {
            }
        }

        #endregion
    }
}
