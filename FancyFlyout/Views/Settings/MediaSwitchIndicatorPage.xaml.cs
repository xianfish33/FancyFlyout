using FancyFlyout.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FancyFlyout.Views.Settings
{
    /// <summary>
    /// 曲目切换指示器页面：启用开关加共享的胶囊个性化
    /// 区块（SwitchStyle 组 — 能力与媒体 flyout 的相同，其中基于封面的背景
    /// 显示刚切换到的新曲目的封面）。
    /// </summary>
    public sealed partial class MediaSwitchIndicatorPage : Page
    {
        private readonly SettingsContext _settings = App.Current.SettingsContext;

        public MediaSwitchIndicatorPage()
        {
            InitializeComponent();
        }

        protected override void OnNavigatedTo(Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
        {
            // 本地化的卡片 chrome（每次导航都会重建页面）。
            ApplyLocalizedChrome();

            // 先设置 IsOn 再订阅，使初始赋值不回写设置。
            SwitchEnableToggle.IsOn = _settings.SwitchIndicatorEnabled;
            SwitchEnableToggle.Toggled += (s, _) => _settings.SwitchIndicatorEnabled = ((ToggleSwitch)s).IsOn;

            // 语言变化同样实时刷新当前页面。
            Unloaded += MediaSwitchIndicatorPage_Unloaded;
            _settings.PropertyChanged += Settings_PropertyChanged;
        }

        private void Settings_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName is "AppLanguage" or "" or null)
            {
                DispatcherQueue?.TryEnqueue(ApplyLocalizedChrome);
            }
        }

        private void MediaSwitchIndicatorPage_Unloaded(object sender, RoutedEventArgs e)
        {
            _settings.PropertyChanged -= Settings_PropertyChanged;
        }

        /// <summary>应用本地化的卡片 chrome。</summary>
        private void ApplyLocalizedChrome()
        {
            SwitchSectionTitle.Text = LocalizationService.T("TrackSwitchFlyoutHeader");
            PersonalizationSectionTitle.Text = LocalizationService.T("PersonalizationHeader");
            SwitchEnableCard.Header = LocalizationService.T("SwitchEnableHeader");
            SwitchEnableCard.Description = LocalizationService.T("SwitchEnableDescription");
        }
    }
}
