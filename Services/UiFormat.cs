using System.IO;

namespace BF6_Voice_Switcher.Services
{
    /// <summary>
    /// 与界面展示相关的文件尺寸辅助方法。
    /// </summary>
    internal static class UiFormat
    {
        /// <summary>
        /// 递归统计若干目录下文件的总字节数（读取失败的文件忽略）。
        /// </summary>
        public static long GetTotalSize(IEnumerable<string> directories)
        {
            long total = 0;
            foreach (var dir in directories)
            {
                try
                {
                    foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                    {
                        try
                        {
                            total += new FileInfo(file).Length;
                        }
                        catch
                        {
                            // 忽略单个文件读取失败
                        }
                    }
                }
                catch
                {
                    // 忽略单个目录读取失败
                }
            }

            return total;
        }

        /// <summary>
        /// 把绝对路径显示为相对游戏根目录的形式，便于确认框阅读。
        /// </summary>
        public static string MakeRelativeDisplay(string gameRoot, string path)
        {
            try
            {
                var root = Path.GetFullPath(gameRoot).TrimEnd('\\') + "\\";
                var full = Path.GetFullPath(path);
                return full.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                    ? full.Substring(root.Length)
                    : full;
            }
            catch
            {
                return path;
            }
        }

        /// <summary>把字节数格式化为易读的 B/KB/MB/GB。</summary>
        public static string FormatSize(long bytes)
        {
            if (bytes >= 1024L * 1024 * 1024)
            {
                return $"{bytes / (1024.0 * 1024 * 1024):0.00} GB";
            }

            if (bytes >= 1024L * 1024)
            {
                return $"{bytes / (1024.0 * 1024):0.00} MB";
            }

            if (bytes >= 1024)
            {
                return $"{bytes / 1024.0:0.00} KB";
            }

            return $"{bytes} B";
        }
    }
}