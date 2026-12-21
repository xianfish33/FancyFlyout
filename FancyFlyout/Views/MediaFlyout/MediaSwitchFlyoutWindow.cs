using FancyFlyout.Helper;
using Microsoft.UI;
using Microsoft.UI.Content;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml.Hosting;
using System;
using System.Runtime.InteropServices;

namespace FancyFlyout.Views.MediaFlyout
{
    /// <summary>
    /// 曲目切换通告胶囊：独立 Win32 窗口 + XAML island
    /// 以 <see cref="MediaFlyoutMode.TrackSwitch"/> 模式承载一个 <see cref="MediaFlyoutRootPage"/>
    /// TOPMOST + NOACTIVATE + TOOLWINDOW + NOREDIRECTIONBITMAP
    /// </summary>
    public static class MediaSwitchFlyoutWindow
    {
        private const string WindowClassName = "FancyFlyout_MediaSwitch";
        private const int BaseHeight = 72;
        private static readonly NativeHelper.WndProc _delegateWindowProc = WindowProc;
        private static NativeHelper.WNDCLASSEX _windowClass;
        private static ushort _regResult;

        private static AppWindow? _appWindow;
        private static MediaFlyoutRootPage? _rootPage;

        public static void ShowSwitchFlyout()
        {
            if (_appWindow == null)
            {
                InitializeWindow();
            }

            _rootPage?.OpenSwitchFlyout();
        }

        public static void ForceHide()
        {
            _rootPage?.ForceHide(animate: false);
        }

        private static void InitializeWindow()
        {
            if (_regResult == 0)
            {
                _regResult = CreateWindowClass();
            }

            CalculateWindowPosition(BaseHeight, out int x, out int y, out int scaledWidth, out int scaledHeight);

            var windowHwnd = NativeHelper.CreateWindowEx(
                NativeHelper.WS_EX_TRANSPARENT | NativeHelper.WS_EX_TOPMOST | NativeHelper.WS_EX_NOACTIVATE | NativeHelper.WS_EX_TOOLWINDOW | NativeHelper.WS_EX_NOREDIRECTIONBITMAP,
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

        private static ushort CreateWindowClass()
        {
            _windowClass = new()
            {
                cbSize = Marshal.SizeOf(typeof(NativeHelper.WNDCLASSEX)),
                style = (int)(NativeHelper.CS_HREDRAW | NativeHelper.CS_VREDRAW),
                hbrBackground = IntPtr.Zero,   // 空背景 — 背景材质（或页面绘制的回退）充当背景
                cbClsExtra = 0,
                cbWndExtra = 0,
                hInstance = Marshal.GetHINSTANCE(App.Current.GetType().Module),
                hIcon = IntPtr.Zero,
                hCursor = IntPtr.Zero,
                lpszMenuName = string.Empty,
                lpszClassName = WindowClassName,
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_delegateWindowProc),
                hIconSm = IntPtr.Zero
            };
            return NativeHelper.RegisterClassEx(ref _windowClass);
        }

        private static void WinUIHost(WindowId windowId)
        {
            var xamlSource = new DesktopWindowXamlSource();
            xamlSource.Initialize(windowId);
            xamlSource.SiteBridge.ResizePolicy = ContentSizePolicy.ResizeContentToParentWindow;
            _rootPage = new MediaFlyoutRootPage(xamlSource, windowId, MediaFlyoutMode.TrackSwitch);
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

        private static void CalculateWindowPosition(int height, out int x, out int y, out int scaledWidth, out int scaledHeight)
        {
            var workArea = NativeHelper.GetWorkAreaFromPoint(out var dpiX, out var dpiY);
            double dpiScaleY = dpiY / 96.0;   // 96 是默认 DPI（100% 缩放）

            scaledWidth = workArea.Width;
            scaledHeight = (int)Math.Ceiling(height * dpiScaleY);

            x = workArea.X;
            y = workArea.Y + workArea.Height - scaledHeight;
        }
    }
}
