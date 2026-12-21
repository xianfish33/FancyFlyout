using FancyFlyout.Helper;
using FancyFlyout.Helper.WindowBackdrop;
using FancyFlyout.Services;
using FancyFlyout.Views.LockFlyout;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Timers;

namespace FancyFlyout.Views.SimpleFlyout
{
    /// <summary>
    /// 每个简单胶囊指示器页面（键盘锁定键、系统无线设备操作等）的抽象基类
    /// </summary>
    public abstract class SimpleIndicatorRootPage : Page
    {
        protected const double ContainerHeight = 42;
        private const double ShowDurationMs = 400;
        private const double HideDurationMs = 180;

        // ---- 代码构建的骨架（替代原先每个页面的 XAML） ---------------
        /// <summary>外层透明网格，使背景材质透出</summary>
        protected readonly Grid RootGrid;
        /// <summary>动画承载容器 Border（其 visual 上的 composition 动画）</summary>
        protected readonly Border RootContainer;
        /// <summary>方案 B：承载容器内的 SystemBackdropElement；半径遵循隐藏条带规则</summary>
        protected readonly SystemBackdropElement BackdropElement;
        /// <summary>承载容器的内层网格：材质 + 内容行 + 可选的状态附加</summary>
        protected readonly Grid ContentHost;
        /// <summary>图标 + 文本行（两个自动列），内边距 10/0 — 宽度测量的范围</summary>
        protected readonly Grid ContentGrid;
        /// <summary>图标槽位（Viewbox 22×22，右边距 10）— 子类填充其 Child</summary>
        protected readonly Viewbox SymbolHost;
        /// <summary>状态文本（FontSize 14、Medium、省略号截断）</summary>
        protected readonly TextBlock StatusTextBlock;

        private readonly DesktopWindowXamlSource _xamlSource;
        private readonly AppWindow _appWindow;
        private readonly Timer _timer;
        private readonly Visual _containerVisual;
        private readonly Compositor _compositor;
        private readonly WindowsSystemDispatcherQueueHelper _wsdqHelper = new();
        private readonly bool _useAcrylicBackdrop;
        // 使待处理的隐藏动画完成回调失效：在更新的打开之后到达的
        // 批次 Completed 绝不能隐藏刚显示的胶囊。
        private int _openGeneration;

        /// <summary>本胶囊自己的样式组（每个指示器独立）</summary>
        protected abstract FlyoutStyleSettings CapsuleStyle { get; }

        /// <summary>指示器的全局"持续显示"开关（每次触发时实时读取）</summary>
        protected abstract bool ContinuousDisplayEnabled { get; }

        /// <summary>
        /// 子类内容钩子，在骨架存在后从基类构造函数调用：
        /// 填充 <see cref="SymbolHost"/>（图标），保留 <see cref="StatusTextBlock"/> 作为
        /// 文本，并存储状态动画所需的任何私有元素引用。
        /// </summary>
        protected abstract void BuildContent();

        /// <summary>
        /// 胶囊可能显示的每一个（键, 状态）文本对
        /// <see cref="UpdateWindowSize"/> 中的绝对自然宽度是它们的最大值，
        /// 这样"持续显示"的文本切换绝不会移动窗口
        /// </summary>
        protected abstract IEnumerable<(string KeyName, bool IsOn)> GetMeasuredTexts();

        /// <summary>键/状态对的本地化显示文本（与测量共享）</summary>
        protected abstract string GetDisplayText(string keyName, bool isOn);

        /// <summary>
        /// 追加进 <see cref="ContentHost"/> 的可选附加状态元素
        /// （键盘：强调色下划线条）；null = 无附加物（系统指示器）
        /// </summary>
        protected virtual UIElement? CreateStatusIndicator() => null;

        /// <summary>
        /// 在显示动画之后运行的状态动画。
        /// </summary>
        protected virtual void AnimateStatus(bool isOn) { }

        /// <summary>更新键/状态对的状态文本（子类可扩展）</summary>
        protected virtual void UpdateStatus(string keyName, bool isOn)
        {
            StatusTextBlock.Text = GetDisplayText(keyName, isOn);
        }

        protected SimpleIndicatorRootPage(DesktopWindowXamlSource xamlSource, WindowId windowId)
        {
            _wsdqHelper.EnsureWindowsSystemDispatcherQueueController();
            _xamlSource = xamlSource;
            _appWindow = AppWindow.GetFromWindowId(windowId);

            // 骨架：
            // RootGrid（透明）> RootContainer（承载容器 Border）> ContentHost >（BackdropElement + ContentGrid）
            RootGrid = new Grid
            {
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent)
            };

            RootContainer = new Border
            {
                Height = ContainerHeight,
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(4),
                BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(0xFF, 0x34, 0x3E, 0x45)),
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            BackdropElement = new SystemBackdropElement
            {
                CornerRadius = new CornerRadius(0)
            };

            ContentHost = new Grid();
            ContentHost.Children.Add(BackdropElement);

            ContentGrid = new Grid
            {
                Padding = new Thickness(10, 0, 10, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            ContentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) });
            ContentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) });

            SymbolHost = new Viewbox
            {
                Width = 22,
                Height = 22,
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(SymbolHost, 0);

            StatusTextBlock = new TextBlock
            {
                FontSize = 14,
                FontWeight = Microsoft.UI.Text.FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(StatusTextBlock, 1);

            ContentGrid.Children.Add(SymbolHost);
            ContentGrid.Children.Add(StatusTextBlock);
            ContentHost.Children.Add(ContentGrid);

            RootContainer.Child = ContentHost;
            RootGrid.Children.Add(RootContainer);
            Content = RootGrid;

            var statusIndicator = CreateStatusIndicator();
            if (statusIndicator is not null)
            {
                ContentHost.Children.Add(statusIndicator);
            }

            BuildContent();

            _containerVisual = ElementCompositionPreview.GetElementVisual(RootContainer);
            _compositor = _containerVisual.Compositor;

            _useAcrylicBackdrop = DesktopAcrylicController.IsSupported();
            if (_useAcrylicBackdrop)
            {
                // 只设置一次，SystemBackdrop 在元素进入 island 可视树时连接；
                // 每次显示都重建会让控制器抖动并闪烁。
                BackdropElement.SystemBackdrop = new AlwaysActiveAcrylicBackdrop();
            }

            _timer = new()
            {
                Interval = Math.Max(1, CapsuleStyle.DwellMs),
                AutoReset = false
            };
            _timer.Elapsed += Timer_Elapsed;

            // 用户在设置窗口编辑外观设置时实时重新应用
            CapsuleStyle.PropertyChanged += CapsuleStyle_PropertyChanged;

            Unloaded += SimpleIndicatorRootPage_Unloaded;
        }

        private void CapsuleStyle_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                ApplyCapsuleStyle();
                // 实时的停留时间变化也会到达正在停留的胶囊
                // （对启用的计时器设置 Interval 会重启其倒计时）
                _timer.Interval = Math.Max(1, CapsuleStyle.DwellMs);
                if (_appWindow.IsVisible)
                {
                    UpdateWindowSize();
                }
            });
        }

        /// <summary>
        /// 承载容器飞入时距最终位置下方的距离（飞入行程）。
        /// 首次打开时 RootContainer 尚未布局，ActualHeight 仍为 0 ，此时以配置的胶囊高度为回退，否则偏移会算得过小/未初始化
        /// 启用"延伸到边缘"时行程为整个窗口高度 H + 偏移：
        /// 胶囊从窗口底边（任务栏区域内）开始，向上飞到任务栏顶边上方居中停驻
        /// </summary>
        private float ComputeStartOffsetY()
        {
            var style = CapsuleStyle;
            if (style.ExtendToEdge)
            {
                return (float)(Math.Max(ContainerHeight, style.MinHeight) + style.VerticalOffset);
            }

            double height = Math.Max(RootContainer.ActualHeight, Math.Max(ContainerHeight, style.MinHeight));
            return (float)height + 40f;
        }

        /// <summary>
        /// 为一次触发（按键切换或无线设备状态变化）打开胶囊
        /// 启用"持续显示"且胶囊已在屏时，就地刷新
        /// </summary>
        public void Open(string keyName, bool isOn)
        {
            // "持续显示"：胶囊已在屏，就地刷新
            if (ContinuousDisplayEnabled && _appWindow.IsVisible)
            {
                RefreshContinuous(keyName, isOn);
                return;
            }

            // 被中断的停留绝不计入：新触发立即停止旧周期的
            // 停留计时器。同时使待处理的隐藏完成失效。
            _timer.Stop();
            _openGeneration++;

            // 先做静态状态（文本 + 最终状态值），动画在窗口可见后运行
            // （见下方的 StartShowAnimationsAfterFirstFrame）
            ApplyCapsuleStyle();
            UpdateStatus(keyName, isOn);

            // 生命周期规则：窗口内周期开始时胶囊默认隐藏：
            // 停放承载容器（不透明度 + 起始偏移），为仍隐藏的窗口设置尺寸和位置，然后才显示它并开始动画
            // 重置完成前就显示曾让胶囊在旧位置闪现一帧（重置发生在显示之后）
            _containerVisual.StopAnimation("Opacity");
            _containerVisual.StopAnimation("Offset.Y");
            _containerVisual.Opacity = 0;
            _containerVisual.Offset = new Vector3(0, ComputeStartOffsetY(), 0);

            int generation = _openGeneration;
            DispatcherQueue.TryEnqueue(() =>
            {
                // 被较新的触发在此周期到达显示步骤前打断
                // 那个周期已拥有窗口；绝不能显示过期的周期
                if (generation != _openGeneration)
                {
                    return;
                }

                UpdateWindowSize();
                _appWindow.Show(false);
                _xamlSource.SiteBridge.Show();
                StartShowAnimationsAfterFirstFrame(isOn);
            });
        }

        /// <summary>
        /// "持续显示"刷新：新触发到来时，胶囊仍在屏上
        /// 就地更新文本/状态，调整窗口尺寸（其宽度为绝对自然需求，因此它不会在变体之间移动）
        /// 把 visual 吸附回静息姿态（取消任何飞行中的隐藏动画），并立即重启停留倒计时
        /// </summary>
        private void RefreshContinuous(string keyName, bool isOn)
        {
            _timer.Stop();
            _openGeneration++;

            ApplyCapsuleStyle();
            UpdateStatus(keyName, isOn);

            // 吸附回静息姿态：动画拥有子通道时属性赋值会被忽略，因此先停掉两者
            _containerVisual.StopAnimation("Opacity");
            _containerVisual.StopAnimation("Offset.Y");
            _containerVisual.Opacity = 1;
            _containerVisual.Offset = new Vector3(0, 0, 0);

            UpdateWindowSize();
            AnimateStatus(isOn);

            // 递增并启动：递增的 generation 使前一周期的停留批次
            // （及任何待处理的隐藏）失效，然后停留从现在重新开始。
            _timer.Interval = Math.Max(1, CapsuleStyle.DwellMs);
            _timer.Start();
        }

        /// <summary>
        /// 等到确实渲染出包含胶囊的一帧之后才开始显示动画
        /// 冷启动时 island 的第一次呈现可能滞后窗口显示几十毫秒；
        /// 更早开始的动画会在任何像素出现之前基本播完（表现为"只有淡入，没有飞入"）。
        /// 一个短回退保证即使没有渲染 tick 到达（例如窗口从未在屏上可见）动画也会开始
        /// </summary>
        private void StartShowAnimationsAfterFirstFrame(bool isOn)
        {
            bool started = false;
            int frames = 0;
            var fallback = DispatcherQueue.CreateTimer();
            fallback.Interval = TimeSpan.FromMilliseconds(150);

            void Start()
            {
                if (started)
                {
                    return;
                }
                started = true;
                CompositionTarget.Rendering -= OnRendering;
                fallback.Stop();

                // 捕获飞入动画的作用域批次：只有它们完成后才开始停留
                // 停留 = 飞入结束与飞出开始之间的时间，两个动画都不计入
                // 较新的打开或强制隐藏会递增 _openGeneration 并完全取消本次停留
                int generation = _openGeneration;
                var batch = _compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
                batch.Completed += (_, _) => DispatcherQueue.TryEnqueue(() =>
                {
                    if (generation != _openGeneration)
                    {
                        return;
                    }
                    _timer.Interval = Math.Max(1, CapsuleStyle.DwellMs);
                    _timer.Start();
                });

                AnimateShow();
                AnimateStatus(isOn);

                batch.End();
            }

            void OnRendering(object? sender, object? e)
            {
                frames++;
                // 跳过最开始的渲染 tick：冷启动时 island 的第一次
                // 呈现仍可能滞后首次渲染数十毫秒
                if (frames >= 3)
                {
                    Start();
                }
            }

            CompositionTarget.Rendering += OnRendering;
            fallback.Tick += (s, e) => Start();
            fallback.Start();
        }

        public void ForceHide(bool animate = true)
        {
            _timer.Stop();

            // 强制隐藏会取消飞行中的任何隐藏动画
            // 其完成回调绝不能在下一次打开之后触发
            _openGeneration++;

            if (!animate)
            {
                _containerVisual.StopAnimation("Opacity");
                _containerVisual.StopAnimation("Offset.Y");
                // 会话结束即销毁视觉状态：岛的最后提交帧必须为空（透明载体）
                // 否则窗口隐藏期间岛保留旧帧，下次打开的瞬间 DWM 会先呈现该残留帧
                _containerVisual.Opacity = 0;
                _containerVisual.Offset = new System.Numerics.Vector3(0, ComputeStartOffsetY(), 0);
                // 停靠提交需要一次合成帧落地，窗口隐藏推迟一个调度回执
                DispatcherQueue.TryEnqueue(() =>
                {
                    _xamlSource.SiteBridge.Hide();
                    _appWindow.Hide();
                });
                return;
            }

            AnimateHide(() =>
            {
                _xamlSource.SiteBridge.Hide();
                _appWindow.Hide();
            });
        }

        /// <summary>
        /// 从 SettingsContext 应用胶囊样式
        /// 每次打开和实时设置变化时重新应用。
        /// </summary>
        private void ApplyCapsuleStyle()
        {
            var style = CapsuleStyle;
            double cornerRadius = style.CornerRadius;
            double borderThickness = style.BorderThickness;

            RootContainer.CornerRadius = new CornerRadius(cornerRadius);
            // 隐藏条带半径：SystemBackdropElement 材质裁剪是硬边的
            // 因此走样的弧线必须埋在不透明描边条带内
            // m = max(0, R − 2t) 把弧线安全地拉进条带内
            BackdropElement.CornerRadius = new CornerRadius(Math.Max(0, cornerRadius - 2 * borderThickness));
            RootContainer.BorderBrush = new SolidColorBrush(style.BorderColor);
            RootContainer.BorderThickness = new Thickness(borderThickness);

            // 胶囊最小尺寸：绝不低于自然的 42 DIP 行高 / 内容宽度
            RootContainer.Height = Math.Max(ContainerHeight, style.MinHeight);

            RootContainer.Background = _useAcrylicBackdrop
                ? null   // 透明。SystemBackdropElement 在内容后方绘制亚克力
                : new SolidColorBrush(style.AccentColor);

            if (_useAcrylicBackdrop && BackdropElement.SystemBackdrop is AlwaysActiveAcrylicBackdrop backdrop)
            {
                backdrop.AccentTint = style.AccentColor;
            }
        }

        /// <summary>
        /// 按绝对自然需求为窗口设置尺寸和位置：胶囊可能显示的最宽文本（每个被测键/无线设备的每个状态），受配置的 MinWidth 钳制，再加上 chrome
        /// 启用"持续显示"时文本切换而窗口保持原位，因此按当前文本计宽会让窗口在触发之间跳变，
        /// 需要使其保持稳定。测量会临时修改 StatusTextBlock 并还原：全部同步，之间不会渲染任何帧
        /// </summary>
        private void UpdateWindowSize()
        {
            var style = CapsuleStyle;
            double capsuleHeight = Math.Max(ContainerHeight, style.MinHeight);

            // MinWidth 作用于胶囊本身（胶囊变大以容纳，内容在其中居中），而不只是窗口矩形
            // chrome（内边距 + 描边）围绕内容对称
            double borderThickness = RootContainer.BorderThickness.Left;
            double paddingSum = ContentGrid.Padding.Left + ContentGrid.Padding.Right;
            double chrome = paddingSum + 2 * borderThickness;

            double contentWidth;
            string currentText = StatusTextBlock.Text;
            if (ContinuousDisplayEnabled)
            {
                // 持续显示：就地刷新绝不能改变胶囊宽度，因此计算所有显示文本中最宽者（键盘：4 键 × 开/关）让每次触发都无需跳变即可容纳。
                contentWidth = 0;
                foreach (var (candidateKey, candidateOn) in GetMeasuredTexts())
                {
                    StatusTextBlock.Text = GetDisplayText(candidateKey, candidateOn);
                    ContentGrid.Measure(new Windows.Foundation.Size(double.PositiveInfinity, capsuleHeight));
                    contentWidth = Math.Max(contentWidth, Math.Max(0, ContentGrid.DesiredSize.Width - paddingSum));
                }
                StatusTextBlock.Text = currentText;
            }
            else
            {
                // 非持续显示：胶囊只为当前触发定尺寸
                // 其自身的自然宽度（文本已设置）与配置的 MinWidth 比较
                // 每次触发按其实际显示内容为胶囊定尺寸
                ContentGrid.Measure(new Windows.Foundation.Size(double.PositiveInfinity, capsuleHeight));
                contentWidth = Math.Max(0, ContentGrid.DesiredSize.Width - paddingSum);
            }

            double desiredWidth = Math.Max(contentWidth, style.MinWidth) + chrome;
            RootContainer.Width = desiredWidth;

            double scale = XamlRoot.RasterizationScale;
            // 向上取整让每条边都落在整数物理像素上
            // 截断可能把圆角放到半像素边界上，这会明显破坏抗锯齿。
            int scaledWidth = (int)Math.Ceiling(desiredWidth * scale);
            int scaledHeight = (int)Math.Ceiling(capsuleHeight * scale);

            var (_, workArea) = NativeHelper.GetMonitorRectsFromPoint(out _, out _);
            int x = workArea.X + (workArea.Width - scaledWidth) / 2;
            int scaledOffset = (int)Math.Ceiling(style.VerticalOffset * scale);
            if (style.ExtendToEdge)
            {
                // "延伸到边缘"选项：胶囊高度 H = max(绝对最小值 42, 配置的最小值)；
                // 窗口高度 W = H + offset
                // 窗口底边正好落在任务栏顶边上，且胶囊顶部对齐，因此其底部骑在边缘上方 `offset` 处
                // offset 是可见间隙，胶囊下方的透明条带给飞入留出从边缘起飞的空间
                int taskbarTop = workArea.Y + workArea.Height;
                int scaledWindow = scaledHeight + scaledOffset;
                RootContainer.VerticalAlignment = VerticalAlignment.Top;
                _appWindow.MoveAndResize(new(x, taskbarTop - scaledWindow, scaledWidth, scaledWindow));
            }
            else
            {
                RootContainer.VerticalAlignment = VerticalAlignment.Center;
                int y = Math.Max(workArea.Y, workArea.Y + workArea.Height - scaledHeight - scaledOffset);
                _appWindow.MoveAndResize(new(x, y, scaledWidth, scaledHeight));
            }
        }

        private void AnimateShow()
        {
            _containerVisual.StopAnimation("Opacity");
            _containerVisual.StopAnimation("Offset.Y");

            // 淡入可配置：关闭时不透明度恒为 1，
            // 只运行滑动动画（淡入 = 仅不透明度动画）。
            bool fadeIn = CapsuleStyle.FadeInEnabled;

            // 启动前显式初始化被动画的属性：首次打开时偏移参数从未被提交过，从未动过的属性启动子通道动画会跳过行程
            // 停放在起始偏移处，使动画的第一帧合成从正确的位置开始
            // 与飞出（AnimateHide）对称：有淡入时胶囊溶解期间同样跳 20px
            // （按比例，先下后上）；无淡入时行进完整的飞入距离
            float offsetY = fadeIn ? 20f : ComputeStartOffsetY();
            _containerVisual.Opacity = fadeIn ? 0f : 1f;
            _containerVisual.Offset = new Vector3(0, offsetY, 0);

            var easeOut = _compositor.CreateCubicBezierEasingFunction(new(0.16f, 1f), new(0.3f, 1f));

            var offsetAnim = _compositor.CreateScalarKeyFrameAnimation();
            offsetAnim.InsertKeyFrame(0.0f, offsetY);
            offsetAnim.InsertKeyFrame(1.0f, 0.0f, easeOut);
            offsetAnim.Duration = TimeSpan.FromMilliseconds(ShowDurationMs);

            if (fadeIn)
            {
                var opacityAnim = _compositor.CreateScalarKeyFrameAnimation();
                opacityAnim.InsertKeyFrame(0.0f, 0.0f);
                // 与飞入行程相同的曲线（共享 easeOut）和相同时长
                // 淡入完全搭在位置动画的时序上
                opacityAnim.InsertKeyFrame(1.0f, 1.0f, easeOut);
                opacityAnim.Duration = TimeSpan.FromMilliseconds(ShowDurationMs);
                _containerVisual.StartAnimation("Opacity", opacityAnim);
            }

            _containerVisual.StartAnimation("Offset.Y", offsetAnim);
        }

        private void AnimateHide(Action onComplete)
        {
            int generation = _openGeneration;

            _containerVisual.StopAnimation("Opacity");
            _containerVisual.StopAnimation("Offset.Y");

            var batch = _compositor.CreateScopedBatch(CompositionBatchTypes.Animation);

            var easeIn = _compositor.CreateCubicBezierEasingFunction(new(0.7f, 0f), new(0.84f, 0f));

            bool fadeOut = CapsuleStyle.FadeOutEnabled;

            var offsetAnim = _compositor.CreateScalarKeyFrameAnimation();
            // 有淡出时胶囊在静息位置附近溶解；无淡出时它行进与飞入相同的距离并完全离开视口
            float travel = fadeOut ? 20f : ComputeStartOffsetY();
            offsetAnim.InsertKeyFrame(0.0f, 0.0f);
            offsetAnim.InsertKeyFrame(1.0f, travel, easeIn);
            offsetAnim.Duration = TimeSpan.FromMilliseconds(HideDurationMs);

            // 淡出可配置：关闭时不透明度恒定，只运行向下滑动
            // （淡出 = 仅不透明度动画）
            if (fadeOut)
            {
                var opacityAnim = _compositor.CreateScalarKeyFrameAnimation();
                opacityAnim.InsertKeyFrame(0.0f, 1.0f);
                opacityAnim.InsertKeyFrame(1.0f, 0.0f, easeIn);
                opacityAnim.Duration = TimeSpan.FromMilliseconds(HideDurationMs);
                _containerVisual.StartAnimation("Opacity", opacityAnim);
            }

            batch.Completed += (s, e) =>
            {
                // 较新的打开取代了这次隐藏
                // 隐藏动画飞行中胶囊被重新显示；绝不能把它从底下藏掉
                if (_openGeneration != generation)
                {
                    return;
                }

                // 会话结束销毁视觉状态（同 ForceHide）：最后提交帧 = 空载体，下次打开不再呈现残留帧
                // 停靠提交需要一次合成帧，窗口隐藏推迟一个调度回执执行
                _containerVisual.StopAnimation("Opacity");
                _containerVisual.StopAnimation("Offset.Y");
                _containerVisual.Opacity = 0;
                _containerVisual.Offset = new System.Numerics.Vector3(0, ComputeStartOffsetY(), 0);

                DispatcherQueue.TryEnqueue(() =>
                {
                    // 停靠与隐藏之间可能有新的打开，代数已变则绝不隐藏
                    if (_openGeneration != generation)
                    {
                        return;
                    }
                    onComplete?.Invoke();
                });
            };

            _containerVisual.StartAnimation("Offset.Y", offsetAnim);
            batch.End();
        }

        private void Timer_Elapsed(object? sender, ElapsedEventArgs e)
        {
            DispatcherQueue.TryEnqueue(() => ForceHide());
        }

        private void SimpleIndicatorRootPage_Unloaded(object sender, RoutedEventArgs e)
        {
            _timer.Elapsed -= Timer_Elapsed;
            CapsuleStyle.PropertyChanged -= CapsuleStyle_PropertyChanged;
        }

        /// <summary>面向代码构建内容的主题感知画刷解析器</summary>
        protected Brush ThemeBrush(string key, Windows.UI.Color fallback)
        {
            try
            {
                var dictionaries = Microsoft.UI.Xaml.Application.Current.Resources.ThemeDictionaries;
                var themeKey = ActualTheme == ElementTheme.Light ? "Light" : "Dark";
                if (dictionaries.TryGetValue(themeKey, out var themeObj)
                    && themeObj is ResourceDictionary themeDictionary
                    && themeDictionary.TryGetValue(key, out var themed)
                    && themed is Brush themedBrush)
                {
                    return themedBrush;
                }
                if (Microsoft.UI.Xaml.Application.Current.Resources.TryGetValue(key, out var value)
                    && value is Brush brush)
                {
                    return brush;
                }
            }
            catch (Exception)
            {
                // 资源查找不可用，使用回退颜色
            }
            return new SolidColorBrush(fallback);
        }
    }

}

namespace FancyFlyout.Views.LockFlyout
{
    /// <summary>
    /// 一个策略被强制激活的 DesktopAcrylicController
    /// 放在这里作为简单胶囊基类共享的材质，独立的媒体页面通过此命名空间原样引用
    /// 本 flyout 窗口是 WS_EX_NOACTIVATE 且从不激活，因此内置背景会永久只渲染其回退纯色。
    /// 遵循推荐的 SystemBackdrop 模式：base.OnTargetConnected + GetDefaultSystemBackdropConfiguration 使主题跟踪自动
    /// 然后覆盖平台无法在此推断的那一项策略：IsInputActive 固定为 true
    /// 固定策略在每次默认配置变化时重新断言（OnDefaultSystemBackdropConfigurationChanged）：基础重新求值（例如主题切换）
    /// 会把从不激活的窗口的 IsInputActive 重置为 false
    /// </summary>
    public sealed class AlwaysActiveAcrylicBackdrop : SystemBackdrop
    {
        private DesktopAcrylicController? _controller;
        private SystemBackdropConfiguration? _config;
        private Windows.UI.Color? _accentTint;

        /// <summary>
        /// 应用到亚克力材质的强调色调色
        /// 赋值时立即推送到活动控制器，使强调色变化在下一次打开时立即显示，而无需重建背景
        /// </summary>
        public Windows.UI.Color? AccentTint
        {
            get => _accentTint;
            set
            {
                _accentTint = value;
                if (_controller is not null && value.HasValue)
                {
                    _controller.TintColor = value.Value;
                }
            }
        }

        protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop connectedTarget, XamlRoot xamlRoot)
        {
            DisposeController();

            if (!DesktopAcrylicController.IsSupported())
            {
                return;
            }

            _controller = new DesktopAcrylicController
            {
                Kind = DesktopAcrylicKind.Base
            };
            if (_accentTint.HasValue)
            {
                _controller.TintColor = _accentTint.Value;
            }
            // 推荐的 SystemBackdrop 模式：基类调用初始化默认配置并使其跟随环境变化
            // 主题切换无需手动 ActualThemeChanged 接线即可到达控制器
            base.OnTargetConnected(connectedTarget, xamlRoot);
            _config = GetDefaultSystemBackdropConfiguration(connectedTarget, xamlRoot);
            _config.IsInputActive = true;   // 从不激活的 flyout：强制激活的材质策略
            _controller.SetSystemBackdropConfiguration(_config);
            _controller.AddSystemBackdropTarget(connectedTarget);
        }

        // 基类保持默认配置跟随环境变化并在每次更新时触发本方法；
        // 固定的策略必须重新断言并重新推送
        // 原因是基础重新求值（主题切换）会把从不激活的窗口的 IsInputActive 重置为 false，材质将回退到它的平涂色
        protected override void OnDefaultSystemBackdropConfigurationChanged(ICompositionSupportsSystemBackdrop target, XamlRoot xamlRoot)
        {
            base.OnDefaultSystemBackdropConfigurationChanged(target, xamlRoot);

            if (_controller is null)
            {
                return;
            }

            _config = GetDefaultSystemBackdropConfiguration(target, xamlRoot);
            _config.IsInputActive = true;   // 从不激活的 flyout：在基础重新求值之后重新断言
            _controller.SetSystemBackdropConfiguration(_config);
        }

        protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop disconnectedTarget)
        {
            base.OnTargetDisconnected(disconnectedTarget);
            DisposeController();
        }

        private void DisposeController()
        {
            if (_controller is not null)
            {
                _controller.RemoveAllSystemBackdropTargets();
                _controller.Dispose();
                _controller = null;
            }
            _config = null;
        }
    }
}
