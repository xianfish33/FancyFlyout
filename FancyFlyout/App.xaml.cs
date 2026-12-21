using FancyFlyout.Helper;
using FancyFlyout.Hooks;
using FancyFlyout.Services;
using FancyFlyout.Views;
using FancyFlyout.Views.LockFlyout;
using FancyFlyout.Views.MediaFlyout;
using FancyFlyout.Views.SimpleFlyout;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.Windows.AppLifecycle;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using System;
using WinUIEx;

namespace FancyFlyout
{
    /// <summary>
    /// 无窗口的后台应用：启动时安装全局低级键盘钩子，在 Caps Lock / Num Lock / Scroll Lock
    /// 切换和 Insert 按下时显示锁定键胶囊 flyout。胶囊驻留在自己的 Win32 弹出窗口 + XAML island
    /// 中（见 LockFlyoutWindow）；WinUIEx 托盘图标（占位图标）打开设置窗口并承载 WinUI 上下文菜单。
    /// </summary>
    public partial class App : Application
    {
        private GlobalKeyboardHook? _keyboardHook;
        private DispatcherQueue? _dispatcherQueue;
        private TrayIcon? _trayIcon;
        private Window? _trayHost;

        public static new App Current => (App)Application.Current;

        public SettingsContext SettingsContext { get; private set; } = null!;

        public App()
        {
            InitializeComponent();
        }

        public App(string[] args)
        {
            InitializeComponent();
        }

        protected override void OnLaunched(LaunchActivatedEventArgs args)
        {
            _dispatcherQueue = DispatcherQueue.GetForCurrentThread();

            // 单实例：第二次启动会把激活请求重定向到本进程
            // （见 Program.Main）— 显示设置窗口，让已在运行的应用
            // 可见地响应，而不是第二个进程默默退出。
            AppInstance.GetCurrent().Activated += (_, _) =>
                _dispatcherQueue?.TryEnqueue(() => Views.SettingsWindow.ShowSettingsWindow());

            SettingsContext = SettingsContext.Load();

            // SMTC 媒体会话管理器（媒体 flyout 的数据源）。异步初始化
            // 在本线程的 dispatcher 上下文上继续；事件被封送
            // 回服务中。
            _ = MediaSessionService.Instance.InitializeAsync();
            // 曲目切换指示器触发（SMTC 媒体属性变化 → 新曲目）。
            MediaSessionService.Instance.TrackChanged += (_, _) =>
                _dispatcherQueue?.TryEnqueue(ShowSwitchFlyoutGuarded);

            // 系统无线设备监视器（蓝牙 / Wi-Fi 开关 → 系统操作胶囊）。
            // 与媒体会话服务相同的模式：在本线程的 dispatcher 上下文上
            // 异步初始化，事件封送回该上下文。
            _ = SystemRadioService.Instance.InitializeAsync();
            SystemRadioService.Instance.RadioStateChanged += OnRadioStateChanged;

            _keyboardHook = new GlobalKeyboardHook();
            _keyboardHook.KeyboardHandler += OnKeyboardEvent;
            _keyboardHook.AddKeyboardHook();

            // WinUIEx 托盘图标（占位图标）：保持实例被引用 — WinUIEx
            // 只在其包装对象存活期间显示图标。
            _trayIcon = new TrayIcon(0, AppContext.BaseDirectory + "Assets\\TrayIcon.ico", "FancyFlyout");
            _trayIcon.IsVisible = true;   // WinUIEx 默认是隐藏的 — Rememory 显式设置此项
            _trayIcon.ContextMenu += OnTrayContextMenu;
            _trayIcon.Selected += OnTraySelected;

            // 现在就预创建托盘菜单 HOST 窗口（直到首次右键前从不显示）：
            // XAML 环境在第一次创建 Window 时才惰性初始化，而在 ShowTrayMenu 里
            // 创建宿主会让第一次右键经历惰性初始化 — MenuFlyout.ShowAt 静默失败，
            // 菜单从未出现（只有第二次点击有效）。在启动时创建宿主把惰性初始化
            // 移到启动阶段；菜单本身仍每次显示时全新构建
            // （见 ShowTrayMenu：复用的 MenuFlyout 在第二次打开时会坏）。
            _trayHost = CreateTrayHost();

            // 启动时（离屏、不可见）预热托盘菜单渲染管线：
            // 在全新 XamlRoot 上第一次实现 MenuFlyout 时，其主题资源
            // 解析得很晚（MenuFlyoutItem 高度/内边距回退到通用度量值），
            // 因此第一次用户触发的右键菜单渲染出更大的条目行；
            // 之后每个菜单读取已预热的缓存并正常渲染。在启动时实现一个菜单
            // （与 ShowTrayMenu 相同的显示/隐藏舞步，置于离屏 0×0 位置）把冷缓存
            // 开销移出用户的第一次点击。
            _dispatcherQueue?.TryEnqueue(WarmUpTrayMenu);
        }

        /// <summary>
        /// 在托盘宿主的 XamlRoot 上、离屏 0×0 位置显示一次托盘菜单，
        /// 并在下一个 dispatcher 周期关闭它（完全实现：模板 + 主题
        /// 资源都已解析）。尽力而为 — 此处的失败绝不能影响启动。
        /// </summary>
        private void WarmUpTrayMenu()
        {
            try
            {
                if (_trayHost is null)
                {
                    return;
                }

                var host = _trayHost;
                var hostHwnd = WinRT.Interop.WindowNative.GetWindowHandle(host);
                // 离屏 0×0 宿主位置 — 即使 popup 实现期间也什么都不显示。
                NativeHelper.SetWindowPos(hostHwnd, IntPtr.Zero, -30000, -30000, 0, 0,
                    NativeHelper.SWP_NOZORDER | NativeHelper.SWP_NOACTIVATE);
                host.AppWindow.Show(false);

                var warmMenu = BuildTrayMenu();
                warmMenu.ShowAt((Grid)host.Content,
                    new FlyoutShowOptions { Position = new Windows.Foundation.Point(0, 0) });

                _dispatcherQueue?.TryEnqueue(() =>
                {
                    try
                    {
                        warmMenu.Hide();
                        host.AppWindow.Hide();
                        // 经典托盘怪癖（见 ShowTrayMenu）：清除 shell 的
                        // 菜单打开状态，使后续不会有游离的 WM_CONTEXTMENU。
                        NativeHelper.PostMessage(hostHwnd, NativeHelper.WM_NULL, IntPtr.Zero, IntPtr.Zero);
                    }
                    catch
                    {
                        try { host.AppWindow.Hide(); } catch { }
                    }
                });
            }
            catch
            {
                try { _trayHost?.AppWindow.Hide(); } catch { }
            }
        }

        private void OnKeyboardEvent(object? sender, GlobalKeyboardHookEventArgs e)
        {
            const int VK_VOLUME_MUTE = 0xAD;
            const int VK_VOLUME_DOWN = 0xAE;
            const int VK_VOLUME_UP = 0xAF;
            const int VK_MEDIA_NEXT_TRACK = 0xB0;
            const int VK_MEDIA_PREV_TRACK = 0xB1;
            const int VK_MEDIA_STOP = 0xB2;
            const int VK_MEDIA_PLAY_PAUSE = 0xB3;
            const int VK_CAPITAL = 0x14;
            const int VK_NUMLOCK = 0x90;
            const int VK_SCROLL = 0x91;
            const int VK_INSERT = 0x2D;

            if (e.State is not (KeyboardState.KeyUp or KeyboardState.SysKeyUp))
            {
                return;
            }

            // 媒体 / 音量键立即触发 MEDIA flyout（无防抖 — 打开路径会就地刷新，
            // 重复触发只是重置停留计时；这里的防抖正是以前音量键按下时 flyout
            // 感觉迟缓的原因）。同一个低级键盘钩子喂给两个 flyout；这些 VK
            // 永远不会到达下方的锁定键路径。
            switch (e.KeyboardData.VirtualCode)
            {
                case VK_VOLUME_MUTE:
                case VK_VOLUME_DOWN:
                case VK_VOLUME_UP:
                case VK_MEDIA_NEXT_TRACK:
                case VK_MEDIA_PREV_TRACK:
                case VK_MEDIA_STOP:
                case VK_MEDIA_PLAY_PAUSE:
                    _dispatcherQueue?.TryEnqueue(ShowMediaFlyoutGuarded);
                    return;
            }

            // 只在按键抬起时反应（与参考实现相同）— 切换状态 bit 由系统在
            // 按键释放后更新，因此 GetKeyState 查询在下方 dispatcher 回调中
            // 执行，即钩子回调已经返回之后（绝不要在钩子内创建或显示窗口）。
            // keyName 是稳定的按键 id；显示文本每次显示时本地化。
            string? keyName = e.KeyboardData.VirtualCode switch
            {
                VK_CAPITAL => "CapsLock",
                VK_NUMLOCK => "NumLock",
                VK_SCROLL => "ScrollLock",
                VK_INSERT => "Insert",
                _ => null
            };

            if (keyName is null)
            {
                return;
            }

            int vkCode = e.KeyboardData.VirtualCode;
            _dispatcherQueue?.TryEnqueue(() =>
            {
                if (FullscreenDetector.IsFullscreenApplicationRunning())
                {
                    return;
                }

                // 各 flyout 的启用开关（浮动指示器设置页），实时读取。
                bool enabled = keyName switch
                {
                    "CapsLock" => SettingsContext.CapsLockEnabled,
                    "NumLock" => SettingsContext.NumLockEnabled,
                    "ScrollLock" => SettingsContext.ScrollLockEnabled,
                    _ => SettingsContext.InsertEnabled
                };
                if (!enabled)
                {
                    return;
                }

                bool isOn = keyName == "Insert" || (NativeHelper.GetKeyState(vkCode) & 1) != 0;
                LockFlyoutWindow.ShowLockFlyout(keyName, isOn);
            });
        }

        /// <summary>
        /// 系统操作指示器触发：蓝牙 / Wi-Fi 无线设备状态改变。
        /// 与媒体 flyout 相同的显示时守护模式 — 守护条件在 dispatcher 上
        /// 评估，绝不在无线设备事件回调内；各类型的启用开关实时读取。
        /// </summary>
        private void OnRadioStateChanged(string radioKey, bool isOn) =>
            _dispatcherQueue?.TryEnqueue(() =>
            {
                try
                {
                    bool enabled = radioKey switch
                    {
                        "Bluetooth" => SettingsContext.BluetoothEnabled,
                        "Wifi" => SettingsContext.WifiEnabled,
                        _ => false
                    };
                    if (!enabled || FullscreenDetector.IsFullscreenApplicationRunning())
                    {
                        return;
                    }

                    SystemFlyoutWindow.ShowSystemFlyout(radioKey, isOn);
                }
                catch
                {
                    // flyout 失败绝不能从事件路径拖垮应用。
                }
            });

        /// <summary>
        /// 媒体 flyout 触发（见 OnKeyboardEvent）：钩子返回后立即在 dispatcher 上
        /// 触发 — 无防抖。守护条件（设置 + 全屏 + 活动会话）
        /// 在显示时评估，绝不在钩子回调内。
        /// </summary>
        private void ShowMediaFlyoutGuarded()
        {
            try
            {
                if (!SettingsContext.MediaIndicatorEnabled ||
                    FullscreenDetector.IsFullscreenApplicationRunning() ||
                    MediaSessionService.Instance.Session is null)
                {
                    return;
                }

                MediaFlyoutWindow.ShowMediaFlyout();
            }
            catch
            {
                // flyout 失败绝不能从钩子路径拖垮应用。
            }
        }

        /// <summary>
        /// 曲目切换指示器触发：SMTC 媒体属性变化（新曲目）。
        /// 与媒体 flyout 相同的显示时守护模式。
        /// </summary>
        private void ShowSwitchFlyoutGuarded()
        {
            try
            {
                if (!SettingsContext.SwitchIndicatorEnabled ||
                    FullscreenDetector.IsFullscreenApplicationRunning() ||
                    MediaSessionService.Instance.Session is null)
                {
                    return;
                }

                MediaSwitchFlyoutWindow.ShowSwitchFlyout();
            }
            catch
            {
                // flyout 失败绝不能拖垮应用。
            }
        }

        // 右键点击托盘图标：WinUIEx 从其 WndProc 回调调用此处。
        // 不要在这里设置 args.Flyout — WinUIEx 内置的 ShowFlyout 依赖
        // Shell_NotifyIconGetRect，对于任务栏溢出区的图标它会静默失败
        // （在 Windows 11 上即使固定图标也可能不可靠），
        // 菜单将永远不出现。因此改为推迟到 dispatcher，由我们自己
        // 显示 WinUI MenuFlyout，锚定在当前光标位置。
        private void OnTrayContextMenu(TrayIcon sender, TrayIconEventArgs args)
        {
            _dispatcherQueue?.TryEnqueue(ShowTrayMenu);
        }

        private void OnTraySelected(TrayIcon sender, TrayIconEventArgs args)
        {
            // 绝不在 WndProc 回调内创建/显示窗口（否则会触发致命的
            // STATUS_FATAL_USER_CALLBACK_EXCEPTION）— 推迟到 dispatcher，
            // 与键盘钩子相同的规则。
            _dispatcherQueue?.TryEnqueue(OpenSettings);
        }

        /// <summary>
        /// 在光标位置显示托盘上下文菜单（WinUI MenuFlyout）。所有 XAML
        /// 工作都在 dispatcher 上运行 — 绝不在托盘 WndProc 回调内。
        /// </summary>
        private void ShowTrayMenu()
        {
            try
            {
                if (_trayHost is null)
                {
                    _trayHost = CreateTrayHost();
                }

                NativeHelper.GetCursorPos(out var cursor);
                var hostHwnd = WinRT.Interop.WindowNative.GetWindowHandle(_trayHost);
                _trayHost.AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(cursor.X, cursor.Y, 0, 0));
                // WinUI 可能把 AppWindow 尺寸钳制到非零最小值 — 在原生层面强制 0x0，
                // 使宿主没有可供 DWM 绘制阴影/边框的像素。
                NativeHelper.SetWindowPos(hostHwnd, IntPtr.Zero, cursor.X, cursor.Y, 0, 0,
                    NativeHelper.SWP_NOZORDER | NativeHelper.SWP_NOACTIVATE);
                _trayHost.AppWindow.Show(false);

                // Win32 托盘菜单规则：菜单必须在其窗口为前台窗口时显示。
                // 从未激活的窗口打开的 flyout 会立即消失，
                // 且 shell 会不断重发 WM_CONTEXTMENU（事件循环）。
                NativeHelper.SetForegroundWindow(hostHwnd);

                // MenuFlyout 每次显示时全新构建：flyout 关闭后仍保留其先前的
                // XamlRoot 关联，而隐藏/重新显示宿主窗口会更换那个 XamlRoot —
                // 复用的 flyout 在第二次打开时会抛出"已关联到不同的 XamlRoot"。
                var menu = BuildTrayMenu();
                // 现在就捕获宿主：到 Closed 触发时字段可能已经没了
                // （例如 ExitApp 在菜单打开时关闭宿主）— 在那里解引用字段
                // 曾导致 NullReferenceException。
                var host = _trayHost;
                menu.Closed += (_, _) =>
                {
                    try
                    {
                        host?.AppWindow.Hide();
                        // 经典托盘怪癖：WM_NULL 让 shell 清除其
                        // "上下文菜单已打开"状态，从而停止重发 WM_CONTEXTMENU。
                        NativeHelper.PostMessage(hostHwnd, NativeHelper.WM_NULL, IntPtr.Zero, IntPtr.Zero);
                    }
                    catch { }
                };

                // 一个 dispatcher 周期，使宿主窗口的内容加载（XamlRoot 变得
                // 可用）之后再在锚点位置显示 flyout。
                _dispatcherQueue?.TryEnqueue(() =>
                {
                    try
                    {
                        menu.ShowAt(
                            (Grid)host.Content,
                            new FlyoutShowOptions { Position = new Windows.Foundation.Point(0, 0) });
                    }
                    catch
                    {
                        // flyout 自身失败绝不能拖垮应用。
                        try { host?.AppWindow.Hide(); } catch { }
                    }
                });
            }
            catch
            {
                // 绝不让托盘菜单失败从其 WndProc 路径崩溃应用。
            }
        }

        /// <summary>
        /// 构建全新的托盘上下文菜单（打开设置 / 退出）及其点击处理程序。
        /// FontFamily 被显式固定：flyout 承载在从不激活的 0x0 托盘宿主窗口上，
        /// 其 XamlRoot 无法解析默认的
        /// ContentControlThemeFontFamily（Segoe UI Variable Display 链），
        /// 会回退到旧版默认字体。
        /// </summary>
        private static readonly Microsoft.UI.Xaml.Media.FontFamily TrayMenuFont =
            new("Segoe UI Variable Display Text, Segoe UI, Microsoft YaHei UI");

        private static MenuFlyout BuildTrayMenu()
        {
            var menu = new MenuFlyout();

            var settingsItem = new MenuFlyoutItem { Text = LocalizationService.T("TrayOpenSettings"), FontFamily = TrayMenuFont };
            settingsItem.Icon = new FontIcon { Glyph = "\uE713" };
            settingsItem.Click += (_, _) => App.Current.OpenSettings();
            menu.Items.Add(settingsItem);

            menu.Items.Add(new MenuFlyoutSeparator());

            var exitItem = new MenuFlyoutItem { Text = LocalizationService.T("TrayExit"), FontFamily = TrayMenuFont };
            exitItem.Icon = new FontIcon { Glyph = "\uEA39" };
            exitItem.Click += (_, _) => App.Current.ExitApp();
            menu.Items.Add(exitItem);

            return menu;
        }

        /// <summary>
        /// 1x1 无边框置顶窗口，仅用作 XAML 宿主，把托盘菜单 flyout
        /// 锚定在光标位置。不在切换器中显示，从不激活 — 菜单自己的
        /// popup 处理焦点和轻量关闭。
        /// </summary>
        private static Window CreateTrayHost()
        {
            var host = new Window();
            host.Content = new Grid();
            host.AppWindow.IsShownInSwitchers = false;
            if (host.AppWindow.Presenter is OverlappedPresenter presenter)
            {
                presenter.SetBorderAndTitleBar(false, false);
                presenter.IsAlwaysOnTop = true;
                presenter.IsResizable = false;
            }
            // 0x0 窗口（WinUIEx TrayIcon 同样如此）：没有像素的话，
            // DWM 就没有可渲染阴影或边框的对象。
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(host);
            NativeHelper.SetWindowLongPtr(hwnd, NativeHelper.GWL_STYLE, new IntPtr((long)NativeHelper.WS_POPUP));
            var exStyle = NativeHelper.GetWindowLongPtr(hwnd, NativeHelper.GWL_EXSTYLE).ToInt64();
            exStyle |= NativeHelper.WS_EX_TRANSPARENT | NativeHelper.WS_EX_TOPMOST
                     | NativeHelper.WS_EX_TOOLWINDOW | NativeHelper.WS_EX_NOACTIVATE;
            NativeHelper.SetWindowLongPtr(hwnd, NativeHelper.GWL_EXSTYLE, new IntPtr(exStyle));

            // 在无边框样式之上再移除 DWM 绘制的阴影和边框。
            var ncrp = NativeHelper.DWMNCRP_DISABLED;
            NativeHelper.DwmSetWindowAttribute(hwnd, NativeHelper.DWMWA_NCRENDERING_POLICY, ref ncrp, sizeof(int));
            var borderColor = NativeHelper.DWMWA_COLOR_NONE;
            NativeHelper.DwmSetWindowAttribute(hwnd, NativeHelper.DWMWA_BORDER_COLOR, ref borderColor, sizeof(int));

            return host;
        }

        private void OpenSettings()
        {
            Views.SettingsWindow.ShowSettingsWindow();
        }

        private void ExitApp()
        {
            _keyboardHook?.Dispose();
            _trayIcon?.Dispose();
            _trayHost?.Close();
            MediaSessionService.Instance.Uninitialize();
            SystemRadioService.Instance.RadioStateChanged -= OnRadioStateChanged;
            SystemRadioService.Instance.Uninitialize();
            Views.SettingsWindow.CloseSettingsWindow();
            Application.Current.Exit();
        }
    }
}
