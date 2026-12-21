using System;
using System.Runtime.InteropServices;

namespace FancyFlyout.Helper
{
    internal static class FullscreenDetector
    {
        private enum QUERY_USER_NOTIFICATION_STATE
        {
            QUNS_NOT_PRESENT = 1,
            QUNS_BUSY = 2,
            QUNS_RUNNING_D3D_FULL_SCREEN = 3,
            QUNS_PRESENTATION_MODE = 4,
            QUNS_ACCEPTS_NOTIFICATIONS = 5,
            QUNS_QUIET_TIME = 6,
            QUNS_APP = 7
        }

        [DllImport("shell32.dll")]
        private static extern int SHQueryUserNotificationState(out QUERY_USER_NOTIFICATION_STATE pquns);

        /// <summary>
        /// 检查当前是否有 DirectX 独占全屏的应用程序或游戏正在运行。
        /// </summary>
        /// <returns>如果有全屏 DirectX 应用正在运行则返回 true；否则返回 false（失败时同样返回 false）</returns>
        public static bool IsFullscreenApplicationRunning()
        {
            try
            {
                int result = SHQueryUserNotificationState(out var state);
                return result == 0 && state == QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
