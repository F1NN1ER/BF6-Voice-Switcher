using System.IO;
using Microsoft.Win32;

namespace BF6_Voice_Switcher.Services.Locator
{
    internal sealed class EaGameInfo
    {
        public string Name { get; init; } = "";
        public string GameRoot { get; init; } = "";
        public string Source { get; init; } = "";
    }

    /// <summary>
    /// 定位通过 EA 平台（EA app / Origin）安装的《战地风云6》。
    /// EA 版没有 Steam 的 appmanifest_*.acf，因此改用以下线索（按可靠性从高到低）：
    /// 1. 注册表 HKLM\SOFTWARE\EA Games\&lt;标题&gt; 的 Install Dir / InstallDir / GAMEDIR；
    /// 2. 卸载注册表项的 InstallLocation（不依赖本地化名称，最终以 bf6.exe 判定）；
    /// 3. EA app 默认安装根 %ProgramFiles%\EA Games 下的子目录；
    /// 4. 固定盘浅层（深度 3）兜底扫描 bf6.exe。
    /// 所有候选最终都以「目录内存在 bf6.exe」为准，避免名称误匹配。
    /// </summary>
    internal static class EaGameLocator
    {
        private static readonly string[] InstallDirValueNames = { "Install Dir", "InstallDir", "GAMEDIR", "InstallLocation" };

        /// <summary>EA App 记录游戏界面语言的注册表值名（现代游戏用 Locale，如 en_US / zh_CN）。</summary>
        private static readonly string[] LocaleValueNames = { "Locale", "Language", "LANGUAGE" };

        private static readonly string[] GameKeyPaths =
        {
            @"SOFTWARE\EA Games",
            @"SOFTWARE\Electronic Arts\EA Games",
            @"SOFTWARE\WOW6432Node\EA Games",
            @"SOFTWARE\WOW6432Node\Electronic Arts\EA Games",
        };

        /// <summary>在 EA 平台相关位置查找《战地风云6》，返回去重后的候选目录。</summary>
        public static IReadOnlyList<EaGameInfo> FindBattlefield6()
        {
            var results = new List<EaGameInfo>();

            TryAddFromRegistry(results);
            TryAddFromUninstallEntries(results);
            TryAddFromDefaultFolders(results);

            // 前三种快路径都没有结果时，才做全盘浅层扫描（较慢）。
            if (results.Count == 0)
            {
                TryAddFromDriveScan(results);
            }

            return results
                .GroupBy(r => SafeFullPath(r.GameRoot), StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .ToList();
        }

        /// <summary>
        /// 读取 EA 平台为指定游戏根目录记录的界面语言（注册表 Locale/Language，如 en_US、zh_CN）。
        /// 找不到返回 false。仅查注册表、不做目录扫描，开销很小。
        /// </summary>
        public static bool TryGetLocale(string gameRoot, out string locale)
        {
            locale = "";
            string normalized;
            try
            {
                if (string.IsNullOrWhiteSpace(gameRoot))
                {
                    return false;
                }

                normalized = Path.GetFullPath(gameRoot).TrimEnd('\\', '/');
            }
            catch
            {
                return false;
            }

            var nameFallback = "";

            foreach (var keyPath in GameKeyPaths)
            {
                foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                {
                    try
                    {
                        using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                        using var gamesKey = baseKey.OpenSubKey(keyPath);
                        if (gamesKey == null)
                        {
                            continue;
                        }

                        foreach (var subName in gamesKey.GetSubKeyNames())
                        {
                            using var gameKey = gamesKey.OpenSubKey(subName);
                            if (gameKey == null)
                            {
                                continue;
                            }

                            var found = ReadLocale(gameKey);
                            if (string.IsNullOrWhiteSpace(found))
                            {
                                continue;
                            }

                            var dir = ReadInstallDir(gameKey);
                            if (dir != null)
                            {
                                try
                                {
                                    var candidate = Path.GetFullPath(dir).TrimEnd('\\', '/');
                                    if (string.Equals(candidate, normalized, StringComparison.OrdinalIgnoreCase))
                                    {
                                        locale = found;
                                        return true;
                                    }
                                }
                                catch
                                {
                                    // 路径非法时忽略
                                }
                            }

                            // 兜底：Install Dir 为空或不匹配时，按游戏标题找“Battlefield”项。
                            if (nameFallback.Length == 0
                                && subName.IndexOf("battlefield", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                nameFallback = found;
                            }
                        }
                    }
                    catch
                    {
                        // 忽略注册表读取失败（权限/视图不存在等）
                    }
                }
            }

            if (nameFallback.Length > 0)
            {
                locale = nameFallback;
                return true;
            }

            return false;
        }

        private static string ReadLocale(RegistryKey key)
        {
            foreach (var name in LocaleValueNames)
            {
                if (key.GetValue(name) is string raw && !string.IsNullOrWhiteSpace(raw))
                {
                    return raw.Trim();
                }
            }

            return "";
        }

        private static void TryAddFromRegistry(List<EaGameInfo> results)
        {
            foreach (var keyPath in GameKeyPaths)
            {
                foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                {
                    try
                    {
                        using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                        using var gamesKey = baseKey.OpenSubKey(keyPath);
                        if (gamesKey == null)
                        {
                            continue;
                        }

                        foreach (var subName in gamesKey.GetSubKeyNames())
                        {
                            using var gameKey = gamesKey.OpenSubKey(subName);
                            if (gameKey == null)
                            {
                                continue;
                            }

                            var dir = ReadInstallDir(gameKey);
                            if (dir != null)
                            {
                                AddCandidate(results, subName, dir, "注册表 Install Dir");
                            }
                        }
                    }
                    catch
                    {
                        // 忽略注册表读取失败（权限/视图不存在等）
                    }
                }
            }
        }

        private static void TryAddFromUninstallEntries(List<EaGameInfo> results)
        {
            foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            {
                foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                {
                    try
                    {
                        using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                        using var uninstall = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                        if (uninstall == null)
                        {
                            continue;
                        }

                        foreach (var subName in uninstall.GetSubKeyNames())
                        {
                            using var entry = uninstall.OpenSubKey(subName);
                            if (entry == null)
                            {
                                continue;
                            }

                            // 不按 DisplayName 过滤：本地化名称可能是“战地风云™ 6”。
                            // AddCandidate 会以目录内是否存在 bf6.exe 做最终判定。
                            var displayName = entry.GetValue("DisplayName") as string ?? "";
                            var loc = entry.GetValue("InstallLocation") as string;
                            if (!string.IsNullOrWhiteSpace(loc))
                            {
                                AddCandidate(results, displayName, loc.Trim().Trim('"'), "卸载项 InstallLocation");
                            }
                        }
                    }
                    catch
                    {
                        // 忽略
                    }
                }
            }
        }

        private static void TryAddFromDefaultFolders(List<EaGameInfo> results)
        {
            var roots = new List<string>();
            foreach (var pf in new[]
                     {
                         Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                         Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                     })
            {
                if (string.IsNullOrEmpty(pf))
                {
                    continue;
                }

                roots.Add(Path.Combine(pf, "EA Games"));
                roots.Add(Path.Combine(pf, "Electronic Arts"));
            }

            foreach (var root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!Directory.Exists(root))
                {
                    continue;
                }

                AddCandidate(results, "Battlefield 6", Path.Combine(root, "Battlefield 6"), "EA 默认目录");

                try
                {
                    foreach (var sub in Directory.GetDirectories(root))
                    {
                        AddCandidate(results, Path.GetFileName(sub), sub, "EA 默认目录");
                    }
                }
                catch
                {
                    // 忽略不可读目录
                }
            }
        }

        /// <summary>
        /// 固定盘浅层（最多 3 层）扫描 bf6.exe。游戏默认目录 C:\Program Files\EA Games\Battlefield 6
        /// 恰好是 3 层，因此 3 层足够覆盖常见安装位置，又不会遍历整个磁盘。
        /// </summary>
        private static void TryAddFromDriveScan(List<EaGameInfo> results)
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (drive.DriveType != DriveType.Fixed || !drive.IsReady)
                    {
                        continue;
                    }
                }
                catch
                {
                    continue;
                }

                string root;
                try
                {
                    root = drive.RootDirectory.FullName;
                }
                catch
                {
                    continue;
                }

                var queue = new Queue<(string Path, int Depth)>();
                queue.Enqueue((root, 0));
                var visited = 0;

                while (queue.Count > 0)
                {
                    var (dir, depth) = queue.Dequeue();
                    visited++;
                    if (visited > 40000)
                    {
                        break;
                    }

                    if (depth > 0)
                    {
                        try
                        {
                            if (File.Exists(Path.Combine(dir, "bf6.exe")))
                            {
                                results.Add(new EaGameInfo
                                {
                                    Name = Path.GetFileName(dir),
                                    GameRoot = dir,
                                    Source = "全盘扫描",
                                });
                                return;
                            }
                        }
                        catch
                        {
                            // 忽略
                        }
                    }

                    if (depth >= 3)
                    {
                        continue;
                    }

                    string[] subs;
                    try
                    {
                        subs = Directory.GetDirectories(dir);
                    }
                    catch
                    {
                        continue;
                    }

                    foreach (var sub in subs)
                    {
                        if (!ShouldSkipDirectory(sub))
                        {
                            queue.Enqueue((sub, depth + 1));
                        }
                    }
                }
            }
        }

        private static bool ShouldSkipDirectory(string path)
        {
            var name = Path.GetFileName(path.TrimEnd('\\', '/'));
            switch (name.ToLowerInvariant())
            {
                case "windows":
                case "programdata":
                case "$recycle.bin":
                case "system volume information":
                case "recovery":
                case "perflogs":
                case "winsxs":
                case "node_modules":
                case ".git":
                case "appdata":
                    return true;
                default:
                    return false;
            }
        }

        private static string? ReadInstallDir(RegistryKey key)
        {
            foreach (var name in InstallDirValueNames)
            {
                if (key.GetValue(name) is string raw && !string.IsNullOrWhiteSpace(raw))
                {
                    return raw.Trim().Trim('"');
                }
            }

            return null;
        }

        private static void AddCandidate(List<EaGameInfo> results, string name, string dir, string source)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(dir) || !Path.IsPathRooted(dir))
                {
                    return;
                }

                var normalized = Path.GetFullPath(dir).TrimEnd('\\', '/');
                if (!Directory.Exists(normalized))
                {
                    return;
                }

                // 最终判定：目录内必须有 bf6.exe，避免标题/路径相似造成的误匹配。
                if (!File.Exists(Path.Combine(normalized, "bf6.exe")))
                {
                    return;
                }

                results.Add(new EaGameInfo
                {
                    Name = string.IsNullOrWhiteSpace(name) ? Path.GetFileName(normalized) : name,
                    GameRoot = normalized,
                    Source = source,
                });
            }
            catch
            {
                // 忽略单个候选的异常（非法路径等）
            }
        }

        private static string SafeFullPath(string path)
        {
            try
            {
                return Path.GetFullPath(path).TrimEnd('\\', '/');
            }
            catch
            {
                return path;
            }
        }
    }
}
