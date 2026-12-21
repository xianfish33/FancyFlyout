using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using System;
using System.Runtime.InteropServices;
using System.Threading;
using WinRT;

namespace FancyFlyout
{
    public class Program
    {
        private const string InstanceKey = "FancyFlyout";

        [STAThread]
        static int Main(string[] args)
        {
            ComWrappersSupport.InitializeComWrappers();

            // 单实例
            var instance = AppInstance.FindOrRegisterForKey(InstanceKey);
            if (!instance.IsCurrent)
            {
                var activatedArgs = AppInstance.GetCurrent().GetActivatedEventArgs();
                if (activatedArgs is not null)
                {
                    instance.RedirectActivationToAsync(activatedArgs).AsTask().Wait();
                }
                return 0;
            }

            Application.Start((p) =>
            {
                var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
                SynchronizationContext.SetSynchronizationContext(context);
                _ = new App(args);
            });

            return 0;
        }
    }
}
