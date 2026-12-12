using System.Globalization;
using System.IO;
using System.Text;

namespace BF6_Voice_Switcher
{
    /// <summary>
    /// 《战地风云6》设置文件（PROFSAVE*_profile，纯文本 key value 行）中
    /// GstAudio.AudioLanguage 的读取与写入。写入前会把原文件备份到 bak\ 时间戳 文件夹，
    /// 写入后读回校验，校验失败会自动用备份回滚；备份仅保留最近若干份。
    ///
    /// 全部读写都基于原始字节（byte[]）完成：不做整文件字符解码/再编码，
    /// 因此文件里存在 BOM 或非 ASCII 内容时也不会错位或损坏。
    /// 若文件中缺少 GstAudio.AudioLanguage 这一行，则会在末尾追加一行。
    /// </summary>
    internal static class BattlefieldProfile
    {
        /// <summary>设置文件中配音语言键（含其后的空格）。</summary>
        private const string AudioLanguageKey = "GstAudio.AudioLanguage ";

        /// <summary>键的 ASCII 字节序列，用于在原始字节上定位（避免字符下标与字节下标混淆）。</summary>
        private static readonly byte[] AudioLanguageKeyBytes = Encoding.ASCII.GetBytes(AudioLanguageKey);

        private const string SinglePlayerProfile = "PROFSAVE_profile";
        private const string MultiplayerProfile = "PROFSAVEbf6mp_profile";

        /// <summary>设置目录下可能的平台子目录，按优先级排列（steam 优先，其次 ea、origin）。</summary>
        private static readonly string[] PlatformSubfolders = { "steam", "ea", "origin" };

        /// <summary>
        /// 战地6设置目录。候选来源有两类：
        /// 1）平台子目录 文档\Battlefield 6\settings\{steam|ea|origin}（Steam 版用 settings\steam）；
        /// 2）settings 根目录 文档\Battlefield 6\settings（EA 版会直接把 PROFSAVE* 放在这里，没有平台子目录）。
        /// 每个根目录依次尝试「我的文档」、用户目录\Documents、OneDrive\Documents。
        ///
        /// 选择顺序：
        /// A. 优先返回「实际存在 PROFSAVE*_profile 文件」的目录（先平台子目录、后 settings 根），
        ///    以此自动区分 Steam(settings\steam) 与 EA(settings) 两种布局；
        /// B. 尚无设置文件时退回旧逻辑：第一个存在的平台子目录；
        /// C. 再退回：存在的 settings 根目录；
        /// D. 全都不存在时返回 我的文档\Battlefield 6\settings\steam 作为默认提示路径。
        /// </summary>
        public static string GetSettingsDirectory()
        {
            var myDocs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            var roots = new[]
            {
                Path.Combine(myDocs, "Battlefield 6", "settings"),
                Path.Combine(userProfile, "Documents", "Battlefield 6", "settings"),
                Path.Combine(userProfile, "OneDrive", "Documents", "Battlefield 6", "settings"),
            };

            // 平台子目录候选：按平台优先级（steam → ea → origin），每个平台依次尝试各根目录。
            var platformCandidates = new List<string>(roots.Length * PlatformSubfolders.Length);
            foreach (var platform in PlatformSubfolders)
            {
                foreach (var root in roots)
                {
                    platformCandidates.Add(Path.Combine(root, platform));
                }
            }

            // settings 根目录候选：EA 版没有平台子目录，PROFSAVE* 直接位于根下，排在平台子目录之后。
            var rootCandidates = new List<string>(roots);
            var allCandidates = new List<string>(platformCandidates.Count + rootCandidates.Count);
            allCandidates.AddRange(platformCandidates);
            allCandidates.AddRange(rootCandidates);

            // A. 优先返回确实包含设置文件的目录，自动区分 Steam / EA 布局。
            foreach (var candidate in allCandidates)
            {
                if (ContainsProfileFile(candidate))
                {
                    return candidate;
                }
            }

            // B. 还没有任何设置文件：退回旧逻辑，第一个存在的平台子目录。
            foreach (var candidate in platformCandidates)
            {
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }
            }

            // C. 再退回：存在的 settings 根目录（EA 版可能尚未生成设置文件）。
            foreach (var candidate in rootCandidates)
            {
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }
            }

            // D. 全都不存在：默认提示路径。
            return platformCandidates[0];
        }

        /// <summary>指定目录是否实际包含单人/多人的设置文件（PROFSAVE_profile / PROFSAVEbf6mp_profile）。</summary>
        private static bool ContainsProfileFile(string directory)
        {
            try
            {
                return Directory.Exists(directory)
                    && (File.Exists(Path.Combine(directory, SinglePlayerProfile))
                        || File.Exists(Path.Combine(directory, MultiplayerProfile)));
            }
            catch
            {
                return false;
            }
        }

        /// <summary>单人、多人两个设置文件的完整路径（顺序固定）。</summary>
        public static IReadOnlyList<string> GetProfilePaths()
        {
            var dir = GetSettingsDirectory();
            return new[]
            {
                Path.Combine(dir, SinglePlayerProfile),
                Path.Combine(dir, MultiplayerProfile),
            };
        }

        /// <summary>读取指定文件中 GstAudio.AudioLanguage 的数值。文件不存在、缺少该键或解析失败返回 false。</summary>
        public static bool TryReadAudioLanguage(string path, out int value)
        {
            value = 0;
            try
            {
                if (!File.Exists(path))
                {
                    return false;
                }

                var bytes = File.ReadAllBytes(path);
                if (!TryLocateValue(bytes, out var start, out var end, out var hasDigits) || !hasDigits)
                {
                    return false;
                }

                return int.TryParse(
                    Encoding.ASCII.GetString(bytes, start, end - start),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out value);
            }
            catch (Exception ex)
            {
                AppLog.Warn($"读取设置文件失败（{path}）：{ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// 计算本次备份文件夹：设置目录\bak\时间戳（同一时间已存在则追加 _n）。
        /// 仅计算路径，目录在真正写入前才创建。
        /// </summary>
        public static string GetBackupFolder(string settingsDir, DateTime when)
        {
            var bakRoot = Path.Combine(settingsDir, "bak");
            var stamp =
                when.Year.ToString("0000", CultureInfo.InvariantCulture)
                + when.Month.ToString("00", CultureInfo.InvariantCulture)
                + when.Day.ToString("00", CultureInfo.InvariantCulture)
                + "_"
                + when.Hour.ToString("00", CultureInfo.InvariantCulture)
                + when.Minute.ToString("00", CultureInfo.InvariantCulture)
                + when.Second.ToString("00", CultureInfo.InvariantCulture);

            var folder = Path.Combine(bakRoot, stamp);
            var index = 1;
            while (Directory.Exists(folder))
            {
                folder = Path.Combine(bakRoot, stamp + "_" + index);
                index++;
            }

            return folder;
        }

        /// <summary>
        /// 将指定文件的 GstAudio.AudioLanguage 改为 <paramref name="newValue"/>。
        /// 值相同则不修改并返回 null；发生修改时先备份到 <paramref name="backupFolder"/>（原文件名），
        /// 返回备份文件的完整路径。若文件中缺少该键，则在末尾追加一行后再写入。
        /// 写入后会读回校验文件长度与目标值，写入失败或校验失败都会自动用备份回滚后重新抛出异常。
        /// </summary>
        public static string? WriteAudioLanguage(string path, int newValue, string backupFolder)
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var bytes = File.ReadAllBytes(path);
            var valueBytes = Encoding.ASCII.GetBytes(newValue.ToString(CultureInfo.InvariantCulture));

            byte[] newBytes;
            bool insertedLine;
            if (TryLocateValue(bytes, out var start, out var end, out var hasDigits))
            {
                // 键存在：值是数字且与目标相同 → 无需修改。
                if (hasDigits
                    && int.TryParse(Encoding.ASCII.GetString(bytes, start, end - start),
                        NumberStyles.None, CultureInfo.InvariantCulture, out var current)
                    && current == newValue)
                {
                    return null;
                }

                // 键存在但值不同（或值为空）：把 [start, end) 区间替换为新的数字。
                newBytes = new byte[bytes.Length - (end - start) + valueBytes.Length];
                Array.Copy(bytes, 0, newBytes, 0, start);
                Array.Copy(valueBytes, 0, newBytes, start, valueBytes.Length);
                Array.Copy(bytes, end, newBytes, start + valueBytes.Length, bytes.Length - end);
                insertedLine = false;
            }
            else
            {
                // 键缺失：在文件末尾追加一行 "GstAudio.AudioLanguage <值>"。
                newBytes = AppendAudioLanguageLine(bytes, valueBytes);
                insertedLine = true;
            }

            // 需要修改时先确认当前进程拥有该目录的创建/写入权限，否则给出可操作的错误提示。
            EnsureDirectoryWritable(path);

            Directory.CreateDirectory(backupFolder);
            var backupPath = MakeUniqueFilePath(Path.Combine(backupFolder, Path.GetFileName(path)));
            File.Copy(path, backupPath, overwrite: false);

            try
            {
                File.WriteAllBytes(path, newBytes);

                // 写后读回校验：确认文件长度与目标值都正确，避免静默的截断/写坏。
                var writtenLength = new FileInfo(path).Length;
                if (writtenLength != newBytes.Length)
                {
                    throw new IOException(
                        $"写入后读回校验失败：文件长度应为 {newBytes.Length} 字节，实际为 {writtenLength} 字节。");
                }

                if (!TryReadAudioLanguage(path, out var verified))
                {
                    throw new IOException($"写入后读回校验失败：无法读取 {AudioLanguageKey.Trim()}。");
                }

                if (verified != newValue)
                {
                    throw new IOException(
                        $"写入后读回校验失败：{AudioLanguageKey.Trim()} 应为 {newValue}，实际为 {verified}。");
                }

                AppLog.Info(
                    $"已写入配音语言 {newValue} → {path}（{(insertedLine ? "新增行" : "替换值")}，备份：{backupPath}）");
            }
            catch (Exception ex)
            {
                // 写入失败或读回校验失败：用备份还原，避免文件损坏
                AppLog.Error($"写入设置文件失败，尝试回滚（{path}）：{ex.Message}");
                try
                {
                    File.Copy(backupPath, path, overwrite: true);
                    AppLog.Info($"已回滚设置文件：{path}");
                }
                catch (Exception rollbackEx)
                {
                    // 忽略回滚中的异常，保留原始异常
                    AppLog.Error($"回滚设置文件失败（{path}）：{rollbackEx.Message}");
                }

                throw;
            }

            return backupPath;
        }

        /// <summary>
        /// 只保留最近 <paramref name="keepCount"/> 份备份（按时间戳文件夹名从新到旧）。
        /// <paramref name="protectFolder"/> 指定的文件夹（通常是本次刚创建的备份）无论排序如何都会保留。
        /// 单个旧备份删除失败（如被占用）时忽略，不影响主流程。
        /// </summary>
        public static void PruneBackups(string settingsDir, int keepCount, string? protectFolder = null)
        {
            if (keepCount < 0)
            {
                keepCount = 0;
            }

            var bakRoot = Path.Combine(settingsDir, "bak");
            string[] folders;
            try
            {
                if (!Directory.Exists(bakRoot))
                {
                    return;
                }

                folders = Directory.GetDirectories(bakRoot);
            }
            catch (Exception ex)
            {
                AppLog.Warn($"读取备份目录失败（{bakRoot}）：{ex.Message}");
                return; // 读取备份目录失败时不影响主流程
            }

            // 时间戳命名（yyyyMMdd_HHmmss）按名称排序即按时间排序；这里从新到旧。
            Array.Sort(folders, (a, b) => string.CompareOrdinal(Path.GetFileName(b), Path.GetFileName(a)));

            var kept = 0;
            foreach (var folder in folders)
            {
                var isProtected = protectFolder != null
                    && string.Equals(
                        Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar),
                        Path.GetFullPath(protectFolder).TrimEnd(Path.DirectorySeparatorChar),
                        StringComparison.OrdinalIgnoreCase);

                if (isProtected || kept < keepCount)
                {
                    kept++;
                    continue;
                }

                try
                {
                    Directory.Delete(folder, recursive: true);
                }
                catch (Exception ex)
                {
                    // 忽略单份旧备份删除失败，保留它不影响本次修改。
                    AppLog.Warn($"删除旧备份失败（{folder}）：{ex.Message}");
                }
            }
        }

        /// <summary>
        /// 在原始字节中找到 "GstAudio.AudioLanguage " 之后的数字区间。
        /// <paramref name="start"/>/<paramref name="end"/> 为字节下标；<paramref name="hasDigits"/> 表示键后是否确实存在数字。
        /// 返回 false 表示整个文件中都没有该键。
        /// </summary>
        private static bool TryLocateValue(byte[] bytes, out int start, out int end, out bool hasDigits)
        {
            start = -1;
            end = -1;
            hasDigits = false;

            var key = AudioLanguageKeyBytes;
            var limit = bytes.Length - key.Length;
            for (var i = 0; i <= limit; i++)
            {
                var matched = true;
                for (var j = 0; j < key.Length; j++)
                {
                    if (bytes[i + j] != key[j])
                    {
                        matched = false;
                        break;
                    }
                }

                if (!matched)
                {
                    continue;
                }

                start = i + key.Length;
                end = start;
                while (end < bytes.Length && bytes[end] >= (byte)'0' && bytes[end] <= (byte)'9')
                {
                    end++;
                }

                hasDigits = end > start;
                return true;
            }

            return false;
        }

        /// <summary>
        /// 在文件末尾追加一行 "GstAudio.AudioLanguage &lt;值&gt;"，沿用既有换行风格（CRLF/LF）。
        /// 不改动原有字节（含 BOM 及其它所有内容），只在末尾补齐换行并追加新行。
        /// </summary>
        private static byte[] AppendAudioLanguageLine(byte[] bytes, byte[] valueBytes)
        {
            var sep = DetectNewline(bytes);
            var endsWithNewline = bytes.Length > 0 && bytes[bytes.Length - 1] == (byte)'\n';

            using var stream = new MemoryStream(
                bytes.Length + AudioLanguageKeyBytes.Length + valueBytes.Length + (sep.Length * 2) + 2);

            stream.Write(bytes, 0, bytes.Length);

            if (bytes.Length > 0 && !endsWithNewline)
            {
                stream.Write(sep, 0, sep.Length);
            }

            stream.Write(AudioLanguageKeyBytes, 0, AudioLanguageKeyBytes.Length);
            stream.Write(valueBytes, 0, valueBytes.Length);
            stream.Write(sep, 0, sep.Length);

            return stream.ToArray();
        }

        /// <summary>探测文件主要使用的换行风格：首个 \n 前若有 \r 则为 CRLF，否则 LF；没有换行时默认 CRLF。</summary>
        private static byte[] DetectNewline(byte[] bytes)
        {
            for (var i = 0; i < bytes.Length; i++)
            {
                if (bytes[i] == (byte)'\n')
                {
                    return i > 0 && bytes[i - 1] == (byte)'\r'
                        ? new byte[] { (byte)'\r', (byte)'\n' }
                        : new byte[] { (byte)'\n' };
                }
            }

            return new byte[] { (byte)'\r', (byte)'\n' };
        }

        /// <summary>
        /// 验证当前进程能否在目标文件所在目录创建文件。不能创建时抛出带可操作说明的异常，
        /// 用于在真正写入前就给出“以管理员身份运行/避免受限环境”的明确提示。
        /// </summary>
        private static void EnsureDirectoryWritable(string path)
        {
            var directory = Path.GetDirectoryName(path) ?? ".";
            var probePath = Path.Combine(directory, "." + Guid.NewGuid().ToString("N") + ".tmp");

            try
            {
                using (var stream = new FileStream(probePath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.WriteByte(0);
                }

                File.Delete(probePath);
            }
            catch (Exception ex)
            {
                throw new UnauthorizedAccessException(
                    $"无法写入设置目录：{directory}。请右键以管理员身份运行本程序，或不要通过受限环境启动后再试。原始错误：{ex.Message}",
                    ex);
            }
        }

        /// <summary>若目标路径已存在，则在文件名后追加 _n 直到不冲突。</summary>
        private static string MakeUniqueFilePath(string path)
        {
            if (!File.Exists(path))
            {
                return path;
            }

            var directory = Path.GetDirectoryName(path) ?? ".";
            var fileName = Path.GetFileName(path);
            var index = 1;
            string candidate;
            do
            {
                candidate = Path.Combine(directory, fileName + "_" + index);
                index++;
            }
            while (File.Exists(candidate));

            return candidate;
        }
    }
}
