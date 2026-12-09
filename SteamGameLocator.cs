using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace BF6_Voice_Switcher
{
    internal sealed class SteamGameInfo
    {
        public string Name { get; init; } = "";
        public string AppId { get; init; } = "";
        public string Language { get; init; } = "";
        public string InstallDir { get; init; } = "";
        public string GameRoot { get; init; } = "";
        public string Executable { get; init; } = "";
        public IReadOnlyList<string> InstalledDlcIds { get; init; } = Array.Empty<string>();
        public IReadOnlyList<string> DisabledDlcIds { get; init; } = Array.Empty<string>();
    }

    /// <summary>
    /// 通过 Steam 的 appmanifest_*.acf 元数据精准定位游戏游戏目录与主程序。
    /// </summary>
    internal static class SteamGameLocator
    {
        /// <summary>
        /// 在所有 Steam 库中查找《战地风云6》。
        /// </summary>
        public static IReadOnlyList<SteamGameInfo> FindBattlefield6()
        {
            var results = new List<SteamGameInfo>();

            foreach (var library in GetLibraryFolders())
            {
                var steamapps = Path.Combine(library, "steamapps");
                if (!Directory.Exists(steamapps))
                {
                    continue;
                }

                string[] manifests;
                try
                {
                    manifests = Directory.GetFiles(steamapps, "appmanifest_*.acf");
                }
                catch
                {
                    continue;
                }

                foreach (var manifest in manifests)
                {
                    try
                    {
                        var info = ParseManifest(manifest, steamapps);
                        if (info != null
                            && !results.Any(r => string.Equals(r.GameRoot, info.GameRoot, StringComparison.OrdinalIgnoreCase)))
                        {
                            results.Add(info);
                        }
                    }
                    catch
                    {
                        // 单个 manifest 损坏不影响其它游戏
                    }
                }
            }

            return results;
        }

        /// <summary>
        /// 若 manifest 未能匹配，直接在 Steam 库的 common 下找包含 bf6.exe 的目录。
        /// </summary>
        public static IReadOnlyList<string> FindByDirectScan()
        {
            var roots = new List<string>();

            foreach (var library in GetLibraryFolders())
            {
                var common = Path.Combine(library, "steamapps", "common");
                if (!Directory.Exists(common))
                {
                    continue;
                }

                try
                {
                    roots.AddRange(Directory.GetDirectories(common).Where(dir => File.Exists(Path.Combine(dir, "bf6.exe"))));
                }
                catch
                {
                    // 忽略不可读目录
                }
            }

            return roots;
        }

        private static SteamGameInfo? ParseManifest(string manifestPath, string steamapps)
        {
            string text;
            try
            {
                text = File.ReadAllText(manifestPath);
            }
            catch
            {
                return null;
            }

            var tokens = TokenizeAcf(text);

            var name = GetValue(tokens, "name") ?? "";
            var installDir = GetValue(tokens, "installdir");
            var executables = GetValues(tokens, "executable");
            var language = GetValue(tokens, "language") ?? "";

            // DLC：
            // InstalledDepots 里的 dlcappid = 已安装；
            // UserConfig.DisabledDLC = 已拥有但禁用
            var installedDlc = GetValues(tokens, "dlcappid")
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var disabledDlc = (GetValue(tokens, "DisabledDLC") ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (string.IsNullOrWhiteSpace(installDir))
            {
                return null;
            }

            var root = Path.Combine(steamapps, "common", installDir);
            if (!Directory.Exists(root))
            {
                return null;
            }

            var appId = Path.GetFileNameWithoutExtension(manifestPath).Replace("appmanifest_", "");

            if (!IsBattlefield6(name, installDir, root, executables))
            {
                return null;
            }

            // 选主程序：优先 bf6.exe，其次任意存在的 .exe
            var exe = executables
                .Where(e => e.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(e => string.Equals(Path.GetFileName(e), "bf6.exe", StringComparison.OrdinalIgnoreCase))
                .FirstOrDefault() ?? "";

            var exeFull = string.IsNullOrEmpty(exe) ? "" : Path.Combine(root, exe);

            // manifest 可能没有 executable 字段（如通过 EA App 启动的游戏），根目录有 bf6.exe 就用它
            if (string.IsNullOrEmpty(exeFull) && File.Exists(Path.Combine(root, "bf6.exe")))
            {
                exeFull = Path.Combine(root, "bf6.exe");
            }

            return new SteamGameInfo
            {
                Name = string.IsNullOrWhiteSpace(name) ? installDir : name,
                AppId = appId,
                Language = language,
                InstallDir = installDir,
                GameRoot = root,
                Executable = exeFull,
                InstalledDlcIds = installedDlc,
                DisabledDlcIds = disabledDlc,
            };
        }

        private static bool IsBattlefield6(string name, string installDir, string root, List<string> executables)
        {
            // 最可靠：根目录或启动项就是 bf6.exe
            if (File.Exists(Path.Combine(root, "bf6.exe")))
            {
                return true;
            }

            if (executables.Any(e => string.Equals(Path.GetFileName(e), "bf6.exe", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            // 其次：名称/目录名含 Battlefield 且是第 6 代
            var lowered = (name + " " + installDir).ToLowerInvariant();
            if (!lowered.Contains("battlefield"))
            {
                return false;
            }

            return Regex.IsMatch(lowered, @"(?<![0-9])6(?![0-9])")
                || lowered.Contains(" vi")
                || lowered.Contains("bf6");
        }

        private static string? GetValue(List<string> tokens, string key)
        {
            for (var i = 0; i + 1 < tokens.Count; i++)
            {
                if (tokens[i].Equals(key, StringComparison.OrdinalIgnoreCase))
                {
                    var next = tokens[i + 1];
                    if (next != "{" && next != "}")
                    {
                        return next;
                    }
                }
            }

            return null;
        }

        private static List<string> GetValues(List<string> tokens, string key)
        {
            var values = new List<string>();
            for (var i = 0; i + 1 < tokens.Count; i++)
            {
                if (tokens[i].Equals(key, StringComparison.OrdinalIgnoreCase))
                {
                    var next = tokens[i + 1];
                    if (next != "{" && next != "}")
                    {
                        values.Add(next);
                    }
                }
            }

            return values;
        }

        /// <summary>
        /// 把 VDF/ACF 文本切成 token：引号字符串、{、}、裸词。支持 \\ 与 \" 转义，跳过 // 注释。
        /// </summary>
        private static List<string> TokenizeAcf(string text)
        {
            var tokens = new List<string>();
            var i = 0;
            var n = text.Length;

            while (i < n)
            {
                var c = text[i];

                if (char.IsWhiteSpace(c))
                {
                    i++;
                    continue;
                }

                switch (c)
                {
                    case '{':
                    case '}':
                        tokens.Add(c.ToString());
                        i++;
                        continue;
                    case '/' when i + 1 < n && text[i + 1] == '/':
                        {
                            while (i < n && text[i] != '\n')
                            {
                                i++;
                            }
                            continue;
                        }
                    case '"':
                        {
                            i++;
                            var sb = new StringBuilder();
                            while (i < n)
                            {
                                var ch = text[i];
                                if (ch == '\\' && i + 1 < n)
                                {
                                    sb.Append(text[i + 1]);
                                    i += 2;
                                    continue;
                                }
                                if (ch == '"')
                                {
                                    i++;
                                    break;
                                }
                                sb.Append(ch);
                                i++;
                            }
                            tokens.Add(sb.ToString());
                            continue;
                        }
                }

                var start = i;
                while (i < n && !char.IsWhiteSpace(text[i]) && text[i] != '{' && text[i] != '}' && text[i] != '"')
                {
                    i++;
                }
                tokens.Add(text.Substring(start, i - start));
            }

            return tokens;
        }

        /// <summary>
        /// 汇总所有 Steam 库目录：从注册表拿到主安装路径，再顺着 libraryfolders.vdf 扩展。
        /// </summary>
        private static IEnumerable<string> GetLibraryFolders()
        {
            var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var queue = new Queue<string>();

            foreach (var seed in GetSteamInstallPaths())
            {
                queue.Enqueue(seed);
            }

            while (queue.Count > 0)
            {
                var lib = queue.Dequeue();
                if (string.IsNullOrWhiteSpace(lib))
                {
                    continue;
                }

                lib = lib.TrimEnd('\\', '/');
                if (!visited.Add(lib))
                {
                    continue;
                }

                roots.Add(lib);

                var vdf = Path.Combine(lib, "steamapps", "libraryfolders.vdf");
                foreach (var p in ParseLibraryFolders(vdf))
                {
                    if (!visited.Contains(p))
                    {
                        queue.Enqueue(p);
                    }
                }
            }

            return roots;
        }

        private static List<string> GetSteamInstallPaths()
        {
            var list = new List<string>();

            void TryAdd(string? p)
            {
                if (string.IsNullOrWhiteSpace(p))
                {
                    return;
                }

                var normalized = p.Replace('/', '\\').TrimEnd('\\');
                if (!list.Contains(normalized, StringComparer.OrdinalIgnoreCase))
                {
                    list.Add(normalized);
                }
            }

            try
            {
                using var currentUser = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
                TryAdd(currentUser?.GetValue("SteamPath") as string);
            }
            catch
            {
                // 忽略注册表读取失败
            }

            foreach (var path in new[] { @"SOFTWARE\WOW6432Node\Valve\Steam", @"SOFTWARE\Valve\Steam" })
            {
                try
                {
                    using var localMachine = Registry.LocalMachine.OpenSubKey(path);
                    TryAdd(localMachine?.GetValue("InstallPath") as string);
                }
                catch
                {
                    // 忽略
                }
            }

            // 常见默认安装位置兜底
            foreach (var p in new[] { @"C:\Program Files (x86)\Steam", @"C:\Program Files\Steam" })
            {
                if (Directory.Exists(p))
                {
                    TryAdd(p);
                }
            }

            return list;
        }

        private static IEnumerable<string> ParseLibraryFolders(string vdfPath)
        {
            if (!File.Exists(vdfPath))
            {
                yield break;
            }

            var paths = new List<string>();
            try
            {
                var tokens = TokenizeAcf(File.ReadAllText(vdfPath));

                // 新格式："path" "D:\\SteamLibrary"
                for (var i = 0; i + 1 < tokens.Count; i++)
                {
                    if (!tokens[i].Equals("path", StringComparison.OrdinalIgnoreCase)) continue;
                    var v = tokens[i + 1];
                    if (v != "{" && v != "}")
                    {
                        paths.Add(v);
                    }
                }

                // 旧格式没有 "path" 键，直接抓绝对路径样的 token
                if (paths.Count == 0)
                {
                    paths.AddRange(tokens.Where(t => Regex.IsMatch(t, @"^[A-Za-z]:[\\/]")));
                }
            }
            catch
            {
                yield break;
            }

            foreach (var p in paths.Where(p => !string.IsNullOrWhiteSpace(p)))
            {
                yield return p.Replace('/', '\\').TrimEnd('\\');
            }
        }
    }
}