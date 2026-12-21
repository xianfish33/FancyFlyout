using FancyFlyout.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FancyFlyout.Views.Settings
{
    /// <summary>
    /// 系统操作 flyout（胶囊）页面：蓝牙 / Wi-Fi 启用开关加
    /// 共享的胶囊个性化区块（独立的 SystemStyle 组）。
    /// SystemRadioService 在每次无线设备事件时实时读取这些设置，
    /// 因此开关无需重启即立即生效。
    /// </summary>
    public sealed partial class SystemIndicatorPage : Page
    {
        private readonly SettingsContext _settings = App.Current.SettingsContext;

        public SystemIndicatorPage()
        {
            InitializeComponent();
        }

        protected override void OnNavigatedTo(Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
        {
            // 本地化的卡片 chrome（每次导航都会重建页面）。
            ApplyLocalizedChrome();

            // 先设置 IsOn 再订阅，使初始赋值不回写设置。
            BluetoothToggle.IsOn = _settings.BluetoothEnabled;
            WifiToggle.IsOn = _settings.WifiEnabled;

            BluetoothToggle.Toggled += (s, _) => _settings.BluetoothEnabled = ((ToggleSwitch)s).IsOn;
            WifiToggle.Toggled += (s, _) => _settings.WifiEnabled = ((ToggleSwitch)s).IsOn;

            // 语言变化同样实时刷新当前页面。
            Unloaded += SystemIndicatorPage_Unloaded;
            _settings.PropertyChanged += Settings_PropertyChanged;
        }

        private void Settings_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName is "AppLanguage" or "" or null)
            {
                DispatcherQueue?.TryEnqueue(ApplyLocalizedChrome);
            }
        }

        private void SystemIndicatorPage_Unloaded(object sender, RoutedEventArgs e)
        {
            _settings.PropertyChanged -= Settings_PropertyChanged;
        }

        /// <summary>应用本地化的卡片 chrome。</summary>
        private void ApplyLocalizedChrome()
        {
            SystemSectionTitle.Text = LocalizationService.T("SystemFlyoutHeader");
            PersonalizationSectionTitle.Text = LocalizationService.T("PersonalizationHeader");
            BluetoothCard.Header = LocalizationService.T("FlyoutBluetoothHeader");
            BluetoothCard.Description = LocalizationService.T("FlyoutBluetoothDescription");
            WifiCard.Header = LocalizationService.T("FlyoutWifiHeader");
            WifiCard.Description = LocalizationService.T("FlyoutWifiDescription");
        }
    }
}
