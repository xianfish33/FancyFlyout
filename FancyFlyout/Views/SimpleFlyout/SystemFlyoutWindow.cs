using FancyFlyout.Views.SimpleFlyout;
using Microsoft.UI;

namespace FancyFlyout.Views.SimpleFlyout
{
    /// <summary>系统操作指示器的独立 <see cref="SimpleFlyoutWindow"/> 实例</summary>
    public static class SystemFlyoutWindow
    {
        private static SimpleFlyoutWindow? _instance;

        public static void ShowSystemFlyout(string radioKey, bool isOn) =>
            (_instance ??= new SystemFlyoutInstance()).ShowTrigger(radioKey, isOn);

        private sealed class SystemFlyoutInstance : SimpleFlyoutWindow
        {
            public SystemFlyoutInstance() : base("FancyFlyout_SystemFlyout")
            {
            }

            protected override bool ContinuousDisplayEnabled => App.Current.SettingsContext.SystemContinuousDisplay;

            protected override SimpleIndicatorRootPage CreateRootPage(
                Microsoft.UI.Xaml.Hosting.DesktopWindowXamlSource xamlSource, WindowId windowId)
                => new SystemFlyoutRootPage(xamlSource, windowId);
        }
    }
}
