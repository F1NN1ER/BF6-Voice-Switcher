using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using BF6_Voice_Switcher.Services;

namespace BF6_Voice_Switcher.Views.UserControls
{
    /// <summary>
    /// 第三步：修改音频配置（配音语言 / 恢复默认 / 清空备份）。
    /// </summary>
    public partial class Step3VoiceView : UserControl
    {
        /// <summary>主窗口持有的共享游戏上下文，由主窗口在构造后注入。</summary>
        internal GameSession? Session { get; set; }

        /// <summary>请求主窗口弹出提示（并同步到本步提示行）。</summary>
        public event EventHandler<InfoRequestedEventArgs>? InfoRequested;

        /// <summary>初始化/读取设置文件期间，抑制下拉框选择变化触发的写文件逻辑。</summary>
        private bool _suppressVoiceLanguageChanged = true;

        /// <summary>第一步「确定」是否已成功加载游戏信息（约束写操作）。</summary>
        private bool GameDetailsLoaded => Session?.GameDetailsLoaded == true;

        public Step3VoiceView()
        {
            InitializeComponent();

            InitVoiceLanguageOptions();

            // 界面语言、已安装配音包等派生信息统一在点击「确定」后加载。
            ResetVoiceLanguageDisplay();
        }

        /// <summary>
        /// 第一步确认后调用：从设置文件重读当前配音语言并同步到下拉框。
        /// </summary>
        public void ReloadVoiceLanguage() => LoadVoiceLanguageFromSettings();

        /// <summary>清空第三步显示并暂停写文件，避免未点「确定」时误改设置。</summary>
        public void Clear() => ResetVoiceLanguageDisplay();

        /// <summary>
        /// 第二步删除配音包后调用：若被删除的配音包正是第三步当前选中的配音语言，
        /// 则自动恢复默认（Depot 0），并同步下拉框显示为「默认」。
        /// </summary>
        /// <param name="voiceFolder">被删除配音包对应的配音文件夹名（如 voen）。</param>
        /// <returns>是否触发了自动恢复默认。</returns>
        public bool RestoreDefaultIfVoiceLanguageSelected(string voiceFolder)
        {
            if (string.IsNullOrEmpty(voiceFolder)
                || VoiceLanguageComboBox.SelectedItem is not VoiceLanguageOption selected
                || !string.Equals(selected.VoiceFolder, voiceFolder, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var defaultOption = FindDefaultOption();
            if (defaultOption == null)
            {
                return false;
            }

            if (!ApplyVoiceLanguage(defaultOption, restoringDefault: true))
            {
                return false;
            }

            SelectVoiceLanguageOption(defaultOption);
            return true;
        }

        /// <summary>把提示文本同步到本步底部提示行（主窗口统一调用，保持原有行为）。</summary>
        public void ShowHint(string message) => VoiceLanguageHintText.Text = message;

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

        /// <summary>清空第三步显示并暂停写文件，避免未点「确定」时误改设置。</summary>
        private void ResetVoiceLanguageDisplay()
        {
            _suppressVoiceLanguageChanged = true;
            VoiceLanguageComboBox.SelectedIndex = 0;
            VoiceLanguageHintText.Text = string.Empty;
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
            if (!GameDetailsLoaded)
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
            if (!GameDetailsLoaded)
            {
                ShowInfo("请先在第一步点击「确定」加载游戏信息后再修改配音语言。", "尚未加载", MessageBoxImage.Warning);
                return;
            }

            var defaultOption = FindDefaultOption();

            if (defaultOption == null)
            {
                ShowInfo("未找到「默认」配音语言选项。", "操作失败", MessageBoxImage.Error);
                return;
            }

            if (ApplyVoiceLanguage(defaultOption, restoringDefault: true))
            {
                // 写入成功后同步下拉框显示为「默认」。
                SelectVoiceLanguageOption(defaultOption);
            }
        }

        /// <summary>找到「默认」配音语言选项（Depot 0）。</summary>
        private VoiceLanguageOption? FindDefaultOption()
            => VoiceLanguageComboBox.Items
                .OfType<VoiceLanguageOption>()
                .FirstOrDefault(o => string.Equals(o.Code, "Default", StringComparison.OrdinalIgnoreCase));

        /// <summary>在不触发选择变化提示的情况下，把下拉框选中项设为指定配音语言。</summary>
        private void SelectVoiceLanguageOption(VoiceLanguageOption option)
        {
            _suppressVoiceLanguageChanged = true;
            try
            {
                VoiceLanguageComboBox.SelectedItem = option;
            }
            finally
            {
                _suppressVoiceLanguageChanged = false;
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
                size = UiFormat.GetTotalSize(subDirs);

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
                + $"约 {UiFormat.FormatSize(size)}。";

            if (MessageBox.Show(Window.GetWindow(this), confirm, "清空备份", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                return;
            }

            if (!RecycleBin.TryMoveToRecycleBin(new[] { backupRoot }, out var error))
            {
                AppLog.Error($"清空备份失败：{error}");
                ShowInfo($"移入回收站失败：{error}", "清空失败", MessageBoxImage.Error);
                return;
            }

            AppLog.Info($"已清空备份文件夹（{backupCount} 份，约 {UiFormat.FormatSize(size)}）：{backupRoot}");
            ShowInfo(
                $"已清空备份文件夹并移入回收站（约 {UiFormat.FormatSize(size)}）。\n如需恢复，请在 Windows 回收站中还原。",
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
            var runningWarning = GameProcessGuard.GetRunningWarning("修改配音语言");
            if (runningWarning != null)
            {
                ShowInfo(runningWarning, "游戏正在运行", MessageBoxImage.Warning);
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

        private void ShowInfo(string message, string title, MessageBoxImage icon)
        {
            InfoRequested?.Invoke(this, new InfoRequestedEventArgs(message, title, icon));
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

        /// <summary>
        /// 该配音语言对应的配音文件夹名（如 voen）。由语言代码换算（EN → voen），
        /// 用于和第二步 LanguagePackOption.VoiceFolder 比对（两侧的显示名不完全一致）。
        /// 「默认」没有独立配音文件夹，返回空串。
        /// </summary>
        public string VoiceFolder => string.Equals(Code, "Default", StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : "vo" + Code.ToLowerInvariant();
    }
}
