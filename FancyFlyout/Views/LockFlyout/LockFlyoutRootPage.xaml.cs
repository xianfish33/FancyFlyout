using FancyFlyout.Services;
using FancyFlyout.Views.SimpleFlyout;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using System;
using System.Collections.Generic;

namespace FancyFlyout.Views.LockFlyout
{
    /// <summary>
    /// 键盘（锁定键）指示器的胶囊内容页。<see cref="SimpleIndicatorRootPage"/> 的纯 C#
    /// 子类（原 XAML 页面 — 通用骨架/动画机制已移入基类）：提供锁定图标
    /// （Viewbox 槽位）及其锁扣动画、强调色下划线条
    /// （CreateStatusIndicator）和锁扣/指示器状态 storyboard
    /// （AnimateStatus）。使用独立的 KeyboardStyle 组和全局
    /// KeyboardContinuousDisplay 开关。
    /// </summary>
    public sealed class LockFlyoutRootPage : SimpleIndicatorRootPage
    {
        private RotateTransform _shackleRotation;
        private TranslateTransform _shackleBounce;
        private Rectangle _lockIndicator;
        private Path _lockShackle;

        public LockFlyoutRootPage(DesktopWindowXamlSource xamlSource, WindowId windowId)
            : base(xamlSource, windowId)
        {
            // 跟随主题切换实时更新（原 XAML 的 ThemeResource 填充会自动更新；代码构建的内容需显式重新解析）
            ActualThemeChanged += (_, _) =>
            {
                var fill = ThemeBrush("TextFillColorPrimaryBrush", Microsoft.UI.Colors.White);
                foreach (var child in ((Canvas)SymbolHost.Child).Children)
                {
                    if (child is Path path)
                    {
                        path.Fill = fill;
                    }
                }
            };
        }

        /// <summary>锁定键胶囊自己的样式组（独立于媒体 flyout 的）</summary>
        protected override FlyoutStyleSettings CapsuleStyle => App.Current.SettingsContext.KeyboardStyle;

        protected override bool ContinuousDisplayEnabled => App.Current.SettingsContext.KeyboardContinuousDisplay;

        /// <summary>四个测量键的所有状态对（绝对自然宽度）</summary>
        protected override IEnumerable<(string KeyName, bool IsOn)> GetMeasuredTexts()
        {
            yield return ("CapsLock", true);
            yield return ("CapsLock", false);
            yield return ("NumLock", true);
            yield return ("NumLock", false);
            yield return ("ScrollLock", true);
            yield return ("ScrollLock", false);
            yield return ("Insert", true);
            yield return ("Insert", false);
        }

        /// <summary>键、状态对的本地化显示文本（与 UpdateWindowSize 中的绝对宽度测量共享）</summary>
        protected override string GetDisplayText(string keyName, bool isOn)
        {
            if (keyName == "Insert")
            {
                return LocalizationService.T("InsertPressed");
            }

            string suffixKey = keyName == "NumLock"
                ? (isOn ? "FlyoutEnable" : "FlyoutDisable")
                : (isOn ? "FlyoutOn" : "FlyoutOff");
            return $"{LocalizationService.T(keyName)} {LocalizationService.T(suffixKey)}";
        }

        /// <summary>
        /// 构建键盘专属内容
        /// 锁定图标及其锁扣变换和强调色下划线条
        /// </summary>
        protected override void BuildContent()
        {
            // 锁定图标
            string iconXaml =
                "<Canvas xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"" +
                " Width=\"24\" Height=\"24\">" +
                "<Path Data=\"M7.25 7A3.25 3.25 0 0 0 4 10.25v7.5C4 19.55 5.46 21 7.25 21h9.5c1.8 0 3.25-1.46 3.25-3.25v-7.5C20 8.45 18.54 7 16.75 7H7.25Zm0 1.5h9.5c.97 0 1.75.78 1.75 1.75v7.5c0 .97-.78 1.75-1.75 1.75h-9.5c-.97 0-1.75-.78-1.75-1.75v-7.5c0-.97.78-1.75 1.75-1.75Z\" />" +
                "<Path Data=\"M12 15.5a1.5 1.5 0 1 0 0-3 1.5 1.5 0 0 0 0 3Z\" />" +
                "<Path Data=\"M8 7V5a4 4 0 0 1 8 0v2h-1.5V5a2.5 2.5 0 0 0-5 0v2H8Z\" />" +
                "</Canvas>";
            var canvas = (Canvas)XamlReader.Load(iconXaml);

            var fill = ThemeBrush("TextFillColorPrimaryBrush", Microsoft.UI.Colors.White);
            foreach (var child in canvas.Children)
            {
                if (child is Path path)
                {
                    path.Fill = fill;
                }
            }
            SymbolHost.Child = canvas;

            // 锁扣变换组（旋转 + 弹跳），AnimateStatus 的目标
            _lockShackle = (Path)canvas.Children[2];
            var group = new TransformGroup();
            _shackleRotation = new RotateTransform { Angle = 0, CenterX = 16, CenterY = 7 };
            _shackleBounce = new TranslateTransform { Y = 0 };
            group.Children.Add(_shackleRotation);
            group.Children.Add(_shackleBounce);
            _lockShackle.RenderTransform = group;
        }

        /// <summary>状态条：强调色下划线，宽度/不透明度在开/关之间动画</summary>
        protected override UIElement? CreateStatusIndicator()
        {
            _lockIndicator = new Rectangle
            {
                Fill = ThemeBrush("AccentFillColorDefaultBrush", Microsoft.UI.Colors.White),
                Height = 3,
                RadiusX = 2,
                RadiusY = 2,
                Width = 60,
                Opacity = 1.0,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 3)
            };
            return _lockIndicator;
        }

        /// <summary>
        /// 状态动画（移植自参考的锁定键窗口）
        /// 指示器宽度/不透明度、锁扣旋转（开 0 / 关 25）和一小段锁扣弹跳关键帧对
        /// </summary>
        protected override void AnimateStatus(bool isOn)
        {
            double targetWidth = isOn ? 60.0 : 36.0;
            double targetOpacity = isOn ? 1.0 : 0.2;
            double targetShackleAngle = isOn ? 0.0 : 25.0;
            int msDuration = 200;

            var storyboard = new Storyboard();

            var widthAnim = new DoubleAnimation
            {
                To = targetWidth,
                Duration = new Duration(TimeSpan.FromMilliseconds(msDuration)),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            Storyboard.SetTarget(widthAnim, _lockIndicator);
            Storyboard.SetTargetProperty(widthAnim, "Width");
            storyboard.Children.Add(widthAnim);

            var opacityAnim = new DoubleAnimation
            {
                To = targetOpacity,
                Duration = new Duration(TimeSpan.FromMilliseconds(msDuration)),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            Storyboard.SetTarget(opacityAnim, _lockIndicator);
            Storyboard.SetTargetProperty(opacityAnim, "Opacity");
            storyboard.Children.Add(opacityAnim);

            var rotationAnim = new DoubleAnimation
            {
                To = targetShackleAngle,
                Duration = new Duration(TimeSpan.FromMilliseconds(msDuration)),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            Storyboard.SetTarget(rotationAnim, _shackleRotation);
            Storyboard.SetTargetProperty(rotationAnim, "Angle");
            storyboard.Children.Add(rotationAnim);

            var bounceAnim = new DoubleAnimationUsingKeyFrames
            {
                Duration = new Duration(TimeSpan.FromMilliseconds(msDuration))
            };
            bounceAnim.KeyFrames.Add(new EasingDoubleKeyFrame
            {
                KeyTime = KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(msDuration * 0.1)),
                Value = 1.0,
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
            bounceAnim.KeyFrames.Add(new EasingDoubleKeyFrame
            {
                KeyTime = KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(msDuration)),
                Value = 0.0,
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
            });
            Storyboard.SetTarget(bounceAnim, _shackleBounce);
            Storyboard.SetTargetProperty(bounceAnim, "Y");
            storyboard.Children.Add(bounceAnim);

            storyboard.Begin();
        }
    }
}
