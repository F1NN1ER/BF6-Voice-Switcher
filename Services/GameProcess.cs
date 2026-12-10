using System.Diagnostics;

namespace BF6_Voice_Switcher
{
    /// <summary>
    /// 检测《战地风云6》主进程是否正在运行，用于在写设置 / 删除配音 / 下载前给出提示，
    /// 避免文件被占用导致失败，或被云存档同步覆盖本地修改。
    /// </summary>
    internal static class GameProcess
    {
        /// <summary>
        /// 游戏主进程名（不含 .exe，比较不区分大小写）。
        /// </summary>
        private static readonly string[] ProcessNames = { "bf6" };

        /// <summary>
        /// 是否有游戏进程正在运行。
        /// </summary>
        public static bool IsRunning()
        {
            foreach (var name in ProcessNames)
            {
                try
                {
                    var processes = Process.GetProcessesByName(name);
                    if (processes.Length == 0)
                    {
                        continue;
                    }

                    foreach (var process in processes)
                    {
                        process.Dispose();
                    }

                    return true;
                }
                catch (Exception ex)
                {
                    AppLog.Warn($"检测游戏进程 {name} 失败：{ex.Message}");
                }
            }

            return false;
        }
    }
}