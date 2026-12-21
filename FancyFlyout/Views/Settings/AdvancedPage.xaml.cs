using FancyFlyout.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;

namespace FancyFlyout.Views.Settings
{
    /// <summary>
    /// 高级（面向诊断的）选项：裁剪/输入区域的扩展边距
    /// 及其圆角形状。两者都是 SettingsContext 上的全局设置，应用于
    /// 每个使用 SetWindowRgn 输入区域的 flyout（媒体播放 + 曲目切换
    /// 指示器）；flyout 页面监听相同的 PropertyChanged，并在胶囊显示期间
    /// 实时重新推导区域。
    /// </summary>
    public sealed partial class AdvancedPage : Page
    {
        private readonly SettingsContext _settings = App.Current.SettingsContext;

        public AdvancedPage()
        {
            InitializeComponent();
        }

        protected override void OnNavigatedTo(Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
        {
            // 本地化的卡片 chrome（每次导航都会重建页面）。
            ApplyLocalizedChrome();

            // 先设置控件状态再订阅，使初始赋值不回写设置。
            RegionExpandBox.Value = _settings.RegionExpandMargin;
            RegionSquareToggle.IsOn = _settings.RegionSquareCorners;

            RegionExpandBox.ValueChanged += RegionExpandBox_ValueChanged;
            RegionSquareToggle.Toggled += (s, _) => _settings.RegionSquareCorners = ((ToggleSwitch)s).IsOn;

            // 语言变化同样实时刷新当前页面。
            Unloaded += AdvancedPage_Unloaded;
            _settings.PropertyChanged += Settings_PropertyChanged;
        }

        private void Settings_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName is "AppLanguage" or "" or null)
            {
                DispatcherQueue?.TryEnqueue(ApplyLocalizedChrome);
            }
        }

        private void AdvancedPage_Unloaded(object sender, RoutedEventArgs e)
        {
            _settings.PropertyChanged -= Settings_PropertyChanged;
        }

        /// <summary>应用本地化的卡片 chrome。</summary>
        private void ApplyLocalizedChrome()
        {
            RegionExpandCard.Header = LocalizationService.T("RegionExpandHeader");
            RegionExpandCard.Description = LocalizationService.T("RegionExpandDescription");
            RegionSquareCard.Header = LocalizationService.T("RegionSquareHeader");
            RegionSquareCard.Description = LocalizationService.T("RegionSquareDescription");
        }

        private void RegionExpandBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
        {
            if (double.IsFinite(args.NewValue))
            {
                // -1 = 自动（跟随边框厚度）；属性内部会钳制。
                _settings.RegionExpandMargin = args.NewValue;
            }
        }
    }
}
