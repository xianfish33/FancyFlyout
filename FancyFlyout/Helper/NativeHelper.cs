using System;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Windows.Graphics;

namespace FancyFlyout.Helper
{
    /// <summary>
    /// 用于锁定键 flyout 的 P/Invoke 接口
    /// Win32 弹出式窗口创建（WS_EX_NOREDIRECTIONBITMAP island 管线）
    /// 按显示器 DPI 的工作区查询、低级键盘钩子、切换状态查询、全屏应用检测器
    /// </summary>
    public static class NativeHelper
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        internal static extern IntPtr LoadLibrary(string lpFileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        internal static extern bool FreeLibrary(IntPtr hModule);


        internal const int WH_KEYBOARD_LL = 13;

        internal delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Auto, CallingConvention = CallingConvention.StdCall, SetLastError = true)]
        internal static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, int dwThreadId);

        [DllImport("user32.dll", CharSet = CharSet.Auto, CallingConvention = CallingConvention.StdCall, SetLastError = true)]
        internal static extern bool UnhookWindowsHookEx(IntPtr idHook);

        [DllImport("user32.dll", CharSet = CharSet.Auto, CallingConvention = CallingConvention.StdCall, SetLastError = true)]
        internal static extern IntPtr CallNextHookEx(IntPtr idHook, int nCode, IntPtr wParam, IntPtr lParam);


        [DllImport("user32.dll")]
        internal static extern bool GetCursorPos(out PointInt32 lpPoint);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        internal static extern bool ScreenToClient(IntPtr hWnd, ref PointInt32 lpPoint);

        internal const uint WM_NULL = 0x0000;

        [DllImport("user32.dll")]
        internal static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        internal const int GWL_STYLE = -16;
        internal const int GWL_EXSTYLE = -20;

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        internal static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        internal static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        // 禁用合成器在无边框窗口上绘制的系统阴影/边框
        internal const int DWMWA_NCRENDERING_POLICY = 2;
        internal const int DWMNCRP_DISABLED = 2;
        internal const int DWMWA_BORDER_COLOR = 34;
        internal const int DWMWA_COLOR_NONE = unchecked((int)0xFFFFFFFE);

        [DllImport("dwmapi.dll")]
        internal static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        internal const uint SWP_NOSIZE = 0x0001;
        internal const uint SWP_NOMOVE = 0x0002;
        internal const uint SWP_NOZORDER = 0x0004;
        internal const uint SWP_NOACTIVATE = 0x0010;

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

        internal const int MONITOR_DEFAULTTONEAREST = 2;

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        [ResourceExposure(ResourceScope.None)]
        internal static extern bool GetMonitorInfo(IntPtr hmonitor, [In, Out] MonitorInfoEx info);

        [DllImport("Shcore.dll")]
        internal static extern IntPtr GetDpiForMonitor([In] IntPtr hmonitor, [In] int dpiType, [Out] out uint dpiX, [Out] out uint dpiY);

        [DllImport("user32.dll")]
        internal static extern IntPtr MonitorFromPoint(PointInt32 pt, int flags);

        [StructLayout(LayoutKind.Sequential)]
        internal struct Rect
        {
            public int left;
            public int top;
            public int right;
            public int bottom;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto, Pack = 4)]
        internal class MonitorInfoEx
        {
            public int cbSize = Marshal.SizeOf(typeof(MonitorInfoEx));
            public Rect rcMonitor;
            public Rect rcWork;
            public int dwFlags;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public char[] szDevice = new char[32];
        }

        /// <param name="dpiX">显示器的 dpiX</param>
        /// <param name="dpiY">显示器的 dpiY</param>
        /// <param name="point">可选的坐标点，用于获取所在区域</param>
        /// <returns>该坐标点下方（或当前光标所在位置）显示器工作区的 <see cref="RectInt32"/></returns>
        internal static RectInt32 GetWorkAreaFromPoint(out uint dpiX, out uint dpiY, PointInt32? point = null)
        {
            return GetMonitorRectsFromPoint(out dpiX, out dpiY, point).WorkArea;
        }

        /// <param name="dpiX">显示器的 dpiX</param>
        /// <param name="dpiY">显示器的 dpiY</param>
        /// <param name="point">可选的坐标点，用于获取所在区域</param>
        /// <returns>该坐标点下方（或当前光标所在位置）显示器的完整矩形与工作区</returns>
        internal static (RectInt32 Monitor, RectInt32 WorkArea) GetMonitorRectsFromPoint(out uint dpiX, out uint dpiY, PointInt32? point = null)
        {
            if (!point.HasValue)
            {
                GetCursorPos(out var cursorPoint);
                point = cursorPoint;
            }
            IntPtr monitor = MonitorFromPoint(point.Value, MONITOR_DEFAULTTONEAREST);
            MonitorInfoEx info = new();
            GetMonitorInfo(monitor, info);
            GetDpiForMonitor(monitor, 0, out dpiX, out dpiY);   // 获取 MDT_EFFECTIVE_DPI

            var monitorRect = new RectInt32(
                info.rcMonitor.left,
                info.rcMonitor.top,
                info.rcMonitor.right - info.rcMonitor.left,
                info.rcMonitor.bottom - info.rcMonitor.top);
            var workArea = new RectInt32(
                info.rcWork.left,
                info.rcWork.top,
                info.rcWork.right - info.rcWork.left,
                info.rcWork.bottom - info.rcWork.top);
            return (monitorRect, workArea);
        }


        /// <summary>
        /// 低位的 bit 表示切换状态（例如 Caps Lock 已开启）。在钩子返回之后的
        /// dispatcher 回调中查询，此时系统已更新该 bit。
        /// </summary>
        [DllImport("user32.dll")]
        internal static extern short GetKeyState(int nVirtualKey);

        [DllImport("user32.dll")]
        internal static extern uint GetDpiForWindow(IntPtr hWnd);


        internal const uint WS_POPUP = 0x80000000;
        internal const uint WS_EX_TOPMOST = 0x00000008;
        internal const uint WS_EX_TRANSPARENT = 0x00000020;
        internal const uint WS_EX_NOACTIVATE = 0x08000000;
        internal const uint WS_EX_TOOLWINDOW = 0x00000080;
        internal const uint WS_EX_LAYERED = 0x00080000;
        internal const uint WS_EX_NOREDIRECTIONBITMAP = 0x00200000;   // 无重定向表面：island 内容直接合成（合成器可对 XAML 圆角做抗锯齿）

        internal const uint CS_VREDRAW = 1;
        internal const uint CS_HREDRAW = 2;
        internal const uint WM_DESTROY = 2;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        internal struct WNDCLASSEX
        {
            [MarshalAs(UnmanagedType.U4)]
            public int cbSize;
            [MarshalAs(UnmanagedType.U4)]
            public int style;
            public IntPtr lpfnWndProc;
            public int cbClsExtra;
            public int cbWndExtra;
            public IntPtr hInstance;
            public IntPtr hIcon;
            public IntPtr hCursor;
            public IntPtr hbrBackground;
            public string lpszMenuName;
            public string lpszClassName;
            public IntPtr hIconSm;
        }

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool DestroyWindow(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true, EntryPoint = "CreateWindowEx")]
        internal static extern IntPtr CreateWindowEx(
           uint dwExStyle,
           ushort regResult,
           string lpWindowName,
           uint dwStyle,
           int x,
           int y,
           int nWidth,
           int nHeight,
           IntPtr hWndParent,
           IntPtr hMenu,
           IntPtr hInstance,
           IntPtr lpParam);

        [DllImport("user32.dll", SetLastError = true, EntryPoint = "RegisterClassEx", CharSet = CharSet.Auto)]
        internal static extern ushort RegisterClassEx([In] ref WNDCLASSEX lpWndClass);

        internal delegate IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        internal static extern IntPtr DefWindowProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam);

        [DllImport("gdi32.dll")]
        internal static extern IntPtr CreateRoundRectRgn(int x1, int y1, int x2, int y2, int w, int h);

        [DllImport("gdi32.dll")]
        internal static extern IntPtr CreateRectRgn(int x1, int y1, int x2, int y2);

        [DllImport("user32.dll")]
        internal static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);

        [DllImport("gdi32.dll")]
        internal static extern bool DeleteObject(IntPtr hObject);

        /// <summary>
        /// 将 flyout 窗口的鼠标输入限制在胶囊矩形内（区域相对于窗口客户区原点，物理像素）
        /// 区域之外的点完全不属于窗口，因此鼠标输入会确定性地穿透。
        /// </summary>
        internal static void ApplyInputRegion(IntPtr hwnd, RectInt32 relativeRect, int cornerRadiusPx)
        {
            if (hwnd == 0)
            {
                return;
            }

            IntPtr region;
            if (relativeRect.Width <= 0 || relativeRect.Height <= 0)
            {
                region = IntPtr.Zero;   // 空矩形 -> 重置为默认（完整）区域
            }
            else if (cornerRadiusPx > 0)
            {
                region = CreateRoundRectRgn(
                    relativeRect.X, relativeRect.Y,
                    relativeRect.X + relativeRect.Width, relativeRect.Y + relativeRect.Height,
                    cornerRadiusPx, cornerRadiusPx);
            }
            else
            {
                region = CreateRectRgn(
                    relativeRect.X, relativeRect.Y,
                    relativeRect.X + relativeRect.Width, relativeRect.Y + relativeRect.Height);
            }

            if (region == IntPtr.Zero)
            {
                return;
            }

            // 成功时系统拥有该区域（绝不能删除它）；失败时句柄仍归我们所有——释放它
            if (SetWindowRgn(hwnd, region, bRedraw: false) == 0)
            {
                DeleteObject(region);
            }
        }
    }
}
