using FancyFlyout.Views.SimpleFlyout;
using Microsoft.UI;

namespace FancyFlyout.Views.LockFlyout
{
    /// <summary>
    /// 键盘（锁定键）胶囊的独立 <see cref="SimpleFlyoutWindow"/> 实例（窗口类 FancyFlyout_LockFlyout）
    /// 所有窗口机制都在基类；本类只固定键盘设置（KeyboardContinuousDisplay 开关、LockFlyoutRootPage）
    /// 并保留App.xaml.cs 使用的公共 API：<see cref="ShowLockFlyout(string, bool)"/>。
    /// </summary>
    public static class LockFlyoutWindow
    {
        private static SimpleFlyoutWindow? _instance;

        public static void ShowLockFlyout(string keyName, bool isOn) =>
            (_instance ??= new LockFlyoutInstance()).ShowTrigger(keyName, isOn);

        private sealed class LockFlyoutInstance : SimpleFlyoutWindow
        {
            public LockFlyoutInstance() : base("FancyFlyout_LockFlyout")
            {
            }

            protected override bool ContinuousDisplayEnabled => App.Current.SettingsContext.KeyboardContinuousDisplay;

            protected override SimpleIndicatorRootPage CreateRootPage(
                Microsoft.UI.Xaml.Hosting.DesktopWindowXamlSource xamlSource, WindowId windowId)
                => new LockFlyoutRootPage(xamlSource, windowId);
        }
    }
}
