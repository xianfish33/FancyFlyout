using FancyFlyout.Services;
using Microsoft.UI;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace FancyFlyout.Views.SimpleFlyout
{
    /// <summary>
    /// 系统操作指示器（蓝牙 / Wi-Fi 开关）的胶囊内容页
    /// <see cref="SimpleIndicatorRootPage"/> 的子类
    /// </summary>
    public sealed class SystemFlyoutRootPage : SimpleIndicatorRootPage
    {
        private FontIcon _systemIcon;
        // "关闭"斜线叠加
        private Microsoft.UI.Xaml.Shapes.Line _slashLine;
        private const double IconBox = 18;

        public SystemFlyoutRootPage(DesktopWindowXamlSource xamlSource, WindowId windowId)
            : base(xamlSource, windowId)
        {
        }

        /// <summary>系统胶囊自己的样式组（独立于键盘胶囊的）</summary>
        protected override FlyoutStyleSettings CapsuleStyle => App.Current.SettingsContext.SystemStyle;

        protected override bool ContinuousDisplayEnabled => App.Current.SettingsContext.SystemContinuousDisplay;

        /// <summary>两个无线设备的所有状态对（绝对自然宽度）</summary>
        protected override IEnumerable<(string KeyName, bool IsOn)> GetMeasuredTexts()
        {
            yield return ("Bluetooth", true);
            yield return ("Bluetooth", false);
            yield return ("Wifi", true);
            yield return ("Wifi", false);
        }

        /// <summary>无线设备/状态对的本地化显示文本</summary>
        protected override string GetDisplayText(string keyName, bool isOn)
        {
            string nameKey = keyName == "Bluetooth" ? "BluetoothDisplay" : "WifiDisplay";
            string suffixKey = isOn ? "FlyoutOn" : "FlyoutOff";
            return $"{LocalizationService.T(nameKey)} {LocalizationService.T(suffixKey)}";
        }

        /// <summary>
        /// 内容：图标槽位中的 Fluent 字形（文本经 UpdateStatus 更新），
        /// 同一框内叠加关闭斜线 Line，使 Viewbox 一起缩放两者斜线初始隐藏
        /// （无线设备开是视觉默认；处于关闭状态的全新打开会经 AnimateStatus 把它画入）
        /// </summary>
        protected override void BuildContent()
        {
            _systemIcon = new FontIcon
            {
                FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Segoe Fluent Icons"),
                Glyph = "\uE702",
                FontSize = 18,
                Margin = new Microsoft.UI.Xaml.Thickness(0)
            };

            _slashLine = new Microsoft.UI.Xaml.Shapes.Line
            {
                X1 = IconBox - 1.5, Y1 = 1.5,          // 右上端（动画锚点）
                X2 = 1.5, Y2 = IconBox - 1.5,          // 左下端
                StrokeThickness = 2.2,
                StrokeStartLineCap = Microsoft.UI.Xaml.Media.PenLineCap.Round,
                StrokeEndLineCap = Microsoft.UI.Xaml.Media.PenLineCap.Round,
                IsHitTestVisible = false
            };

            var iconBox = new Grid { Width = IconBox, Height = IconBox };
            iconBox.Children.Add(_systemIcon);
            iconBox.Children.Add(_slashLine);

            // 在斜线进入可视树之前就把它完全收起：visual 的
            // Scale 子通道默认为 (1,1)，否则第一次"关"的画入会闪现完整斜线一帧。
            ElementCompositionPreview.GetElementVisual(_slashLine).Scale = new Vector3(0, 0, 1);

            SymbolHost.Child = iconBox;
        }

        /// <summary>字形与文本一起切换（蓝牙 E702 / Wi-Fi E701）</summary>
        protected override void UpdateStatus(string keyName, bool isOn)
        {
            base.UpdateStatus(keyName, isOn);
            _systemIcon.Glyph = keyName == "Bluetooth" ? "\uE702" : "\uE701";
        }

        // 系统指示器没有状态指示器（基类默认 = null），但字形有自己的入场强调

        /// <summary>字形弹出</summary>
        protected override void AnimateStatus(bool isOn)
        {
            var visual = ElementCompositionPreview.GetElementVisual(_systemIcon);
            var compositor = visual.Compositor;

            // 缩放的轴点在字形中心。首次布局之前 ActualWidth 可能为 0 ，回退到 FontSize 的框尺寸
            float w = (float)(_systemIcon.ActualWidth > 0 ? _systemIcon.ActualWidth : 18);
            float h = (float)(_systemIcon.ActualHeight > 0 ? _systemIcon.ActualHeight : 18);
            visual.CenterPoint = new Vector3(w / 2f, h / 2f, 0);

            visual.StopAnimation("Scale");
            visual.Scale = new Vector3(0.55f, 0.55f, 1f);

            var easeOut = compositor.CreateCubicBezierEasingFunction(new(0.16f, 1f), new(0.3f, 1f));
            var easeInOut = compositor.CreateCubicBezierEasingFunction(new(0.42f, 0f), new(0.58f, 1f));

            var scaleAnim = compositor.CreateVector3KeyFrameAnimation();
            scaleAnim.InsertKeyFrame(0.00f, new Vector3(0.55f, 0.55f, 1f));
            // 过冲超过 1 再回落
            scaleAnim.InsertKeyFrame(0.65f, new Vector3(1.18f, 1.18f, 1f), easeOut);
            scaleAnim.InsertKeyFrame(1.00f, new Vector3(1f, 1f, 1f), easeInOut);
            scaleAnim.Duration = TimeSpan.FromMilliseconds(420);
            visual.StartAnimation("Scale", scaleAnim);

            // 关闭斜线：描边颜色跟随状态文本画刷
            // （每次调用廉价重新同步，无需额外事件接线即可保持主题/强调色更新）
            _slashLine.Stroke = StatusTextBlock.Foreground;

            var slashVisual = ElementCompositionPreview.GetElementVisual(_slashLine);
            // 缩放的轴点在笔画的右上端：增大 scale 从右上角向左下画入斜线；缩小则收回
            float sw = (float)(_slashLine.ActualWidth > 0 ? _slashLine.ActualWidth : IconBox);
            slashVisual.CenterPoint = new Vector3(sw, 0, 0);
            slashVisual.StopAnimation("Scale");

            var slashAnim = compositor.CreateVector3KeyFrameAnimation();
            slashAnim.Duration = TimeSpan.FromMilliseconds(300);
            if (isOn)
            {
                // 无线设备开：斜线消失 — 向右上端收回。
                slashVisual.Scale = new Vector3(1f, 1f, 1f);
                slashAnim.InsertKeyFrame(0.00f, new Vector3(1f, 1f, 1f));
                slashAnim.InsertKeyFrame(1.00f, new Vector3(0f, 0f, 1f), easeInOut);
            }
            else
            {
                // 无线设备关：斜线出现 — 从右上向左下画入。
                slashVisual.Scale = new Vector3(0f, 0f, 1f);
                slashAnim.InsertKeyFrame(0.00f, new Vector3(0f, 0f, 1f));
                slashAnim.InsertKeyFrame(1.00f, new Vector3(1f, 1f, 1f), easeOut);
            }
            slashVisual.StartAnimation("Scale", slashAnim);
        }
    }
}
