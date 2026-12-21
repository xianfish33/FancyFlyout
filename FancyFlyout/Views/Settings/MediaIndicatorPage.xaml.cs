using FancyFlyout.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FancyFlyout.Views.Settings
{
    /// <summary>
    /// 媒体 flyout 页面：启用开关 + 内容选项开关加共享的胶囊
    /// 个性化区块。按键钩子和媒体 flyout 实时读取这些设置，
    /// 因此开关无需重启即立即生效。
    /// </summary>
    public sealed partial class MediaIndicatorPage : Page
    {
        private readonly SettingsContext _settings = App.Current.SettingsContext;

        public MediaIndicatorPage()
        {
            InitializeComponent();
        }

        protected override void OnNavigatedTo(Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
        {
            // 本地化的卡片 chrome（每次导航都会重建页面）。
            ApplyLocalizedChrome();

            // 先设置 IsOn 再订阅，使初始赋值不回写设置。
            MediaEnableToggle.IsOn = _settings.MediaIndicatorEnabled;
            MediaProgressBarToggle.IsOn = _settings.MediaShowProgressBar;
            MediaOrderControlsToggle.IsOn = _settings.MediaShowOrderControls;
            MediaPlayPauseToggle.IsOn = _settings.MediaShowPlayPause;

            MediaEnableToggle.Toggled += (s, _) => _settings.MediaIndicatorEnabled = ((ToggleSwitch)s).IsOn;
            MediaProgressBarToggle.Toggled += (s, _) => _settings.MediaShowProgressBar = ((ToggleSwitch)s).IsOn;
            MediaOrderControlsToggle.Toggled += (s, _) => _settings.MediaShowOrderControls = ((ToggleSwitch)s).IsOn;
            MediaPlayPauseToggle.Toggled += (s, _) => _settings.MediaShowPlayPause = ((ToggleSwitch)s).IsOn;

            // 语言变化同样实时刷新当前页面。
            Unloaded += MediaIndicatorPage_Unloaded;
            _settings.PropertyChanged += Settings_PropertyChanged;
        }

        private void Settings_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName is "AppLanguage" or "" or null)
            {
                DispatcherQueue?.TryEnqueue(ApplyLocalizedChrome);
            }
        }

        private void MediaIndicatorPage_Unloaded(object sender, RoutedEventArgs e)
        {
            _settings.PropertyChanged -= Settings_PropertyChanged;
        }

        /// <summary>应用本地化的卡片 chrome。</summary>
        private void ApplyLocalizedChrome()
        {
            MediaSectionTitle.Text = LocalizationService.T("MediaFlyoutHeader");
            PersonalizationSectionTitle.Text = LocalizationService.T("PersonalizationHeader");
            MediaEnableExpander.Header = LocalizationService.T("MediaEnableHeader");
            MediaEnableExpander.Description = LocalizationService.T("MediaEnableDescription");
            MediaProgressBarCard.Header = LocalizationService.T("MediaProgressBarHeader");
            MediaProgressBarCard.Description = LocalizationService.T("MediaProgressBarDescription");
            MediaOrderControlsCard.Header = LocalizationService.T("MediaOrderControlsHeader");
            MediaOrderControlsCard.Description = LocalizationService.T("MediaOrderControlsDescription");
            MediaPlayPauseCard.Header = LocalizationService.T("MediaPlayPauseHeader");
            MediaPlayPauseCard.Description = LocalizationService.T("MediaPlayPauseDescription");
        }
    }
}
