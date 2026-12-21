using FancyFlyout.Helper;
using Microsoft.UI;
using Microsoft.UI.Content;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml.Hosting;
using System;
using System.Runtime.InteropServices;

namespace FancyFlyout.Views.SimpleFlyout
{
    /// <summary>
    /// 简单胶囊指示器 Win32 窗口外壳的抽象实例基类
    /// </summary>
    public abstract class SimpleFlyoutWindow
    {
        private static readonly NativeHelper.WndProc _delegateWindowProc = WindowProc;

        private NativeHelper.WNDCLASSEX _windowClass;
        private ushort _regResult;

        private AppWindow? _appWindow;
        private SimpleIndicatorRootPage? _rootPage;

        private readonly string _windowClassName;

        /// <summary>指示器的全局"持续显示"开关（每次触发时实时读取）</summary>
        protected abstract bool ContinuousDisplayEnabled { get; }

        /// <summary>创建承载在此窗口 XAML island 中的页面</summary>
        protected abstract SimpleIndicatorRootPage CreateRootPage(DesktopWindowXamlSource xamlSource, WindowId windowId);

        protected SimpleFlyoutWindow(string windowClassName)
        {
            _windowClassName = windowClassName;
        }

        /// <summary>
        /// 本指示器的一次触发：启用"持续显示"时可见胶囊就地刷新
        /// 否则强制隐藏任何先前的胶囊，并在首次使用时创建窗口
        /// </summary>
        public void ShowTrigger(string keyName, bool isOn)
        {
            // "持续显示"：胶囊可见时的触发就地刷新它
            // 绝不能运行显示前重置，否则页面将永远看不到可见窗口，
            // 持续分支也就无法触发。
            bool continuousRefresh = ContinuousDisplayEnabled
                && _appWindow is { } window && window.IsVisible;
            if (!continuousRefresh)
            {
                _rootPage?.ForceHide(animate: false);
            }

            if (_appWindow == null)
            {
                InitializeWindow();
            }

            _rootPage?.Open(keyName, isOn);
        }

        private void InitializeWindow()
        {
            if (_regResult == 0)
            {
                _regResult = CreateWindowClass();
            }

            CalculateWindowPosition(BaseWidth, BaseHeight, out int x, out int y, out int scaledWidth, out int scaledHeight);

            var windowHwnd = NativeHelper.CreateWindowEx(
                NativeHelper.WS_EX_TRANSPARENT | NativeHelper.WS_EX_TOPMOST | NativeHelper.WS_EX_NOACTIVATE | NativeHelper.WS_EX_NOREDIRECTIONBITMAP,
                _regResult,
                string.Empty,
                NativeHelper.WS_POPUP,
                x, y, scaledWidth, scaledHeight,
                IntPtr.Zero,
                IntPtr.Zero,
                _windowClass.hInstance,
                IntPtr.Zero);

            if (windowHwnd == 0)
            {
                return;
            }

            var windowId = Win32Interop.GetWindowIdFromWindow(windowHwnd);
            _appWindow = AppWindow.GetFromWindowId(windowId);

            WinUIHost(windowId);
        }

        /// <summary>初始的离屏尺寸（页面每次打开时都会为窗口定尺寸）</summary>
        private const int BaseWidth = 200;
        private const int BaseHeight = 42;

        private ushort CreateWindowClass()
        {
            _windowClass = new()
            {
                cbSize = Marshal.SizeOf(typeof(NativeHelper.WNDCLASSEX)),
                style = (int)(NativeHelper.CS_HREDRAW | NativeHelper.CS_VREDRAW),
                hbrBackground = IntPtr.Zero,   // 空背景：背景材质（或页面绘制的回退）充当背景
                cbClsExtra = 0,
                cbWndExtra = 0,
                hInstance = Marshal.GetHINSTANCE(App.Current.GetType().Module),
                hIcon = IntPtr.Zero,
                hCursor = IntPtr.Zero,
                lpszMenuName = string.Empty,
                lpszClassName = _windowClassName,
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_delegateWindowProc),
                hIconSm = IntPtr.Zero
            };
            return NativeHelper.RegisterClassEx(ref _windowClass);
        }

        private void WinUIHost(WindowId windowId)
        {
            var xamlSource = new DesktopWindowXamlSource();
            xamlSource.Initialize(windowId);
            xamlSource.SiteBridge.ResizePolicy = ContentSizePolicy.ResizeContentToParentWindow;
            _rootPage = CreateRootPage(xamlSource, windowId);
            xamlSource.Content = _rootPage;
        }

        private static IntPtr WindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            switch (msg)
            {
                case NativeHelper.WM_DESTROY:
                    NativeHelper.DestroyWindow(hWnd);
                    break;
            }
            return NativeHelper.DefWindowProc(hWnd, msg, wParam, lParam);
        }

        private static void CalculateWindowPosition(int width, int height, out int x, out int y, out int scaledWidth, out int scaledHeight)
        {
            var workArea = NativeHelper.GetWorkAreaFromPoint(out var dpiX, out var dpiY);
            double dpiScaleX = dpiX / 96.0;   // 96 是默认 DPI（100% 缩放）
            double dpiScaleY = dpiY / 96.0;

            // 向上取整让窗口边缘落在整数物理像素上
            // （半像素的窗口边界会劣化圆角渲染）
            scaledWidth = (int)Math.Ceiling(width * dpiScaleX);
            scaledHeight = (int)Math.Ceiling(height * dpiScaleY);

            x = workArea.X + (workArea.Width - scaledWidth) / 2;
            y = workArea.Y + workArea.Height - scaledHeight;
        }
    }
}
