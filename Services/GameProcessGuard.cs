namespace BF6_Voice_Switcher
{
    /// <summary>操作前检查《战地风云6》是否正在运行（第二步、第三步共用）。</summary>
    internal static class GameProcessGuard
    {
        /// <summary>
        /// 若游戏正在运行则返回提示文本（调用方弹窗并中止），否则返回 null。
        /// </summary>
        public static string? GetRunningWarning(string action)
        {
            if (!GameProcess.IsRunning())
            {
                return null;
            }

            AppLog.Warn($"尝试{action}时检测到游戏正在运行（bf6）。");
            return $"检测到《战地风云6》正在运行（bf6.exe）。\n\n请先完全退出游戏后再{action}，"
                + "否则可能因文件被占用而失败，或因云存档同步覆盖本地设置。";
        }
    }
}
