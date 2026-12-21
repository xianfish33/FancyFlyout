using FancyFlyout.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System;
using System.Collections.Generic;

namespace FancyFlyout.Views.Settings
{
    /// <summary>本区块编辑哪个指示器的样式组。</summary>
    public enum FlyoutKind
    {
        Keyboard = 0,
        Media = 1,
        TrackSwitch = 2,
        System = 3
    }

    /// <summary>
    /// 胶囊外观区块（先前的 Personalization 页面），由 <see cref="Kind"/> 参数化 —
    /// 键盘胶囊和媒体 flyout 各自拥有独立的样式组
    /// （SettingsContext.KeyboardStyle / MediaStyle），因此它们的个性化设置
    /// 被分开管理。更改立即穿透 — flyout 页面经 PropertyChanged 实时重新应用样式。
    /// 颜色编辑在 Flyout（独立顶层弹出窗口）中打开，Rememory 模式。
    /// </summary>
    public sealed partial class PersonalizationSectionControl : UserControl
    {
        private readonly SettingsContext _settings = App.Current.SettingsContext;
        private bool _wired;

        /// <summary>本区块编辑哪个指示器；由宿主页面在 XAML 中设置。</summary>
        public FlyoutKind Kind { get; set; } = FlyoutKind.Keyboard;

        /// <summary>本区块编辑的样式组（每个指示器独立）。</summary>
        private new FlyoutStyleSettings Style =>
            Kind switch
            {
                FlyoutKind.Media => _settings.MediaStyle,
                FlyoutKind.TrackSwitch => _settings.SwitchStyle,
                FlyoutKind.System => _settings.SystemStyle,
                _ => _settings.KeyboardStyle
            };

        public PersonalizationSectionControl()
        {
            InitializeComponent();

            // 状态 + 订阅在 Loaded 时接线：XAML 解析器在构造函数之后才赋值 Kind，
            // 因此在那之前样式组未知（父级的 Loaded 触发时子级已加载完成）。
            Loaded += PersonalizationSectionControl_Loaded;
            Unloaded += PersonalizationSectionControl_Unloaded;
            _settings.PropertyChanged += Settings_PropertyChanged;
        }

        private void PersonalizationSectionControl_Loaded(object sender, RoutedEventArgs e)
        {
            if (_wired)
            {
                return;
            }
            _wired = true;

            // 本地化的卡片 chrome。
            ApplyLocalizedChrome();

            // 先刷新状态再挂订阅，使初始赋值不回写。
            RefreshControlStates();

            OffsetBox.ValueChanged += OffsetBox_ValueChanged;
            CornerRadiusBox.ValueChanged += CornerRadiusBox_ValueChanged;
            ThicknessSlider.ValueChanged += ThicknessSlider_ValueChanged;
            MinWidthBox.ValueChanged += MinWidthBox_ValueChanged;
            MaxWidthBox.ValueChanged += MaxWidthBox_ValueChanged;
            MinHeightBox.ValueChanged += MinHeightBox_ValueChanged;
            ExtendToEdgeToggle.Toggled += (s, _) => Style.ExtendToEdge = ((ToggleSwitch)s).IsOn;
            DwellBox.ValueChanged += DwellBox_ValueChanged;
            FadeInCheck.Checked += FadeChildCheckChanged;
            FadeInCheck.Unchecked += FadeChildCheckChanged;
            FadeOutCheck.Checked += FadeChildCheckChanged;
            FadeOutCheck.Unchecked += FadeChildCheckChanged;
            FadeMasterCheck.Click += FadeMasterCheck_Click;

            // NumberBox 只有在回车/失焦/点击步进时才提交输入文本，因此胶囊会
            // 滞后直到用户按回车。挂接模板内部的 TextBox，使每个能解析为有效
            // 范围内数字的击键立即提交，输入时可见胶囊实时刷新。父级的
            // Loaded 在子级加载之后触发，因此模板已经实现 —
            // 直接挂接而不再等另一次 Loaded。
            AttachEagerCommit(OffsetBox);
            AttachEagerCommit(CornerRadiusBox);
            // MinWidth 只接受偶数值 — 把输入/步进的值取整到 2 的倍数。
            AttachEagerCommit(MinWidthBox, value => Math.Round(value / 2d, MidpointRounding.AwayFromZero) * 2);
            // MaxWidth（正在播放上限）：相同的偶数取整规则。
            AttachEagerCommit(MaxWidthBox, value => Math.Round(value / 2d, MidpointRounding.AwayFromZero) * 2);
            AttachEagerCommit(MinHeightBox);
            AttachEagerCommit(DwellBox);
            AttachEagerCommit(PositionLeftMarginBox);
            AttachEagerCommit(PositionCenterOffsetBox);
            AttachEagerCommit(PositionRightMarginBox);
            AttachEagerCommit(AvoidDistanceBox);
            AttachEagerCommit(ArtCornerRadiusBox);
        }

        private void RefreshControlStates()
        {
            var style = Style;
            OffsetBox.Value = style.VerticalOffset;
            CornerRadiusBox.Value = style.CornerRadius;
            ThicknessSlider.Value = style.BorderThickness;
            MinWidthBox.Value = Kind == FlyoutKind.TrackSwitch ? style.MaxWidth : style.MinWidth;
            MinHeightBox.Value = style.MinHeight;
            ExtendToEdgeToggle.IsOn = style.ExtendToEdge;
            DwellBox.Value = style.DwellMs;
            // 淡入子项先于主控状态，然后主控由其推导视觉状态。
            FadeInCheck.IsChecked = style.FadeInEnabled;
            FadeOutCheck.IsChecked = style.FadeOutEnabled;
            UpdateFadeMasterState();
            UpdateSwatches();

            // 背景框 + 位置框：仅媒体和曲目切换指示器
            // （键盘 AND 系统胶囊始终底部居中且没有封面）。
            bool hasArtAndPosition = Kind is FlyoutKind.Media or FlyoutKind.TrackSwitch;
            AccentCard.Visibility = hasArtAndPosition ? Visibility.Collapsed : Visibility.Visible;
            BackgroundExpander.Visibility = hasArtAndPosition ? Visibility.Visible : Visibility.Collapsed;
            ArtCornerRadiusCard.Visibility = hasArtAndPosition ? Visibility.Visible : Visibility.Collapsed;
            // 最大宽度上限卡片只是正在播放媒体指示器的设置。
            MaxWidthCard.Visibility = Kind == FlyoutKind.Media ? Visibility.Visible : Visibility.Collapsed;
            PositionExpander.Visibility = hasArtAndPosition ? Visibility.Visible : Visibility.Collapsed;
            // 躲让设置只属于曲目切换指示器。
            AvoidExpander.Visibility = Kind == FlyoutKind.TrackSwitch ? Visibility.Visible : Visibility.Collapsed;
            // "持续显示"只属于曲目切换指示器（全局设置）。
            SwitchContinuousCard.Visibility = Kind == FlyoutKind.TrackSwitch ? Visibility.Visible : Visibility.Collapsed;
            if (Kind == FlyoutKind.TrackSwitch)
            {
                // Toggled 会回写相同值；安全。
                SwitchContinuousToggle.IsOn = _settings.SwitchContinuousDisplay;
                DodgeExtendToggle.IsOn = style.DodgeExtendToEdge;
            }
            // "持续显示"的键盘变体（全局设置，相同规则）。
            KeyboardContinuousCard.Visibility = Kind == FlyoutKind.Keyboard ? Visibility.Visible : Visibility.Collapsed;
            if (Kind == FlyoutKind.Keyboard)
            {
                KeyboardContinuousToggle.IsOn = _settings.KeyboardContinuousDisplay;
            }
            // "持续显示"的系统变体（全局设置，相同规则）。
            SystemContinuousCard.Visibility = Kind == FlyoutKind.System ? Visibility.Visible : Visibility.Collapsed;
            if (Kind == FlyoutKind.System)
            {
                // Toggled 会回写相同值；安全。
                SystemContinuousToggle.IsOn = _settings.SystemContinuousDisplay;
            }
            if (hasArtAndPosition)
            {
                // SelectionChanged 会回写相同值；安全。
                BackgroundModeBox.SelectedIndex = (int)style.BackgroundMode;
                ArtBlurSlider.Value = style.ArtBlurAmount;
                ArtFillBox.SelectedIndex = (int)style.ArtFillMode;
                ArtAccentOpacitySlider.Value = style.ArtAccentOpacity;
                ArtTintSwatch.Background = new SolidColorBrush(style.ArtTintColor);
                UpdateBackgroundSubitemVisibility();

                // ValueChanged 会回写相同值；安全。
                ArtCornerRadiusBox.Value = style.ArtCornerRadius;
                MaxWidthBox.Value = style.MaxWidth;

                // SelectionChanged/ValueChanged 会回写相同的值；安全。
                PositionBox.SelectedIndex = (int)style.HorizontalPosition;
                PositionLeftMarginBox.Value = style.LeftMargin;
                PositionCenterOffsetBox.Value = style.CenterOffsetX;
                PositionRightMarginBox.Value = style.RightMargin;
                UpdatePositionSubitemVisibility();

                // 躲让值（仅曲目切换；对其他类型同步也无害）。
                AvoidToggle.IsOn = style.AvoidMediaPlayEnabled;
                AvoidDistanceBox.Value = style.AvoidDistance;
                // 依据显示位置重建选项并重新选中
                // 存储的方向（SelectionChanged 会回写相同值）。
                UpdateAvoidDirectionOptions();
            }
        }

        /// <summary>
        /// 只显示与所选背景模式匹配的子项配置
        /// （子项不带垂直边距 — 见 FadeExpander 模式）。
        /// </summary>
        private void UpdateBackgroundSubitemVisibility()
        {
            var mode = Style.BackgroundMode;
            AcrylicAccentCard.Visibility = mode == FlyoutBackgroundMode.Acrylic ? Visibility.Visible : Visibility.Collapsed;
            ArtBlurCard.Visibility = mode == FlyoutBackgroundMode.BlurredArtwork ? Visibility.Visible : Visibility.Collapsed;
            ArtFillCard.Visibility = mode == FlyoutBackgroundMode.BlurredArtwork ? Visibility.Visible : Visibility.Collapsed;
            ArtTintCard.Visibility = mode == FlyoutBackgroundMode.BlurredArtwork ? Visibility.Visible : Visibility.Collapsed;
            ArtAccentOpacityCard.Visibility = mode == FlyoutBackgroundMode.AcrylicArtworkAccent ? Visibility.Visible : Visibility.Collapsed;
        }

        private void BackgroundModeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (BackgroundModeBox.SelectedIndex >= 0)
            {
                Style.BackgroundMode = (FlyoutBackgroundMode)BackgroundModeBox.SelectedIndex;
                UpdateBackgroundSubitemVisibility();
            }
        }

        /// <summary>
        /// 只显示与所选显示位置匹配的子项配置：
        /// BottomLeft → 左边距，BottomCenter → 水平中轴偏移，
        /// BottomRight → 右边距（子项不带垂直边距）。
        /// </summary>
        private void UpdatePositionSubitemVisibility()
        {
            var position = Style.HorizontalPosition;
            PositionLeftMarginCard.Visibility = position == FlyoutHorizontalPosition.BottomLeft ? Visibility.Visible : Visibility.Collapsed;
            PositionCenterOffsetCard.Visibility = position == FlyoutHorizontalPosition.BottomCenter ? Visibility.Visible : Visibility.Collapsed;
            PositionRightMarginCard.Visibility = position == FlyoutHorizontalPosition.BottomRight ? Visibility.Visible : Visibility.Collapsed;
        }

        private void PositionBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (PositionBox.SelectedIndex >= 0)
            {
                Style.HorizontalPosition = (FlyoutHorizontalPosition)PositionBox.SelectedIndex;
                UpdatePositionSubitemVisibility();
                // 支持的躲让方向集合取决于显示位置 —
                // 重建下拉框并清理存储的方向。
                UpdateAvoidDirectionOptions();
            }
        }

        /// <summary>
        /// 为当前显示位置重建躲让方向下拉框
        /// （原始规格）：左下提供 右避让/上避让，右下提供
        /// 左避让/上避让，居中只提供 上避让。存储的方向不再被支持时
        /// （位置变化），清理为 Auto（角落）或
        /// Up（居中）。条目在此（重新）创建，使每个位置的选项集保持同步；
        /// <see cref="ApplyLocalizedChrome"/> 按 Tag 刷新其标签。
        /// </summary>
        private void UpdateAvoidDirectionOptions()
        {
            var position = Style.HorizontalPosition;
            var stored = Style.AvoidDirection;

            // 不提供 自动（用户规格）：方向是按位置的具体选择 —
            // 右下提供 左/上，左下提供 右/上，居中只提供 上。
            // （枚举的 Auto 默认只存在于持久化数据 / 旧版导入中；页面侧的躲让逻辑仍会解析它。）
            var options = new List<(FlyoutAvoidDirection Value, string Key)>();
            if (position == FlyoutHorizontalPosition.BottomRight)
            {
                options.Add((FlyoutAvoidDirection.Left, "AvoidDirLeft"));
            }
            else if (position == FlyoutHorizontalPosition.BottomLeft)
            {
                options.Add((FlyoutAvoidDirection.Right, "AvoidDirRight"));
            }
            options.Add((FlyoutAvoidDirection.Up, "AvoidDirUp"));   // 上避让: 每个位置都可用

            AvoidDirectionCombo.Items.Clear();
            foreach (var (value, key) in options)
            {
                AvoidDirectionCombo.Items.Add(new ComboBoxItem
                {
                    Tag = value,
                    Content = LocalizationService.T(key)
                });
            }

            // 清理：位置不再提供的存储方向（包括从不显示的
            // Auto 数据默认值）解析为该位置的第一个
            // 具体选项。SelectionChanged 会回写。
            bool supported = options.Exists(o => o.Value == stored);
            FlyoutAvoidDirection target = supported ? stored : options[0].Value;
            AvoidDirectionCombo.SelectedIndex = options.FindIndex(o => o.Value == target);
        }

        private void PositionLeftMarginBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
        {
            if (double.IsFinite(args.NewValue))
            {
                Style.LeftMargin = args.NewValue;
            }
        }

        private void PositionCenterOffsetBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
        {
            if (double.IsFinite(args.NewValue))
            {
                Style.CenterOffsetX = args.NewValue;
            }
        }

        private void PositionRightMarginBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
        {
            if (double.IsFinite(args.NewValue))
            {
                Style.RightMargin = args.NewValue;
            }
        }

        private void AvoidToggle_Toggled(object sender, RoutedEventArgs e)
        {
            Style.AvoidMediaPlayEnabled = AvoidToggle.IsOn;
        }

        private void DodgeExtendToggle_Toggled(object sender, RoutedEventArgs e)
        {
            // 仅曲目切换指示器有此设置；开关对相同值的回写无害。
            if (Kind == FlyoutKind.TrackSwitch)
            {
                Style.DodgeExtendToEdge = DodgeExtendToggle.IsOn;
            }
        }

        private void SwitchContinuousToggle_Toggled(object sender, RoutedEventArgs e)
        {
            _settings.SwitchContinuousDisplay = SwitchContinuousToggle.IsOn;
        }

        private void KeyboardContinuousToggle_Toggled(object sender, RoutedEventArgs e)
        {
            _settings.KeyboardContinuousDisplay = KeyboardContinuousToggle.IsOn;
        }

        private void SystemContinuousToggle_Toggled(object sender, RoutedEventArgs e)
        {
            _settings.SystemContinuousDisplay = SystemContinuousToggle.IsOn;
        }

        private void AvoidDistanceBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
        {
            if (double.IsFinite(args.NewValue))
            {
                Style.AvoidDistance = args.NewValue;
            }
        }

        private void AvoidDirectionCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // 下拉框条目是按位置过滤的子集（[左,上] / [右,上] / [上]）—
            // SelectedIndex 不能映射到 FlyoutAvoidDirection 枚举值。条目的 Tag
            // 携带真实方向（由 UpdateAvoidDirectionOptions 设置）；
            // 把存储的 Left 按索引转型为 Auto / Up 为 Right 曾使设置在躲让时变成 no-op。
            if (AvoidDirectionCombo.SelectedItem is ComboBoxItem item
                && item.Tag is FlyoutAvoidDirection direction)
            {
                Style.AvoidDirection = direction;
            }
        }

        private void ArtBlurSlider_ValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs args)
        {
            Style.ArtBlurAmount = args.NewValue;
        }

        private void ArtFillBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ArtFillBox.SelectedIndex >= 0)
            {
                Style.ArtFillMode = (FlyoutArtFillMode)ArtFillBox.SelectedIndex;
            }
        }

        private void ArtAccentOpacitySlider_ValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs args)
        {
            Style.ArtAccentOpacity = args.NewValue;
        }

        private void ArtCornerRadiusBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
        {
            if (double.IsFinite(args.NewValue))
            {
                Style.ArtCornerRadius = args.NewValue;
            }
        }

        private void Settings_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName is "AppLanguage")
            {
                DispatcherQueue?.TryEnqueue(ApplyLocalizedChrome);
            }
            else if (e.PropertyName is "" or null)
            {
                // 导入替换了每个值 — 重新同步控件（用户未交互时赋值不回写）。
                DispatcherQueue?.TryEnqueue(() =>
                {
                    RefreshControlStates();
                    ApplyLocalizedChrome();
                });
            }
        }

        private void PersonalizationSectionControl_Unloaded(object sender, RoutedEventArgs e)
        {
            _settings.PropertyChanged -= Settings_PropertyChanged;
        }

        /// <summary>Applies the localized card chrome.</summary>
        private void ApplyLocalizedChrome()
        {
            ExtendToEdgeCard.Header = LocalizationService.T("ExtendToEdgeHeader");
            ExtendToEdgeCard.Description = LocalizationService.T("ExtendToEdgeDescription");
            DwellCard.Header = LocalizationService.T("DwellHeader");
            DwellCard.Description = LocalizationService.T("DwellDescription");
            SwitchContinuousCard.Header = LocalizationService.T("SwitchContinuousHeader");
            SwitchContinuousCard.Description = LocalizationService.T("SwitchContinuousDescription");
            KeyboardContinuousCard.Header = LocalizationService.T("KeyboardContinuousHeader");
            KeyboardContinuousCard.Description = LocalizationService.T("KeyboardContinuousDescription");
            SystemContinuousCard.Header = LocalizationService.T("SystemContinuousHeader");
            SystemContinuousCard.Description = LocalizationService.T("SystemContinuousDescription");
            AccentCard.Header = LocalizationService.T("AccentHeader");
            AccentCard.Description = LocalizationService.T("AccentDescription");
            FadeExpander.Header = LocalizationService.T("FadeHeader");
            FadeExpander.Description = LocalizationService.T("FadeDescription");
            FadeInCard.Header = LocalizationService.T("FadeInHeader");
            FadeInCard.Description = LocalizationService.T("FadeInDescription");
            FadeOutCard.Header = LocalizationService.T("FadeOutHeader");
            FadeOutCard.Description = LocalizationService.T("FadeOutDescription");
            OffsetCard.Header = LocalizationService.T("OffsetHeader");
            OffsetCard.Description = LocalizationService.T("OffsetDescription");
            CornerRadiusCard.Header = LocalizationService.T("CornerRadiusHeader");
            CornerRadiusCard.Description = LocalizationService.T("CornerRadiusDescription");
            ThicknessCard.Header = LocalizationService.T("ThicknessHeader");
            ThicknessCard.Description = LocalizationService.T("ThicknessDescription");
            // 曲目切换标签页把此卡片重命名为它实际使用的 MaxWidth 上限；
            // 键盘和媒体播放标签页保持 MinWidth 下限语义。
            MinWidthCard.Header = LocalizationService.T(Kind == FlyoutKind.TrackSwitch ? "MaxWidthHeader" : "MinWidthHeader");
            MinWidthCard.Description = LocalizationService.T(Kind == FlyoutKind.TrackSwitch ? "MaxWidthDescription" : "MinWidthDescription");
            // 正在播放媒体标签页把上限显示为独立卡片（只在此处可见）。
            MaxWidthCard.Header = LocalizationService.T("MaxWidthHeader");
            MaxWidthCard.Description = LocalizationService.T("MaxWidthDescription");
            MinHeightCard.Header = LocalizationService.T("MinHeightHeader");
            MinHeightCard.Description = LocalizationService.T("MinHeightDescription");
            BorderColorCard.Header = LocalizationService.T("BorderColorHeader");
            BorderColorCard.Description = LocalizationService.T("BorderColorDescription");

            if (Kind != FlyoutKind.Keyboard)
            {
                BackgroundExpander.Header = LocalizationService.T("BackgroundHeader");
                BackgroundExpander.Description = LocalizationService.T("BackgroundDescription");
                BackgroundModeAcrylicItem.Content = LocalizationService.T("BackgroundModeAcrylic");
                BackgroundModeArtworkItem.Content = LocalizationService.T("BackgroundModeArtwork");
                BackgroundModeArtAccentItem.Content = LocalizationService.T("BackgroundModeArtAccent");
                AcrylicAccentCard.Header = LocalizationService.T("AcrylicAccentHeader");
                AcrylicAccentCard.Description = LocalizationService.T("AccentDescription");
                ArtBlurCard.Header = LocalizationService.T("ArtBlurHeader");
                ArtBlurCard.Description = LocalizationService.T("ArtBlurDescription");
                ArtFillCard.Header = LocalizationService.T("ArtFillHeader");
                ArtFillCard.Description = LocalizationService.T("ArtFillDescription");
                ArtFillStretchItem.Content = LocalizationService.T("ArtFillStretch");
                ArtFillUniformFillItem.Content = LocalizationService.T("ArtFillUniformFill");
                ArtTintCard.Header = LocalizationService.T("ArtTintHeader");
                ArtTintCard.Description = LocalizationService.T("ArtTintDescription");
                ArtAccentOpacityCard.Header = LocalizationService.T("ArtOpacityHeader");
                ArtAccentOpacityCard.Description = LocalizationService.T("ArtOpacityDescription");
                ArtCornerRadiusCard.Header = LocalizationService.T("ArtCornerRadiusHeader");
                ArtCornerRadiusCard.Description = LocalizationService.T("ArtCornerRadiusDescription");
                PositionExpander.Header = LocalizationService.T("MediaPositionHeader");
                PositionExpander.Description = LocalizationService.T("MediaPositionDescription");
                PositionBottomLeftItem.Content = LocalizationService.T("MediaPositionBottomLeft");
                PositionBottomCenterItem.Content = LocalizationService.T("MediaPositionBottomCenter");
                PositionBottomRightItem.Content = LocalizationService.T("MediaPositionBottomRight");
                PositionLeftMarginCard.Header = LocalizationService.T("MediaLeftMarginHeader");
                PositionLeftMarginCard.Description = LocalizationService.T("MediaLeftMarginDescription");
                PositionCenterOffsetCard.Header = LocalizationService.T("MediaCenterOffsetHeader");
                PositionCenterOffsetCard.Description = LocalizationService.T("MediaCenterOffsetDescription");
                PositionRightMarginCard.Header = LocalizationService.T("MediaRightMarginHeader");
                PositionRightMarginCard.Description = LocalizationService.T("MediaRightMarginDescription");
                AvoidExpander.Header = LocalizationService.T("AvoidHeader");
                AvoidExpander.Description = LocalizationService.T("AvoidDescription");
                AvoidDistanceCard.Header = LocalizationService.T("AvoidDistanceHeader");
                AvoidDistanceCard.Description = LocalizationService.T("AvoidDistanceDescription");
                AvoidDirectionCard.Header = LocalizationService.T("AvoidDirectionHeader");
                AvoidDirectionCard.Description = LocalizationService.T("AvoidDirectionDescription");
                DodgeExtendCard.Header = LocalizationService.T("DodgeExtendHeader");
                DodgeExtendCard.Description = LocalizationService.T("DodgeExtendDescription");
                // 下拉框条目由 UpdateAvoidDirectionOptions 重建 — 按 Tag 刷新
                // 当前选项集的标签。
                foreach (var obj in AvoidDirectionCombo.Items)
                {
                    if (obj is ComboBoxItem comboItem && comboItem.Tag is FlyoutAvoidDirection value)
                    {
                        comboItem.Content = LocalizationService.T(value switch
                        {
                            FlyoutAvoidDirection.Left => "AvoidDirLeft",
                            FlyoutAvoidDirection.Right => "AvoidDirRight",
                            FlyoutAvoidDirection.Up => "AvoidDirUp",
                            _ => "AvoidDirAuto"
                        });
                    }
                }
            }
            else
            {
                // 强调色 chrome 在上方无条件应用（键盘 AND 系统变体）。
            }
        }

        private static void AttachEagerCommit(NumberBox box, Func<double, double>? snap = null)
        {
            void Hook()
            {
                if (FindDescendantTextBox(box) is { } input)
                {
                    input.TextChanged += (_, _) =>
                    {
                        if (double.TryParse(input.Text, out var value)
                            && value >= box.Minimum
                            && value <= box.Maximum
                            && Math.Abs(box.Value - value) > 0.001)
                        {
                            box.Value = snap?.Invoke(value) ?? value;
                        }
                    };
                }
            }

            // 父级 Loaded 时子级模板通常已实现；
            // 否则回退到子级自己的 Loaded。
            if (FindDescendantTextBox(box) is not null)
            {
                Hook();
            }
            else
            {
                box.Loaded += (_, _) => Hook();
            }
        }

        private static TextBox? FindDescendantTextBox(DependencyObject root)
        {
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is TextBox textBox)
                {
                    return textBox;
                }
                if (FindDescendantTextBox(child) is { } nested)
                {
                    return nested;
                }
            }
            return null;
        }

        private void UpdateSwatches()
        {
            BorderSwatch.Background = new SolidColorBrush(Style.BorderColor);
            AccentSwatch.Background = new SolidColorBrush(Style.AccentColor);
            // 媒体/曲目切换变体的亚克力-强调色色块位于折叠的
            // BackgroundExpander 内 — 这里也要设置它，否则展开 expander
            // 时会显示取色器的默认颜色，直到 flyout 打开。
            MediaAccentSwatch.Background = new SolidColorBrush(Style.AccentColor);
        }

        private void OffsetBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
        {
            if (double.IsFinite(args.NewValue))
            {
                Style.VerticalOffset = args.NewValue;
            }
        }

        private void CornerRadiusBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
        {
            if (double.IsFinite(args.NewValue))
            {
                Style.CornerRadius = args.NewValue;
            }
        }

        private void MinWidthBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
        {
            if (double.IsFinite(args.NewValue))
            {
                // 曲目切换指示器按最大宽度上限定尺寸；键盘胶囊和
                // 正在播放媒体胶囊保留 MinWidth。
                if (Kind == FlyoutKind.TrackSwitch)
                {
                    Style.MaxWidth = args.NewValue;
                }
                else
                {
                    Style.MinWidth = args.NewValue;
                }
            }
        }

        private void MaxWidthBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
        {
            if (double.IsFinite(args.NewValue))
            {
                // 只有正在播放媒体指示器受窗口上限约束。
                Style.MaxWidth = args.NewValue;
            }
        }

        private void MinHeightBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
        {
            if (double.IsFinite(args.NewValue))
            {
                Style.MinHeight = args.NewValue;
            }
        }

        private void DwellBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
        {
            if (double.IsFinite(args.NewValue))
            {
                Style.DwellMs = (int)args.NewValue;
            }
        }

        private void FadeChildCheckChanged(object sender, RoutedEventArgs e)
        {
            Style.FadeInEnabled = FadeInCheck.IsChecked == true;
            Style.FadeOutEnabled = FadeOutCheck.IsChecked == true;
            UpdateFadeMasterState();
        }

        private void FadeMasterCheck_Click(object sender, RoutedEventArgs e)
        {
            // Click 在 IsChecked 更新后触发：不确定状态（短划线）点击 → 选中。
            bool enable = FadeMasterCheck.IsChecked == true;
            Style.FadeInEnabled = enable;
            Style.FadeOutEnabled = enable;
            // 同步子项（设置相同值不会引发 Checked/Unchecked 事件）。
            FadeInCheck.IsChecked = enable;
            FadeOutCheck.IsChecked = enable;
            UpdateFadeMasterState();
        }

        /// <summary>
        /// 主控复选框的视觉状态：两个子项都开 → 选中，都关 → 未选中，
        /// 混合 → 不确定（短划线）— "未全选"状态。
        /// </summary>
        private void UpdateFadeMasterState()
        {
            FadeMasterCheck.IsChecked =
                Style.FadeInEnabled && Style.FadeOutEnabled ? true :
                !Style.FadeInEnabled && !Style.FadeOutEnabled ? false : (bool?)null;
        }

        private void ThicknessSlider_ValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs args)
        {
            Style.BorderThickness = args.NewValue;
        }

        private void BorderFlyout_Opening(object sender, object e)
        {
            BorderColorPicker.Color = Style.BorderColor;
        }

        private void BorderColorPicker_ColorChanged(ColorPicker sender, ColorChangedEventArgs args)
        {
            Style.BorderColorHex = FlyoutStyleSettings.ToHex(args.NewColor);
            BorderSwatch.Background = new SolidColorBrush(args.NewColor);
        }

        private void BorderFlyout_Closed(object sender, object e) => _settings.Save();

        private void AccentFlyout_Opening(object sender, object e)
        {
            AccentColorPicker.Color = Style.AccentColor;
        }

        private void AccentColorPicker_ColorChanged(ColorPicker sender, ColorChangedEventArgs args)
        {
            Style.AccentColorHex = FlyoutStyleSettings.ToHex(args.NewColor);
            AccentSwatch.Background = new SolidColorBrush(args.NewColor);
        }

        private void MediaAccentFlyout_Opening(object sender, object e)
        {
            MediaAccentColorPicker.Color = Style.AccentColor;
        }

        private void MediaAccentColorPicker_ColorChanged(ColorPicker sender, ColorChangedEventArgs args)
        {
            Style.AccentColorHex = FlyoutStyleSettings.ToHex(args.NewColor);
            MediaAccentSwatch.Background = new SolidColorBrush(args.NewColor);
        }

        private void AccentFlyout_Closed(object sender, object e) => _settings.Save();

        private void MediaAccentFlyout_Closed(object sender, object e) => _settings.Save();

        private void ArtTintFlyout_Opening(object sender, object e)
        {
            ArtTintColorPicker.Color = Style.ArtTintColor;
        }

        private void ArtTintColorPicker_ColorChanged(ColorPicker sender, ColorChangedEventArgs args)
        {
            Style.ArtTintColorHex = FlyoutStyleSettings.ToHex(args.NewColor);
            ArtTintSwatch.Background = new SolidColorBrush(args.NewColor);
        }

        private void ArtTintFlyout_Closed(object sender, object e) => _settings.Save();
    }
}
