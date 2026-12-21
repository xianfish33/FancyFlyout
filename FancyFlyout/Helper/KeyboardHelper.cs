using System;
using System.Runtime.InteropServices;

namespace FancyFlyout.Helper
{
    public static class KeyboardHelper
    {
        /// <summary>
        /// KBDLLHOOKSTRUCT
        /// 低级键盘钩子在 lParam 中接收到的结构布局。
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        internal struct LowLevelKeyboardInputEvent
        {
            public int VirtualCode;
            public int HardwareScanCode;
            public int Flags;
            public int TimeStamp;
            public IntPtr AdditionalInformation;
        }
    }
}
