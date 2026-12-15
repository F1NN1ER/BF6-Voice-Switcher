using System.IO;
using System.Windows;
using System.Windows.Controls;
using BF6_Voice_Switcher.Services;
using BF6_Voice_Switcher.Services.Locator;

namespace BF6_Voice_Switcher.Views.UserControls
{
    /// <summary>
    /// 第二步：下载 / 删除配音包。列表中的界面语言与已安装标记由主窗口在第一步确认后传入。
    /// </summary>
    public partial class Step2PackView : UserControl
    {
        /// <summary>主窗口持有的共享游戏上下文，由主窗口在构造后注入。</summary>
        internal GameSession? Session { get; set; }

        /// <summary>请求主窗口弹出提示。</summary>
        public event EventHandler<InfoRequestedEventArgs>? InfoRequested;

        /// <summary>配音包被删除/下载后，第二、三步需要按当前游戏目录重新加载。</summary>
        public event EventHandler? GameDetailsChanged;

        /// <summary>配音包删除成功后触发，携带被删除的配音包（供主窗口判断是否自动恢复默认配音语言）。</summary>
        public event EventHandler<VoicePackDeletedEventArgs>? VoicePackDeleted;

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

        /// <summary>全部配音文件夹名（与语言对应的 voXX）。</summary>
        private static readonly string[] VoiceFolderCodes =
        {
            "voen", "vofr", "vode", "voes", "vomx", "voit", "voja", "vopl", "vocn", "voko", "vobr",
        };

        /// <summary>判定“配音已安装”时单语言 cas 的最小合计体积，用于排除文本包/占位包。</summary>
        private const long MinVoiceCasBytes = 100L * 1024 * 1024; // 100 MiB

        /// <summary>《战地风云6》的 Steam App ID；EA 版没有 Steam 清单时用它在 Steam 上下载配音 Depot。</summary>
        private const string Battlefield6SteamAppId = "2807960";

        public Step2PackView()
        {
            InitializeComponent();

            // 初始化「下载音频文件」中可下载的语言包列表（界面语言等标记留待「确定」后填充）。
            LanguagePackList.ItemsSource = BuildLanguagePackList(string.Empty);
            UpdateLanguagePackButtons();
        }

        /// <summary>
        /// 按当前游戏目录与游戏信息刷新语言包列表：界面语言打勾、已安装配音打勾，并刷新按钮状态。
        /// </summary>
        internal void Refresh(string gameRoot, SteamGameInfo? game)
        {
            // 已安装配音包：按游戏目录特征扫描，在「已安装配音包」列打勾。
            // 界面语言：Steam 版读 ACF 的 UserConfig.language；EA 版读 EA App 注册表的 Locale。
            var installedVoiceCodes = DetectInstalledVoicePacks(gameRoot);
            LanguagePackList.ItemsSource = BuildLanguagePackList(
                GetCurrentInterfaceLanguageChineseName(gameRoot, game),
                installedVoiceCodes);
            UpdateLanguagePackButtons();
        }

        /// <summary>清空派生信息，回到未加载状态。</summary>
        public void Clear()
        {
            LanguagePackList.ItemsSource = BuildLanguagePackList(string.Empty);
            UpdateLanguagePackButtons();
        }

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
        private static string GetCurrentInterfaceLanguageChineseName(string gameRoot, SteamGameInfo? game)
        {
            var fromSteam = GetInterfaceLanguageChineseName(game);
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

            var runningWarning = GameProcessGuard.GetRunningWarning("删除配音包");
            if (runningWarning != null)
            {
                ShowInfo(runningWarning, "游戏正在运行", MessageBoxImage.Warning);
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
            var uiLanguage = GetInterfaceLanguageChineseName(Session?.CurrentGame);
            if (string.IsNullOrEmpty(uiLanguage))
            {
                var rootForLanguage = Session?.ResolveGameRoot();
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

            var gameRoot = Session?.ResolveGameRoot();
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

            var size = UiFormat.GetTotalSize(existing);
            var confirm =
                $"确定要删除「{option.Name}」的配音包吗？\n\n"
                + $"将把以下 {existing.Count} 个目录移入回收站（可在回收站还原）：\n"
                + string.Join("\n", existing.Select(p => "· " + UiFormat.MakeRelativeDisplay(gameRoot, p)))
                + $"\n\n合计约 {UiFormat.FormatSize(size)}。";

            if (MessageBox.Show(Window.GetWindow(this), confirm, "删除配音包", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                return;
            }

            if (!RecycleBin.TryMoveToRecycleBin(existing, out var error))
            {
                AppLog.Error($"删除配音包失败（{option.Name}）：{error}");
                ShowInfo($"移入回收站失败：{error}", "删除失败", MessageBoxImage.Error);
                return;
            }

            AppLog.Info($"已将配音包「{option.Name}」移入回收站，目录：{string.Join("; ", existing)}，约 {UiFormat.FormatSize(size)}。");

            // 若被删除的配音包正是第三步当前选中的配音语言，交由主窗口通知第三步自动恢复默认（Depot 0）。
            VoicePackDeleted?.Invoke(this, new VoicePackDeletedEventArgs(option));

            // 重新扫描，刷新「已安装配音包」列的勾选状态（并让第三步重读配音语言）。
            GameDetailsChanged?.Invoke(this, EventArgs.Empty);

            ShowInfo(
                $"已将「{option.Name}」的配音包移入回收站（约 {UiFormat.FormatSize(size)}）。\n如需恢复，请在 Windows 回收站中还原。",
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
        /// 按当前选中项刷新右侧「下载/更新配音包」「删除配音包」与「验证配音包完整性」按钮的状态。
        /// 以下情况直接禁用两个按钮：界面语言；以及没有独立配音包的语言（阿拉伯语、繁体中文，实际使用英语配音）。
        /// </summary>
        private void UpdateLanguagePackButtons()
        {
            var option = LanguagePackList.SelectedItem as LanguagePackOption;

            // 「验证配音包完整性」只对已安装、有独立配音包目录的配音语言可用。
            VerifyVoicePackButton.IsEnabled = option != null
                && option.IsVoicePackInstalled
                && !string.IsNullOrEmpty(option.VoiceFolder);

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

        /// <summary>
        /// 「验证配音包完整性」按钮：读取 .DepotDownloader 的本地清单，逐 chunk 校验所选已安装配音包。
        /// 只读，不修改文件。
        /// </summary>
        private void VerifyVoicePack_Click(object sender, RoutedEventArgs e)
        {
            if (LanguagePackList.SelectedItem is not LanguagePackOption option)
            {
                ShowInfo("请先在列表中选择要验证的配音包。", "未选择", MessageBoxImage.Warning);
                return;
            }

            if (string.IsNullOrEmpty(option.VoiceFolder))
            {
                ShowInfo($"「{option.Name}」没有独立的配音包（借用英语配音），无法验证。", "无法验证", MessageBoxImage.Warning);
                return;
            }

            if (!option.IsVoicePackInstalled)
            {
                ShowInfo($"未检测到「{option.Name}」的配音包（可能尚未安装），无法验证。", "未安装", MessageBoxImage.Information);
                return;
            }

            var gameRoot = Session?.ResolveGameRoot();
            if (gameRoot == null)
            {
                ShowInfo("请先在第一步选择并「确定」《战地风云6》游戏根目录，再验证配音包。", "无法验证", MessageBoxImage.Warning);
                return;
            }

            if (!uint.TryParse(option.DepotId, out var depotId))
            {
                ShowInfo("缺少有效的 Depot ID，无法验证。", "无法验证", MessageBoxImage.Warning);
                return;
            }

            AppLog.Info($"开始验证配音包完整性：{option.Name}（Depot {option.DepotId}） → {gameRoot}。");

            var verify = new VoicePackVerifyWindow(option.Name, depotId, gameRoot)
            {
                Owner = Window.GetWindow(this)
            };
            verify.ShowDialog();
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

            var gameRoot = Session?.ResolveGameRoot();
            if (gameRoot == null)
            {
                ShowInfo("请先在第一步选择并「确定」《战地风云6》游戏根目录，再下载配音包。", "无法下载", MessageBoxImage.Warning);
                return;
            }

            var runningWarning = GameProcessGuard.GetRunningWarning("下载配音包");
            if (runningWarning != null)
            {
                ShowInfo(runningWarning, "游戏正在运行", MessageBoxImage.Warning);
                return;
            }

            // 配音包是 Steam Depot 内容，与本地安装方式无关：EA 版同样可以登录
            // 拥有《战地风云6》的 Steam 账号下载。没有 Steam 清单时使用固定的 App ID。
            var appIdText = string.IsNullOrEmpty(Session?.CurrentGame?.AppId)
                ? Battlefield6SteamAppId
                : Session!.CurrentGame!.AppId;
            if (!uint.TryParse(appIdText, out var appId) || !uint.TryParse(option.DepotId, out var depotId))
            {
                ShowInfo("缺少有效的 App ID 或 Depot ID，无法下载。", "无法下载", MessageBoxImage.Warning);
                return;
            }

            var action = IsUpdateTarget(option) ? "更新" : "下载";
            var warning =
                $"即将{action}「{option.Name}」（Depot {option.DepotId}）并合并到：\n{gameRoot}\n\n"
                + "需要登录拥有《战地风云6》或《战地风云：禁区冲突》的 Steam 账号；下载和合并期间请先关闭游戏。\n是否继续？";
            if (MessageBox.Show(Window.GetWindow(this), warning, $"{action}配音包", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                return;
            }

            var owner = Window.GetWindow(this);

            // 先经过独立的登录窗口；同一进程内已登录则直接复用会话。
            if (!DepotSession.IsAlive)
            {
                var login = new LoginWindow { Owner = owner };
                if (login.ShowDialog() != true)
                {
                    return;
                }
            }

            var download = new DownloadWindow(appId, depotId, gameRoot) { Owner = owner };
            if (download.ShowDialog() == true)
            {
                AppLog.Info($"配音包「{option.Name}」（Depot {option.DepotId}）已{action}并合并到 {gameRoot}。");
                GameDetailsChanged?.Invoke(this, EventArgs.Empty);
                ShowInfo($"「{option.Name}」配音包已{action}并合并到游戏目录。", $"{action}完成", MessageBoxImage.Information);
            }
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

        private void ShowInfo(string message, string title, MessageBoxImage icon)
        {
            InfoRequested?.Invoke(this, new InfoRequestedEventArgs(message, title, icon));
        }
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

    /// <summary>第二步删除配音包成功的事件参数：被删除的配音包选项。</summary>
    public sealed class VoicePackDeletedEventArgs : EventArgs
    {
        public VoicePackDeletedEventArgs(LanguagePackOption option) => Option = option;

        public LanguagePackOption Option { get; }
    }
}
