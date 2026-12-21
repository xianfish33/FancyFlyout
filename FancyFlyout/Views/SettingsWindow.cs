using FancyFlyout.Helper;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using System;
using Windows.Foundation;
using Windows.Graphics;
using WinUIEx;
using WinUIEx.Messaging;

namespace FancyFlyout.Views
{
    /// <summary>设置窗口</summary>
    public class SettingsWindow
    {
        public static event TypedEventHandler<object, WindowActivatedEventArgs>? WindowActivated;

        /// <summary>取色器初始化所需的原生句柄（General 页需要）</summary>
        public static IntPtr WindowHandle => _window is not null ? WinRT.Interop.WindowNative.GetWindowHandle(_window) : IntPtr.Zero;

        private static WindowEx? _window;
        private static WindowMessageMonitor? _messageMonitor;

        private const uint WM_NCRBUTTONUP = 0x00A5;
        private const nint HTCAPTION = 2;

        private SettingsWindow() { }

        public static void ShowSettingsWindow()
        {
            if (_window is null)
            {
                InitializeWindow();
            }

            // 从托盘首次显示：本进程此前从未显示过 XAML 窗口（无窗口的后台应用，XAML 环境在这第一次调用时才惰性初始化），
            // 而在同一个 dispatcher 周期内激活一个刚创建的窗口会让它不可见；
            // 下一次 Activate() 才有效（表现为"第一次托盘点击无反应，第二次才打开"）
            // 把激活推迟一个 dispatcher 周期，使每次显示都遵循创建 →（泵消息）→ 激活的顺序。
            var window = _window;
            window?.DispatcherQueue.TryEnqueue(() =>
            {
                try
                {
                    window.Activate();
                }
                catch
                {
                    // 激活失败绝不能从托盘路径崩溃应用
                }
            });
        }

        public static void CloseSettingsWindow() => _window?.Close();

        /// <summary>
        /// 语言变化后重新应用本地化的窗口标题（以及根页面 chrome），不重建窗口
        /// </summary>
        public static void UpdateTitle()
        {
            if (_window is null)
            {
                return;
            }
            var title = FancyFlyout.Services.LocalizationService.T("SettingsWindowTitle");
            _window.AppWindow.Title = title;
            if (_window.Content is Settings.SettingsRootPage root)
            {
                root.Title = title;
                root.UpdateLocalizedTexts();
            }
        }

        private static void InitializeWindow()
        {
            _window = new WindowEx
            {
                MinHeight = 500,
                MinWidth = 500,
                ExtendsContentIntoTitleBar = true,
                SystemBackdrop = new MicaBackdrop()
            };

            _window.Content = new Settings.SettingsRootPage(_window) { Title = FancyFlyout.Services.LocalizationService.T("SettingsWindowTitle") };
            _window.AppWindow.Title = FancyFlyout.Services.LocalizationService.T("SettingsWindowTitle");
            _window.AppWindow.SetIcon("Assets\\TrayIcon.ico");   // 任务栏 / alt-tab 图标
            _window.AppWindow.Resize(new SizeInt32(720, 640));
            _window.AppWindow.TitleBar.SetDragRectangles([new RectInt32(0, 0, _window.AppWindow.ClientSize.Width, 48)]);

            _window.Activated += Window_Activated;
            _window.Closed += SettingsWindow_Closed;

            // 接管标题栏右键：WM_NCRBUTTONUP（HTCAPTION）被拦截并标记 Handled
            // 使 DefWindowProc 永不显示 Win32 系统菜单
            // 改为在光标处显示 WinUI MenuFlyout
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(_window);
            _messageMonitor = new WindowMessageMonitor(hwnd);
            _messageMonitor.WindowMessageReceived += TitleBarMessageReceived;
        }

        private static void TitleBarMessageReceived(object? sender, WindowMessageEventArgs args)
        {
            if (args.Message.MessageId != WM_NCRBUTTONUP || (nint)args.Message.WParam != HTCAPTION)
            {
                return;
            }

            var window = _window;
            if (window is null)
            {
                return;
            }

            // 完全抑制 Win32 系统菜单
            args.Handled = true;

            // 光标 → 客户区坐标 → FlyoutShowOptions 用的 DIP
            NativeHelper.GetCursorPos(out var cursor);
            var client = cursor;
            NativeHelper.ScreenToClient(args.Message.Hwnd, ref client);
            var scale = window.GetDpiForWindow() / 96d;

            var presenter = window.AppWindow.Presenter as OverlappedPresenter;
            bool maximized = presenter?.State == OverlappedPresenterState.Maximized;

            // 每次显示全新构建：flyout 关闭后保留其 XamlRoot 关联，无法再次显示
            var menuFont = new FontFamily("Segoe UI Variable Display Text, Segoe UI, Microsoft YaHei UI");
            var menu = new MenuFlyout();

            var maxItem = new MenuFlyoutItem
            {
                Text = maximized ? FancyFlyout.Services.LocalizationService.T("TitleRestore") : FancyFlyout.Services.LocalizationService.T("TitleMaximize"),
                Icon = new FontIcon { Glyph = maximized ? "\uE923" : "\uE922", FontSize = 12 },
                FontFamily = menuFont
            };
            maxItem.Click += (_, _) =>
            {
                if (presenter is null)
                {
                    return;
                }
                if (maximized)
                {
                    presenter.Restore();
                }
                else
                {
                    presenter.Maximize();
                }
            };
            AddAccelerator(maxItem,
                Windows.System.VirtualKeyModifiers.Windows,
                maximized ? Windows.System.VirtualKey.Down : Windows.System.VirtualKey.Up);
            // 显示的文本内容
            maxItem.KeyboardAcceleratorTextOverride = maximized ? "Win+↓" : "Win+↑";
            menu.Items.Add(maxItem);

            var minItem = new MenuFlyoutItem
            {
                Text = FancyFlyout.Services.LocalizationService.T("TitleMinimize"),
                Icon = new FontIcon { Glyph = "\uE921", FontSize = 12 },
                FontFamily = menuFont
            };
            minItem.Click += (_, _) => presenter?.Minimize();
            AddAccelerator(minItem, Windows.System.VirtualKeyModifiers.Windows, Windows.System.VirtualKey.Down);
            minItem.KeyboardAcceleratorTextOverride = "Win+↓";
            menu.Items.Add(minItem);

            menu.Items.Add(new MenuFlyoutSeparator());

            var closeItem = new MenuFlyoutItem
            {
                Text = FancyFlyout.Services.LocalizationService.T("TitleClose"),
                Icon = new FontIcon { Glyph = "\uE8BB", FontSize = 12 },
                FontFamily = menuFont
            };
            closeItem.Click += (_, _) => window.Close();
            AddAccelerator(closeItem, Windows.System.VirtualKeyModifiers.Menu, Windows.System.VirtualKey.F4);
            closeItem.KeyboardAcceleratorTextOverride = "Alt+F4";
            menu.Items.Add(closeItem);

            window.DispatcherQueue.TryEnqueue(() =>
            {
                if (_window is null || window.Content is not FrameworkElement root)
                {
                    return;
                }
                try
                {
                    menu.ShowAt(root, new FlyoutShowOptions
                    {
                        Position = new Point(client.X / scale, client.Y / scale)
                    });
                }
                catch
                {
                    // 绝不让窗口过程因菜单崩溃
                }
            });
        }

        /// <summary>MenuFlyoutItem 上的键盘快捷键渲染为右对齐提示，并在菜单打开期间触发该条目</summary>
        private static void AddAccelerator(Microsoft.UI.Xaml.Controls.MenuFlyoutItem item,
            Windows.System.VirtualKeyModifiers modifiers, Windows.System.VirtualKey key)
        {
            item.KeyboardAccelerators.Add(new Microsoft.UI.Xaml.Input.KeyboardAccelerator
            {
                Modifiers = modifiers,
                Key = key
            });
        }

        private static void Window_Activated(object sender, WindowActivatedEventArgs args) => WindowActivated?.Invoke(sender, args);

        private static void SettingsWindow_Closed(object sender, WindowEventArgs args)
        {
            if (_window is null)
            {
                return;
            }

            _window.Activated -= Window_Activated;
            _window.Closed -= SettingsWindow_Closed;
            if (_messageMonitor is not null)
            {
                _messageMonitor.WindowMessageReceived -= TitleBarMessageReceived;
                _messageMonitor.Dispose();
                _messageMonitor = null;
            }
            _window.Content = null;
            _window = null;
        }
    }
}
