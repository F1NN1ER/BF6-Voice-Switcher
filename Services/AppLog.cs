using System;
using System.IO;
using System.Text;
using System.Threading;

namespace BF6_Voice_Switcher
{
    /// <summary>
    /// 轻量文件日志：写入 %LOCALAPPDATA%\BF6 VoiceSwitcher\logs\app-yyyyMMdd.log。
    /// 任何写日志失败都不会影响主流程（全部吞掉）。
    /// </summary>
    internal static class AppLog
    {
        private static readonly object Gate = new();
        private static readonly string LogDirectory = BuildLogDirectory();

        /// <summary>当前日志目录，便于在错误提示里告知用户去哪里找日志。</summary>
        public static string DirectoryPath => LogDirectory;

        private static string BuildLogDirectory()
        {
            try
            {
                var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrEmpty(baseDir))
                {
                    baseDir = Path.GetTempPath();
                }

                return Path.Combine(baseDir, "BF6 VoiceSwitcher", "logs");
            }
            catch
            {
                return Path.Combine(Path.GetTempPath(), "BF6 VoiceSwitcher", "logs");
            }
        }

        public static void Info(string message) => Write("INFO", message);

        public static void Warn(string message) => Write("WARN", message);

        public static void Error(string message, Exception? ex = null)
            => Write("ERROR", ex == null ? message : message + " | " + Describe(ex));

        private static string Describe(Exception ex)
            => ex.GetType().Name + ": " + ex.Message + Environment.NewLine + ex;

        private static void Write(string level, string message)
        {
            try
            {
                var now = DateTime.Now;
                var line = $"{now:yyyy-MM-dd HH:mm:ss.fff} [{level}] [T{Environment.CurrentManagedThreadId}] {message}{Environment.NewLine}";
                lock (Gate)
                {
                    Directory.CreateDirectory(LogDirectory);
                    var file = Path.Combine(LogDirectory, $"app-{now:yyyyMMdd}.log");
                    File.AppendAllText(file, line, Encoding.UTF8);
                    TrimIfLarge(file);
                }
            }
            catch
            {
                // 日志失败绝不影响主流程
            }
        }

        /// <summary>单个日志文件超过 2 MiB 时，截取最后约 20 万字符，避免无限膨胀。</summary>
        private static void TrimIfLarge(string file)
        {
            try
            {
                var info = new FileInfo(file);
                const long maxBytes = 2 * 1024 * 1024;
                if (info.Length <= maxBytes)
                {
                    return;
                }

                var text = File.ReadAllText(file, Encoding.UTF8);
                const int keepChars = 200_000;
                if (text.Length > keepChars)
                {
                    File.WriteAllText(file, text.Substring(text.Length - keepChars), Encoding.UTF8);
                }
            }
            catch
            {
                // 忽略
            }
        }
    }
}
