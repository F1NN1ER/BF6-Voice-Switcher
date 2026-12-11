using System.IO;
using System.Text;

namespace BF6_Voice_Switcher
{
    /// <summary>
    /// 轻量文件日志：默认写入 %LOCALAPPDATA%\BF6 VoiceSwitcher\logs\app-yyyyMMdd.log。
    /// 正确识别到游戏目录后，会切换到 &lt;游戏根目录&gt;\BF6VoiceSwitcher\logs，并把旧版 AppData 日志迁移过去。
    /// 超过 7 天的历史日志会在进程内首次写日志时自动删除。
    /// 任何写日志失败都不会影响主流程（全部吞掉）。
    /// </summary>
    internal static class AppLog
    {
        private static readonly object Gate = new();

        /// <summary>默认（旧版）日志目录，位于用户本地应用数据目录。</summary>
        private static readonly string DefaultLogDirectory = BuildDefaultLogDirectory();

        /// <summary>当前生效的日志目录；识别到游戏目录后会指向游戏目录下。</summary>
        private static string _logDirectory = DefaultLogDirectory;

        /// <summary>本进程内是否已执行过旧日志清理。</summary>
        private static bool _cleanupDone;

        /// <summary>日志保留天数，超过该天数的历史日志会在进程内首次写日志时删除。</summary>
        private const int RetentionDays = 7;

        /// <summary>当前日志目录，便于在错误提示里告知用户去哪里找日志。</summary>
        public static string DirectoryPath
        {
            get
            {
                lock (Gate)
                {
                    return _logDirectory;
                }
            }
        }

        private static string BuildDefaultLogDirectory()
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

        static AppLog()
        {
            WriteInitialDirectoryMarker();
        }

        /// <summary>
        /// 把“最开始的”默认日志目录（切换到游戏目录之前）写入 %TEMP%\BF6VoiceSwitcher\initial-log-dir.txt，
        /// 便于排障时定位原始日志位置。写入失败忽略。
        /// </summary>
        private static void WriteInitialDirectoryMarker()
        {
            try
            {
                var dir = Path.Combine(Path.GetTempPath(), "BF6VoiceSwitcher");
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "initial-log-dir.txt"), DefaultLogDirectory);
            }
            catch
            {
                // 忽略
            }
        }

        public static void Info(string message) => Write("INFO", message);

        public static void Warn(string message) => Write("WARN", message);

        public static void Error(string message, Exception? ex = null)
            => Write("ERROR", ex == null ? message : message + " | " + Describe(ex));

        /// <summary>
        /// 切换日志目录到 &lt;游戏根目录&gt;\BF6VoiceSwitcher\logs，并把当前目录（旧版 AppData）的日志迁移过去。
        /// 可在更换游戏目录时重复调用；同名日志合并追加、迁移后删除旧文件。
        /// 创建目录/迁移失败时保持原目录，绝不影响主流程。
        /// </summary>
        public static void UseGameDirectory(string gameRoot)
        {
            if (string.IsNullOrWhiteSpace(gameRoot))
            {
                return;
            }

            string target;
            try
            {
                target = Path.Combine(Path.GetFullPath(gameRoot), "BF6VoiceSwitcher", "logs");
            }
            catch
            {
                return;
            }

            lock (Gate)
            {
                if (PathsEqual(_logDirectory, target))
                {
                    return;
                }

                try
                {
                    // 先在游戏目录下建好日志目录：无写入权限（如 Program Files）时这里会失败并保持原目录。
                    Directory.CreateDirectory(target);
                    MigrateLogs(_logDirectory, target);
                    _logDirectory = target;
                    _cleanupDone = false; // 新目录重新执行一次过期清理
                }
                catch
                {
                    // 无法在游戏目录创建日志目录时，继续使用原目录。
                }
            }
        }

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
                    EnsureCleanupOnce();

                    // 优先写入当前目录；失败时回退到默认目录，确保日志不丢失。
                    if (!TryAppend(_logDirectory, now, line) && !PathsEqual(_logDirectory, DefaultLogDirectory))
                    {
                        _logDirectory = DefaultLogDirectory;
                        TryAppend(_logDirectory, now, line);
                    }
                }
            }
            catch
            {
                // 日志失败绝不影响主流程
            }
        }

        private static bool TryAppend(string directory, DateTime now, string line)
        {
            try
            {
                Directory.CreateDirectory(directory);
                var file = Path.Combine(directory, $"app-{now:yyyyMMdd}.log");
                File.AppendAllText(file, line, Encoding.UTF8);
                TrimIfLarge(file);
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>把 source 目录下的 app-*.log 迁移到 target；同名文件合并追加，成功后删除源文件。</summary>
        private static void MigrateLogs(string source, string target)
        {
            try
            {
                if (!Directory.Exists(source) || PathsEqual(source, target))
                {
                    return;
                }

                foreach (var file in Directory.GetFiles(source, "app-*.log"))
                {
                    try
                    {
                        var dest = Path.Combine(target, Path.GetFileName(file));
                        if (File.Exists(dest))
                        {
                            // 目标已存在同名日志（通常是当天的文件）：合并内容后再删除源文件。
                            File.AppendAllText(dest, File.ReadAllText(file, Encoding.UTF8), Encoding.UTF8);
                            File.Delete(file);
                        }
                        else
                        {
                            File.Move(file, dest);
                        }
                    }
                    catch
                    {
                        // 单个文件迁移失败不影响其余文件
                    }
                }
            }
            catch
            {
                // 迁移失败绝不影响主流程
            }
        }

        private static bool PathsEqual(string left, string right)
        {
            try
            {
                return string.Equals(
                    Path.GetFullPath(left).TrimEnd('\\'),
                    Path.GetFullPath(right).TrimEnd('\\'),
                    StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>每个进程内只在首次写日志时清理一次过期日志（需在 Gate 内调用）。</summary>
        private static void EnsureCleanupOnce()
        {
            if (_cleanupDone)
            {
                return;
            }

            _cleanupDone = true;
            CleanupOldLogs();
        }

        /// <summary>删除超过 <see cref="RetentionDays"/> 天的历史日志文件，任何失败都忽略（需在 Gate 内调用）。</summary>
        private static void CleanupOldLogs()
        {
            try
            {
                var directory = _logDirectory;
                if (!Directory.Exists(directory))
                {
                    return;
                }

                var cutoff = DateTime.UtcNow.AddDays(-RetentionDays);
                foreach (var file in Directory.GetFiles(directory, "app-*.log"))
                {
                    try
                    {
                        if (File.GetLastWriteTimeUtc(file) < cutoff)
                        {
                            File.Delete(file);
                        }
                    }
                    catch
                    {
                        // 单个文件删除失败不影响其他文件
                    }
                }
            }
            catch
            {
                // 清理失败绝不影响主流程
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
