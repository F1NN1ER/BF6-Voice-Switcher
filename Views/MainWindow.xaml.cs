using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Navigation;
using BF6_Voice_Switcher.Services.Locator;
using Microsoft.Win32;

namespace BF6_Voice_Switcher
{
    public partial class MainWindow : Window
    {
        /// <summary>初始化/读取设置文件期间，抑制下拉框选择变化触发的写文件逻辑。</summary>
        private bool _suppressVoiceLanguageChanged = true;

        /// <summary>点击「确定」后定位到的《战地风云6》Steam 信息；未确认为 null。</summary>
        private SteamGameInfo? _currentGame;

        /// <summary>第一步「确定」是否已成功加载游戏信息（用于约束第三步的写入操作）。</summary>
        private bool _gameDetailsLoaded;

        /// <summary>Steam API 语言代码 → 中文名。</summary>
        private static readonly Dictionary<string, string> SteamLanguageChineseNames = new(StringComparer.OrdinalIgnoreCase)
        {
            ["arabic"] = "阿拉伯语",
            ["bulgarian"] = "保加利亚语",
            ["schinese"] = "简体中文",
            ["tchinese"] = "繁体中文",
            ["czech"] = "捷克语",
            ["danish"] = "丹麦语",
            ["dutch"] = "荷兰语",
            ["english"] = "英语",
            ["finnish"] = "芬兰语",
            ["french"] = "法语",
            ["german"] = "德语",
            ["greek"] = "希腊语",
            ["hungarian"] = "匈牙利语",
            ["indonesian"] = "印度尼西亚语",
            ["italian"] = "意大利语",
            ["japanese"] = "日语",
            ["koreana"] = "韩语",
            ["malay"] = "马来语",
            ["norwegian"] = "挪威语",
            ["polish"] = "波兰语",
            ["portuguese"] = "葡萄牙语",
            ["brazilian"] = "葡萄牙语（巴西）",
            ["romanian"] = "罗马尼亚语",
            ["russian"] = "俄语",
            ["spanish"] = "西班牙语（西班牙）",
            ["latam"] = "西班牙语（拉丁美洲）",
            ["swedish"] = "瑞典语",
            ["turkish"] = "土耳其语",
            ["ukrainian"] = "乌克兰语",
            ["vietnamese"] = "越南语",
        };

        /// <summary>EA App 注册表 Locale/Language（如 en_US、zh_CN）→ 中文界面语言名。</summary>
        private static readonly Dictionary<string, string> EaLocaleChineseNames = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en_us"] = "英语",
            ["en_gb"] = "英语",
            ["english"] = "英语",
            ["en"] = "英语",
            ["zh_cn"] = "简体中文",
            ["zh_hans"] = "简体中文",
            ["schinese"] = "简体中文",
            ["zh_tw"] = "繁体中文",
            ["zh_hk"] = "繁体中文",
            ["zh_hant"] = "繁体中文",
            ["tchinese"] = "繁体中文",
            ["ja_jp"] = "日语",
            ["japanese"] = "日语",
            ["ja"] = "日语",
            ["ko_kr"] = "韩语",
            ["korean"] = "韩语",
            ["ko"] = "韩语",
            ["fr_fr"] = "法语",
            ["french"] = "法语",
            ["fr"] = "法语",
            ["de_de"] = "德语",
            ["german"] = "德语",
            ["de"] = "德语",
            ["es_es"] = "西班牙语（西班牙）",
            ["spanish"] = "西班牙语（西班牙）",
            ["es"] = "西班牙语（西班牙）",
            ["es_mx"] = "西班牙语（拉丁美洲）",
            ["es_419"] = "西班牙语（拉丁美洲）",
            ["it_it"] = "意大利语",
            ["italian"] = "意大利语",
            ["it"] = "意大利语",
            ["pl_pl"] = "波兰语",
            ["polish"] = "波兰语",
            ["pl"] = "波兰语",
            ["pt_br"] = "葡萄牙语（巴西）",
            ["brazilian"] = "葡萄牙语（巴西）",
            ["pt"] = "葡萄牙语（巴西）",
            ["ar_sa"] = "阿拉伯语",
            ["ar_ae"] = "阿拉伯语",
            ["arabic"] = "阿拉伯语",
            ["ar"] = "阿拉伯语",
        };

        public MainWindow()
        {
            InitializeComponent();

            VersionLink.Inlines.Add(new Run(GetDisplayVersion()));

            InitVoiceLanguageOptions();
            InitLanguagePackList();

            // 界面语言、已安装配音包等派生信息统一在点击「确定」后加载。
            ResetDerivedDisplays();

            // 窗口首次显示后自动执行一次「扫描」，只负责探测并填入游戏目录、提示用户点击「确定」，
            // 不自动加载游戏信息（不自动点「确定」）。
            Loaded += OnWindowLoaded;
        }

        /// <summary>
        /// 首次显示时自动扫描游戏目录；仅执行一次，避免重复探测。
        /// </summary>
        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            Loaded -= OnWindowLoaded;

            // 用户已在路径框留有内容（例如手动填写）时不覆盖，交由用户自行点击「确定」。
            if (!string.IsNullOrWhiteSpace((GamePathTextBox.Text ?? string.Empty).Trim().Trim('"')))
            {
                return;
            }

            PerformScan(auto: true);
        }

        /// <summary>
        /// 读取程序集版本号用于界面展示；优先使用信息性版本（去掉 +提交哈希 之类的元数据）。
        /// </summary>
        private static string GetDisplayVersion()
        {
            var assembly = typeof(MainWindow).Assembly;

            var informational = assembly
                .GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>()
                ?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(informational))
            {
                int plusIndex = informational.IndexOf('+');
                return plusIndex >= 0 ? informational[..plusIndex] : informational;
            }

            var version = assembly.GetName().Version;
            return version is null ? "1.0.0" : version.ToString(3);
        }

        /// <summary>
        /// 初始化第三步「修改配音语言」下拉候选框。
        /// </summary>
        private void InitVoiceLanguageOptions()
        {
            VoiceLanguageComboBox.ItemsSource = new List<VoiceLanguageOption>
            {
                new() { Name = "默认", Code = "Default", DepotId = "0" },
                new() { Name = "英语", Code = "EN", DepotId = "5861806" },
                new() { Name = "法语", Code = "FR", DepotId = "5861905" },
                new() { Name = "意大利语", Code = "IT", DepotId = "5862200" },
                new() { Name = "德语", Code = "DE", DepotId = "5861956" },
                new() { Name = "西班牙语（西班牙）", Code = "ES", DepotId = "5861811" },
                new() { Name = "波兰语", Code = "PL", DepotId = "5862617" },
                new() { Name = "日语", Code = "JP", DepotId = "5862303" },
                new() { Name = "葡萄牙语（巴西）", Code = "BR", DepotId = "5862037" },
                new() { Name = "简体中文", Code = "SC", DepotId = "5862645" },
                new() { Name = "西班牙语（拉美）", Code = "MX", DepotId = "5862064" },
                new() { Name = "韩语", Code = "KR", DepotId = "5862396" },
            };
            VoiceLanguageComboBox.SelectedIndex = 0;
        }

        /// <summary>
        /// 初始化第二步「下载音频文件」中可下载的语言包列表（界面语言等标记留待「确定」后填充）。
        /// </summary>
        private void InitLanguagePackList()
        {
            LanguagePackList.ItemsSource = BuildLanguagePackList(string.Empty);
        }

        /// <summary>全部配音文件夹名（与语言对应的 voXX）。</summary>
        private static readonly string[] VoiceFolderCodes =
        {
            "voen", "vofr", "vode", "voes", "vomx", "voit", "voja", "vopl", "vocn", "voko", "vobr",
        };

        /// <summary>判定“配音已安装”时单语言 cas 的最小合计体积，用于排除文本包/占位包。</summary>
        private const long MinVoiceCasBytes = 100L * 1024 * 1024; // 100 MiB

        /// <summary>《战地风云6》的 Steam App ID；EA 版没有 Steam 清单时用它在 Steam 上下载配音 Depot。</summary>
        private const string Battlefield6SteamAppId = "2807960";

        /// <summary>
        /// 构建语言包列表；<paramref name="uiLanguage"/> 为当前界面语言的中文名，命中项在「界面语言」列打勾；
        /// <paramref name="installedVoiceCodes"/> 为扫描得到的已安装配音文件夹名（如 voen），命中项在「已安装配音包」列打勾。
        /// </summary>
        private static List<LanguagePackOption> BuildLanguagePackList(
            string uiLanguage,
            HashSet<string>? installedVoiceCodes = null)
        {
            LanguagePackOption Item(string name, string depotId, string voiceFolder) => new()
            {
                Name = name,
                DepotId = depotId,
                VoiceFolder = voiceFolder,
                IsInterfaceLanguage = string.Equals(name, uiLanguage, StringComparison.Ordinal),
                IsVoicePackInstalled = voiceFolder.Length > 0
                    && installedVoiceCodes != null
                    && installedVoiceCodes.Contains(voiceFolder),
            };

            var list = new List<LanguagePackOption>
            {
                Item("英语", "3028321", "voen"),
                Item("法语", "3028322", "vofr"),
                Item("德语", "3028323", "vode"),
                Item("西班牙语（西班牙）", "3028324", "voes"),
                Item("西班牙语（拉丁美洲）", "3028325", "vomx"),
                Item("意大利语", "3028326", "voit"),
                Item("日语", "3028327", "voja"),
                Item("波兰语", "3028328", "vopl"),
                Item("简体中文", "3028329", "vocn"),
                Item("韩语", "3028331", "voko"),
                Item("葡萄牙语（巴西）", "3028332", "vobr"),
                Item("阿拉伯语", "3028333", ""),
                Item("繁体中文", "3028334", ""),
            };

            // 把当前界面语言那一项排到列表第一。
            var interfaceItem = list.FirstOrDefault(o => o.IsInterfaceLanguage);
            if (interfaceItem != null)
            {
                list.Remove(interfaceItem);
                list.Insert(0, interfaceItem);
            }

            return list;
        }

        /// <summary>
        /// 扫描游戏目录，返回已安装配音的配音文件夹名集合（如 voen）。
        /// 判定依据：Data\Win32\installation\commonbase\&lt;voXX&gt; 下 cas_*.cas 合计超过 100 MiB。
        /// 界面文本包仅约 1 MiB、freetrial/grainstall/san2 占位包没有 cas，都会被排除。
        /// </summary>
        private static HashSet<string> DetectInstalledVoicePacks(string gameRoot)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(gameRoot))
            {
                return result;
            }

            var commonBase = Path.Combine(gameRoot, "Data", "Win32", "installation", "commonbase");

            foreach (var code in VoiceFolderCodes)
            {
                try
                {
                    var dir = Path.Combine(commonBase, code);
                    if (!Directory.Exists(dir))
                    {
                        continue;
                    }

                    long total = 0;
                    foreach (var cas in Directory.EnumerateFiles(dir, "cas_*.cas", SearchOption.TopDirectoryOnly))
                    {
                        total += new FileInfo(cas).Length;
                        if (total >= MinVoiceCasBytes)
                        {
                            break;
                        }
                    }

                    if (total >= MinVoiceCasBytes)
                    {
                        result.Add(code);
                    }
                }
                catch
                {
                    // 单个语言目录读取失败不影响其它语言
                }
            }

            return result;
        }

        /// <summary>
        /// 把 Steam 游戏信息中的界面语言（ACF 的 UserConfig.language）转换为中文名。
        /// 读取不到时返回空串，此时列表不打勾。
        /// </summary>
        private static string GetInterfaceLanguageChineseName(SteamGameInfo? game)
        {
            try
            {
                var code = game?.Language ?? string.Empty;
                return SteamLanguageChineseNames.TryGetValue(code, out var zh) ? zh : string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        /// <summary>
        /// 当前界面语言的中文名：优先读取 Steam ACF；EA 版没有 ACF 时回退到 EA App 注册表的 Locale。
        /// </summary>
        private string GetCurrentInterfaceLanguageChineseName(string gameRoot)
        {
            var fromSteam = GetInterfaceLanguageChineseName(_currentGame);
            return string.IsNullOrEmpty(fromSteam)
                ? GetEaInterfaceLanguageChineseName(gameRoot)
                : fromSteam;
        }

        /// <summary>
        /// EA 版界面语言：读取 EA App 为《战地风云6》写入的注册表 Locale/Language（如 zh_CN、en_US）。
        /// 读不到或无法映射时返回空串。
        /// </summary>
        private static string GetEaInterfaceLanguageChineseName(string gameRoot)
        {
            try
            {
                if (!EaGameLocator.TryGetLocale(gameRoot, out var locale))
                {
                    return string.Empty;
                }

                var key = (locale ?? string.Empty).Trim().Replace('-', '_').ToLowerInvariant();
                return EaLocaleChineseNames.TryGetValue(key, out var zh) ? zh : string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        /// <summary>
        /// 「删除配音包」按钮：把所选语言的配音包目录移入回收站（可还原）。
        /// 不允许删除当前界面语言对应的配音包；界面语言为繁体中文/阿拉伯语时不能删除其依赖的英文配音包。
        /// </summary>
        private void DeleteVoicePack_Click(object sender, RoutedEventArgs e)
        {
            if (LanguagePackList.SelectedItem is not LanguagePackOption option)
            {
                ShowInfo("请先在列表中选择要删除的配音包。", "未选择", MessageBoxImage.Warning);
                return;
            }

            if (!EnsureGameNotRunning("删除配音包"))
            {
                return;
            }

            if (option.IsInterfaceLanguage)
            {
                ShowInfo(
                    $"「{option.Name}」是当前界面语言，不能删除该配音包。\n如确需删除，请先在 Steam / EA App 中把界面语言切换为其它语言。",
                    "无法删除",
                    MessageBoxImage.Warning);
                return;
            }

            // 繁体中文、阿拉伯语的配音包实际使用英文配音包，因此这两者作为界面语言时不能删除英文配音包。
            var uiLanguage = GetInterfaceLanguageChineseName(_currentGame);
            if (string.IsNullOrEmpty(uiLanguage))
            {
                var rootForLanguage = GetCurrentGameRoot();
                if (rootForLanguage != null)
                {
                    uiLanguage = GetEaInterfaceLanguageChineseName(rootForLanguage);
                }
            }

            if (string.Equals(option.Name, "英语", StringComparison.Ordinal)
                && (string.Equals(uiLanguage, "繁体中文", StringComparison.Ordinal)
                    || string.Equals(uiLanguage, "阿拉伯语", StringComparison.Ordinal)))
            {
                ShowInfo(
                    $"当前界面语言「{uiLanguage}」的配音使用英文配音包，不能删除英文配音包。",
                    "无法删除",
                    MessageBoxImage.Warning);
                return;
            }

            if (string.IsNullOrEmpty(option.VoiceFolder))
            {
                ShowInfo(
                    $"「{option.Name}」没有独立的配音包（借用英语配音），无法删除。",
                    "无法删除",
                    MessageBoxImage.Warning);
                return;
            }

            var gameRoot = GetCurrentGameRoot();
            if (gameRoot == null)
            {
                ShowInfo("请先在第一步选择并「确定」《战地风云6》游戏根目录，再删除配音包。", "无法删除", MessageBoxImage.Warning);
                return;
            }

            if (!option.IsVoicePackInstalled)
            {
                ShowInfo($"未检测到「{option.Name}」的配音包（可能尚未安装），无需删除。", "未安装", MessageBoxImage.Information);
                return;
            }

            var existing = GetVoicePackDirectories(gameRoot, option.VoiceFolder)
                .Where(Directory.Exists)
                .ToList();

            if (existing.Count == 0)
            {
                ShowInfo($"未在游戏目录中找到「{option.Name}」的配音文件。", "未找到", MessageBoxImage.Warning);
                return;
            }

            long size = GetTotalSize(existing);
            var confirm =
                $"确定要删除「{option.Name}」的配音包吗？\n\n"
                + $"将把以下 {existing.Count} 个目录移入回收站（可在回收站还原）：\n"
                + string.Join("\n", existing.Select(p => "· " + MakeRelativeDisplay(gameRoot, p)))
                + $"\n\n合计约 {FormatSize(size)}。";

            if (MessageBox.Show(this, confirm, "删除配音包", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                return;
            }

            if (!RecycleBin.TryMoveToRecycleBin(existing, out var error))
            {
                AppLog.Error($"删除配音包失败（{option.Name}）：{error}");
                ShowInfo($"移入回收站失败：{error}", "删除失败", MessageBoxImage.Error);
                return;
            }

            AppLog.Info($"已将配音包「{option.Name}」移入回收站，目录：{string.Join("; ", existing)}，约 {FormatSize(size)}。");

            // 重新扫描，刷新「已安装配音包」列的勾选状态。
            LoadGameDetails(gameRoot);

            ShowInfo(
                $"已将「{option.Name}」的配音包移入回收站（约 {FormatSize(size)}）。\n如需恢复，请在 Windows 回收站中还原。",
                "已移入回收站",
                MessageBoxImage.Information);
        }

        /// <summary>
        /// 第二步语言包列表选择变化：
        /// 选中当前界面语言时直接禁用右侧两个按钮（界面语言无需下载/更新或删除）；
        /// 其余情况启用按钮，已安装配音包的语言显示「更新配音包」，否则「下载配音包」。
        /// </summary>
        private void LanguagePackList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateLanguagePackButtons();
        }

        /// <summary>
        /// 按当前选中项刷新右侧「下载/更新配音包」与「删除配音包」两个按钮的状态。
        /// 以下情况直接禁用两个按钮：界面语言；以及没有独立配音包的语言（阿拉伯语、繁体中文，实际使用英语配音）。
        /// </summary>
        private void UpdateLanguagePackButtons()
        {
            var option = LanguagePackList.SelectedItem as LanguagePackOption;

            // 界面语言：无需下载/更新或删除。
            // 无独立配音包的语言（阿拉伯语、繁体中文）使用英语配音，也没有可单独下载/删除的配音包。
            if (option != null
                && (option.IsInterfaceLanguage || string.IsNullOrEmpty(option.VoiceFolder)))
            {
                DownloadVoicePackButton.Content = "下载配音包";
                DownloadVoicePackButton.IsEnabled = false;
                DeleteVoicePackButton.IsEnabled = false;
                return;
            }

            DownloadVoicePackButton.IsEnabled = true;
            DeleteVoicePackButton.IsEnabled = true;

            var isUpdate = option != null && IsUpdateTarget(option);
            DownloadVoicePackButton.Content = isUpdate ? "更新配音包" : "下载配音包";
        }

        /// <summary>是否为需要「更新」的目标：该语言的配音包已安装，且它不是当前界面语言。</summary>
        private static bool IsUpdateTarget(LanguagePackOption option)
            => option.IsVoicePackInstalled && !option.IsInterfaceLanguage;

        /// <summary>
        /// 「下载配音包」按钮：用打包的官方 DepotDownloader（SteamRE）下载所选 Depot，
        /// 下载完成后合并到游戏目录。登录与进度在下载窗口内完成。
        /// </summary>
        private void DownloadVoicePack_Click(object sender, RoutedEventArgs e)
        {
            if (LanguagePackList.SelectedItem is not LanguagePackOption option)
            {
                ShowInfo("请先在列表中选择要下载的配音包。", "未选择", MessageBoxImage.Warning);
                return;
            }

            var gameRoot = GetCurrentGameRoot();
            if (gameRoot == null)
            {
                ShowInfo("请先在第一步选择并「确定」《战地风云6》游戏根目录，再下载配音包。", "无法下载", MessageBoxImage.Warning);
                return;
            }

            if (!EnsureGameNotRunning("下载配音包"))
            {
                return;
            }

            // 配音包是 Steam Depot 内容，与本地安装方式无关：EA 版同样可以登录
            // 拥有《战地风云6》的 Steam 账号下载。没有 Steam 清单时使用固定的 App ID。
            var appIdText = string.IsNullOrEmpty(_currentGame?.AppId)
                ? Battlefield6SteamAppId
                : _currentGame!.AppId;
            if (!uint.TryParse(appIdText, out var appId) || !uint.TryParse(option.DepotId, out var depotId))
            {
                ShowInfo("缺少有效的 App ID 或 Depot ID，无法下载。", "无法下载", MessageBoxImage.Warning);
                return;
            }

            var action = IsUpdateTarget(option) ? "更新" : "下载";
            var warning =
                $"即将{action}「{option.Name}」（Depot {option.DepotId}）并合并到：\n{gameRoot}\n\n"
                + "需要登录拥有《战地风云6》的 Steam 账号；下载和合并期间请先关闭游戏。\n是否继续？";
            if (MessageBox.Show(this, warning, $"{action}配音包", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                return;
            }

            // 先经过独立的登录窗口；同一进程内已登录则直接复用会话。
            if (!DepotSession.IsAlive)
            {
                var login = new LoginWindow { Owner = this };
                if (login.ShowDialog() != true)
                {
                    return;
                }
            }

            var download = new DownloadWindow(appId, depotId, gameRoot) { Owner = this };
            if (download.ShowDialog() == true)
            {
                AppLog.Info($"配音包「{option.Name}」（Depot {option.DepotId}）已{action}并合并到 {gameRoot}。");
                LoadGameDetails(gameRoot);
                ShowInfo($"「{option.Name}」配音包已{action}并合并到游戏目录。", $"{action}完成", MessageBoxImage.Information);
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            DepotSession.Logout();
            base.OnClosed(e);
        }

        /// <summary>取当前已确认的游戏根目录；未加载/无效时返回 null。</summary>
        private string? GetCurrentGameRoot()
        {
            if (_currentGame != null && Directory.Exists(_currentGame.GameRoot))
            {
                return _currentGame.GameRoot;
            }

            var path = (GamePathTextBox.Text ?? string.Empty).Trim().Trim('"');
            if (Directory.Exists(path))
            {
                var (ok, _) = DetectGameRoot(path);
                if (ok)
                {
                    return path;
                }
            }

            return null;
        }

        /// <summary>
        /// 操作前确认《战地风云6》没有在运行；若在运行则提示用户先退出并返回 false。
        /// </summary>
        private bool EnsureGameNotRunning(string action)
        {
            if (!GameProcess.IsRunning())
            {
                return true;
            }

            AppLog.Warn($"尝试{action}时检测到游戏正在运行（bf6）。");
            ShowInfo(
                $"检测到《战地风云6》正在运行（bf6.exe）。\n\n请先完全退出游戏后再{action}，"
                + "否则可能因文件被占用而失败，或因云存档同步覆盖本地设置。",
                "游戏正在运行",
                MessageBoxImage.Warning);
            return false;
        }

        /// <summary>某配音语言对应的所有 depot 目录（主体/首体验/各增量/单人分支）。</summary>
        private static List<string> GetVoicePackDirectories(string gameRoot, string voiceFolder)
        {
            var win32 = Path.Combine(gameRoot, "Data", "Win32");
            return new List<string>
            {
                Path.Combine(win32, "installation", "commonbase", voiceFolder),
                Path.Combine(win32, "installation", "initialexperienceinstallpackage", voiceFolder),
                Path.Combine(win32, "installation", "freetrialinstallpackage", voiceFolder),
                Path.Combine(win32, "installation", "grainstallpackage", voiceFolder),
                Path.Combine(win32, "installation", "san2installpackage", voiceFolder),
                Path.Combine(win32, "SP", "installation", "san1installpackage", voiceFolder),
            };
        }

        /// <summary>递归统计若干目录下文件的总字节数（读取失败的文件忽略）。</summary>
        private static long GetTotalSize(IEnumerable<string> directories)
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

        /// <summary>把绝对路径显示为相对游戏根目录的形式，便于确认框阅读。</summary>
        private static string MakeRelativeDisplay(string gameRoot, string path)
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
        private static string FormatSize(long bytes)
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

        /// <summary>
        /// 从单人/多人设置文件的 GstAudio.AudioLanguage 读取当前配音语言，并同步到下拉框。
        /// </summary>
        private void LoadVoiceLanguageFromSettings()
        {
            _suppressVoiceLanguageChanged = true;
            try
            {
                var paths = BattlefieldProfile.GetProfilePaths();

                int? singleValue = null;
                int? multiValue = null;
                if (paths.Count > 0 && BattlefieldProfile.TryReadAudioLanguage(paths[0], out var sv))
                {
                    singleValue = sv;
                }
                if (paths.Count > 1 && BattlefieldProfile.TryReadAudioLanguage(paths[1], out var mv))
                {
                    multiValue = mv;
                }

                var currentValue = singleValue ?? multiValue;
                if (currentValue is not int value)
                {
                    VoiceLanguageHintText.Text = "未找到设置文件中的配音语言（GstAudio.AudioLanguage），保持默认。";
                    return;
                }

                var match = VoiceLanguageComboBox.Items
                    .OfType<VoiceLanguageOption>()
                    .FirstOrDefault(o => string.Equals(
                        o.DepotId,
                        value.ToString(CultureInfo.InvariantCulture),
                        StringComparison.Ordinal));

                if (match == null)
                {
                    VoiceLanguageComboBox.SelectedIndex = -1;
                    VoiceLanguageHintText.Text = $"设置文件中的配音语言值 {value} 不在候选列表中。";
                    return;
                }

                VoiceLanguageComboBox.SelectedItem = match;

                if (singleValue.HasValue && multiValue.HasValue && singleValue.Value != multiValue.Value)
                {
                    VoiceLanguageHintText.Text =
                        $"单人存档({singleValue.Value})与多人存档({multiValue.Value})的配音语言不一致，当前以单人为准，修改后将同步两者。";
                }
                else
                {
                    VoiceLanguageHintText.Text = $"当前设置文件中的配音语言：{match.Name}（{match.Code}）。";
                }
            }
            finally
            {
                _suppressVoiceLanguageChanged = false;
            }
        }

        /// <summary>
        /// 用户更改配音语言：仅记录待修改的选择，不立即写文件；需点击「确认」后才执行修改。
        /// </summary>
        private void VoiceLanguageComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressVoiceLanguageChanged)
            {
                return;
            }

            if (VoiceLanguageComboBox.SelectedItem is not VoiceLanguageOption option)
            {
                return;
            }

            VoiceLanguageHintText.Text = $"已选择「{option.Name}（{option.Code}）」，点击「确认」后才会写入设置文件。";
        }

        /// <summary>
        /// 「确认」按钮：把当前下拉框选择的配音语言写入单人/多人设置文件（写入前自动备份）。
        /// </summary>
        private void ConfirmVoiceLanguage_Click(object sender, RoutedEventArgs e)
        {
            if (!_gameDetailsLoaded)
            {
                ShowInfo("请先在第一步点击「确定」加载游戏信息后再修改配音语言。", "尚未加载", MessageBoxImage.Warning);
                return;
            }

            if (VoiceLanguageComboBox.SelectedItem is not VoiceLanguageOption option)
            {
                ShowInfo("请先选择要使用的配音语言。", "未选择", MessageBoxImage.Warning);
                return;
            }

            ApplyVoiceLanguage(option);
        }

        /// <summary>
        /// 「恢复默认」按钮：立即把配音语言写回默认值（Depot 0），写入前自动备份。
        /// </summary>
        private void RestoreDefaultVoiceLanguage_Click(object sender, RoutedEventArgs e)
        {
            if (!_gameDetailsLoaded)
            {
                ShowInfo("请先在第一步点击「确定」加载游戏信息后再修改配音语言。", "尚未加载", MessageBoxImage.Warning);
                return;
            }

            var defaultOption = VoiceLanguageComboBox.Items
                .OfType<VoiceLanguageOption>()
                .FirstOrDefault(o => string.Equals(o.Code, "Default", StringComparison.OrdinalIgnoreCase));

            if (defaultOption == null)
            {
                ShowInfo("未找到「默认」配音语言选项。", "操作失败", MessageBoxImage.Error);
                return;
            }

            if (ApplyVoiceLanguage(defaultOption, restoringDefault: true))
            {
                // 写入成功后同步下拉框显示为「默认」。
                _suppressVoiceLanguageChanged = true;
                try
                {
                    VoiceLanguageComboBox.SelectedItem = defaultOption;
                }
                finally
                {
                    _suppressVoiceLanguageChanged = false;
                }
            }
        }

        /// <summary>
        /// 「清空备份」按钮：把设置目录下的整个备份文件夹（bak）移入回收站（可在回收站还原）。
        /// 不依赖第一步「确定」，随时可清空。
        /// </summary>
        private void ClearBackup_Click(object sender, RoutedEventArgs e)
        {
            var settingsDir = BattlefieldProfile.GetSettingsDirectory();
            var backupRoot = Path.Combine(settingsDir, "bak");

            if (!Directory.Exists(backupRoot))
            {
                ShowInfo("当前没有可清空的备份。", "无需清空", MessageBoxImage.Information);
                return;
            }

            // 统计备份份数与占用体积，便于在确认框中展示。
            var backupCount = 0;
            long size = 0;
            try
            {
                var subDirs = Directory.GetDirectories(backupRoot);
                backupCount = subDirs.Length;
                size = GetTotalSize(subDirs);

                foreach (var file in Directory.GetFiles(backupRoot, "*", SearchOption.TopDirectoryOnly))
                {
                    try
                    {
                        size += new FileInfo(file).Length;
                    }
                    catch
                    {
                        // 忽略单个文件读取失败
                    }
                }
            }
            catch
            {
                // 统计失败不影响清空流程
            }

            var confirm =
                "确定要清空备份吗？\n\n"
                + "将把整个备份文件夹移入回收站（可在回收站还原）：\n"
                + backupRoot + "\n\n"
                + (backupCount > 0 ? $"共 {backupCount} 份备份，" : string.Empty)
                + $"约 {FormatSize(size)}。";

            if (MessageBox.Show(this, confirm, "清空备份", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                return;
            }

            if (!RecycleBin.TryMoveToRecycleBin(new[] { backupRoot }, out var error))
            {
                AppLog.Error($"清空备份失败：{error}");
                ShowInfo($"移入回收站失败：{error}", "清空失败", MessageBoxImage.Error);
                return;
            }

            AppLog.Info($"已清空备份文件夹（{backupCount} 份，约 {FormatSize(size)}）：{backupRoot}");
            ShowInfo(
                $"已清空备份文件夹并移入回收站（约 {FormatSize(size)}）。\n如需恢复，请在 Windows 回收站中还原。",
                "已清空备份",
                MessageBoxImage.Information);
        }

        /// <summary>
        /// 将指定配音语言写入单人/多人设置文件（写入前自动备份、写入后读回校验），并弹窗告知结果。
        /// 备份仅保留最近 3 份。返回是否成功完成（未发生异常）；
        /// <paramref name="restoringDefault"/> 为真时使用「恢复默认」的文案。
        /// </summary>
        private bool ApplyVoiceLanguage(VoiceLanguageOption option, bool restoringDefault = false)
        {
            if (!EnsureGameNotRunning("修改配音语言"))
            {
                return false;
            }

            if (!int.TryParse(option.DepotId, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
            {
                ShowInfo($"无法识别的配音语言：{option.Name}。", "修改失败", MessageBoxImage.Error);
                return false;
            }

            var paths = BattlefieldProfile.GetProfilePaths();
            if (!paths.Any(File.Exists))
            {
                var notFound = "未找到《战地风云6》设置文件（PROFSAVE_profile / PROFSAVEbf6mp_profile），无法写入。\n设置目录：" + BattlefieldProfile.GetSettingsDirectory();
                AppLog.Warn(notFound);
                ShowInfo(notFound, "无法修改", MessageBoxImage.Warning);
                return false;
            }

            var backups = new List<string>();
            var errors = new List<string>();
            var settingsDir = BattlefieldProfile.GetSettingsDirectory();
            var backupFolder = BattlefieldProfile.GetBackupFolder(settingsDir, DateTime.Now);

            foreach (var path in paths)
            {
                try
                {
                    var backup = BattlefieldProfile.WriteAudioLanguage(path, value, backupFolder);
                    if (backup != null)
                    {
                        backups.Add(backup);
                    }
                }
                catch (Exception ex)
                {
                    errors.Add($"{Path.GetFileName(path)}：{ex.Message}");
                }
            }

            // 备份仅保留最近 3 份（本次备份文件夹始终保留）。
            BattlefieldProfile.PruneBackups(settingsDir, 3, backupFolder);

            if (errors.Count > 0)
            {
                var message = "修改配音语言时出错：\n" + string.Join("\n", errors);
                if (backups.Count > 0)
                {
                    message += "\n\n已创建的备份文件：\n" + string.Join("\n", backups.Select(Path.GetFileName));
                }

                AppLog.Error(message);
                ShowInfo(message, "修改失败", MessageBoxImage.Error);
                return false;
            }

            if (backups.Count == 0)
            {
                AppLog.Info($"配音语言未变化，无需写入（{option.Name} {option.Code} → Depot {option.DepotId}）。");
                VoiceLanguageHintText.Text = restoringDefault
                    ? "配音语言已是默认值，无需修改。"
                    : $"配音语言已是「{option.Name}（{option.Code}）」，无需修改。";
                return true;
            }

            var backupFolderDisplay = Path.GetDirectoryName(backups[0]) ?? backupFolder;
            var successMessage =
                (restoringDefault ? "已恢复默认配音语言。\n" : $"已修改配音语言为「{option.Name}（{option.Code}）」。\n")
                + $"备份文件夹：{backupFolderDisplay}\n"
                + "备份文件：\n"
                + string.Join("\n", backups.Select(Path.GetFileName));
            AppLog.Info($"配音语言已写入：{option.Name}（{option.Code}，Depot {option.DepotId}），备份 {backups.Count} 份。");
            ShowInfo(successMessage, restoringDefault ? "已恢复默认" : "修改成功", MessageBoxImage.Information);
            return true;
        }

        /// <summary>
        /// 第一步：选择《战地风云6》游戏根目录。
        /// </summary>
        private void SelectFolder_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFolderDialog
            {
                Title = "选择《战地风云6》游戏根目录",
                Multiselect = false,
            };

            var current = (GamePathTextBox.Text ?? string.Empty).Trim().Trim('"');
            if (Directory.Exists(current))
            {
                dialog.InitialDirectory = current;
            }

            if (dialog.ShowDialog(this) == true)
            {
                GamePathTextBox.Text = dialog.FolderName;
                ResetDerivedDisplays();
                SetStatus("已选择目录，请点击右侧「确定」校验是否为游戏根目录。");
            }
        }

        /// <summary>
        /// 确定按钮：校验所选目录是否为《战地风云6》游戏根目录。
        /// </summary>
        private void Detect_Click(object sender, RoutedEventArgs e)
        {
            var path = (GamePathTextBox.Text ?? string.Empty).Trim().Trim('"');

            if (path.Length == 0)
            {
                ResetDerivedDisplays();
                SetStatus("路径错误", Brushes.Red);
                return;
            }

            if (!Directory.Exists(path))
            {
                ResetDerivedDisplays();
                SetStatus("路径错误", Brushes.Red);
                return;
            }

            try
            {
                var (ok, _) = DetectGameRoot(path);
                if (!ok)
                {
                    ResetDerivedDisplays();
                    SetStatus("路径错误", Brushes.Red);
                    return;
                }

                LoadGameDetails(path);
                SetStatus("路径正确，已加载游戏信息并标记已安装配音包。", Brushes.Green);
            }
            catch (Exception ex)
            {
                AppLog.Error("校验游戏目录时出错", ex);
                ResetDerivedDisplays();
                SetStatus("路径错误", Brushes.Red);
            }
        }

        /// <summary>
        /// 点击「确定」后加载派生信息：界面语言标记、已安装配音包、当前配音语言。
        /// </summary>
        private void LoadGameDetails(string path)
        {
            var games = SteamGameLocator.FindBattlefield6();
            _currentGame = games.FirstOrDefault(g => SamePath(g.GameRoot, path));

            // 已安装配音包：按游戏目录特征扫描，在「已安装配音包」列打勾。
            // 界面语言：Steam 版读 ACF 的 UserConfig.language；EA 版读 EA App 注册表的 Locale。
            var installedVoiceCodes = DetectInstalledVoicePacks(path);
            LanguagePackList.ItemsSource = BuildLanguagePackList(
                GetCurrentInterfaceLanguageChineseName(path),
                installedVoiceCodes);
            UpdateLanguagePackButtons();

            // 当前配音语言：读取设置文件。
            LoadVoiceLanguageFromSettings();

            _gameDetailsLoaded = true;
        }

        /// <summary>清空所有需要点击「确定」后才显示的派生信息。</summary>
        private void ResetDerivedDisplays()
        {
            _gameDetailsLoaded = false;
            _currentGame = null;
            LanguagePackList.ItemsSource = BuildLanguagePackList(string.Empty);
            UpdateLanguagePackButtons();
            ResetVoiceLanguageDisplay();
        }

        /// <summary>清空第三步显示并暂停写文件，避免未点「确定」时误改设置。</summary>
        private void ResetVoiceLanguageDisplay()
        {
            _suppressVoiceLanguageChanged = true;
            VoiceLanguageComboBox.SelectedIndex = 0;
            VoiceLanguageHintText.Text = string.Empty;
        }

        private static bool SamePath(string left, string right)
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

        /// <summary>
        /// 扫描按钮：先按 Steam 元数据（appmanifest_*.acf）探测；找不到时再按 EA 平台线索
        /// （注册表 Install Dir、卸载项 InstallLocation、EA 默认目录、浅层全盘扫描）探测，
        /// 命中后自动填写路径。扫描阶段不检查游戏内容；需随后点击「确定」才加载
        /// 已安装配音包、界面语言、当前配音语言等信息。
        /// </summary>
        private void Scan_Click(object sender, RoutedEventArgs e) => PerformScan();

        /// <summary>
        /// 探测游戏目录并填入路径框（不加载游戏信息，需用户随后点击「确定」）。
        /// <paramref name="auto"/> 为真表示启动时的自动扫描，此时「未找到」只给出温和提示而非报错观感。
        /// </summary>
        private void PerformScan(bool auto = false)
        {
            try
            {
                var games = SteamGameLocator.FindBattlefield6();

                if (games.Count > 0)
                {
                    FillScannedPath(games[0].GameRoot, "已找到《战地风云6》");
                    return;
                }

                // 兜底一：直接在 Steam 库里找包含 bf6.exe 的目录
                var direct = SteamGameLocator.FindByDirectScan();
                if (direct.Count > 0)
                {
                    FillScannedPath(direct[0], "已找到游戏目录");
                    return;
                }

                // 兜底二：通过 EA 平台（EA app / Origin）的注册表与默认目录探测
                var eaGames = EaGameLocator.FindBattlefield6();
                if (eaGames.Count > 0)
                {
                    FillScannedPath(
                        eaGames[0].GameRoot,
                        $"已找到《战地风云6》（EA 平台 · {eaGames[0].Source}）");
                    return;
                }

                // 兜底三：目录框已有有效路径时，沿用该路径（仅校验是否为游戏根目录，不检查内容）。
                // 自动扫描在进入本方法前已确认目录框为空，因此不会命中此分支。
                var current = (GamePathTextBox.Text ?? string.Empty).Trim().Trim('"');
                if (Directory.Exists(current) && DetectGameRoot(current).Ok)
                {
                    FillScannedPath(current, "已按当前填写的目录");
                    return;
                }

                ResetDerivedDisplays();

                if (auto)
                {
                    // 启动自动扫描未命中：保持与手动一致的可操作提示，但不显示为红色错误。
                    SetStatus("未自动找到《战地风云6》，请点击「扫描」重试或手动选择游戏根目录。");
                }
                else
                {
                    SetStatus("未在 Steam / EA 平台找到《战地风云6》，请手动选择游戏根目录，或确认游戏已安装。");
                }
            }
            catch (Exception ex)
            {
                AppLog.Error("扫描游戏目录时出错", ex);
                ResetDerivedDisplays();

                if (auto)
                {
                    // 启动自动扫描失败时不打断用户，仅提示可手动操作。
                    SetStatus("自动扫描未能完成，请点击「扫描」重试或手动选择游戏根目录。");
                }
                else
                {
                    SetStatus($"扫描出错：{ex.Message}");
                }
            }
        }

        /// <summary>
        /// 扫描阶段只把探测到的目录写入路径框并清空派生信息，提示用户点击「确定」后再检查游戏内容。
        /// </summary>
        private void FillScannedPath(string directory, string prefix)
        {
            GamePathTextBox.Text = directory;
            ResetDerivedDisplays();
            SetStatus($"{prefix}：{directory}\r\n请点击右侧「确定」检查游戏内容。", Brushes.Green);
        }

        private static (bool Ok, string Message) DetectGameRoot(string path)
        {
            // 游戏根目录下必须存在 bf6.exe
            var exePath = Path.Combine(path, "bf6.exe");
            if (!File.Exists(exePath))
            {
                return (false, "未在游戏根目录找到 bf6.exe，请确认选择的是《战地风云6》游戏根目录。");
            }

            var detail = new List<string> { "bf6.exe" };
            if (Directory.Exists(Path.Combine(path, "Data")))
            {
                detail.Add("Data");
            }
            if (Directory.Exists(Path.Combine(path, "Data", "Win32")))
            {
                detail.Add(@"Data\Win32");
            }

            return (true, $"已识别为《战地风云6》游戏目录。 检测到：{string.Join("、", detail)}");
        }

        private void SetStatus(string message)
        {
            StatusText.Text = message;
            StatusText.Foreground = Brushes.Black;
        }

        private void SetStatus(string message, Brush brush)
        {
            StatusText.Text = message;
            StatusText.Foreground = brush;
        }

        /// <summary>
        /// 显示提示框并把信息同步到第三步提示行。
        /// </summary>
        private void ShowInfo(string message, string title, MessageBoxImage icon)
        {
            VoiceLanguageHintText.Text = message;
            MessageBox.Show(this, message, title, MessageBoxButton.OK, icon);
        }

        /// <summary>
        /// 点击底部的外部链接（作者主页、版本仓库等）时，用系统默认浏览器打开。
        /// </summary>
        private void ExternalLink_RequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
            }
            catch
            {
                // 打开浏览器失败时忽略，避免影响主功能。
            }

            e.Handled = true;
        }
    }

    /// <summary>
    /// 第三步「修改配音语言」下拉项：中文名称、语言代码、对应的 Steam 音频 Depot ID。
    /// </summary>
    public sealed class VoiceLanguageOption
    {
        public string Name { get; init; } = "";

        public string Code { get; init; } = "";

        public string DepotId { get; init; } = "";
    }

    /// <summary>
    /// 第二步「下载音频文件」列表项：中文语言名与对应的 Steam 音频 Depot ID。
    /// </summary>
    public sealed class LanguagePackOption
    {
        public string Name { get; init; } = "";

        public string DepotId { get; init; } = "";

        /// <summary>该语言对应的配音文件夹名（如 voen）；无独立配音的语言为空。</summary>
        public string VoiceFolder { get; init; } = "";

        /// <summary>是否为当前 Steam 界面语言。</summary>
        public bool IsInterfaceLanguage { get; init; }

        /// <summary>该语言对应的配音包是否已安装（由扫描游戏目录得出）。</summary>
        public bool IsVoicePackInstalled { get; init; }

        /// <summary>界面语言列的显示文本：命中显示 ✓，否则为空。</summary>
        public string InterfaceMark => IsInterfaceLanguage ? "✓" : "";

        /// <summary>已安装配音包列的显示文本：已安装显示 ✓，否则为空。</summary>
        public string InstalledMark => IsVoicePackInstalled ? "✓" : "";
    }
}