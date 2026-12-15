using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Navigation;
using BF6_Voice_Switcher.Services;
using BF6_Voice_Switcher.Views.UserControls;

namespace BF6_Voice_Switcher
{
    /// <summary>
    /// 主窗口：仅作为宿主，组合三个步骤组件并串联它们之间的事件。
    /// </summary>
    public partial class MainWindow : Window
    {
        private readonly GameSession _session = new();

        public MainWindow()
        {
            InitializeComponent();

            VersionLink.Inlines.Add(new Run(GetDisplayVersion()));

            // 未确认第一步时，第二、三步仍可回退到第一步路径框里填写的有效目录（保持旧行为）。
            _session.GameRootResolver = () => Step1View.ResolveValidGameRoot();

            // 第一步：确认后生产游戏信息，清空/扫描未命中时重置派生状态。
            Step1View.GameConfirmed += OnGameConfirmed;
            Step1View.GameCleared += OnGameCleared;

            // 第二步：需要共享上下文，并在删除/下载后通知第二、三步刷新。
            Step2View.Session = _session;
            Step2View.InfoRequested += OnInfoRequested;
            Step2View.GameDetailsChanged += OnGameDetailsChanged;
            Step2View.VoicePackDeleted += OnVoicePackDeleted;

            // 第三步：需要共享上下文以判断是否已加载游戏信息。
            Step3View.Session = _session;
            Step3View.InfoRequested += OnInfoRequested;
        }

        /// <summary>第一步「确定」成功：写入共享状态并刷新第二、三步。</summary>
        private void OnGameConfirmed(object? sender, GameConfirmedEventArgs e)
        {
            // 正确识别到游戏目录后，把日志切换到游戏目录下，并迁移旧版 AppData 日志。
            AppLog.Info($"已确认游戏目录：{e.GameRoot}");
            AppLog.UseGameDirectory(e.GameRoot);

            _session.CurrentGame = e.Game;
            _session.GameRoot = e.GameRoot;
            _session.GameDetailsLoaded = true;

            Step2View.Refresh(e.GameRoot, e.Game);
            Step3View.ReloadVoiceLanguage();
        }

        /// <summary>目录被清空/扫描未命中：清空共享状态并重置第二、三步。</summary>
        private void OnGameCleared(object? sender, EventArgs e)
        {
            _session.Clear();
            Step2View.Clear();
            Step3View.Clear();
        }

        /// <summary>第二步删除/下载完成：按当前游戏目录重新加载第二步列表与第三步配音语言。</summary>
        private void OnGameDetailsChanged(object? sender, EventArgs e)
        {
            var gameRoot = _session.GameRoot;
            if (!string.IsNullOrEmpty(gameRoot))
            {
                Step2View.Refresh(gameRoot, _session.CurrentGame);
            }

            Step3View.ReloadVoiceLanguage();
        }

        /// <summary>第二步删除配音包成功：若被删除的是第三步当前选中的配音语言，则自动恢复默认（Depot 0）。</summary>
        private void OnVoicePackDeleted(object? sender, VoicePackDeletedEventArgs e)
        {
            Step3View.RestoreDefaultIfVoiceLanguageSelected(e.Option.VoiceFolder);
        }

        /// <summary>统一弹窗，并同步到第三步提示行（保持原有行为）。</summary>
        private void OnInfoRequested(object? sender, InfoRequestedEventArgs e)
        {
            Step3View.ShowHint(e.Message);
            MessageBox.Show(this, e.Message, e.Title, MessageBoxButton.OK, e.Icon);
        }

        protected override void OnClosed(EventArgs e)
        {
            DepotSession.Logout();
            base.OnClosed(e);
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
}
