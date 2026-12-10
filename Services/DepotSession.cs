using DepotDownloader;

namespace BF6_Voice_Switcher
{
    /// <summary>
    /// 进程内 DepotDownloader 会话状态（登录后在多次下载间复用）。
    /// </summary>
    internal static class DepotSession
    {
        public static bool IsLoggedIn { get; private set; }

        public static bool IsAlive => IsLoggedIn && ContentDownloader.IsLoggedOn;

        public static void MarkLoggedIn()
        {
            IsLoggedIn = ContentDownloader.IsLoggedOn;
        }

        public static void Logout()
        {
            try
            {
                ContentDownloader.ShutdownSteam3();
            }
            catch
            {
                // 忽略断开异常
            }

            IsLoggedIn = false;
        }
    }
}