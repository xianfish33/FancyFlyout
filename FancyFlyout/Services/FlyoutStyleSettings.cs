using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Text.Json.Serialization;

namespace FancyFlyout.Services
{
    /// <summary>胶囊内容背后显示的背景材质。</summary>
    public enum FlyoutBackgroundMode
    {
        /// <summary>桌面亚克力，带用户可配置的强调色调色（默认）。</summary>
        Acrylic = 0,
        /// <summary>当前曲目的专辑封面模糊后平铺铺满胶囊。</summary>
        BlurredArtwork = 1,
        /// <summary>桌面亚克力，以当前曲目封面的平均色调色。</summary>
        AcrylicArtworkAccent = 2
    }

    /// <summary>flyout 在工作区底部的水平锚点。</summary>
    public enum FlyoutHorizontalPosition
    {
        /// <summary>工作区左边缘 + 左边距。</summary>
        BottomLeft = 0,
        /// <summary>完全居中 + 水平中轴偏移（正值 = 向右）。</summary>
        BottomCenter = 1,
        /// <summary>工作区右边缘 - 右边距。</summary>
        BottomRight = 2
    }

    /// <summary>模糊封面填充胶囊的方式（映射到 ImageBrush.Stretch）。</summary>
    public enum FlyoutArtFillMode
    {
        /// <summary>拉伸: 填满区域，但会扭曲图像纵横比。</summary>
        Stretch = 0,
        /// <summary>等比填充: 保持纵横比，覆盖整个区域，裁掉溢出部分。</summary>
        UniformFill = 1
    }

    /// <summary>曲目切换指示器的躲让方向（避让特性）。</summary>
    public enum FlyoutAvoidDirection
    {
        /// <summary>自动：几何条件允许时水平躲让，否则向上躲让。</summary>
        Auto = 0,
        /// <summary>从媒体胶囊向左逃逸（右下显示位置对应的躲让方向）。</summary>
        Left = 1,
        /// <summary>从媒体胶囊向右逃逸（左下显示位置对应的躲让方向）。</summary>
        Right = 2,
        /// <summary>向上升至媒体胶囊上方（每个显示位置都可用；该元素
        /// 仅垂直移动 — 它在承载容器内的左右姿态保持不变）。</summary>
        Up = 3
    }

    /// <summary>
    /// 单个 flyout（胶囊）的外观 + 动画样式。键盘胶囊和
    /// 媒体 flyout 各自拥有一个独立实例（SettingsContext 上的 KeyboardStyle / MediaStyle），
    /// 因此它们的个性化设置被分开管理。属性写入立即穿透到其所有者，并通过共享的防抖 Save() 持久化；
    /// flyout 页面监听 PropertyChanged 并实时重新应用。
    /// </summary>
    public sealed class FlyoutStyleSettings : ObservableObject
    {
        private readonly Action _save;

        private double _verticalOffset = 12;
        private double _cornerRadius = 16;
        private double _borderThickness = 1;
        private double _minWidth = 80;
        private double _maxWidth = 460;
        private double _minHeight = 42;
        private string _borderColorHex = "#4DF3F3F3";
        private string _accentColorHex = "#B3051926";
        private bool _extendToEdge = false;
        private int _dwellMs = 2000;
        private bool _fadeInEnabled = true;
        private bool _fadeOutEnabled = true;
        private FlyoutHorizontalPosition _horizontalPosition = FlyoutHorizontalPosition.BottomCenter;
        private double _leftMargin = 12;
        private double _centerOffsetX = 0;
        private double _rightMargin = 12;
        private bool _avoidMediaPlayEnabled = true;
        private double _avoidDistance = 12;
        private FlyoutAvoidDirection _avoidDirection = FlyoutAvoidDirection.Auto;

        /// <summary>上避让触发且入场动画仍在播放时，动画是否按"延伸到底部"的一般性行为从底边完整播放（false = 只在裁切区域内播放）。</summary>
        private bool _dodgeExtendToEdge = false;
        private FlyoutBackgroundMode _backgroundMode = FlyoutBackgroundMode.Acrylic;
        private FlyoutArtFillMode _artFillMode = FlyoutArtFillMode.UniformFill;
        private double _artBlurAmount = 50;
        private double _artAccentOpacity = 70;
        private string _artTintColorHex = "#00000000";
        private double _artCornerRadius = 8;

        public FlyoutStyleSettings(Action save)
        {
            _save = save ?? throw new ArgumentNullException(nameof(save));
        }

        /// <summary>胶囊与工作区底部之间的垂直间距（DIP）。</summary>
        public double VerticalOffset
        {
            get => _verticalOffset;
            set
            {
                if (SetProperty(ref _verticalOffset, Math.Clamp(value, 0, 500))) _save();
            }
        }

        /// <summary>胶囊圆角半径（DIP）。背景半径经由隐藏条带规则跟随此值。</summary>
        public double CornerRadius
        {
            get => _cornerRadius;
            set
            {
                if (SetProperty(ref _cornerRadius, Math.Clamp(value, 0, 24))) _save();
            }
        }

        /// <summary>胶囊描边厚度（DIP）— 必须保持足够厚，以掩盖背景的走样弧线。</summary>
        public double BorderThickness
        {
            get => _borderThickness;
            set
            {
                if (SetProperty(ref _borderThickness, Math.Clamp(value, 0, 12))) _save();
            }
        }

        /// <summary>胶囊描边颜色，#AARRGGBB。</summary>
        public string BorderColorHex
        {
            get => _borderColorHex;
            set
            {
                if (SetProperty(ref _borderColorHex, value)) _save();
            }
        }

        /// <summary>亚克力调色 / 回退背景色，#AARRGGBB。</summary>
        public string AccentColorHex
        {
            get => _accentColorHex;
            set
            {
                if (SetProperty(ref _accentColorHex, value)) _save();
            }
        }

        /// <summary>
        /// 胶囊最小宽度（DIP），取整为偶数。胶囊本身
        /// 会扩展到该宽度（内容保持居中），而不只是窗口。
        /// </summary>
        public double MinWidth
        {
            get => _minWidth;
            set
            {
                var clamped = Math.Clamp(value, 0, 600);
                var snapped = Math.Round(clamped / 2d, MidpointRounding.AwayFromZero) * 2;
                if (SetProperty(ref _minWidth, snapped)) _save();
            }
        }

        /// <summary>
        /// 胶囊最大宽度（DIP），取整为偶数。正在播放的媒体
        /// 胶囊取 min(显示完整文本所需的宽度, 此值) — 更长的
        /// 标题以省略号截断，而不是把胶囊再撑宽。
        /// 只有媒体播放指示器使用它；键盘胶囊和
        /// 曲目切换指示器仍按 MinWidth 自适应尺寸。
        /// </summary>
        public double MaxWidth
        {
            get => _maxWidth;
            set
            {
                var clamped = Math.Clamp(value, 0, 1200);
                var snapped = Math.Round(clamped / 2d, MidpointRounding.AwayFromZero) * 2;
                if (SetProperty(ref _maxWidth, snapped)) _save();
            }
        }

        /// <summary>胶囊最小高度（DIP）。胶囊绝不会缩小到低于其自然的 42 DIP 行高。</summary>
        public double MinHeight
        {
            get => _minHeight;
            set
            {
                if (SetProperty(ref _minHeight, Math.Clamp(value, 0, 200))) _save();
            }
        }

        /// <summary>
        /// 将显示区域延伸到屏幕边缘：胶囊底部紧贴
        /// 任务栏顶部（忽略 VerticalOffset），且飞入动画从屏幕最底部开始，
        /// 行进整个任务栏高度。
        /// </summary>
        public bool ExtendToEdge
        {
            get => _extendToEdge;
            set
            {
                if (SetProperty(ref _extendToEdge, value)) _save();
            }
        }

        /// <summary>
        /// 飞入动画结束与飞出动画开始之间的停留时间（ms）— 两个动画都不计入停留。
        /// 被中断的周期会立即停止停留计时（被中断的时间绝不计入）。
        /// </summary>
        /// <summary>
        /// 上避让触发且入场动画仍在播放时的"延伸到底部"行为：
        /// true = 动画从底边完整播放（与延伸到边缘的一般性行为一致）；
        /// false = 动画只在裁切区域内播放（底部被正确裁切）。
        /// </summary>
        public bool DodgeExtendToEdge
        {
            get => _dodgeExtendToEdge;
            set
            {
                if (SetProperty(ref _dodgeExtendToEdge, value)) _save();
            }
        }

        public int DwellMs
        {
            get => _dwellMs;
            set
            {
                if (SetProperty(ref _dwellMs, Math.Clamp(value, 0, 10000))) _save();
            }
        }

        /// <summary>飞入动画期间的不透明度淡入（滑动始终执行）。</summary>
        public bool FadeInEnabled
        {
            get => _fadeInEnabled;
            set
            {
                if (SetProperty(ref _fadeInEnabled, value)) _save();
            }
        }

        /// <summary>飞出动画期间的不透明度淡出（滑动始终执行）。</summary>
        public bool FadeOutEnabled
        {
            get => _fadeOutEnabled;
            set
            {
                if (SetProperty(ref _fadeOutEnabled, value)) _save();
            }
        }

        /// <summary>flyout 在工作区底部的水平锚点。</summary>
        public FlyoutHorizontalPosition HorizontalPosition
        {
            get => _horizontalPosition;
            set
            {
                if (value is < FlyoutHorizontalPosition.BottomLeft or > FlyoutHorizontalPosition.BottomRight)
                {
                    value = FlyoutHorizontalPosition.BottomCenter;
                }
                if (SetProperty(ref _horizontalPosition, value)) _save();
            }
        }

        /// <summary>
        /// BottomLeft 模式下的左边距（DIP）：flyout 左边缘与
        /// 工作区左边缘之间的距离。
        /// </summary>
        public double LeftMargin
        {
            get => _leftMargin;
            set
            {
                if (SetProperty(ref _leftMargin, Math.Clamp(value, 0, 2000))) _save();
            }
        }

        /// <summary>
        /// BottomCenter 模式下相对于完全中心点的水平偏移（DIP）：
        /// 正值将 flyout 右移过中轴，负值左移。
        /// </summary>
        public double CenterOffsetX
        {
            get => _centerOffsetX;
            set
            {
                if (SetProperty(ref _centerOffsetX, Math.Clamp(value, -2000, 2000))) _save();
            }
        }

        /// <summary>
        /// BottomRight 模式下的右边距（DIP）：flyout 右边缘与
        /// 工作区右边缘之间的距离。
        /// </summary>
        public double RightMargin
        {
            get => _rightMargin;
            set
            {
                if (SetProperty(ref _rightMargin, Math.Clamp(value, 0, 2000))) _save();
            }
        }

        /// <summary>
        /// 曲目切换指示器：当正在播放的媒体 flyout 可见时，改为在其旁边
        /// （左右显示模式）或上方（居中模式）躲让，而不是常规摆放位置。
        /// 仅为躲让而设的值 — 它们绝不影响常规的
        /// 边距配置。
        /// </summary>
        public bool AvoidMediaPlayEnabled
        {
            get => _avoidMediaPlayEnabled;
            set
            {
                if (SetProperty(ref _avoidMediaPlayEnabled, value)) _save();
            }
        }

        /// <summary>
        /// 统一的躲让距离（DIP）：躲让时与媒体胶囊边缘保持的间距，
        /// 在每个方向（左 / 右 / 上方）都一样。所有躲让方向共用一个值 —
        /// 方向本身按显示位置自动选择（左躲让适用于右下位置，
        /// 右躲让适用于左下位置，向上躲让到处可用）。
        /// </summary>
        public double AvoidDistance
        {
            get => _avoidDistance;
            set
            {
                if (SetProperty(ref _avoidDistance, Math.Clamp(value, 0, 2000))) _save();
            }
        }

        /// <summary>
        /// 曲目切换指示器的躲让方向：自动判定
        /// （显示位置匹配且留有余地时水平躲让，否则向上躲让）
        /// 或用户强制指定方向（左 / 右 / 上）。强制指定的方向若实际不可行
        /// （钳位后没有空间），仍会回退到向上躲让，该方向总是可用。
        /// </summary>
        public FlyoutAvoidDirection AvoidDirection
        {
            get => _avoidDirection;
            set
            {
                if (value is < FlyoutAvoidDirection.Auto or > FlyoutAvoidDirection.Up)
                {
                    value = FlyoutAvoidDirection.Auto;
                }
                if (SetProperty(ref _avoidDirection, value)) _save();
            }
        }

        /// <summary>背景材质模式（封面模式只对媒体 flyout 有意义）。</summary>
        public FlyoutBackgroundMode BackgroundMode
        {
            get => _backgroundMode;
            set
            {
                if (value is < FlyoutBackgroundMode.Acrylic or > FlyoutBackgroundMode.AcrylicArtworkAccent)
                {
                    value = FlyoutBackgroundMode.Acrylic;
                }
                if (SetProperty(ref _backgroundMode, value)) _save();
            }
        }

        /// <summary>模糊封面在胶囊上的铺展方式（封面背景模式）。</summary>
        public FlyoutArtFillMode ArtFillMode
        {
            get => _artFillMode;
            set
            {
                if (value is < FlyoutArtFillMode.Stretch or > FlyoutArtFillMode.UniformFill)
                {
                    value = FlyoutArtFillMode.UniformFill;
                }
                if (SetProperty(ref _artFillMode, value)) _save();
            }
        }

        /// <summary>
        /// 封面背景的模糊量（%）。通过降采样背景位图的解码尺寸实现：
        /// 解码尺寸越小，放大越柔和 —
        /// 0% = 64 px 解码（轻微），100% = 8 px 解码（重度的一片色）。
        /// </summary>
        public double ArtBlurAmount
        {
            get => _artBlurAmount;
            set
            {
                if (SetProperty(ref _artBlurAmount, Math.Clamp(value, 0, 100))) _save();
            }
        }

        /// <summary>亚克力-封面-强调色模式下封面平均色调色的不透明度（%）。</summary>
        public double ArtAccentOpacity
        {
            get => _artAccentOpacity;
            set
            {
                if (SetProperty(ref _artAccentOpacity, Math.Clamp(value, 0, 100))) _save();
            }
        }

        /// <summary>模糊封面背景上的颜色叠加，#AARRGGBB（alpha 为 0 = 无叠加）。</summary>
        public string ArtTintColorHex
        {
            get => _artTintColorHex;
            set
            {
                if (SetProperty(ref _artTintColorHex, value)) _save();
            }
        }

        /// <summary>胶囊内显示的封面缩略图的圆角半径（DIP）。</summary>
        public double ArtCornerRadius
        {
            get => _artCornerRadius;
            set
            {
                if (SetProperty(ref _artCornerRadius, Math.Clamp(value, 0, 64))) _save();
            }
        }

        [JsonIgnore]
        public Windows.UI.Color BorderColor => ParseHex(_borderColorHex, Windows.UI.Color.FromArgb(0x4D, 0xF3, 0xF3, 0xF3));

        [JsonIgnore]
        public Windows.UI.Color AccentColor => ParseHex(_accentColorHex, Windows.UI.Color.FromArgb(0xB3, 0x05, 0x19, 0x26));

        [JsonIgnore]
        public Windows.UI.Color ArtTintColor => ParseHex(_artTintColorHex, Microsoft.UI.Colors.Transparent);

        /// <summary>应用 DTO（加载 / 导入），对所有内容抛出 PropertyChanged 以使活动表面刷新。</summary>
        public void ApplyDto(StyleDto dto)
        {
            _verticalOffset = Math.Clamp(dto.VerticalOffset, 0, 500);
            _cornerRadius = Math.Clamp(dto.CornerRadius, 0, 24);
            _borderThickness = Math.Clamp(dto.BorderThickness, 0, 12);
            _minWidth = Math.Clamp(dto.MinWidth, 0, 600);
            _maxWidth = Math.Clamp(dto.MaxWidth, 0, 1200);
            _minHeight = Math.Clamp(dto.MinHeight, 0, 200);
            _borderColorHex = dto.BorderColorHex ?? _borderColorHex;
            _accentColorHex = dto.AccentColorHex ?? _accentColorHex;
            _extendToEdge = dto.ExtendToEdge;
            _dwellMs = Math.Clamp(dto.DwellMs, 0, 10000);
            _fadeInEnabled = dto.FadeInEnabled;
            _fadeOutEnabled = dto.FadeOutEnabled;
            _horizontalPosition = dto.HorizontalPosition is >= FlyoutHorizontalPosition.BottomLeft and <= FlyoutHorizontalPosition.BottomRight
                ? dto.HorizontalPosition : FlyoutHorizontalPosition.BottomCenter;
            _leftMargin = Math.Clamp(dto.LeftMargin, 0, 2000);
            _centerOffsetX = Math.Clamp(dto.CenterOffsetX, -2000, 2000);
            _rightMargin = Math.Clamp(dto.RightMargin, 0, 2000);
            _avoidMediaPlayEnabled = dto.AvoidMediaPlayEnabled;
            // 旧版配置（三个按方向的边距）没有 AvoidDistance 键 —
            // JSON 反序列化器保持 DTO 默认值（12），自动方向选择会
            // 依据始终可用的向上躲让回退来解析它。
            _avoidDistance = Math.Clamp(dto.AvoidDistance, 0, 2000);
            _avoidDirection = dto.AvoidDirection is >= FlyoutAvoidDirection.Auto and <= FlyoutAvoidDirection.Up
                ? dto.AvoidDirection : FlyoutAvoidDirection.Auto;
            _dodgeExtendToEdge = dto.DodgeExtendToEdge;
            _backgroundMode = dto.BackgroundMode is >= FlyoutBackgroundMode.Acrylic and <= FlyoutBackgroundMode.AcrylicArtworkAccent
                ? dto.BackgroundMode : FlyoutBackgroundMode.Acrylic;
            _artFillMode = dto.ArtFillMode is >= FlyoutArtFillMode.Stretch and <= FlyoutArtFillMode.UniformFill
                ? dto.ArtFillMode : FlyoutArtFillMode.UniformFill;
            _artBlurAmount = Math.Clamp(dto.ArtBlurAmount, 0, 100);
            _artAccentOpacity = Math.Clamp(dto.ArtAccentOpacity, 0, 100);
            _artTintColorHex = dto.ArtTintColorHex ?? _artTintColorHex;
            _artCornerRadius = Math.Clamp(dto.ArtCornerRadius, 0, 64);

            OnPropertyChanged(string.Empty);
        }

        public StyleDto BuildDto() => new()
        {
            VerticalOffset = _verticalOffset,
            CornerRadius = _cornerRadius,
            BorderThickness = _borderThickness,
            MinWidth = _minWidth,
            MaxWidth = _maxWidth,
            MinHeight = _minHeight,
            BorderColorHex = _borderColorHex,
            AccentColorHex = _accentColorHex,
            ExtendToEdge = _extendToEdge,
            DwellMs = _dwellMs,
            FadeInEnabled = _fadeInEnabled,
            FadeOutEnabled = _fadeOutEnabled,
            HorizontalPosition = _horizontalPosition,
            LeftMargin = _leftMargin,
            CenterOffsetX = _centerOffsetX,
            RightMargin = _rightMargin,
            AvoidMediaPlayEnabled = _avoidMediaPlayEnabled,
            AvoidDistance = _avoidDistance,
            AvoidDirection = _avoidDirection,
            DodgeExtendToEdge = _dodgeExtendToEdge,
            BackgroundMode = _backgroundMode,
            ArtFillMode = _artFillMode,
            ArtBlurAmount = _artBlurAmount,
            ArtAccentOpacity = _artAccentOpacity,
            ArtTintColorHex = _artTintColorHex,
            ArtCornerRadius = _artCornerRadius
        };

        public static string ToHex(Windows.UI.Color color) => $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}";

        public static Windows.UI.Color ParseHex(string hex, Windows.UI.Color fallback)
        {
            try
            {
                hex = hex.TrimStart('#');
                if (hex.Length != 8)
                {
                    return fallback;
                }
                return Windows.UI.Color.FromArgb(
                    Convert.ToByte(hex.Substring(0, 2), 16),
                    Convert.ToByte(hex.Substring(2, 2), 16),
                    Convert.ToByte(hex.Substring(4, 2), 16),
                    Convert.ToByte(hex.Substring(6, 2), 16));
            }
            catch (Exception)
            {
                return fallback;
            }
        }

        public sealed class StyleDto
        {
            public double VerticalOffset { get; set; } = 12;
            public double CornerRadius { get; set; } = 16;
            public double BorderThickness { get; set; } = 1;
            /// <summary>胶囊最小宽度（DIP），始终为偶数。</summary>
            public double MinWidth { get; set; } = 80;
            /// <summary>胶囊最大宽度（DIP），始终为偶数（仅正在播放的媒体指示器）。</summary>
            public double MaxWidth { get; set; } = 460;
            public double MinHeight { get; set; } = 42;
            public string? BorderColorHex { get; set; }
            public string? AccentColorHex { get; set; }
            public bool ExtendToEdge { get; set; } = false;
            public int DwellMs { get; set; } = 2000;
            public bool FadeInEnabled { get; set; } = true;
            public bool FadeOutEnabled { get; set; } = true;
            public FlyoutHorizontalPosition HorizontalPosition { get; set; } = FlyoutHorizontalPosition.BottomCenter;
            public double LeftMargin { get; set; } = 12;
            /// <summary>相对完全中心点的水平偏移（DIP）：正 = 右，负 = 左。</summary>
            public double CenterOffsetX { get; set; } = 0;
            public double RightMargin { get; set; } = 12;
            /// <summary>曲目切换指示器：躲让可见的正在播放媒体 flyout。</summary>
            public bool AvoidMediaPlayEnabled { get; set; } = true;
            /// <summary>所有躲让方向共用的统一躲让距离（DIP）。</summary>
            public double AvoidDistance { get; set; } = 12;
            /// <summary>躲让方向：自动判定或用户强制指定左/右/上。</summary>
            public FlyoutAvoidDirection AvoidDirection { get; set; } = FlyoutAvoidDirection.Auto;
            /// <summary>上避让且入场动画仍在播放时的"延伸到底部"行为（仅上避让生效）。</summary>
            public bool DodgeExtendToEdge { get; set; } = false;
            public FlyoutBackgroundMode BackgroundMode { get; set; } = FlyoutBackgroundMode.Acrylic;
            public FlyoutArtFillMode ArtFillMode { get; set; } = FlyoutArtFillMode.UniformFill;
            /// <summary>封面背景的模糊量（%；0 = 轻微的 64px 解码，100 = 重度的 8px 解码）。</summary>
            public double ArtBlurAmount { get; set; } = 50;
            public double ArtAccentOpacity { get; set; } = 70;
            public string? ArtTintColorHex { get; set; }
            /// <summary>胶囊内封面缩略图的圆角半径（DIP）。</summary>
            public double ArtCornerRadius { get; set; } = 8;
        }
    }
}
