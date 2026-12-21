using FancyFlyout.Helper;
using FancyFlyout.Helper.WindowBackdrop;
using FancyFlyout.Services;
using FancyFlyout.Views.LockFlyout;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using System;
using System.Numerics;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Graphics;

namespace FancyFlyout.Views.MediaFlyout
{
    /// <summary>此页面实例渲染哪个胶囊。</summary>
    public enum MediaFlyoutMode
    {
        /// <summary>正在播放胶囊（音量/媒体键触发）。</summary>
        NowPlaying = 0,
        /// <summary>曲目切换通告胶囊（SMTC 媒体属性变化触发）。</summary>
        TrackSwitch = 1
    }

    /// <summary>
    /// 媒体胶囊内容页。与锁定键胶囊相同的承载机制
    /// （RootContainer Border + SystemBackdropElement、composition 飞入/飞出、停留），
    /// 有两点不同：窗口可悬停（光标悬停在 flyout 上时延长停留），
    /// 且内容从 <see cref="MediaSessionService"/> 实时刷新（播放状态、时间轴、缩略图）。
    /// </summary>
    public sealed partial class MediaFlyoutRootPage : Page
    {
        private const double ShowDurationMs = 400;
        private const double HideDurationMs = 180;
        private const double MinCapsuleHeight = 42;
        private const double FlyOverhead = 40;
        // 非线性胶囊宽度变化的时长（曲目切换时的变宽/变窄）。
        private const double WidthAnimationMs = 250;

        private readonly DesktopWindowXamlSource _xamlSource;
        private readonly AppWindow _appWindow;
        private readonly Visual _containerVisual;
        private readonly Compositor _compositor;
        private readonly WindowsSystemDispatcherQueueHelper _wsdqHelper = new();
        private readonly bool _useAcrylicBackdrop;
        private readonly DispatcherQueueTimer _hoverPollTimer;
        private readonly DispatcherQueueTimer _positionTimer;
        private readonly MediaSessionService _media = MediaSessionService.Instance;
        // 使待处理的隐藏动画完成回调失效：在更新的打开之后到达的
        // 批次 Completed 绝不能隐藏刚显示的胶囊。
        private int _openGeneration;
        // 仅在打开生命周期内部的 UpdateWindowSize 调用期间为 true：新的打开会
        // 替换正在显示的胶囊，因此新曲目的宽度直接烘焙进进入时的几何 —
        // 宽度动画会跨越中断并在飞入重播时变形。其他所有 UpdateWindowSize
        // 调用者（样式编辑、快照刷新）都正常做宽度动画。
        private bool _openingLifecycle;
        private DateTime? _hoverIdleStart;
        private RectInt32 _windowRect;
        // 胶囊在屏幕上的矩形（物理像素）— 窗口可能被开到胶囊大小
        // （媒体播放模式）而胶囊元素在窗口内更窄，因此窗口矩形不是占用的区域。
        // 躲让几何使用这个。
        private RectInt32 _capsuleRect;
        // 由 SetCapsuleWidth 设置：当这次调用启动了一个宽度 storyboard 时为 true
        // （胶囊可见且宽度实际变化）。UpdateWindowSize 依据它来生成前导的
        // 扫过输入区域 — 宽度动画绝不能让区域在动画中途切到仍然很宽（收缩中）
        // 或仍然很窄（增长中）的胶囊。
        private bool _capsuleWidthAnimating;
        // 输入区域的前导瞬态：当显示阶段的移动/缩放动画运行时，
        // 输入区域覆盖整个扫过路径（起点 ∪ 终点）；这个一次性计时器在
        // 250 ms 动画落定后（间隔 = 动画时长 + 余量）把它收敛到精确的胶囊矩形。
        // 每次应用扫过区域时都会重启，因此 tick 总是在最后一次动画之后触发。
        private readonly DispatcherQueueTimer _inputRegionSettleTimer;
        // 区域动画运行期间累积的扫过并集（屏幕像素）：同一次转换中的连续
        // UpdateWindowSize 调用（快照刷新在宽度动画仍在飞行时再次测量）
        // 每次只看到自己那次的旧矩形 — 第二次的"起点"已经是第一次的
        // 终点，这会让并集塌缩、在动画中途缩小区域。扫过在这里累积，
        // 直到 settle tick（或精确应用）清空它。
        private RectInt32? _sweepUnion;
        private double _lastCapsuleHeight = 116;
        private MediaInfo? _lastInfo;
        private string? _lastArtKey;
        private bool _userSeeking;
        // 模糊封面背景 + 其平均色（BackgroundMode = 封面模式）。
        // 平均色以无 alpha（不透明）存储；色调 alpha 在使用时由
        // ArtAccentOpacity（百分比）合成，这样滑块可以实时编辑它。
        private Microsoft.UI.Xaml.Media.Imaging.SoftwareBitmapSource? _backdropArtSource;
        private Windows.UI.Color? _artAverageColor;
        // 保留用于重新解码：模糊量变化会使已解码的背景位图失效，
        // 需要原始缩略图流引用才能再次解码。
        private Windows.Storage.Streams.IRandomAccessStreamReference? _lastThumbnail;
        // 当前 _backdropArtSource 解码时的模糊量（%）（NaN = 尚未解码；
        // 值变化会触发基于保留缩略图的防抖重解码）。
        private double _decodedBlurAmount = double.NaN;
        // 模糊滑块重解码的防抖：拖动滑块会触发许多值变化，
        // 但只有最后一次需要执行（相对昂贵的）解码。
        private readonly DispatcherQueueTimer _blurRedecodeTimer;
        // flyout 的 HWND：它的 DPI（GetDpiForWindow）是权威的光栅化
        // 缩放来源 — XamlRoot.RasterizationScale 在 DPI 变化后会滞后一个布局
        // 周期，这曾导致变更后的第一个胶囊被裁剪（放大时）或计算出
        // 过大的飞行距离（缩小时）。
        private readonly IntPtr _hwnd;
        private bool _xamlRootHooked;
        // 活动的宽度变化 storyboard（HoldEnd）：动画中途有更新的宽度到达时
        // 停止并重新定向（快速连续切曲）。
        private Storyboard? _widthStoryboard;

        /// <summary>媒体 flyout 自己的样式组（独立于键盘胶囊的）。</summary>
        private new FlyoutStyleSettings Style =>
            _mode == MediaFlyoutMode.TrackSwitch
                ? App.Current.SettingsContext.SwitchStyle
                : App.Current.SettingsContext.MediaStyle;

        private readonly MediaFlyoutMode _mode;

        // 唯一的正在播放实例（本页面类承载两种 flyout 模式）：
        // 曲目切换页面读取它的实时窗口矩形 / 胶囊高度 / 样式，
        // 以计算躲让。同类 → 私有成员可访问。
        private static MediaFlyoutRootPage? _nowPlayingInstance;

        // 唯一的曲目切换实例：正在播放一侧在自己的几何或可见性变化时
        // （躲让 / 重新归位触发）通知它。
        private static MediaFlyoutRootPage? _switchInstance;

        // 胶囊元素在窗口内的姿态（DIP，X 相对窗口左边缘，Y 相对窗口顶部）。
        // 手动 composition Offset 写入会使 visual 与布局跟踪脱钩，因此
        // 承载容器一旦停放，元素位置就归 visual 所有 — 这些字段是 visual
        // 必须停驻的布局位置（每次调用由 UpdateWindowSize 重新计算）。
        // 对于曲目切换承载容器，姿态包含活动的躲让：
        // X = 静息摆放 ± 水平躲让，Y = 静息摆放 − 向上躲让。
        // 正在播放承载容器从不躲让：Y 恒为 0。
        private double _layoutOffsetX;
        private double _layoutOffsetY;

        // 当正在播放 flyout 从未创建时，躲让承载容器尺寸的跨实例回退：
        // 样式 DTO 的默认 MaxWidth 和媒体胶囊的自然高度
        // （_lastCapsuleHeight 的初始化值）。
        private const double FallbackOpponentMaxWidth = 460;
        private const double FallbackOpponentCapsuleHeight = 116;

        // 隐藏动画在飞行中时为 true — 其作用域批次拥有 visual；
        // 显示阶段的重定位绝不能中止它（否则窗口永远隐藏不了）。
        private bool _hideInFlight;

        /// <summary>入场动画（飞入）是否仍在播放：上避让在入场中途触发时，
        /// "避让时延伸到底部"选项据此决定重启完整入场还是仅姿态内归位。</summary>
        private bool _entranceInFlight;

        /// <summary>最近一次 UpdateWindowSize 计算出的上避让位移（DIP；0 = 无上避让）。
        /// 供躲让中途的入场重启判定使用。</summary>
        private double _lastDodgeUpDip;

        /// <summary>当前在飞动画的行程余量（DIP）与其时长：区域集中派生的状态源。
        /// 飞入/飞出/避让重入启动时写入（延伸模式下区域据此保持延伸量），
        /// 对应动画批次完成或快照吸附静息时清空 — 显示中途的几何/样式/DPI
        /// 重推导据此保持区域延伸，绝不裁断正在飞行的胶囊。</summary>
        private float? _travelAllowanceDip;
        private double _travelAllowanceMs;

        public MediaFlyoutRootPage(DesktopWindowXamlSource xamlSource, WindowId windowId, MediaFlyoutMode mode = MediaFlyoutMode.NowPlaying)
        {
            InitializeComponent();

            _mode = mode;
            if (mode == MediaFlyoutMode.NowPlaying)
            {
                _nowPlayingInstance = this;
            }
            else
            {
                _switchInstance = this;
            }

            _wsdqHelper.EnsureWindowsSystemDispatcherQueueController();
            _xamlSource = xamlSource;
            _appWindow = AppWindow.GetFromWindowId(windowId);
            _hwnd = Win32Interop.GetWindowFromWindowId(windowId);
            _containerVisual = ElementCompositionPreview.GetElementVisual(RootContainer);
            _compositor = _containerVisual.Compositor;

            _useAcrylicBackdrop = DesktopAcrylicController.IsSupported();
            if (_useAcrylicBackdrop)
            {
                BackdropElement.SystemBackdrop = new AlwaysActiveAcrylicBackdrop();
            }

            _hoverPollTimer = DispatcherQueue.CreateTimer();
            _hoverPollTimer.Interval = TimeSpan.FromMilliseconds(100);
            _hoverPollTimer.Tick += HoverPoll_Tick;

            _positionTimer = DispatcherQueue.CreateTimer();
            _positionTimer.Interval = TimeSpan.FromMilliseconds(300);
            _positionTimer.Tick += PositionTimer_Tick;

            _inputRegionSettleTimer = DispatcherQueue.CreateTimer();
            _inputRegionSettleTimer.IsRepeating = false;
            _inputRegionSettleTimer.Interval = TimeSpan.FromMilliseconds(WidthAnimationMs + 50);
            _inputRegionSettleTimer.Tick += InputRegionSettle_Tick;

            // 模糊变化的防抖背景重解码（变化即重启、一次性）。
            _blurRedecodeTimer = DispatcherQueue.CreateTimer();
            _blurRedecodeTimer.Interval = TimeSpan.FromMilliseconds(250);
            _blurRedecodeTimer.Tick += async (_, _) =>
            {
                if (_lastThumbnail is not null && _decodedBlurAmount != Style.ArtBlurAmount)
                {
                    await DecodeArtAsync(_lastThumbnail);
                }
            };

            // 传输命令（flyout 是发出它们的唯一界面）。
            ControlBack.Click += async (_, _) => await _media.SkipPreviousAsync();
            ControlForward.Click += async (_, _) => await _media.SkipNextAsync();
            ControlPlayPause.Click += async (_, _) => await _media.TogglePlayPauseAsync();

            // 进度拖动：用户拖动时位置计时器不能与滑块抢；
            // 松开时发出 seek 命令（指针捕获丢失会取消）。
            SeekbarSlider.PointerPressed += (_, _) => _userSeeking = true;
            SeekbarSlider.PointerReleased += async (_, _) => await CommitSeekAsync();
            SeekbarSlider.PointerCaptureLost += (_, _) => _userSeeking = false;
            SeekbarSlider.ValueChanged += SeekbarSlider_ValueChanged;

            // 用户在设置窗口编辑外观设置时实时重新应用：
            // 样式变化来自媒体 flyout 自己的样式组；内容选项
            // 开关（进度条 / 顺序控件 / 播放-暂停）存于 SettingsContext。
            Style.PropertyChanged += MediaStyle_PropertyChanged;
            App.Current.SettingsContext.PropertyChanged += SettingsContext_PropertyChanged;

            // 媒体数据变化（会话切换 / 播放信息 / 时间轴）刷新可见的
            // flyout；隐藏时忽略（下次打开会重新读取一切）。
            _media.SessionChanged += Media_SessionChanged;
            _media.SessionInfoChanged += Media_SessionInfoChanged;

            Unloaded += MediaFlyoutRootPage_Unloaded;
            Loaded += MediaFlyoutRootPage_Loaded;
        }

        /// <summary>
        /// 监视 DPI 变化：XamlRoot.Changed 报告 island 更新后的
        /// 光栅化缩放 — 如果它与窗口上次定尺寸时的缩放不同，
        /// 胶囊立即重新测量并重新定位（可见情形）。
        /// 这弥补了滞后缩放留下的空隙：即使 DPI 变化后的第一次触发也正确渲染。
        /// </summary>
        private void MediaFlyoutRootPage_Loaded(object sender, RoutedEventArgs e)
        {
            if (_xamlRootHooked || XamlRoot is null)
            {
                return;
            }

            _xamlRootHooked = true;
            XamlRoot.Changed += XamlRoot_Changed;
        }

        private void XamlRoot_Changed(Microsoft.UI.Xaml.XamlRoot sender, Microsoft.UI.Xaml.XamlRootChangedEventArgs args)
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (_appWindow.IsVisible)
                {
                    // UpdateWindowSize 读取窗口的 DPI（已是最新）—
                    // 在这里重新运行一次即可把窗口矩形与 island 的新缩放重新同步。
                    UpdateWindowSize();
                }
            });
        }

        private void MediaFlyoutRootPage_Unloaded(object sender, RoutedEventArgs e)
        {
            _hoverPollTimer.Stop();
            _positionTimer.Stop();
            _blurRedecodeTimer.Stop();
            if (_nowPlayingInstance == this)
            {
                _nowPlayingInstance = null;
            }
            if (_switchInstance == this)
            {
                _switchInstance = null;
            }
            if (_xamlRootHooked)
            {
                XamlRoot?.Changed -= XamlRoot_Changed;
                _xamlRootHooked = false;
            }
            Style.PropertyChanged -= MediaStyle_PropertyChanged;
            App.Current.SettingsContext.PropertyChanged -= SettingsContext_PropertyChanged;
            _media.SessionChanged -= Media_SessionChanged;
            _media.SessionInfoChanged -= Media_SessionInfoChanged;
        }

        private void Media_SessionChanged(object? sender, EventArgs e)
        {
            DispatcherQueue.TryEnqueue(() => { if (_appWindow.IsVisible) RefreshMediaInfo(); });
        }

        private void Media_SessionInfoChanged(object? sender, EventArgs e)
        {
            DispatcherQueue.TryEnqueue(() => { if (_appWindow.IsVisible) RefreshMediaInfo(); });
        }

        private void MediaStyle_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            DispatcherQueue.TryEnqueue(async () =>
            {
            // 模糊量变化会使已解码的背景位图失效 — 安排基于保留缩略图的
            // 防抖重解码（DecodeArtAsync 以背景重新应用结束）。做了防抖：滑块
            // 会触发很多变化，只有最后那次需要相对昂贵的解码。
                if (e.PropertyName is nameof(FlyoutStyleSettings.ArtBlurAmount))
                {
                    _blurRedecodeTimer.Stop();
                    _blurRedecodeTimer.Start();
                    return;
                }

                // 其他所有样式变化（填充模式 / 色调叠加 / 不透明度 / 圆角 /
                // 颜色，或带 PropertyChanged(string.Empty) 的完整导入）重新应用
                // 样式；色调和拉伸从当前设置重新合成。
                ApplyMediaFlyoutStyle();
                if (_appWindow.IsVisible)
                {
                    // 元素正在显示：目标变化（位置/边距/偏移编辑）
                    // 以非线性元素移动应用，而不是跳变。
                    UpdateWindowSize(animateReposition: _appWindow.IsVisible);
                }
            });
        }

        private void SettingsContext_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            // 仅内容选项开关（样式值存于 MediaStyle，其自身的 PropertyChanged 负责
            // 视觉重新应用 — 包括导入时，样式组会为每个值抛出自己的
            // PropertyChanged）。高级区域选项改变的是裁剪几何本身：重新运行
            // UpdateWindowSize（无重定位动画 — 相同矩形，只有区域被重新推导）。
            DispatcherQueue.TryEnqueue(() =>
            {
                ApplyContentOptions();
                if ((e.PropertyName is "RegionExpandMargin" or "RegionSquareCorners" or "" or null)
                    && _appWindow.IsVisible)
                {
                    UpdateWindowSize();
                }
            });
        }

        /// <summary>承载容器飞入时相对姿态的起始距离（飞行行程）。
        /// 元素停在窗口顶部下方 _layoutOffsetY 处（曲目切换承载容器比胶囊高，
        /// 以给向上躲让留出空间），因此起始偏移也必须越过静息姿态。保留各模式的观感：
        /// extend → 胶囊顶部正好从任务栏顶边开始；normal → 窗口底部下方 40 DIP
        /// （两者都化简为与之前相同的视觉效果）。
        /// </summary>
        private float ComputeStartOffsetY()
        {
            var style = Style;
            // 躲让补偿：上避让后姿态在窗口内上移 D（_lastDodgeUpDip），窗口底部
            // 仍在原静息底边处。全行程必须越过窗口下边界 D 才算"完整通过"，
            // 否则飞出结束时窗口下沿上方还残留 2D−R 的胶囊未离场。淡入/淡出
            // 分支（20 DIP 短跳溶解）不经过本方法，语义不受影响。
            if (style.ExtendToEdge)
            {
                return (float)(_layoutOffsetY + _lastCapsuleHeight + style.VerticalOffset + _lastDodgeUpDip);
            }

            return (float)(_layoutOffsetY + _lastCapsuleHeight + 40f + _lastDodgeUpDip);
        }

        /// <summary>打开正在播放胶囊（音量 / 媒体键触发）。</summary>
        public void OpenMediaFlyout() => OpenFlyoutCore();

        /// <summary>打开曲目切换胶囊（SMTC 媒体属性变化触发）。</summary>
        public void OpenSwitchFlyout() => OpenFlyoutCore();

        private async void OpenFlyoutCore()
        {
            // 媒体播放 flyout 规则：胶囊可见时，任何重复触发（音量/媒体键）
            // 都绝不能重播飞入 — 它只会取消任何待处理/进行中的隐藏、
            // 恢复静息姿态、刷新快照（播放时间 / 进度条 / 状态）并重启停留倒计时。
            // 无会话比较：服务是全局单例，flyout 打开时每个键的触发语义都相同。
            if (_mode == MediaFlyoutMode.NowPlaying && _appWindow.IsVisible)
            {
                RefreshSameSession();
                return;
            }

            // 曲目切换"持续显示"模式：指示器仍在显示（停留或飞出中）时的重复触发
            // 不会重播飞入 — 新曲目通过非线性宽度变化作用到显示中的胶囊上
            // （RefreshSameSessionAsync 重新测量并对宽度 + 布局 X 做动画），
            // 然后停留倒计时重启。
            if (_mode == MediaFlyoutMode.TrackSwitch && _appWindow.IsVisible
                && App.Current.SettingsContext.SwitchContinuousDisplay)
            {
                RefreshSameSession();
                return;
            }

            // 被中断的停留绝不计入：新触发立即停止旧周期的停留计时器。
            // 同时使待处理的隐藏完成失效。
            _hoverPollTimer.Stop();
            _positionTimer.Stop();
            _openGeneration++;
            // 新生命周期开始：不再有隐藏批次拥有 visual，新元素
            // 直接取其计算出的坐标（不从上一个元素水平延续 —
            // Offset.X 在下方停放到 0）。
            _hideInFlight = false;

            ApplyMediaFlyoutStyle();
            ApplyContentOptions();

            // 生命周期规则（同锁定键胶囊）：停放承载容器，对仍隐藏的窗口
            // 设置尺寸和位置，然后显示它并开始动画。停放运行在
            // UpdateWindowSize 之后的 dispatcher 内，这样 visual X 携带最新的
            // 布局偏移（手动 Offset 写入会使 visual 与布局跟踪脱钩 — 见 _layoutOffsetX）。

            int generation = _openGeneration;

            // 在测量 + 显示之前应用文本：胶囊宽度由最终的标题文本计算
            // （所需宽度 = 封面 + 文本，切换模式下受 MaxWidth 上限），
            // 因此快照必须在显示前完整。封面解码在其后运行 — 它从不改变布局。
            bool hasInfo = await ApplyMediaSnapshotAsync();
            if (generation != _openGeneration)
            {
                return;
            }
            if (hasInfo)
            {
                MaybeDecodeArt();
            }

            DispatcherQueue.TryEnqueue(() =>
            {
                if (generation != _openGeneration)
                {
                    return;
                }

                // 作用域宽度动画抑制：见 _openingLifecycle。
                _openingLifecycle = true;
                UpdateWindowSize();
                _openingLifecycle = false;

                // 停放仍隐藏的承载容器再显示：不透明度 0 + 起始
                // 偏移，X = 最新的布局偏移（visual 拥有元素位置 —
                // 见 _layoutOffsetX）。行程与 AnimateShow 的规则一致：
                // 淡入 = 静息姿态下方 20 DIP 短跳溶解，无淡入 = 全程。
                float travel = Style.FadeInEnabled ? (float)(_layoutOffsetY + 20f) : ComputeStartOffsetY();
                _containerVisual.StopAnimation("Opacity");
                _containerVisual.StopAnimation("Offset.Y");
                _containerVisual.StopAnimation("Offset.X");
                _containerVisual.Opacity = 0;
                _containerVisual.Offset = new Vector3((float)_layoutOffsetX, travel, 0);
                _entranceInFlight = true;

                // 飞入扫过：在窗口显示之前区域覆盖本次动画的实际行进路径
                //（静息 ∪ 起始姿态）。延伸模式：窗口打开那一刻区域已延伸到
                // 动画的最远端（无淡入 = 底边；有淡入 = 20 DIP 下方），之后
                // 才进入进一步的动画逻辑。非 extend 模式不向下扫过：底部由
                // 区域正确裁切（见 ApplyFlyTravelRegion）。
                ApplyFlyTravelRegion(travel, ShowDurationMs, EffectiveExtendToEdge);

                _appWindow.Show(false);
                _xamlSource.SiteBridge.Show();
                if (_mode == MediaFlyoutMode.NowPlaying)
                {
                    // 躲让对手刚出现在屏幕上：显示中的切换 flyout 以元素移动
                    // （而非窗口跳变）躲让。
                    NotifySwitchFlyoutIfOpponent();
                }
                StartShowAnimationsAfterFirstFrame();
            });
        }

        private void RefreshSameSession()
        {
            _openGeneration++;
            _hideInFlight = false;
            _entranceInFlight = false;
            _travelAllowanceDip = null;   // 吸附静息：飞行余量随之失效
            _containerVisual.StopAnimation("Opacity");
            _containerVisual.StopAnimation("Offset.Y");
            _containerVisual.StopAnimation("Offset.X");
            _containerVisual.Opacity = 1;
            _containerVisual.Offset = new System.Numerics.Vector3((float)_layoutOffsetX, (float)_layoutOffsetY, 0);

            _ = RefreshSameSessionAsync();
        }

        /// <summary>
        /// 媒体播放 flyout 已可见时的刷新分支：完全不动画 — 快照刷新
        /// （时间/进度/状态）+ 停留倒计时重启（悬停时 → 完全不启动空闲计时器）。
        /// （重新）启动计时器是因为飞行中的隐藏曾停止过它们。在曲目切换
        /// "持续显示"模式下快照携带新曲目的标题：之后重新运行 UpdateWindowSize，
        /// 让显示中的胶囊通过其非线性动画（宽度 + 布局 X 移动，与显示阶段样式编辑
        /// 相同的路径）采用新宽度，而不是直到下次打开都保持旧宽度。
        /// </summary>
        private async Task RefreshSameSessionAsync()
        {
            if (await ApplyMediaSnapshotAsync())
            {
                MaybeDecodeArt();
            }

            if (_mode == MediaFlyoutMode.TrackSwitch)
            {
                UpdateWindowSize(animateReposition: _appWindow.IsVisible);
            }

            // 重启倒计时：光标悬停在 flyout 上时停留永不超时
            // （_hoverIdleStart = null）；否则空闲从现在重新开始。
            _hoverIdleStart = IsCursorOverWindow() ? null : DateTime.UtcNow;
            _positionTimer.Start();
            _hoverPollTimer.Start();
        }

        public void ForceHide(bool animate = true)
        {
            _hoverPollTimer.Stop();
            _positionTimer.Stop();

            _openGeneration++;

            if (!animate)
            {
                _containerVisual.StopAnimation("Opacity");
                _containerVisual.StopAnimation("Offset.Y");
                _containerVisual.StopAnimation("Offset.X");
                // 会话结束即销毁视觉状态：岛的最后提交帧必须为空（透明载体）。
                // 窗口隐藏期间岛会保留最后一次提交的帧 — 若那帧仍是不透明
                // 胶囊（如持续刷新吸附后的静息姿态），下次打开的瞬间 DWM 会
                // 先呈现该残留帧，正是"打开一瞬间出现在动画完成位置"的闪烁根源。
                _containerVisual.Opacity = 0;
                _containerVisual.Offset = new Vector3((float)_layoutOffsetX, ComputeStartOffsetY(), 0);
                // 停靠提交需要一次合成帧落地 — 窗口隐藏推迟一个调度回执，
                // 让"空帧"先于窗口消失被合成。
                DispatcherQueue.TryEnqueue(() =>
                {
                    _xamlSource.SiteBridge.Hide();
                    _appWindow.Hide();
                    _hideInFlight = false;
                    NotifySwitchFlyoutIfOpponent();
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
        /// 正在播放胶囊是躲让对手：每当其几何或可见性变化时，
        /// 显示中的切换 flyout 都有机会躲让/重新归位（带动画的元素移动）。
        /// 在切换侧自身上为 no-op。
        /// </summary>
        private void NotifySwitchFlyoutIfOpponent()
        {
            if (_mode == MediaFlyoutMode.NowPlaying)
            {
                _switchInstance?.NotifyOpponentChanged();
            }
        }

        /// <summary>
        /// 从媒体 flyout 的样式组应用胶囊样式：圆角半径、
        /// 描边颜色/厚度，然后是背景材质（亚克力 / 模糊封面 /
        /// 封面色调亚克力 — 见 ApplyMediaBackdrop）。
        /// </summary>
        private void ApplyMediaFlyoutStyle()
        {
            var style = Style;
            double cornerRadius = style.CornerRadius;
            double borderThickness = style.BorderThickness;

            RootContainer.CornerRadius = new CornerRadius(cornerRadius);
            BackdropElement.CornerRadius = new CornerRadius(Math.Max(0, cornerRadius - 2 * borderThickness));
            RootContainer.BorderBrush = new SolidColorBrush(style.BorderColor);
            RootContainer.BorderThickness = new Thickness(borderThickness);

            // 封面缩略图圆角半径（两个布局的封面矩形）。
            double artRadius = Math.Clamp(style.ArtCornerRadius, 0, 64);
            ArtImageRect.RadiusX = artRadius;
            ArtImageRect.RadiusY = artRadius;
            SwitchArtRect.RadiusX = artRadius;
            SwitchArtRect.RadiusY = artRadius;

            // 媒体胶囊自然高于 42 DIP 的锁定键行 — MinHeight 是下限，
            // 内容会超出它。
            RootContainer.MinHeight = Math.Max(MinCapsuleHeight, style.MinHeight);
            // MinWidth 为键盘惯例模式设置胶囊下限；曲目切换模式
            // 改由 MaxWidth 封顶，因此下限绝不能与之冲突。
            RootContainer.MinWidth = _mode == MediaFlyoutMode.TrackSwitch ? 0 : Math.Max(0, style.MinWidth);

            // 背景绘制器决定 RootContainer.Background（纯色回退）和
            // 亚克力调色 — 三种背景模式的唯一入口。
            RootContainer.Background = null;
            ApplyMediaBackdrop();
        }

        /// <summary>
        /// 将配置的背景材质应用到胶囊。
        /// Acrylic：带用户强调色调色的 SystemBackdropElement（不支持亚克力时用纯色
        /// 强调色回退）。BlurredArtwork：曲目封面以极小尺寸解码后填满一个圆角
        /// Rectangle（放大产生自然模糊；解码出封面之前用纯色强调色回退）。
        /// AcrylicArtworkAccent：以封面平均色调色的亚克力（无封面时用强调色回退）。
        /// </summary>
        private void ApplyMediaBackdrop()
        {
            var style = Style;
            double backdropRadius = Math.Max(0, style.CornerRadius - 2 * style.BorderThickness);
            ArtBackdropRect.RadiusX = backdropRadius;
            ArtBackdropRect.RadiusY = backdropRadius;
            ArtTintRect.RadiusX = backdropRadius;
            ArtTintRect.RadiusY = backdropRadius;

            var backdrop = _useAcrylicBackdrop && BackdropElement.SystemBackdrop is AlwaysActiveAcrylicBackdrop b
                ? b : null;

            switch (style.BackgroundMode)
            {
                case FlyoutBackgroundMode.BlurredArtwork:
                {
                    BackdropElement.Visibility = Visibility.Collapsed;
                    ArtBackdropRect.Visibility = Visibility.Visible;
                    if (_backdropArtSource is not null)
                    {
                        ArtBackdropRect.Fill = new ImageBrush
                        {
                            ImageSource = _backdropArtSource,
                            Stretch = MapArtStretch(style.ArtFillMode)
                        };
                    }
                    else
                    {
                        // 没有（尚未有）封面 — 纯色强调色回退，胶囊绝不空着。
                        ArtBackdropRect.Fill = new SolidColorBrush(style.AccentColor);
                    }

                    // 封面上的自定义色调叠加（alpha 为 0 = 关闭）。画在
                    // 封面之上、内容之下 — 用户通过取色器的 alpha 通道同时选择
                    // 颜色和强度。
                    Windows.UI.Color artTint = style.ArtTintColor;
                    if (artTint.A > 0)
                    {
                        ArtTintRect.Visibility = Visibility.Visible;
                        ArtTintRect.Fill = new SolidColorBrush(artTint);
                    }
                    else
                    {
                        ArtTintRect.Visibility = Visibility.Collapsed;
                        ArtTintRect.Fill = null;
                    }

                    RootContainer.Background = null;
                    break;
                }

                case FlyoutBackgroundMode.AcrylicArtworkAccent:
                {
                    ArtBackdropRect.Visibility = Visibility.Collapsed;
                    ArtTintRect.Visibility = Visibility.Collapsed;
                    ArtTintRect.Fill = null;
                    BackdropElement.Visibility = Visibility.Visible;
                    Windows.UI.Color tint;
                    if (_artAverageColor is { } average)
                    {
                        // 封面平均 RGB 加上配置的色调不透明度（百分比）：
                        // 滑块实时编辑 alpha，封面决定色相。
                        byte alpha = (byte)Math.Clamp(
                            Math.Round(style.ArtAccentOpacity * 255d / 100d), 0, 255);
                        tint = Windows.UI.Color.FromArgb(alpha, average.R, average.G, average.B);
                    }
                    else
                    {
                        // 没有（尚未有）封面 — 用户强调色（含其自身的 alpha）作为回退。
                        tint = style.AccentColor;
                    }

                    if (backdrop is not null)
                    {
                        RootContainer.Background = null;
                        backdrop.AccentTint = tint;
                    }
                    else
                    {
                        RootContainer.Background = new SolidColorBrush(tint);
                    }

                    break;
                }

                default: // FlyoutBackgroundMode.Acrylic
                {
                    ArtBackdropRect.Visibility = Visibility.Collapsed;
                    ArtTintRect.Visibility = Visibility.Collapsed;
                    ArtTintRect.Fill = null;
                    BackdropElement.Visibility = Visibility.Visible;
                    if (backdrop is not null)
                    {
                        RootContainer.Background = null;
                        backdrop.AccentTint = style.AccentColor;
                    }
                    else
                    {
                        RootContainer.Background = new SolidColorBrush(style.AccentColor);
                    }

                    break;
                }
            }
        }

        /// <summary>将配置的封面填充模式映射到 ImageBrush.Stretch（WinUI 没有平铺模式）。</summary>
        private static Stretch MapArtStretch(FlyoutArtFillMode mode) => mode switch
        {
            FlyoutArtFillMode.Stretch => Stretch.Fill,
            _ => Stretch.UniformToFill
        };

        /// <summary>
        /// 模糊量对应的背景位图解码尺寸。模糊观感来自
        /// 放大小位图，因此更小的解码是更强的模糊：0% 以
        /// 64px 解码（轻微），100% 以 8px（重度的一片色）；50% = 32px（旧版 Medium）。
        /// </summary>
        private static int GetArtBackdropDecodeSize(double blurAmount)
        {
            double amount = Math.Clamp(blurAmount, 0, 100) / 100d;
            return Math.Max(8, (int)Math.Round(64d * (1d - amount)));
        }

        /// <summary>应用内容选项设置（进度条 / 顺序控件 / 播放-暂停可见性）。</summary>
        private void ApplyContentOptions()
        {
            if (_mode == MediaFlyoutMode.TrackSwitch)
            {
                // 切换通告使用专用的两行布局：图标 +
                // "媒体切换:" 在第 0 行，方形封面 + 歌曲标题在第 1 行。
                LayoutRoot.Visibility = Visibility.Collapsed;
                SwitchLayoutRoot.Visibility = Visibility.Visible;
                return;
            }

            LayoutRoot.Visibility = Visibility.Visible;
            SwitchLayoutRoot.Visibility = Visibility.Collapsed;

            var settings = App.Current.SettingsContext;
            SeekbarRow.Visibility = settings.MediaShowProgressBar ? Visibility.Visible : Visibility.Collapsed;
            var orderVisibility = settings.MediaShowOrderControls ? Visibility.Visible : Visibility.Collapsed;
            ControlBack.Visibility = orderVisibility;
            ControlForward.Visibility = orderVisibility;
            ControlPlayPause.Visibility = settings.MediaShowPlayPause ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>
        /// 重新读取媒体快照并把文本/图标/进度字段应用到 UI。
        /// 在胶囊被测量 + 显示之前 await，使宽度由最终标题文本计算
        /// （所需宽度必须在显示前已知）。
        /// </summary>
        private async Task<bool> ApplyMediaSnapshotAsync()
        {
            var info = await _media.GetMediaInfoAsync();
            if (info is null)
            {
                return false;
            }

            _lastInfo = info;

            if (_mode == MediaFlyoutMode.TrackSwitch)
            {
                // 切换通告布局：第 0 行 = 本地化前缀，第 1 行 =
                // 新曲目的标题（由胶囊的固定宽度截断）。
                SwitchPrefixTextBlock.Text = LocalizationService.T("MediaSwitchPrefix");
                SwitchSongTitleTextBlock.Text = string.IsNullOrEmpty(info.Title)
                    ? LocalizationService.T("MediaUnknownTitle")
                    : info.Title;
            }
            else
            {
                SongTitleTextBlock.Text = string.IsNullOrEmpty(info.Title)
                    ? LocalizationService.T("MediaUnknownTitle")
                    : info.Title;
                SongArtistTextBlock.Text = string.IsNullOrEmpty(info.Artist)
                    ? LocalizationService.T("MediaUnknownArtist")
                    : info.Artist;
            }

            PlayPauseIcon.Glyph = info.IsPlaying ? "\uE769" : "\uE768";
            ControlPlayPause.IsEnabled = info.CanPlay || info.CanPause;
            ControlBack.IsEnabled = info.CanSkipPrevious;
            ControlForward.IsEnabled = info.CanSkipNext;

            // 进度条边界 + 总时长（长度未知的流 → 禁用滑块）。
            SeekbarSlider.Maximum = info.DurationSeconds > 0 ? info.DurationSeconds : 100;
            SeekbarSlider.IsEnabled = info.DurationSeconds > 0;
            SeekbarMaxDuration.Text = FormatTime(info.DurationSeconds);

            if (!_userSeeking)
            {
                SeekbarSlider.Value = Math.Clamp(info.PositionSeconds, 0, SeekbarSlider.Maximum);
                SeekbarCurrentDuration.Text = FormatTime(info.PositionSeconds);
            }

            return true;
        }

        /// <summary>后台刷新（计时器 / 会话事件）：先文本，曲目变化时再解码封面。</summary>
        private void RefreshMediaInfo()
        {
            _ = RefreshMediaInfoAsync();
        }

        private async Task RefreshMediaInfoAsync()
        {
            if (!await ApplyMediaSnapshotAsync())
            {
                return;
            }

            MaybeDecodeArt();

            // 胶囊可见时的切曲可能改变所需宽度 —
            // 立即重新测量：SetCapsuleWidth 对变宽/变窄做动画（NowPlaying）或
            // 直接调整大小（TrackSwitch）；窗口本身保持固定的胶囊大小。
            // visual 拥有元素位置（见 _layoutOffsetX）：当
            // 胶囊正在显示时，宽度变化也会移动布局 X — 用非线性元素移动重新定位，
            // 使摆放跟随动画。
            if (_appWindow.IsVisible)
            {
                UpdateWindowSize(animateReposition: true);
            }
        }

        /// <summary>
        /// 仅当曲目变化时才解码封面（时间轴刷新很频繁；
        /// 重复解码会闪烁并造成抖动）。key = 标题+艺术家足够可靠。
        /// 发后不管：解码从不改变胶囊布局。
        /// </summary>
        private void MaybeDecodeArt()
        {
            var info = _lastInfo;
            if (info is null)
            {
                return;
            }

            string artKey = $"{info.Title}|{info.Artist}";
            if (artKey != _lastArtKey)
            {
                _lastArtKey = artKey;
                _ = DecodeArtAsync(info.Thumbnail);
            }
        }

        /// <summary>
        /// 从同一条流以三种方式解码封面：自然尺寸的内容区缩略图、
        /// 手动盒式降采样的小尺寸副本（用于模糊的胶囊背景 — 放大产生自然模糊 —
        /// 此 SDK 投影没有 BitmapTransform.ScaledSize；解码尺寸就是模糊级别：越小越模糊），
        /// 以及由该降采样计算的封面平均色（AcrylicArtworkAccent
        /// 色调；以不透明存储 — 色调 alpha 在使用时由 ArtAccentOpacity 合成）。
        /// </summary>
        private async Task DecodeArtAsync(Windows.Storage.Streams.IRandomAccessStreamReference? thumbnail)
        {
            _lastThumbnail = thumbnail;

            try
            {
                if (thumbnail is null)
                {
                    _backdropArtSource = null;
                    _artAverageColor = null;
                    ShowArtPlaceholder();
                    ApplyMediaBackdrop();
                    return;
                }

                using var stream = await thumbnail.OpenReadAsync();
                var decoder = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream);

                // 内容缩略图（自然尺寸）。
                var thumbBitmap = await decoder.GetSoftwareBitmapAsync(
                    Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8,
                    Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied);
                var thumbSource = new Microsoft.UI.Xaml.Media.Imaging.SoftwareBitmapSource();
                await thumbSource.SetBitmapAsync(thumbBitmap);
                ArtImageRect.Fill = new ImageBrush
                {
                    ImageSource = thumbSource,
                    Stretch = Stretch.UniformToFill
                };
                ArtPlaceholder.Visibility = Visibility.Collapsed;

                // 同一张封面喂给切换布局的方形缩略图（每个目标一个新画刷 —
                // 画刷可共享，但按目标使用画刷更简单）。
                SwitchArtRect.Fill = new ImageBrush
                {
                    ImageSource = thumbSource,
                    Stretch = Stretch.UniformToFill
                };
                SwitchArtPlaceholder.Visibility = Visibility.Collapsed;

                // 模糊背景副本 + 平均色：把封面的像素数据盒式降采样到
                // 配置的模糊级别对应的尺寸（计算平均色时跳过透明像素）。
                try
                {
                    var data = (await decoder.GetPixelDataAsync(
                        Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8,
                        Windows.Graphics.Imaging.BitmapAlphaMode.Ignore,
                        new Windows.Graphics.Imaging.BitmapTransform(),
                        Windows.Graphics.Imaging.ExifOrientationMode.RespectExifOrientation,
                        Windows.Graphics.Imaging.ColorManagementMode.DoNotColorManage)).DetachPixelData();

                    int srcW = (int)decoder.OrientedPixelWidth, srcH = (int)decoder.OrientedPixelHeight;
                    int size = GetArtBackdropDecodeSize(Style.ArtBlurAmount);
                    var dst = new byte[size * size * 4];
                    long r = 0, g = 0, b = 0, count = 0;

                    for (int dy = 0; dy < size; dy++)
                    {
                        int y0 = dy * srcH / size;
                        int y1 = Math.Max(y0 + 1, (dy + 1) * srcH / size);
                        for (int dx = 0; dx < size; dx++)
                        {
                            int x0 = dx * srcW / size;
                            int x1 = Math.Max(x0 + 1, (dx + 1) * srcW / size);
                            long sr = 0, sg = 0, sb = 0, sa = 0, n = 0;
                            for (int y = y0; y < y1; y++)
                            {
                                for (int x = x0; x < x1; x++)
                                {
                                    int i = (y * srcW + x) * 4;
                                    sb += data[i];
                                    sg += data[i + 1];
                                    sr += data[i + 2];
                                    sa += data[i + 3];
                                    n++;
                                }
                            }

                            if (n == 0)
                            {
                                continue;
                            }

                            int o = (dy * size + dx) * 4;
                            dst[o] = (byte)(sb / n);
                            dst[o + 1] = (byte)(sg / n);
                            dst[o + 2] = (byte)(sr / n);
                            dst[o + 3] = 255;

                            if (sa / n >= 32)
                            {
                                b += dst[o];
                                g += dst[o + 1];
                                r += dst[o + 2];
                                count++;
                            }
                        }
                    }

                    _artAverageColor = count > 0
                        ? Windows.UI.Color.FromArgb(255,
                            (byte)(r / count),
                            (byte)(g / count),
                            (byte)(b / count))
                        : null;

                    var smallBitmap = Windows.Graphics.Imaging.SoftwareBitmap.CreateCopyFromBuffer(
                        System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.AsBuffer(dst),
                        Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8,
                        size,
                        size,
                        Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied);
                    var backdropSource = new Microsoft.UI.Xaml.Media.Imaging.SoftwareBitmapSource();
                    await backdropSource.SetBitmapAsync(smallBitmap);
                    _backdropArtSource = backdropSource;
                    // 记录（成功）解码使用的模糊量 — 之后 ArtBlurAmount
                    // 变化与此比较，决定是否需要重解码。
                    _decodedBlurAmount = Style.ArtBlurAmount;
                }
                catch (Exception)
                {
                    _backdropArtSource = null;
                    _artAverageColor = null;
                }

                // 新的背景源/色调只在封面模式激活时才显示。
                ApplyMediaBackdrop();
            }
            catch (Exception)
            {
                _backdropArtSource = null;
                _artAverageColor = null;
                ShowArtPlaceholder();
                ApplyMediaBackdrop();
            }
        }

        private void ShowArtPlaceholder()
        {
            ArtImageRect.Fill = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            ArtPlaceholder.Visibility = Visibility.Visible;
            SwitchArtRect.Fill = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            SwitchArtPlaceholder.Visibility = Visibility.Visible;
        }

        private void SeekbarSlider_ValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
        {
            // 拖动时，让当前时间标签跟随滑块。
            if (_userSeeking)
            {
                SeekbarCurrentDuration.Text = FormatTime(e.NewValue);
            }
        }

        private async Task CommitSeekAsync()
        {
            if (!_userSeeking)
            {
                return;
            }
            _userSeeking = false;

            double position = SeekbarSlider.Value;
            // 忽略到最末尾的退化 seek（轨道边缘上的点击穿透）。
            if (_lastInfo is { } info && info.DurationSeconds > 0 && position > 0 && position < info.DurationSeconds)
            {
                await _media.SeekToAsync(position);
            }
        }

        private void PositionTimer_Tick(DispatcherQueueTimer sender, object args)
        {
            // 位置计时器只推进滑块；底层快照由会话事件
            // （播放信息 / 时间轴变化）刷新。
            if (_userSeeking || _lastInfo is not { } info || !info.IsPlaying || SeekbarRow.Visibility != Visibility.Visible)
            {
                return;
            }

            // 估算的"现在"位置：上次报告的位置按墙上时钟推进。
            double position = _media.GetEstimatedPositionSeconds(info.DurationSeconds);
            position = Math.Clamp(position, 0, SeekbarSlider.Maximum);
            SeekbarSlider.Value = position;
            SeekbarCurrentDuration.Text = FormatTime(position);
        }

        private void HoverPoll_Tick(DispatcherQueueTimer sender, object args)
        {
            if (IsCursorOverWindow())
            {
                _hoverIdleStart = null;
                return;
            }

            _hoverIdleStart ??= DateTime.UtcNow;
            var dwellMs = Math.Max(1, Style.DwellMs);
            if ((DateTime.UtcNow - _hoverIdleStart.Value).TotalMilliseconds >= dwellMs)
            {
                ForceHide();
            }
        }

        /// <summary>当光标位于胶囊元素最后已知矩形内时为 true
        /// （切换窗口横跨整个工作区 — 窗口矩形远大于可见胶囊，
        /// 因此悬停测试必须用元素矩形）。</summary>
        private bool IsCursorOverWindow()
        {
            if (!NativeHelper.GetCursorPos(out var cursor))
            {
                return false;
            }

            return cursor.X >= _capsuleRect.X && cursor.X < _capsuleRect.X + _capsuleRect.Width
                && cursor.Y >= _capsuleRect.Y && cursor.Y < _capsuleRect.Y + _capsuleRect.Height;
        }

        private static string FormatTime(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds <= 0)
            {
                return "-:--";
            }
            var t = TimeSpan.FromSeconds(seconds);
            return $"{(int)t.TotalMinutes}:{t.Seconds:00}";
        }

        /// <summary>
        /// 等到确实渲染出包含胶囊的一帧之后才开始显示动画
        /// （与锁定键胶囊相同的冷启动理由：island 的第一次呈现
        /// 滞后于窗口显示）。
        /// </summary>
        private void StartShowAnimationsAfterFirstFrame()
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

                int generation = _openGeneration;
                var batch = _compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
                batch.Completed += (_, _) => DispatcherQueue.TryEnqueue(() =>
                {
                    // 入场动画已完整播放（或被取代）。
                    _entranceInFlight = false;
                    _travelAllowanceDip = null;
                    if (generation != _openGeneration)
                    {
                        return;
                    }

                    // 停留：光标悬停在 flyout 上时它从不隐藏；否则
                    // 配置的停留时间到期并执行飞出（HoverPoll_Tick）。
                    _positionTimer.Start();
                    _hoverIdleStart = DateTime.UtcNow;
                    _hoverPollTimer.Start();
                });

                AnimateShow();
                _entranceInFlight = true;

                batch.End();
            }

            void OnRendering(object? sender, object? e)
            {
                frames++;
                if (frames >= 3)
                {
                    Start();
                }
            }

            CompositionTarget.Rendering += OnRendering;
            fallback.Tick += (s, e) => Start();
            fallback.Start();
        }

        /// <summary>
        /// 曲目切换模式的尺寸计算。胶囊的绝对最小高度是
        /// 两行文本的高度（前缀行 + 封面行）— 而不是封面高度：在最小值处
        /// 方形封面只有一行文本高，更大的 MinHeight 会让封面变大
        /// （始终保持 1:1，此处以 DIP 固定）。宽度 = min(显示完整标题
        /// 所需的宽度, MaxWidth)：先计算封面一侧（由高度得出），
        /// 再测量标题的自然宽度，两者之和即所需宽度 —
        /// 全部在胶囊显示之前完成。超过 MaxWidth 上限的标题
        /// 以省略号截断，而不是把胶囊撑宽。
        /// </summary>
        private (double Width, double Height) MeasureSwitchCapsule()
        {
            var style = Style;
            var pad = SwitchLayoutRoot.Padding;

            SwitchHeaderPanel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double headerW = SwitchHeaderPanel.DesiredSize.Width;
            double headerH = SwitchHeaderPanel.DesiredSize.Height;   // 一行文本

            double borderThickness = RootContainer.BorderThickness.Left;
            double chromeW = 2 * borderThickness + pad.Left + pad.Right;
            double chromeH = 2 * borderThickness + pad.Top + pad.Bottom;

            // 高度下限：前缀行 + 间距 + 封面行 = 两行文本。
            double naturalMin = chromeH + headerH + SwitchLayoutRoot.RowSpacing + headerH;
            double height = Math.Max(naturalMin, style.MinHeight);

            // 1) 先算封面一侧：填满前缀行下方的空间，始终方形
            //    （1:1）— 其宽度等于刚算出的高度。
            double cover = height - chromeH - headerH - SwitchLayoutRoot.RowSpacing;
            cover = Math.Clamp(cover, 12, 400);

            // 2) 文本一侧：标题的自然（无约束）宽度。
            SwitchSongTitleTextBlock.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double titleW = SwitchSongTitleTextBlock.DesiredSize.Width;

            // 3) 所需宽度 = 封面 + 列间距 + 标题，再加上边框；受 MaxWidth 上限 —
            //    更长的标题截断，胶囊绝不超过上限。
            // 退化保护：胶囊至少要装下方形封面。
            double needed = Math.Max(headerW, cover + SwitchRow1.ColumnSpacing + titleW) + chromeW;
            double width = Math.Min(needed, Math.Max(0, style.MaxWidth));
            // 退化保护：胶囊至少要装下方形封面。
            width = Math.Max(width, chromeW + SwitchRow1.ColumnSpacing + cover);

            SwitchArtGrid.Width = cover;
            SwitchArtGrid.Height = cover;
            SwitchRow1.Width = width - chromeW;

            return (width, height);
        }

        /// <summary>
        /// 应用胶囊的目标宽度。flyout 可见时（切曲 / 实时刷新）变化以非线性方式动画
        /// （cubic ease-out）— 边框、SystemBackdropElement 材质和封面背景
        /// 都随承载容器一起变大/变小；窗口本身保持固定宽度，因此
        /// 增长方向跟随胶囊在其内的对齐（居中：两边，左：向右，右：向左）。
        /// 打开路径上（窗口隐藏）宽度直接应用 — 不为不可见元素做动画。
        /// </summary>
        private void SetCapsuleWidth(double width)
        {
            // 胶囊显示时（两种模式）都做动画：曲目切换的标题可能在可见期间变化，
            // 归属的 visual X 必须并行跟随宽度驱动的布局位移（AnimateCapsuleReposition）—
            // 除了新的打开生命周期期间，此时宽度直接烘焙进
            // 进入几何（_openingLifecycle）。
            bool animate = _appWindow.IsVisible && !_openingLifecycle;

            if (_widthStoryboard is { } previous)
            {
                // 在停止之前，把当前持有的（动画中的）值烘焙为基值 —
                // 否则 Stop 会把 Width 回退到基值，胶囊会有一帧可见地跳回旧宽度。
                double held = RootContainer.Width;
                previous.Stop();
                if (!double.IsNaN(held))
                {
                    RootContainer.Width = held;
                }

                _widthStoryboard = null;
            }

            double current = RootContainer.Width;
            if (double.IsNaN(current))
            {
                current = 0;
            }

            if (!animate || Math.Abs(current - width) <= 0.5)
            {
                RootContainer.Width = width;
                _capsuleWidthAnimating = false;
                return;
            }

            _capsuleWidthAnimating = true;

            // Width 是布局属性 — WinUI 把它归类为"依赖"动画，
            // 只有 EnableDependentAnimation = true 才会运行。
            var storyboard = new Storyboard();
            var anim = new DoubleAnimation
            {
                From = current,
                To = width,
                Duration = new Duration(TimeSpan.FromMilliseconds(WidthAnimationMs)),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                EnableDependentAnimation = true
            };
            Storyboard.SetTarget(anim, RootContainer);
            Storyboard.SetTargetProperty(anim, "Width");
            storyboard.Children.Add(anim);
            _widthStoryboard = storyboard;
            storyboard.Begin();
        }

        /// <summary>
        /// 设置 flyout 尺寸和位置。两个严格分离的定位阶段：
        /// （1）打开时 — 新生命周期直接计算最终坐标并直接采用，
        /// 没有任何移动动画（只有入场动画；animateReposition 默认 false）；
        /// （2）显示中 — 已显示元素的目标变化时（样式编辑、躲让触发/取消），
        /// 变化以非线性元素移动应用（AnimateCapsuleReposition）。
        /// 曲目切换窗口始终横跨整个工作区：水平摆放是元素内部的
        /// （island 内的 Margin.Left），因此显示中的移动对元素做动画而不是跳变窗口。
        /// </summary>
        private void UpdateWindowSize(bool animateReposition = false)
        {
            var style = Style;
            RectInt32 oldCapsuleRect = _capsuleRect;   // 显示阶段移动的起点
            double oldLayoutX = _layoutOffsetX;        // 显示阶段移动的起点（X）
            double oldLayoutY = _layoutOffsetY;        // 显示阶段移动的起点（Y）
            double desiredWidth, capsuleHeight, windowWidth, windowHeight;

            var (_, workArea) = NativeHelper.GetMonitorRectsFromPoint(out _, out _);

            // 躲让对手（仅曲目切换）：正在播放实例 — 即使它隐藏，
            // 其最大宽度和胶囊高度也为本承载容器定尺寸。
            var opponent = _mode == MediaFlyoutMode.TrackSwitch ? _nowPlayingInstance : null;

            // 权威 DPI 来源：窗口自身的 DPI（GetDpiForWindow）在系统/显示器缩放
            // 变化时立即更新，而 XamlRoot.RasterizationScale 可能滞后一个布局周期 —
            // 使用过期值曾导致变化后的第一次触发裁剪胶囊（放大）或计算出
            // 过大的飞行距离（缩小）；只有第二次触发时（island 已跟上）才看起来正常。
            // 当 island 的缩放最终落地时 XamlRoot.Changed 处理程序会重新运行本方法，
            // 因此任何残余差异在一两帧内自我纠正。
            double dpi = NativeHelper.GetDpiForWindow(_hwnd);
            double scale = dpi > 0 ? dpi / 96.0 : XamlRoot.RasterizationScale;

            if (_mode == MediaFlyoutMode.TrackSwitch)
            {
                (desiredWidth, capsuleHeight) = MeasureSwitchCapsule();

                // 静态的超尺寸承载容器 — 躲让是窗口内的纯元素移动，
                // 躲让期间窗口本身从不移动或调整大小。
                // 承载尺寸不再一律取最极端组合，而是按配置实际可用的躲避
                // 方向集合分支（与下方躲让解析的门控规则一致）：
                //  - 居中显示：水平躲让不可能（自动规则只对同角对手水平躲离，
                //    UI 也不为居中提供强制左右）→ 宽度只需自身最大宽度；
                //    上避让是唯一方向 → 高度 = 自身胶囊高度 + 对手胶囊高度 + 躲让距离。
                //  - 左/右下角 + 强制向上：同居中（宽度自身、高度加对手）。
                //  - 左/右下角 + 水平躲避（自动或强制左右）：宽度 = 自身最大宽度
                //    + 对手最大宽度 + 躲让距离（从同角对手水平躲离需要对手宽度
                //    + 距离的空间）；高度按用户意图只保留自身胶囊高度（"左右避让
                //    时高度不需要加媒体播放指示器的"）。注意：这使强制水平躲离
                //    找不到空间时的向上回退在窗口内没有预留的对手高度空间
                //    （dodgeUpDip 被 Math.Clamp 钳为 0，即不回退）— 极窄工作区下
                //    居中对手与本胶囊重叠时将不再向上躲让，属用户明确的取舍。
                // 最大宽度取偶数 DIP 值（UI 中两者都按偶数取整）使居中承载容器的
                // 计算保持精确。
                double ownMax = Math.Max(0, style.MaxWidth);
                double oppMax = opponent is null
                    ? FallbackOpponentMaxWidth
                    : Math.Max(0, opponent.Style.MaxWidth);
                double avoidDistance = Math.Max(0, style.AvoidDistance);
                double oppHeight = opponent?._lastCapsuleHeight ?? FallbackOpponentCapsuleHeight;

                bool centerPosition = style.HorizontalPosition == FlyoutHorizontalPosition.BottomCenter;
                // 该配置是否可能水平躲避：居中永远不可能；角位在强制向上时也不可能。
                bool horizontalDodge = !centerPosition && Style.AvoidDirection != FlyoutAvoidDirection.Up;

                windowWidth = Math.Max(desiredWidth,
                    horizontalDodge ? ownMax + oppMax + avoidDistance : ownMax);
                // "延伸到边缘"按比例叠加到承载容器上（等比叠加）：
                // 静息胶囊下方的条带叠在躲让空间之上。
                // 高度侧：只有上避让在方向集合内（居中/强制向上）才预留
                // 对手胶囊高度 + 躲让距离的顶部空间；水平躲避配置只保留自身高度。
                windowHeight = capsuleHeight
                    + (horizontalDodge ? 0 : Math.Max(0, oppHeight) + avoidDistance)
                    + (style.ExtendToEdge ? Math.Max(0, style.VerticalOffset) : 0);
            }
            else
            {
                // 测量内层内容网格：之前打开留下的 RootContainer.Width
                // 会泄漏进它自己的 DesiredSize，而 LayoutRoot 无论何时都报告自然的
                // 内容尺寸。
                LayoutRoot.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

                double borderThickness = RootContainer.BorderThickness.Left;
                double chrome = 2 * borderThickness;
                double naturalWidth = LayoutRoot.DesiredSize.Width + chrome;

                // 媒体播放胶囊同时有宽度下限（MinWidth）和上限
                // （MaxWidth）：显示宽度是夹在 [MinWidth, MaxWidth] 中的自然内容宽度。
                double lower = Math.Max(0, style.MinWidth);
                double upper = Math.Max(lower, Math.Max(0, style.MaxWidth));
                double clamped = Math.Clamp(naturalWidth, lower, upper);

                // 窗口（而非胶囊元素）始终按胶囊上限定尺寸：可见时的切曲
                // 可能需要额外空间，胶囊在其中变大而无需调整窗口大小。
                // visual 偏移（见 _layoutOffsetX）决定元素在窗口内的位置，
                // 从而决定哪些边缘增长：居中 → 两边一起，左 → 只向右，
                // 右 → 只向左。边框和 SystemBackdropElement 填充随承载容器自动增长。
                RootContainer.HorizontalAlignment = HorizontalAlignment.Left;

                // 当上限钳到自然宽度以下时，固定文本列宽度，使标题/艺术家
                // 以省略号截断而不是溢出视口（按钮/文本绝不超出胶囊）。
                double artCol = ArtGrid.Width + ArtGrid.Margin.Left + ArtGrid.Margin.Right;
                double textAvail = clamped - chrome - artCol
                    - SongTextPanel.Margin.Left - SongTextPanel.Margin.Right
                    - ControlsStackPanel.DesiredSize.Width;
                SongTextPanel.Width = clamped < naturalWidth - 0.5 ? Math.Max(0, textAvail) : double.NaN;

                desiredWidth = clamped;
                windowWidth = upper;
                capsuleHeight = Math.Max(LayoutRoot.DesiredSize.Height + chrome, Math.Max(MinCapsuleHeight, style.MinHeight));
                // 普通模式：媒体窗口高度 == 胶囊高度。Extend
                // 模式：与 [W] 承载容器相同的锁定键胶囊规则 — 下方的条带
                // 叠到窗口上（高度 = 胶囊高度 + 偏移），
                // 胶囊保持顶部对齐（姿态 Y = 0），使其底部在任务栏顶边之上
                // 保持 `offset` 间隙。
                windowHeight = capsuleHeight
                    + (style.ExtendToEdge ? Math.Max(0, style.VerticalOffset) : 0);
            }

            RootContainer.Height = capsuleHeight;
            _lastCapsuleHeight = capsuleHeight;
            SetCapsuleWidth(desiredWidth);

            // 向上取整让每条边都落在整数物理像素上 — 截断可能把圆角放到半像素
            // 边界上，这会明显破坏抗锯齿。
            // scaledWidth/scaledWindowHeight 是窗口的尺寸（切换胶囊为 [W] 尺寸的
            // 躲让承载容器，媒体胶囊为胶囊上限尺寸）。
            int scaledWidth = (int)Math.Ceiling(windowWidth * scale);
            int scaledWindowHeight = (int)Math.Ceiling(windowHeight * scale);
            int scaledHeight = (int)Math.Ceiling(capsuleHeight * scale);
            // 胶囊的缩放宽度 — 躲让几何和显示阶段移动增量都以
            // 元素矩形（而非窗口矩形）表达。
            int scaledCapsule = (int)Math.Ceiling(desiredWidth * scale);
            int scaledOffset = (int)Math.Ceiling(style.VerticalOffset * scale);

            int taskbarTop = workArea.Y + workArea.Height;
            // 自然的垂直位置（任何躲让之前）。"延伸到边缘"在两种模式下
            // 都把窗口底部锚在任务栏顶边；普通模式将胶囊静息底部对齐在边缘上方
            // `offset` 处。对于媒体窗口（高度 == 胶囊高度）这与旧公式逐字节相同；
            // 对于 [W] 承载容器，躲让空间从不变的静息胶囊位置向上生长。
            int y = style.ExtendToEdge
                ? taskbarTop - scaledWindowHeight
                : Math.Max(workArea.Y, taskbarTop - scaledWindowHeight - scaledOffset);

            int windowX;
            int capsuleX = 0;
            double restXDip = 0;   // 切换模式：元素在窗口内的静息 X（DIP）
            if (_mode == MediaFlyoutMode.TrackSwitch)
            {
                // 显示边距现在位于窗口边缘（到屏幕边缘的距离 —
                // 与媒体窗口和垂直偏移相同的规则）；元素静息时钉在窗口的
                // 对应边缘，居中模式下在窗口内居中。
                windowX = style.HorizontalPosition switch
                {
                    FlyoutHorizontalPosition.BottomLeft =>
                        workArea.X + (int)Math.Ceiling(style.LeftMargin * scale),
                    FlyoutHorizontalPosition.BottomRight =>
                        workArea.X + workArea.Width - scaledWidth - (int)Math.Ceiling(style.RightMargin * scale),
                    _ => workArea.X + ((workArea.Width - scaledWidth) / 2)
                        + (int)Math.Round(style.CenterOffsetX * scale)
                };

                // 窗口的横向位置不再被 Math.Clamp 钳回工作区。载体按躲让配置的
                // 最坏宽度开（ownMax + oppMax + avoidDistance），高缩放下可能宽于
                // 工作区 — 原钳制此时把窗口（连同钉在其对齐边缘上的胶囊）压向
                // 屏幕边缘，可见边距被吃掉，且缺口随缩放增大（载体宽度 ∝ 缩放，
                // 工作区宽度是固定的物理像素）。这正是"触发过一次媒体播放指示器
                // 后（opponent 实例常驻、oppMax 从回退值 460 换成真实 MaxWidth、
                // 载体变宽）左边距随缩放变小"的根源。窗口是透明载体（输入区域
                // 是胶囊矩形），伸出工作区没有任何可见/交互副作用 — 静息边距/
                // 居中完全由窗口自身的横向位置保证；窗口内的元素摆放
                // （restXDip/Offset.X）维持原语义，不作为补丁通道。
                //
                // 胶囊静息位置必须用与媒体分支完全相同的整数像素算术
                //（capsuleX = windowX + scaledWidth − scaledCapsule 等）
                // 再换算回 DIP 姿态。
                // 若改用纯 DIP 公式 （windowWidth − desiredWidth）再经 Math.Round 取整回像素，
                // 与 scaledWidth/scaledCapsule 的 Math.Ceiling 之间会积累 1–2 px 的舍入差 — 在 125%/150% 下可见边距比配置值偏小
                // （媒体分支靠像素算术天然精确，因此只有切换边距偏小）。
                capsuleX = style.HorizontalPosition switch
                {
                    FlyoutHorizontalPosition.BottomRight => windowX + (scaledWidth - scaledCapsule),
                    FlyoutHorizontalPosition.BottomCenter => windowX + ((scaledWidth - scaledCapsule) / 2),
                    _ => windowX
                };
                restXDip = (capsuleX - windowX) / scale;
                RootContainer.HorizontalAlignment = HorizontalAlignment.Left;
            }
            else
            {
                // 按显示位置模式做水平摆放：左对齐
                // （+ 左边距）、完全居中（+ 中轴偏移，正值 = 中轴之右，
                // 负值 = 左）、或右对齐（+ 右边距）。
                // 窗口按胶囊上限定尺寸；居中的是元素（而非窗口），由胶囊的中心
                // 目标推导窗口 x。与切换分支相同：不把窗口钳回工作区（高缩放下
                // 窗口按 MaxWidth 上限开出，同样可能宽于工作区 — 同类的边距被吃
                // 问题），静息边距/居中由窗口自身的横向位置保证。
                windowX = style.HorizontalPosition switch
                {
                    FlyoutHorizontalPosition.BottomLeft =>
                        workArea.X + (int)Math.Ceiling(style.LeftMargin * scale),
                    FlyoutHorizontalPosition.BottomRight =>
                        workArea.X + workArea.Width - scaledWidth - (int)Math.Ceiling(style.RightMargin * scale),
                    _ => workArea.X + ((workArea.Width - scaledCapsule) / 2)
                        - ((scaledWidth - scaledCapsule) / 2)
                        + (int)Math.Round(style.CenterOffsetX * scale)
                };

                capsuleX = style.HorizontalPosition switch
                {
                    FlyoutHorizontalPosition.BottomRight => windowX + (scaledWidth - scaledCapsule),
                    FlyoutHorizontalPosition.BottomCenter => windowX + ((scaledWidth - scaledCapsule) / 2),
                    _ => windowX
                };
            }

            // 躲让（仅曲目切换 flyout）：接触驱动（"顶着走"）— 无重叠则
            // 完全不躲让；有重叠时把切换胶囊推到刚好恢复躲让距离的位置。
            // 承载窗口是静态的：躲让是纯元素移动（下方的姿态偏移），显示阶段
            // 的变化由 AnimateCapsuleReposition 做动画 — 窗口从不跳变。
            // 方向取决于对手的显示位置，并受本指示器自身位置的门控
            // （左躲让适用于右下位置，右躲让适用于左下位置，向上躲让到处可用）：
            // 被门控排除或几何上不足的水平躲让回退到向上躲让，
            // 其顶部空间是构造性保证的。
            double dodgeXDip = 0;
            double dodgeUpDip = 0;
            double restYDip = windowHeight - capsuleHeight - (style.ExtendToEdge ? Math.Max(0, style.VerticalOffset) : 0);
            bool avoid = Style.AvoidMediaPlayEnabled && opponent is not null && opponent._appWindow.IsVisible;
            if (avoid && opponent is not null)
            {
                int restCapX = windowX + (int)Math.Round(restXDip * scale);
                int restCapY = y + (int)Math.Round(restYDip * scale);
                var opp = opponent._capsuleRect;
                bool overlap = opp.X < restCapX + scaledCapsule && opp.X + opp.Width > restCapX
                            && opp.Y < restCapY + scaledHeight && opp.Y + opp.Height > restCapY;
                if (overlap)
                {
                    int avoidPx = (int)Math.Ceiling(Style.AvoidDistance * scale);

                    // 应用 (dx, 0) 之后能清开吗？每个实例的显示边距相互独立，
                    // 因此 [W] 空间保证只对同角对手严格成立 — 复查覆盖其余情况。
                    bool ClearsHorizontally(double dx)
                    {
                        int dodgedX = windowX + (int)Math.Round((restXDip + dx) * scale);
                        return opp.X >= dodgedX + scaledCapsule + avoidPx
                            || opp.X + opp.Width <= dodgedX - avoidPx
                            || opp.Y >= restCapY + scaledHeight + avoidPx
                            || opp.Y + opp.Height <= restCapY - avoidPx;
                    }

                    bool horizontalDodged = false;
                    var own = Style.HorizontalPosition;
                    var forced = Style.AvoidDirection;

                    // 方向解析：AUTO 遵循原始规则 — 两个 flyout 都锚定右下时左避让，
                    // 都锚定左下时右避让，否则向上（包括居中）。用户强制方向
                    // （UI 只在位置支持处提供：左下 → 右/上，右下 → 左/上，居中 → 上）覆盖
                    // 自动选择；找不到空间的强制水平躲让仍
                    // 回退到始终可用的向上躲让。
                    bool tryLeft = forced == FlyoutAvoidDirection.Left
                        || (forced == FlyoutAvoidDirection.Auto
                            && opponent.Style.HorizontalPosition == FlyoutHorizontalPosition.BottomRight
                            && own == FlyoutHorizontalPosition.BottomRight);
                    bool tryRight = !tryLeft && (forced == FlyoutAvoidDirection.Right
                        || (forced == FlyoutAvoidDirection.Auto
                            && opponent.Style.HorizontalPosition == FlyoutHorizontalPosition.BottomLeft
                            && own == FlyoutHorizontalPosition.BottomLeft));

                    bool TryDodgeHorizontally(bool leftward)
                    {
                        double targetX = leftward
                            ? (opp.X - avoidPx - scaledCapsule - windowX) / scale
                            : (opp.X + opp.Width + avoidPx - windowX) / scale;
                        double dx = leftward
                            ? Math.Clamp(targetX - restXDip, -restXDip, 0)
                            : Math.Clamp(targetX - restXDip, 0, Math.Max(0, windowWidth - desiredWidth - restXDip));
                        if (!ClearsHorizontally(dx))
                        {
                            return false;
                        }
                        dodgeXDip = dx;
                        return true;
                    }

                    if (tryLeft)
                    {
                        // 左避让: capsule right = opponent left − distance.
                        horizontalDodged = TryDodgeHorizontally(leftward: true);
                    }

                    if (!horizontalDodged && tryRight)
                    {
                        // 右避让: capsule left = opponent right + distance.
                        horizontalDodged = TryDodgeHorizontally(leftward: false);
                    }

                    if (!horizontalDodged)
                    {
                        // 向上躲让：capsule bottom = opponent top − distance。
                        // 窗口从不移动 — 元素在承载容器内向上骑乘
                        // （完全在窗口矩形内，因此输入区域全程保持可点击，
                        // 不像窗口移动那样）。元素的左右姿态不动（按
                        // 显示位置左右边缘对齐，绝不居中）。
                        double targetY = (opp.Y - avoidPx - scaledHeight - y) / scale;
                        dodgeUpDip = Math.Clamp(restYDip - targetY, 0, restYDip);
                    }
                }
            }

            // 元素在窗口内的姿态（DIP）。composition visual 拥有
            // 元素位置（手动 Offset 写入使它与布局跟踪脱钩），
            // 因此计算出的摆放存入 _layoutOffsetX/_Y；每次
            // Offset 写入都以它们为基线。曲目切换：静息摆放
            // 加上活动躲让（X 向内部移动，Y 减去向上躲让量）。
            // 媒体：上限窗口内的摆放，Y 恒为 0。
            // 记录上避让位移（0 = 无）：躲让中途的入场重启判定依据。
            _lastDodgeUpDip = dodgeUpDip;

            if (_mode == MediaFlyoutMode.TrackSwitch)
            {
                _layoutOffsetX = restXDip + dodgeXDip;
                _layoutOffsetY = restYDip - dodgeUpDip;
            }
            else
            {
                _layoutOffsetX = (capsuleX - windowX) / scale;
                _layoutOffsetY = 0;
            }

            if (style.ExtendToEdge)
            {
                // "延伸到边缘"：窗口底边贴在任务栏顶边；
                // 胶囊的静息底部骑在边缘上方 `offset` 处（[W] 承载容器
                // 按比例把躲让空间向上叠加 — 等比叠加）。
                RootContainer.VerticalAlignment = VerticalAlignment.Top;
                _windowRect = new RectInt32(windowX, y, scaledWidth, scaledWindowHeight);
            }
            else
            {
                // 顶部对齐：普通模式下媒体窗口高度等于胶囊高度，
                // 因此 Top == 旧的 Center；[W] 承载容器通过姿态 Y 把
                // 胶囊停在其底边。
                RootContainer.VerticalAlignment = VerticalAlignment.Top;
                _windowRect = new RectInt32(windowX, Math.Max(workArea.Y, y), scaledWidth, scaledWindowHeight);
            }
            _appWindow.MoveAndResize(_windowRect);

            // 跟踪胶囊元素的屏幕矩形（另一个 flyout 的躲让几何来源 +
            // 悬停测试），以姿态而非窗口矩形为准 —
            // 承载容器是超尺寸的（[W] 媒体承载容器 / 按躲让定尺寸的切换
            // 承载容器），胶囊才是占用的区域。
            _capsuleRect = new RectInt32(
                windowX + (int)Math.Round(_layoutOffsetX * scale),
                y + (int)Math.Round(_layoutOffsetY * scale),
                scaledCapsule, scaledHeight);

            // 输入区域 = 胶囊矩形（相对于窗口客户区原点，
            // 物理像素）：区域之外窗口完全不被命中测试，因此
            // 超大的窗口矩形（按上限定尺寸的媒体窗口 / [W] 尺寸的切换
            // 承载容器）在透明区域上绝不挡鼠标 — 点击穿透
            // 到下方窗口；区域之内 island 保持完整输入
            // （按钮、进度条）。每次几何变化（打开、
            // 样式编辑、躲让目标、DPI 跟上）都重新应用，因此它始终匹配
            // 胶囊的静息矩形。每当动画即将移动或缩放
            // 显示中的胶囊（重定位动画或宽度 storyboard —
            // 包括携带 animateReposition = false 的纯宽度刷新路径），区域以扫过路径
            // 并集（起点 ∪ 终点）领先于它：
            // 伸长 → 区域从第一帧起就是（更大的）终点 —
            // "伸长先扩展"；收缩 → 区域保持（较大的）起点直到
            // settle 计时器收敛它 — "缩短后缩小"。无论哪种，胶囊都绝不被区域在动画中途视觉裁剪。
            bool animatedMove = (animateReposition || _capsuleWidthAnimating) && _appWindow.IsVisible;
            bool dodgeMidEntrance = animateReposition && _appWindow.IsVisible && _lastDodgeUpDip > 0 && _entranceInFlight;
            if (dodgeMidEntrance && !Style.DodgeExtendToEdge)
            {
                // 上避让在入场中途触发 + "避让时延伸到底部"关闭：取消打开时
                // 预留的延伸行程余量及后续延伸逻辑 — 区域立即收敛为裁切状态，
                // flyout 显示与动画区域保持被裁切（窗口整体不变）。随后的扫过
                // 联合只覆盖躲让移动本身（起点 ∪ 终点，底边仍裁在静息底边）。
                _travelAllowanceDip = null;
            }
            RefreshInputRegion(animatedMove ? oldCapsuleRect : null);

            // 显示阶段（2）：已显示元素的目标变化了 — 以非线性元素移动
            // 应用变化而不是跳变。新生命周期（打开）直接落在其计算出的
            // 坐标上，没有移动动画。
            if (animateReposition && _appWindow.IsVisible)
            {
                if (dodgeMidEntrance && Style.DodgeExtendToEdge)
                {
                    // 上避让在入场动画播放中途触发 + "避让时延伸到底部"开启：
                    // 不做姿态内归位，而是按延伸到底部的一般性行为重启完整入场
                    // — 从底边飞向新的（已躲让）姿态。
                    RestartEntranceToDodgedPose();
                }
                else
                {
                    AnimateCapsuleReposition(oldLayoutX, oldLayoutY);
                }
            }
            else if (_appWindow.IsVisible
                && (Math.Abs(_layoutOffsetX - oldLayoutX) > 0.5 || Math.Abs(_layoutOffsetY - oldLayoutY) > 0.5))
            {
                // 罕见的无重定位调用的显示阶段姿态变化（DPI 跟上）：
                // 用子通道动画重新同步归属的 visual 姿态 —
                // X 和/或 Y，哪个变了就动哪个；另一个（可能正处飞入中）不动。
                var ease = _compositor.CreateCubicBezierEasingFunction(new(0.16f, 1f), new(0.3f, 1f));
                if (Math.Abs(_layoutOffsetX - oldLayoutX) > 0.5)
                {
                    var animX = _compositor.CreateScalarKeyFrameAnimation();
                    animX.InsertKeyFrame(0.0f, (float)oldLayoutX);
                    animX.InsertKeyFrame(1.0f, (float)_layoutOffsetX, ease);
                    animX.Duration = TimeSpan.FromMilliseconds(WidthAnimationMs);
                    _containerVisual.StartAnimation("Offset.X", animX);
                }
                if (Math.Abs(_layoutOffsetY - oldLayoutY) > 0.5)
                {
                    var animY = _compositor.CreateScalarKeyFrameAnimation();
                    animY.InsertKeyFrame(0.0f, (float)oldLayoutY);
                    animY.InsertKeyFrame(1.0f, (float)_layoutOffsetY, ease);
                    animY.Duration = TimeSpan.FromMilliseconds(WidthAnimationMs);
                    _containerVisual.StartAnimation("Offset.Y", animY);
                }

                // 姿态动画同样移动胶囊 — 与上方重定位路径相同的前导扫过区域
                // （起点 ∪ 终点的并集，稍后收敛）。
                RefreshInputRegion(oldCapsuleRect);
            }

            if (_mode == MediaFlyoutMode.NowPlaying)
            {
                // 本实例就是躲让对手：它的几何刚变化 —
                // 给显示中的切换 flyout 一个躲让/重新归位的机会。
                NotifySwitchFlyoutIfOpponent();
            }
        }

        /// <summary>
        /// 宿主窗口的胶囊形输入区域（见
        /// <see cref="NativeHelper.ApplyInputRegion"/>）：区域是平移到窗口相对坐标的
        /// 胶囊矩形，按配置的圆角半径圆角化 — 与可见胶囊形状相同，
        /// 因此命中测试与用户所见一致。
        /// </summary>
        /// <param name="sweepFrom">
        /// 动画移动/缩放开始时胶囊先前的屏幕矩形：应用区域变为扫过路径的并集
        /// （起点 ∪ 终点），从而领先于动画 — 伸长立即扩展到更大的目标
        /// （"伸长先扩展"），收缩则保持较大的起点直到动画落定
        /// （"缩短后缩小"，InputRegionSettle_Tick）— 胶囊绝不在转换中途被视觉裁剪。
        /// null = 现在就应用精确矩形。
        /// </param>
        private void ApplyInputRegion(double scale, RectInt32? sweepFrom = null)
        {
            RectInt32 capsule;
            bool sweeping;

            if (sweepFrom is { } fromRect)
            {
                // 跨扫过累积：同一次转换中重新测量调用的 sweepFrom 是上一次调用的
                // 终点（已经缩小）— 只对这两者求并集会丢弃最初的起点，
                // 在宽度动画仍在运行时缩小区域。累积并集保持最大的
                // 扫过范围，直到 settle tick 清空它。
                var union = UnionOf(fromRect, _capsuleRect);
                _sweepUnion = _sweepUnion is { } previous ? UnionOf(previous, union) : union;
                capsule = _sweepUnion.Value;
                sweeping = true;
            }
            else
            {
                _sweepUnion = null;
                capsule = _capsuleRect;
                sweeping = false;
            }

            // 向胶囊数学边界之外扩放：区域裁剪是硬边的（无抗锯齿），因此
            // 精确边界的区域会削掉胶囊边框弧的抗锯齿边缘 — "部分边框被切"。
            // 边距 = 边框描边宽度（最宽的可见 chrome）加 1 px
            // 抗锯齿余量，每一边都是 — 除非用户在高级设置中设置了自定义扩展
            // 边距（RegionExpandMargin >= 0 覆盖自动值；若 flyout 显示部分被切则调大它）。
            // 圆角半径保持视觉半径 — 除非高级的
            // "RegionSquareCorners" 选项用直角区域替换圆角区域
            // （NativeHelper 对半径 0 回退到 CreateRectRgn）。
            var settings = App.Current.SettingsContext;
            double expand = settings.RegionExpandMargin;
            int marginPx = expand >= 0
                ? (int)Math.Ceiling(expand * scale)
                : (int)Math.Ceiling(Style.BorderThickness * scale) + 1;
            capsule = new RectInt32(
                capsule.X - marginPx,
                capsule.Y - marginPx,
                capsule.Width + 2 * marginPx,
                capsule.Height + 2 * marginPx);

            var relative = new RectInt32(
                capsule.X - _windowRect.X,
                capsule.Y - _windowRect.Y,
                capsule.Width,
                capsule.Height);
            int radiusPx = settings.RegionSquareCorners
                ? 0
                : (int)Math.Ceiling(Style.CornerRadius * scale);
            NativeHelper.ApplyInputRegion(_hwnd, relative, radiusPx);

            if (sweeping)
            {
                // 变化即重启的一次性计时器：tick（动画时长 + 余量）在动画之后
                // 把区域收敛到精确的胶囊矩形。
                _inputRegionSettleTimer.Stop();
                _inputRegionSettleTimer.Start();
            }
            else
            {
                // 精确应用 → 没有扫过在飞行；仍然待处理的 settle tick 只会
                // 重新应用同一精确矩形 — 停掉它并丢弃任何累积的并集。
                _inputRegionSettleTimer.Stop();
            }
        }

        /// <summary>两个矩形的屏幕坐标并集范围（物理像素）。</summary>
        private static RectInt32 UnionOf(RectInt32 a, RectInt32 b)
        {
            int left = Math.Min(a.X, b.X);
            int top = Math.Min(a.Y, b.Y);
            int right = Math.Max(a.X + a.Width, b.X + b.Width);
            int bottom = Math.Max(a.Y + a.Height, b.Y + b.Height);
            return new RectInt32(left, top, right - left, bottom - top);
        }

        /// <summary>
        /// 飞行行程扫过：输入区域同样裁剪渲染（硬边、无 AA — 由圆角-14 边框削边
        /// 的问题确立）。静息位置的区域会因此把飞入/飞出行进路径裁剪在胶囊的
        /// 静息底边 — 普通模式下不可见（该边缘 ≈ 窗口边缘），但在 extend 模式
        /// （高窗口、胶囊下方的条带）中是一道悬空裁剪线。
        /// 在飞行动画开始之前应用扫过路径的并集（静息 ∪ 起始姿态），
        /// 使整个行进过程渲染；settle 计时器在动画之后收敛回精确的胶囊区域。
        /// 瞬态输入成本：行进路径短暂捕获点击（亚秒级）— 可接受。
        /// </summary>
        /// <summary>
        /// 当前生效的"延伸到底部"：启动时直接触发避让分支（打开即含躲避位移）
        /// 或入场中途触发躲避时，裁切逻辑追随避让分支下"避让时延伸到底部"
        /// 的配置选择；否则跟随 flyout 层级的主配置。淡入淡出始终读取主层级的
        /// FadeIn/FadeOut，与本生效值组合决定行程与区域。
        /// </summary>
        private bool EffectiveExtendToEdge => _lastDodgeUpDip > 0 ? Style.DodgeExtendToEdge : Style.ExtendToEdge;

        /// <summary>
        /// 区域集中派生（唯一入口）：区域 = f(生效延伸开关, 在飞动画行程余量,
        /// 本轮扫过联合)。显示中途的几何/样式/DPI/配置变化全部经此重推导 —
        /// 延伸模式下只要还有在飞动画（_travelAllowanceDip），区域就保持
        /// 延伸到该动画的最远端（实时跟随配置，绝不裁断正在飞行的胶囊）；
        /// 无在飞动画时回落到精确/扫过联合路径。
        /// </summary>
        private void RefreshInputRegion(RectInt32? sweepFrom = null)
        {
            if (_travelAllowanceDip is { } travel && EffectiveExtendToEdge && _appWindow.IsVisible)
            {
                ApplyFlyTravelRegion(travel, _travelAllowanceMs, sweepBelow: true);
                return;
            }

            double dpi = NativeHelper.GetDpiForWindow(_hwnd);
            double scale = dpi > 0 ? dpi / 96.0 : XamlRoot.RasterizationScale;
            ApplyInputRegion(scale, sweepFrom);
        }

        private void ApplyFlyTravelRegion(float travelDip, double animationMs, bool sweepBelow)
        {
            double dpi = NativeHelper.GetDpiForWindow(_hwnd);
            double scale = dpi > 0 ? dpi / 96.0 : XamlRoot.RasterizationScale;

            if (!sweepBelow)
            {
                // 不向下扫过（延伸到底部关闭，且不在"避让时延伸"重启中）：
                // 区域保持静息矩形 + 外扩 — 窗口大小不变，由裁切区域在底部
                // 正确裁切：飞行行程在静息底边以下不可见（"动画只在其区域内进行"）。
                // 行程余量同步失效（非延伸模式区域由底部裁切规则主导）。
                _travelAllowanceDip = null;
                ApplyInputRegion(scale, null);
                return;
            }

            var startRect = new RectInt32(
                _capsuleRect.X,
                _capsuleRect.Y + (int)Math.Round(travelDip * scale),
                _capsuleRect.Width,
                _capsuleRect.Height);
            _travelAllowanceDip = travelDip;
            _travelAllowanceMs = animationMs;
            _inputRegionSettleTimer.Interval = TimeSpan.FromMilliseconds(animationMs + 50);
            ApplyInputRegion(scale, startRect);
        }

        private void InputRegionSettle_Tick(DispatcherQueueTimer sender, object args)
        {
            // 最后一次扫过动画（≤ WidthAnimationMs）已结束：最新的
            // _capsuleRect 终点就是静息几何 — 精确应用。（更新的扫过
            // 会在 tick 之前重启此计时器，因此它绝不在飞行中途运行。）
            double dpi = NativeHelper.GetDpiForWindow(_hwnd);
            double scale = dpi > 0 ? dpi / 96.0 : XamlRoot.RasterizationScale;
            RefreshInputRegion();
        }

        /// <summary>
        /// 显示阶段的元素移动：composition visual 拥有元素位置
        /// （手动 Offset 写入使它与布局跟踪脱钩），因此移动把 visual 从
        /// 旧姿态起步并缓动到新姿态（cubic ease-out）—
        /// 水平和垂直同时变化时一起运行，并发的隐藏动画叠加其上
        /// （"边归位边关闭"）。姿态字段已由 UpdateWindowSize 更新。
        /// </summary>
        /// <summary>
        /// 上避让打断入场动画时的重启动画（"避让时延伸到底部"开启）：从底边
        /// 完整飞向新的（已躲让）姿态 — 与延伸到边缘选项的一般性行为一致：
        /// 行程到达底边，区域（先行应用）覆盖整条行进路径，淡入只叠加
        /// 不透明度。作废旧入场批次（其停留启动失效），新批次完成后
        /// 照常启动停留倒计时。
        /// </summary>
        private void RestartEntranceToDodgedPose()
        {
            bool fadeIn = Style.FadeInEnabled;
            // 与打开生命周期一致的淡入语义：有淡入 → 静息姿态下方 20 DIP
            // 溶解（短行程，绝不因"避让时延伸到底部"变完整滑动）；无淡入 →
            // 完整行程从底边直达躲让后的静息姿态（延伸的一般性行为）。
            float travel = fadeIn
                ? (float)(_layoutOffsetY + 20f)
                : (float)(_layoutOffsetY + _lastCapsuleHeight + Math.Max(0, Style.VerticalOffset) + _lastDodgeUpDip);

            _containerVisual.StopAnimation("Opacity");
            _containerVisual.StopAnimation("Offset.Y");
            _containerVisual.StopAnimation("Offset.X");
            _containerVisual.Opacity = fadeIn ? 0f : 1f;
            _containerVisual.Offset = new Vector3((float)_layoutOffsetX, travel, 0);

            // 区域先行：扫过路径（静息 ∪ 底边起始姿态）在动画开始前覆盖。
            ApplyFlyTravelRegion(travel, ShowDurationMs, EffectiveExtendToEdge);

            // 作废旧入场批次：其完成回调不再启动停留。
            _openGeneration++;
            _hideInFlight = false;
            _entranceInFlight = true;
            int generation = _openGeneration;

            var batch = _compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
            batch.Completed += (_, _) => DispatcherQueue.TryEnqueue(() =>
            {
                _entranceInFlight = false;
                _travelAllowanceDip = null;
                if (_openGeneration != generation)
                {
                    return;
                }

                // 与打开生命周期相同的停留启动。
                _positionTimer.Start();
                _hoverIdleStart = DateTime.UtcNow;
                _hoverPollTimer.Start();
            });

            var easeOut = _compositor.CreateCubicBezierEasingFunction(new(0.16f, 1f), new(0.3f, 1f));
            var offsetAnim = _compositor.CreateScalarKeyFrameAnimation();
            offsetAnim.InsertKeyFrame(0.0f, travel);
            offsetAnim.InsertKeyFrame(1.0f, (float)_layoutOffsetY, easeOut);
            offsetAnim.Duration = TimeSpan.FromMilliseconds(ShowDurationMs);

            if (fadeIn)
            {
                var opacityAnim = _compositor.CreateScalarKeyFrameAnimation();
                opacityAnim.InsertKeyFrame(0.0f, 0.0f);
                opacityAnim.InsertKeyFrame(1.0f, 1.0f, easeOut);
                opacityAnim.Duration = TimeSpan.FromMilliseconds(ShowDurationMs);
                _containerVisual.StartAnimation("Opacity", opacityAnim);
            }

            _containerVisual.StartAnimation("Offset.Y", offsetAnim);
            batch.End();
        }

        private void AnimateCapsuleReposition(double oldLayoutX, double oldLayoutY)
        {
            // 姿态到姿态的动画：visual 停在 (_layoutOffsetX, _layoutOffsetY)
            // （切换承载容器的 Y 非零 — 窗口顶部下方的躲让空间），
            // 因此两个子通道都在捕获的旧姿态与新姿态之间动画。
            bool xChanged = Math.Abs(oldLayoutX - _layoutOffsetX) > 0.5;
            bool yChanged = Math.Abs(oldLayoutY - _layoutOffsetY) > 0.5;
            if (!xChanged && !yChanged)
            {
                return;
            }

            _containerVisual.StopAnimation("Offset.X");
            _containerVisual.StopAnimation("Offset.Y");
            _containerVisual.Offset = new Vector3((float)oldLayoutX, (float)oldLayoutY, 0);

            var easeOut = _compositor.CreateCubicBezierEasingFunction(new(0.16f, 1f), new(0.3f, 1f));
            var duration = TimeSpan.FromMilliseconds(WidthAnimationMs);

            if (xChanged)
            {
                var animX = _compositor.CreateScalarKeyFrameAnimation();
                animX.InsertKeyFrame(0.0f, (float)oldLayoutX);
                animX.InsertKeyFrame(1.0f, (float)_layoutOffsetX, easeOut);
                animX.Duration = duration;
                _containerVisual.StartAnimation("Offset.X", animX);
            }

            if (yChanged)
            {
                var animY = _compositor.CreateScalarKeyFrameAnimation();
                animY.InsertKeyFrame(0.0f, (float)oldLayoutY);
                animY.InsertKeyFrame(1.0f, (float)_layoutOffsetY, easeOut);
                animY.Duration = duration;
                _containerVisual.StartAnimation("Offset.Y", animY);
            }
        }

        /// <summary>
        /// 由正在播放实例在其几何或可见性变化时调用：如果本（切换）flyout
        /// 正在显示，重新计算躲让并把元素非线性移动到新目标（躲让或重新归位）。
        /// </summary>
        public void NotifyOpponentChanged()
        {
            if (_mode != MediaFlyoutMode.TrackSwitch)
            {
                return;
            }

            DispatcherQueue.TryEnqueue(() =>
            {
                // 飞行中的隐藏拥有 visual：在这里把重定位烘焙进 Offset
                // 会中止隐藏的 Offset.Y 动画及其完成批次
                // （窗口将永远不会隐藏）。下次打开反正会全新计算。
                if (_appWindow.IsVisible && !_hideInFlight)
                {
                    UpdateWindowSize(animateReposition: true);
                }
            });
        }

        private void AnimateShow()
        {
            _containerVisual.StopAnimation("Opacity");
            _containerVisual.StopAnimation("Offset.Y");

            bool fadeIn = Style.FadeInEnabled;

            // 有淡入时胶囊在其静息姿态下方约 20 DIP 处溶解；无淡入时
            // 它行进完整的飞入距离并完全离开视口。（延伸模式同样如此：
            // 淡入的语义就是短行程溶解 — 延伸配置决定的是区域而非行程。）
            float offsetY = fadeIn ? (float)(_layoutOffsetY + 20f) : ComputeStartOffsetY();
            _containerVisual.Opacity = fadeIn ? 0f : 1f;
            _containerVisual.Offset = new Vector3((float)_layoutOffsetX, offsetY, 0);

            var easeOut = _compositor.CreateCubicBezierEasingFunction(new(0.16f, 1f), new(0.3f, 1f));

            var offsetAnim = _compositor.CreateScalarKeyFrameAnimation();
            offsetAnim.InsertKeyFrame(0.0f, offsetY);
            offsetAnim.InsertKeyFrame(1.0f, (float)_layoutOffsetY, easeOut);
            offsetAnim.Duration = TimeSpan.FromMilliseconds(ShowDurationMs);

            if (fadeIn)
            {
                var opacityAnim = _compositor.CreateScalarKeyFrameAnimation();
                opacityAnim.InsertKeyFrame(0.0f, 0.0f);
                opacityAnim.InsertKeyFrame(1.0f, 1.0f, easeOut);
                opacityAnim.Duration = TimeSpan.FromMilliseconds(ShowDurationMs);
                _containerVisual.StartAnimation("Opacity", opacityAnim);
            }

            _containerVisual.StartAnimation("Offset.Y", offsetAnim);
        }

        private void AnimateHide(Action onComplete)
        {
            int generation = _openGeneration;
            _hideInFlight = true;
            _entranceInFlight = false;

            _containerVisual.StopAnimation("Opacity");
            _containerVisual.StopAnimation("Offset.Y");

            var batch = _compositor.CreateScopedBatch(CompositionBatchTypes.Animation);

            var easeIn = _compositor.CreateCubicBezierEasingFunction(new(0.7f, 0f), new(0.84f, 0f));

            bool fadeOut = Style.FadeOutEnabled;

            var offsetAnim = _compositor.CreateScalarKeyFrameAnimation();
            // 行程是相对姿态的：从静息姿态向下驶出视口（无淡出）
            // 或溶解时的 20 DIP 小跳（有淡出）。（延伸模式同样如此：
            // 淡出的语义就是短行程溶解 — 延伸配置决定的是区域而非行程。）
            float travel = fadeOut ? 20f : ComputeStartOffsetY();
            // 飞出扫过：在胶囊滑出之前把区域扩展到行进路径上
            // （否则硬边区域会把胶囊裁剪在其静息底边 — extend 模式中是悬空线）。
            // 非 extend 模式不向下扫过：区域保持静息底边裁切（见 ApplyFlyTravelRegion）。
            ApplyFlyTravelRegion(travel, HideDurationMs, EffectiveExtendToEdge);
            offsetAnim.InsertKeyFrame(0.0f, (float)_layoutOffsetY);
            offsetAnim.InsertKeyFrame(1.0f, (float)(_layoutOffsetY + travel), easeIn);
            offsetAnim.Duration = TimeSpan.FromMilliseconds(HideDurationMs);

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
                // 隐藏批次不再拥有 visual — 无论它完成还是被取代，
                // 显示阶段的重定位重新变为允许。
                _hideInFlight = false;
                _travelAllowanceDip = null;
                // 注意：这里不再通知切换 flyout — 实际的窗口隐藏还被推迟
                // 一个调度回执（见下方 TryEnqueue），此刻 _appWindow.IsVisible
                // 仍为 true；切换侧的躲让重算（同为 FIFO 调度回执）会读到
                // 过期的可见性而继续保持躲让，媒体胶囊关闭后永远不回落。
                // 通知被移入推迟隐藏闭包内、_appWindow.Hide() 之后发出。

                if (_openGeneration != generation)
                {
                    return;
                }

                // 会话结束销毁视觉状态（同 ForceHide）：最后提交帧 = 空载体，
                // 下次打开不再呈现残留帧。停靠提交需要一次合成帧 —
                // 窗口隐藏推迟一个调度回执执行。
                _containerVisual.StopAnimation("Opacity");
                _containerVisual.StopAnimation("Offset.Y");
                _containerVisual.Opacity = 0;
                _containerVisual.Offset = new Vector3((float)_layoutOffsetX, ComputeStartOffsetY(), 0);

                DispatcherQueue.TryEnqueue(() =>
                {
                    // 停靠与隐藏之间可能有新的打开 — 代数已变则绝不隐藏。
                    if (_openGeneration != generation)
                    {
                        return;
                    }
                    onComplete?.Invoke();
                    // 在 _appWindow.Hide() 真正生效之后立即通知切换 flyout：
                    // 此时 IsVisible 已为 false，其躲让重算（排在同一 FIFO
                    // 调度队列的下一个回执）会判定对手已消失并回落静息位置。
                    // 此前通知在 batch.Completed 中过早发出（见上方注释），
                    // 切换侧读到过期可见性导致躲让不回落。
                    NotifySwitchFlyoutIfOpponent();
                });
            };

            _containerVisual.StartAnimation("Offset.Y", offsetAnim);
            batch.End();
        }
    }
}
