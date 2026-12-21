using FancyFlyout.Views;
using FancyFlyout.Services;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Windows.Graphics;

namespace FancyFlyout.Views.Settings
{
    /// <summary>
    /// Rememory 风格的设置根页面：自定义 48px 标题栏行 + NavigationView
    /// （横跨两行的 RowSpan，内容边距 = 标题栏高度），在 Frame 中承载
    /// 页面。导航在 ItemInvoked 时按头标题映射进行。
    /// </summary>
    public sealed partial class SettingsRootPage : Page
    {
        private NavigationViewItemBase? _lastSelectedMenuItem;
        private readonly Dictionary<NavigationViewItemBase, (Type PageType, string Header)> _navigationMap;
        private readonly InputNonClientPointerSource? _inputNonClientPointerSource;

        public string Title { get; set; } = string.Empty;

        public SettingsRootPage(Window window)
        {
            InitializeComponent();

            window.SetTitleBar(WindowTitleBar);
            _inputNonClientPointerSource = InputNonClientPointerSource.GetForWindowId(window.AppWindow.Id);
            _navigationMap = new()
            {
                { GeneralMenuItem, (typeof(GeneralPage), "GeneralHeader") },
                { KeyboardFlyoutMenuItem, (typeof(KeyboardIndicatorPage), "KeyboardFlyoutHeader") },
                { MediaFlyoutMenuItem, (typeof(MediaIndicatorPage), "MediaFlyoutHeader") },
                { TrackSwitchFlyoutMenuItem, (typeof(MediaSwitchIndicatorPage), "TrackSwitchFlyoutHeader") },
                { SystemFlyoutMenuItem, (typeof(SystemIndicatorPage), "SystemFlyoutHeader") },
                { AdvancedMenuItem, (typeof(AdvancedPage), "AdvancedHeader") },
                { AboutMenuItem, (typeof(AboutPage), "AboutHeader") }
            };

            SettingsWindow.WindowActivated += SettingsWindow_Activated;
            App.Current.SettingsContext.PropertyChanged += Settings_PropertyChanged;
        }

        // 语言变化必须刷新已打开窗口的 chrome：导航标签、
        // 标题栏文本和当前页面的 NavigationView 头标题。
        private void Settings_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName is "AppLanguage" or "" or null)
            {
                DispatcherQueue?.TryEnqueue(() =>
                {
                    UpdateLocalizedTexts();
                    if (_lastSelectedMenuItem is not null &&
                        _navigationMap.TryGetValue(_lastSelectedMenuItem, out var current))
                    {
                        SetHeaderTitle(LocalizationService.T(current.Header));
                    }
                });
            }
        }

        private void SettingsWindow_Activated(object sender, WindowActivatedEventArgs args)
        {
            VisualStateManager.GoToState(this, args.WindowActivationState == WindowActivationState.Deactivated ? "Deactivated" : "Activated", true);
        }

        private void NavigationViewPanel_DisplayModeChanged(NavigationView sender, NavigationViewDisplayModeChangedEventArgs args)
        {
            if (args.DisplayMode == NavigationViewDisplayMode.Minimal)
            {
                VisualStateManager.GoToState(this, "Compact", true);
                _inputNonClientPointerSource?.SetRegionRects(NonClientRegionKind.Passthrough, [new RectInt32(0, 0, 96, 48)]);
            }
            else
            {
                VisualStateManager.GoToState(this, "Default", true);
                _inputNonClientPointerSource?.SetRegionRects(NonClientRegionKind.Passthrough, [new RectInt32(0, 0, 48, 48)]);
            }
        }

        private void NavigationViewPanel_Loaded(object sender, RoutedEventArgs e)
        {
            NavigateTo((NavigationViewItemBase)NavigationViewPanel.SelectedItem);
        }

        private void NavigationViewPanel_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
        {
            NavigateTo(args.InvokedItemContainer, args.RecommendedNavigationTransitionInfo);
        }

        // ---- 侧栏设置搜索（AutoSuggestBox） -------------------------------

        private void SettingsSearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        {
            // 程序化/键盘召回的变化被忽略 — 只过滤实时输入。
            if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput)
            {
                return;
            }

            string query = sender.Text.Trim();
            sender.ItemsSource = query.Length == 0 ? null : SettingsSearchCatalog.Match(query);
        }

        private void SettingsSearchBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
        {
            // 选中的建议优先；回车回退到第一个名称匹配
            // （提交的查询是输入框当前文本）。
            string query = sender.Text.Trim();
            var result = args.ChosenSuggestion as SettingsSearchResult
                ?? (query.Length > 0 ? SettingsSearchCatalog.FirstMatch(query) : null);
            if (result is null)
            {
                return;
            }

            // 选中所属菜单项（嵌套时展开其父组）并
            // 经常规路径导航（头标题 + Frame）。
            foreach (var kvp in _navigationMap)
            {
                if (kvp.Value.PageType == result.PageType)
                {
                    if (kvp.Key is NavigationViewItem item && item.Parent is NavigationViewItem parent)
                    {
                        parent.IsExpanded = true;
                    }
                    NavigationViewPanel.SelectedItem = kvp.Key;
                    NavigateTo(kvp.Key);
                    break;
                }
            }

            // 清空以便下一次搜索（会触发 ProgrammaticQuery TextChange — 被忽略）。
            sender.Text = string.Empty;
            sender.ItemsSource = null;
        }

        private void NavigateTo(NavigationViewItemBase navigationViewItem, [Optional] NavigationTransitionInfo navigationTransitionInfo)
        {
            if (navigationViewItem != _lastSelectedMenuItem &&
                _navigationMap.TryGetValue(navigationViewItem, out var navInfo))
            {
                var navOptions = new FrameNavigationOptions
                {
                    TransitionInfoOverride = navigationTransitionInfo,
                    IsNavigationStackEnabled = true
                };

                NavigationViewFrame.NavigateToType(navInfo.PageType, null, navOptions);
                SetHeaderTitle(LocalizationService.T(navInfo.Header));

                _lastSelectedMenuItem = navigationViewItem;
            }
        }

        // ---- 页面标题入场动画 ------------------------------------------

        private const double HeaderFadeDurationMs = 400;   // 飞入时长；下方曲线相同
        private Microsoft.UI.Composition.Visual? _headerTitleVisual;

        /// <summary>
        /// 设置页面标题（HeaderView 头标题）。前一个标题直接隐藏
        /// （瞬时文本切换），新标题以 flyout 的入场方式进入：
        /// 淡入 0→1 加上从下方飞入（Offset.Y +12 → 0），都在 400ms 内
        /// 使用胶囊飞入曲线 — cubic-bezier(0.16,1)-(0.3,1)（TextBlock 的
        /// visual 上的 composition 动画；头标题的布局位置固定，
        /// 因此 visual 拥有 Offset 是无害的 — 与胶囊相同的模式）。
        /// </summary>
        private void SetHeaderTitle(string title)
        {
            if (HeaderTitle.Text == title)
            {
                return;
            }

            HeaderTitle.Text = title;

            _headerTitleVisual ??= ElementCompositionPreview.GetElementVisual(HeaderTitle);
            var visual = _headerTitleVisual;
            var compositor = visual.Compositor;

            // 先停止 — composition 动画仍拥有子通道时属性赋值会被忽略
            // （入场中途切换导航不能让新标题卡在旧动画的残余状态上）。
            visual.StopAnimation("Opacity");
            visual.StopAnimation("Offset.Y");
            visual.Opacity = 0f;
            visual.Offset = new System.Numerics.Vector3(0, 12f, 0);

            var easeOut = compositor.CreateCubicBezierEasingFunction(new(0.16f, 1f), new(0.3f, 1f));
            var fadeIn = compositor.CreateScalarKeyFrameAnimation();
            fadeIn.InsertKeyFrame(0.0f, 0.0f);
            fadeIn.InsertKeyFrame(1.0f, 1.0f, easeOut);
            fadeIn.Duration = TimeSpan.FromMilliseconds(HeaderFadeDurationMs);
            visual.StartAnimation("Opacity", fadeIn);

            // 从下方飞入：与淡入搭同一条曲线和时长，使标题在淡入的同时
            // 正好升入位置（胶囊飞入模式）。
            var riseIn = compositor.CreateScalarKeyFrameAnimation();
            riseIn.InsertKeyFrame(0.0f, 12f);
            riseIn.InsertKeyFrame(1.0f, 0f, easeOut);
            riseIn.Duration = TimeSpan.FromMilliseconds(HeaderFadeDurationMs);
            visual.StartAnimation("Offset.Y", riseIn);
        }

        /// <summary>
        /// 语言变化后重新应用本地化 chrome（标题栏文本 + 菜单项标签），
        /// 使已打开的窗口跟随更新而不重建。
        /// </summary>
        public void UpdateLocalizedTexts()
        {
            GeneralMenuItem.Content = LocalizationService.T("GeneralHeader");
            FlyoutsMenuItem.Content = LocalizationService.T("FlyoutsHeader");
            KeyboardFlyoutMenuItem.Content = LocalizationService.T("KeyboardFlyoutHeader");
            MediaFlyoutMenuItem.Content = LocalizationService.T("MediaFlyoutHeader");
            TrackSwitchFlyoutMenuItem.Content = LocalizationService.T("TrackSwitchFlyoutHeader");
            SystemFlyoutMenuItem.Content = LocalizationService.T("SystemFlyoutHeader");
            AdvancedMenuItem.Content = LocalizationService.T("AdvancedHeader");
            AboutMenuItem.Content = LocalizationService.T("AboutHeader");
            SettingsSearchBox.PlaceholderText = LocalizationService.T("SearchPlaceholderText");
            AppTitle.Text = Title;
        }

        private void Page_Unloaded(object sender, RoutedEventArgs e)
        {
            NavigationViewFrame.Navigate(typeof(Page));
            SettingsWindow.WindowActivated -= SettingsWindow_Activated;
            App.Current.SettingsContext.PropertyChanged -= Settings_PropertyChanged;
            Bindings.StopTracking();
        }
    }
}
