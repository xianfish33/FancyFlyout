using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Timers;

namespace FancyFlyout.Services
{
    /// <summary>
    /// 各功能启用开关 + UI 语言，以 JSON 形式持久化在 %LOCALAPPDATA%\FancyFlyout 下。
    /// 外观/动画样式存放在两个相互独立的 <see cref="FlyoutStyleSettings"/>
    /// 组中 — <see cref="KeyboardStyle"/>（锁定键胶囊）和 <see cref="MediaStyle"/>
    /// （媒体 flyout）— 因此每个指示器的个性化设置被分开管理和持久化。
    /// Save() 做了防抖处理，这样拖动取色器或滑块时不会反复抖动文件写入。
    /// </summary>
    public partial class SettingsContext : ObservableObject
    {
        private static readonly string FilePath =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FancyFlyout", "settings.json");

        private readonly Timer _saveTimer;

        private bool _capsLockEnabled = true;
        private bool _numLockEnabled = true;
        private bool _scrollLockEnabled = true;
        private bool _insertEnabled = true;
        private string _appLanguage = "system";
        private bool _mediaIndicatorEnabled = true;
        private bool _mediaShowProgressBar = true;
        private bool _mediaShowOrderControls = true;
        private bool _mediaShowPlayPause = true;
        private bool _switchIndicatorEnabled = true;
        private bool _switchContinuousDisplay = false;
        private bool _keyboardContinuousDisplay = false;
        private bool _bluetoothEnabled = false;
        private bool _wifiEnabled = false;
        private bool _systemContinuousDisplay = false;
        // 高级区域选项（应用于所有使用 SetWindowRgn
        // 输入/裁剪区域的 flyout — 媒体播放 + 曲目切换指示器）。
        private double _regionExpandMargin = -1;
        private bool _regionSquareCorners = false;

        public SettingsContext()
        {
            _saveTimer = new Timer(300)
            {
                AutoReset = false
            };
            _saveTimer.Elapsed += (_, _) => WriteFile();
            KeyboardStyle = new FlyoutStyleSettings(Save);
            MediaStyle = new FlyoutStyleSettings(Save);
            SwitchStyle = new FlyoutStyleSettings(Save);
            SystemStyle = new FlyoutStyleSettings(Save);
        }

        /// <summary>键盘（锁定键）胶囊 flyout 的个性化设置。</summary>
        [JsonIgnore]
        public FlyoutStyleSettings KeyboardStyle { get; }

        /// <summary>媒体 flyout 的个性化设置（独立于键盘胶囊）。</summary>
        [JsonIgnore]
        public FlyoutStyleSettings MediaStyle { get; }

        /// <summary>曲目切换指示器的个性化设置（独立于另外两者）。</summary>
        [JsonIgnore]
        public FlyoutStyleSettings SwitchStyle { get; }

        /// <summary>系统操作（蓝牙/WLAN）胶囊的个性化设置（独立）。</summary>
        [JsonIgnore]
        public FlyoutStyleSettings SystemStyle { get; }

        /// <summary>切换 Caps Lock 时显示胶囊。</summary>
        public bool CapsLockEnabled
        {
            get => _capsLockEnabled;
            set
            {
                if (SetProperty(ref _capsLockEnabled, value)) Save();
            }
        }

        /// <summary>切换 Num Lock 时显示胶囊。</summary>
        public bool NumLockEnabled
        {
            get => _numLockEnabled;
            set
            {
                if (SetProperty(ref _numLockEnabled, value)) Save();
            }
        }

        /// <summary>切换 Scroll Lock 时显示胶囊。</summary>
        public bool ScrollLockEnabled
        {
            get => _scrollLockEnabled;
            set
            {
                if (SetProperty(ref _scrollLockEnabled, value)) Save();
            }
        }

        /// <summary>按下 Insert 时显示胶囊。</summary>
        public bool InsertEnabled
        {
            get => _insertEnabled;
            set
            {
                if (SetProperty(ref _insertEnabled, value)) Save();
            }
        }

        /// <summary>UI 语言："system"（跟随操作系统）、"zh-CN" 或 "en-US"。</summary>
        public string AppLanguage
        {
            get => _appLanguage;
            set
            {
                var normalized = value is "zh-CN" or "en-US" ? value : "system";
                if (SetProperty(ref _appLanguage, normalized)) Save();
            }
        }

        /// <summary>按下音量键 / 媒体键时显示媒体 flyout。</summary>
        public bool MediaIndicatorEnabled
        {
            get => _mediaIndicatorEnabled;
            set
            {
                if (SetProperty(ref _mediaIndicatorEnabled, value)) Save();
            }
        }

        /// <summary>在媒体 flyout 中显示进度条（进度滑块 + 时间标签）。</summary>
        public bool MediaShowProgressBar
        {
            get => _mediaShowProgressBar;
            set
            {
                if (SetProperty(ref _mediaShowProgressBar, value)) Save();
            }
        }

        /// <summary>在媒体 flyout 中显示上一曲 / 下一曲按钮。</summary>
        public bool MediaShowOrderControls
        {
            get => _mediaShowOrderControls;
            set
            {
                if (SetProperty(ref _mediaShowOrderControls, value)) Save();
            }
        }

        /// <summary>在媒体 flyout 中显示播放 / 暂停按钮。</summary>
        public bool MediaShowPlayPause
        {
            get => _mediaShowPlayPause;
            set
            {
                if (SetProperty(ref _mediaShowPlayPause, value)) Save();
            }
        }

        /// <summary>媒体属性变化时显示曲目切换指示器。</summary>
        public bool SwitchIndicatorEnabled
        {
            get => _switchIndicatorEnabled;
            set
            {
                if (SetProperty(ref _switchIndicatorEnabled, value)) Save();
            }
        }

        /// <summary>
        /// 曲目切换指示器的"持续显示"模式：当指示器仍在显示时又触发一次
        /// 切换触发，飞入动画不会被中断并重播 — 新曲目的宽度变化直接作用于
        /// 正在显示的胶囊，并使用非线性（宽度 + 布局移动）动画。
        /// </summary>
        public bool SwitchContinuousDisplay
        {
            get => _switchContinuousDisplay;
            set
            {
                if (SetProperty(ref _switchContinuousDisplay, value)) Save();
            }
        }

        /// <summary>
        /// 键盘（锁定键）胶囊的"持续显示"模式：当胶囊仍在显示时又触发一次
        /// 按键触发，飞入动画不会被中断并重播 — 文本/状态就地更新，
        /// 窗口（按绝对自然尺寸需求调整大小）保持原位，停留计时重新开始。
        /// </summary>
        public bool KeyboardContinuousDisplay
        {
            get => _keyboardContinuousDisplay;
            set
            {
                if (SetProperty(ref _keyboardContinuousDisplay, value)) Save();
            }
        }

        /// <summary>切换蓝牙无线设备时显示系统操作胶囊。</summary>
        public bool BluetoothEnabled
        {
            get => _bluetoothEnabled;
            set
            {
                if (SetProperty(ref _bluetoothEnabled, value)) Save();
            }
        }

        /// <summary>切换 Wi-Fi 无线设备时显示系统操作胶囊。</summary>
        public bool WifiEnabled
        {
            get => _wifiEnabled;
            set
            {
                if (SetProperty(ref _wifiEnabled, value)) Save();
            }
        }

        /// <summary>
        /// 系统操作胶囊的"持续显示"模式：当胶囊仍在显示时又触发一次
        /// 无线设备触发，飞入动画不会被中断并重播 — 文本/图标就地更新，
        /// 窗口保持原位，停留计时重新开始（与键盘胶囊的切换语义相同）。
        /// </summary>
        public bool SystemContinuousDisplay
        {
            get => _systemContinuousDisplay;
            set
            {
                if (SetProperty(ref _systemContinuousDisplay, value)) Save();
            }
        }

        /// <summary>
        /// 自定义裁剪/输入区域的扩展边距（DIP）；-1 = 自动（
        /// 胶囊边框厚度 + 1 px 抗锯齿余量）。如果 flyout 被区域部分裁切，
        /// 可增大此值。
        /// </summary>
        public double RegionExpandMargin
        {
            get => _regionExpandMargin;
            set
            {
                if (SetProperty(ref _regionExpandMargin, Math.Clamp(value, -1, 200))) Save();
            }
        }

        /// <summary>
        /// 将裁剪区域的圆角替换为直角，使交互和渲染占用的区域
        /// 变成矩形；通常关闭。
        /// </summary>
        public bool RegionSquareCorners
        {
            get => _regionSquareCorners;
            set
            {
                if (SetProperty(ref _regionSquareCorners, value)) Save();
            }
        }

        /// <summary>加载已保存的设置，缺失/损坏的值回退到默认值。</summary>
        public static SettingsContext Load()
        {
            var settings = new SettingsContext();

            try
            {
                if (File.Exists(FilePath))
                {
                    var dto = JsonSerializer.Deserialize<SettingsDto>(File.ReadAllText(FilePath));
                    if (dto is not null)
                    {
                        settings._capsLockEnabled = dto.CapsLockEnabled;
                        settings._numLockEnabled = dto.NumLockEnabled;
                        settings._scrollLockEnabled = dto.ScrollLockEnabled;
                        settings._insertEnabled = dto.InsertEnabled;
                        settings._appLanguage = dto.AppLanguage is "zh-CN" or "en-US" ? dto.AppLanguage : "system";
                        settings._mediaIndicatorEnabled = dto.MediaIndicatorEnabled;
                        settings._mediaShowProgressBar = dto.MediaShowProgressBar;
                        settings._mediaShowOrderControls = dto.MediaShowOrderControls;
                        settings._mediaShowPlayPause = dto.MediaShowPlayPause;
                        settings._switchIndicatorEnabled = dto.SwitchIndicatorEnabled;
                        settings._switchContinuousDisplay = dto.SwitchContinuousDisplay;
                        settings._keyboardContinuousDisplay = dto.KeyboardContinuousDisplay;
                        settings._bluetoothEnabled = dto.BluetoothEnabled;
                        settings._wifiEnabled = dto.WifiEnabled;
                        settings._systemContinuousDisplay = dto.SystemContinuousDisplay;
                        settings._regionExpandMargin = Math.Clamp(dto.RegionExpandMargin, -1, 200);
                        settings._regionSquareCorners = dto.RegionSquareCorners;

                        // 旧版扁平字段（拆分前的格式）迁移到 KeyboardStyle；
                        // 存在的样式组优先于旧版字段。
                        if (dto.KeyboardStyle is not null)
                        {
                            settings.KeyboardStyle.ApplyDto(dto.KeyboardStyle);
                        }
                        else
                        {
                            settings.KeyboardStyle.ApplyDto(LegacyStyleDto(dto));
                        }

                        if (dto.MediaStyle is not null)
                        {
                            settings.MediaStyle.ApplyDto(dto.MediaStyle);
                        }

                        if (dto.SwitchStyle is not null)
                        {
                            settings.SwitchStyle.ApplyDto(dto.SwitchStyle);
                        }

                        if (dto.SystemStyle is not null)
                        {
                            settings.SystemStyle.ApplyDto(dto.SystemStyle);
                        }
                    }
                }
            }
            catch (Exception)
            {
                // 文件损坏 — 保持默认值。
            }

            return settings;
        }

        /// <summary>Builds a style DTO from the pre-split flat settings file format (migration).</summary>
        private static FlyoutStyleSettings.StyleDto LegacyStyleDto(SettingsDto dto) => new()
        {
            VerticalOffset = dto.VerticalOffset,
            CornerRadius = dto.CornerRadius,
            BorderThickness = dto.BorderThickness,
            MinWidth = dto.MinWidth,
            MinHeight = dto.MinHeight,
            BorderColorHex = dto.BorderColorHex,
            AccentColorHex = dto.AccentColorHex,
            ExtendToEdge = dto.ExtendToEdge,
            DwellMs = dto.DwellMs,
            FadeInEnabled = dto.FadeInEnabled,
            FadeOutEnabled = dto.FadeOutEnabled
        };

        public void Save()
        {
            // 防抖：每次变化都重启计时器，静默后写入一次。
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        private void WriteFile()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.WriteAllText(FilePath, ToExportJson());
            }
            catch (Exception)
            {
                // 尽力而为的持久化 — 写入失败绝不能让 flyout 崩溃。
            }
        }

        /// <summary>序列化当前设置，用于导出 / 持久化。</summary>
        public string ToExportJson() => JsonSerializer.Serialize(BuildDto());

        /// <summary>
        /// 从导出的 JSON 字符串（与 ToExportJson 相同格式）应用设置，
        /// 然后对所有属性抛出 PropertyChanged，使每个活动表面
        /// （胶囊样式/尺寸、页面状态）刷新。
        /// </summary>
        public void ApplyImportedJson(string json)
        {
            var dto = JsonSerializer.Deserialize<SettingsDto>(json)
                ?? throw new InvalidDataException("null settings document");

            _capsLockEnabled = dto.CapsLockEnabled;
            _numLockEnabled = dto.NumLockEnabled;
            _scrollLockEnabled = dto.ScrollLockEnabled;
            _insertEnabled = dto.InsertEnabled;
            _appLanguage = dto.AppLanguage is "zh-CN" or "en-US" ? dto.AppLanguage : "system";
            _mediaIndicatorEnabled = dto.MediaIndicatorEnabled;
            _mediaShowProgressBar = dto.MediaShowProgressBar;
            _mediaShowOrderControls = dto.MediaShowOrderControls;
            _mediaShowPlayPause = dto.MediaShowPlayPause;
            _switchIndicatorEnabled = dto.SwitchIndicatorEnabled;
            _switchContinuousDisplay = dto.SwitchContinuousDisplay;
            _keyboardContinuousDisplay = dto.KeyboardContinuousDisplay;
            _bluetoothEnabled = dto.BluetoothEnabled;
            _wifiEnabled = dto.WifiEnabled;
            _systemContinuousDisplay = dto.SystemContinuousDisplay;
            _regionExpandMargin = Math.Clamp(dto.RegionExpandMargin, -1, 200);
            _regionSquareCorners = dto.RegionSquareCorners;

            // 导入的文档可以是当前分组格式，也可以是旧版
            // 扁平格式 — 两种都解析，缺失的组保持当前值。
            if (dto.KeyboardStyle is not null)
            {
                KeyboardStyle.ApplyDto(dto.KeyboardStyle);
            }
            else if (dto.VerticalOffset != 0 || dto.CornerRadius != 0 || dto.BorderColorHex is not null)
            {
                KeyboardStyle.ApplyDto(LegacyStyleDto(dto));
            }

            if (dto.MediaStyle is not null)
            {
                MediaStyle.ApplyDto(dto.MediaStyle);
            }

            if (dto.SwitchStyle is not null)
            {
                SwitchStyle.ApplyDto(dto.SwitchStyle);
            }

            if (dto.SystemStyle is not null)
            {
                SystemStyle.ApplyDto(dto.SystemStyle);
            }

            OnPropertyChanged(string.Empty);
            Save();
        }

        private SettingsDto BuildDto() => new()
        {
            CapsLockEnabled = _capsLockEnabled,
            NumLockEnabled = _numLockEnabled,
            ScrollLockEnabled = _scrollLockEnabled,
            InsertEnabled = _insertEnabled,
            AppLanguage = _appLanguage,
            MediaIndicatorEnabled = _mediaIndicatorEnabled,
            MediaShowProgressBar = _mediaShowProgressBar,
            MediaShowOrderControls = _mediaShowOrderControls,
            MediaShowPlayPause = _mediaShowPlayPause,
            SwitchIndicatorEnabled = _switchIndicatorEnabled,
            SwitchContinuousDisplay = _switchContinuousDisplay,
            KeyboardContinuousDisplay = _keyboardContinuousDisplay,
            BluetoothEnabled = _bluetoothEnabled,
            WifiEnabled = _wifiEnabled,
            SystemContinuousDisplay = _systemContinuousDisplay,
            RegionExpandMargin = _regionExpandMargin,
            RegionSquareCorners = _regionSquareCorners,
            KeyboardStyle = KeyboardStyle.BuildDto(),
            MediaStyle = MediaStyle.BuildDto(),
            SwitchStyle = SwitchStyle.BuildDto(),
            SystemStyle = SystemStyle.BuildDto()
        };

        private sealed class SettingsDto
        {
            public bool CapsLockEnabled { get; set; } = true;
            public bool NumLockEnabled { get; set; } = true;
            public bool ScrollLockEnabled { get; set; } = true;
            public bool InsertEnabled { get; set; } = true;
            public string? AppLanguage { get; set; }
            public bool MediaIndicatorEnabled { get; set; } = true;
            public bool MediaShowProgressBar { get; set; } = true;
            public bool MediaShowOrderControls { get; set; } = true;
            public bool MediaShowPlayPause { get; set; } = true;
            public bool SwitchIndicatorEnabled { get; set; } = true;
            public bool SwitchContinuousDisplay { get; set; } = false;
            public bool KeyboardContinuousDisplay { get; set; } = false;
            public bool BluetoothEnabled { get; set; } = false;
            public bool WifiEnabled { get; set; } = false;
            public bool SystemContinuousDisplay { get; set; } = false;
            public double RegionExpandMargin { get; set; } = -1;
            public bool RegionSquareCorners { get; set; } = false;
            public FlyoutStyleSettings.StyleDto? KeyboardStyle { get; set; }
            public FlyoutStyleSettings.StyleDto? MediaStyle { get; set; }
            public FlyoutStyleSettings.StyleDto? SwitchStyle { get; set; }
            public FlyoutStyleSettings.StyleDto? SystemStyle { get; set; }

            // 旧版扁平字段（拆分前的格式）— 仅为迁移而读取，从不写回。
            public double VerticalOffset { get; set; }
            public double CornerRadius { get; set; }
            public double BorderThickness { get; set; }
            public double MinWidth { get; set; } = 80;
            public double MinHeight { get; set; } = 42;
            public string? BorderColorHex { get; set; }
            public string? AccentColorHex { get; set; }
            public bool ExtendToEdge { get; set; }
            public int DwellMs { get; set; } = 2000;
            public bool FadeInEnabled { get; set; } = true;
            public bool FadeOutEnabled { get; set; } = true;
        }
    }
}
