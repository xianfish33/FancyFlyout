using FancyFlyout.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FancyFlyout.Views.Settings
{
    /// <summary>
    /// 键盘 flyout（胶囊）页面：各键启用开关加共享的胶囊
    /// 个性化区块。键盘钩子在每次派发的按键事件上实时读取这些设置，
    /// 因此开关无需重启即立即生效。
    /// </summary>
    public sealed partial class KeyboardIndicatorPage : Page
    {
        private readonly SettingsContext _settings = App.Current.SettingsContext;

        public KeyboardIndicatorPage()
        {
            InitializeComponent();
        }

        protected override void OnNavigatedTo(Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
        {
            // 本地化的卡片 chrome（每次导航都会重建页面）。
            ApplyLocalizedChrome();

            // 先设置 IsOn 再订阅，使初始赋值不回写设置。
            CapsLockToggle.IsOn = _settings.CapsLockEnabled;
            NumLockToggle.IsOn = _settings.NumLockEnabled;
            ScrollLockToggle.IsOn = _settings.ScrollLockEnabled;
            InsertToggle.IsOn = _settings.InsertEnabled;

            CapsLockToggle.Toggled += (s, _) => _settings.CapsLockEnabled = ((ToggleSwitch)s).IsOn;
            NumLockToggle.Toggled += (s, _) => _settings.NumLockEnabled = ((ToggleSwitch)s).IsOn;
            ScrollLockToggle.Toggled += (s, _) => _settings.ScrollLockEnabled = ((ToggleSwitch)s).IsOn;
            InsertToggle.Toggled += (s, _) => _settings.InsertEnabled = ((ToggleSwitch)s).IsOn;

            // 语言变化同样实时刷新当前页面。
            Unloaded += KeyboardIndicatorPage_Unloaded;
            _settings.PropertyChanged += Settings_PropertyChanged;
        }

        private void Settings_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName is "AppLanguage" or "" or null)
            {
                DispatcherQueue?.TryEnqueue(ApplyLocalizedChrome);
            }
        }

        private void KeyboardIndicatorPage_Unloaded(object sender, RoutedEventArgs e)
        {
            _settings.PropertyChanged -= Settings_PropertyChanged;
        }

        /// <summary>应用本地化的卡片 chrome。</summary>
        private void ApplyLocalizedChrome()
        {
            KeyboardSectionTitle.Text = LocalizationService.T("KeyboardFlyoutHeader");
            PersonalizationSectionTitle.Text = LocalizationService.T("PersonalizationHeader");
            CapsLockCard.Header = LocalizationService.T("FlyoutCapsHeader");
            CapsLockCard.Description = LocalizationService.T("FlyoutCapsDescription");
            NumLockCard.Header = LocalizationService.T("FlyoutNumHeader");
            NumLockCard.Description = LocalizationService.T("FlyoutNumDescription");
            ScrollLockCard.Header = LocalizationService.T("FlyoutScrollHeader");
            ScrollLockCard.Description = LocalizationService.T("FlyoutScrollDescription");
            InsertCard.Header = LocalizationService.T("FlyoutInsertHeader");
            InsertCard.Description = LocalizationService.T("FlyoutInsertDescription");
        }
    }
}
