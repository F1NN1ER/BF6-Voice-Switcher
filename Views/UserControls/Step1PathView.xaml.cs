using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using BF6_Voice_Switcher.Services;
using BF6_Voice_Switcher.Services.Locator;
using Microsoft.Win32;

namespace BF6_Voice_Switcher.Views.UserControls
{
    /// <summary>
    /// 第一步：选择《战地风云6》游戏根目录。仅负责探测/校验目录，确认后通过事件把结果交给主窗口。
    /// </summary>
    public partial class Step1PathView : UserControl
    {
        /// <summary>第一步「确定」成功：携带已确认的根目录与匹配到的游戏信息。</summary>
        internal event EventHandler<GameConfirmedEventArgs>? GameConfirmed;

        /// <summary>目录被清空/扫描未命中：第二、三步应重置为未加载状态。</summary>
        public event EventHandler? GameCleared;

        public Step1PathView()
        {
            InitializeComponent();
            // 窗口首次显示后自动执行一次「扫描」，只负责探测并填入游戏目录、提示用户点击「确定」，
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
        /// 返回第一步路径框中一个有效的游戏根目录（仅校验是否为游戏根目录，不检查内容）；
        /// 无效时返回 null。供主窗口作为未确认时的回退解析。
        /// </summary>
        public string? ResolveValidGameRoot()
        {
            var path = (GamePathTextBox.Text ?? string.Empty).Trim().Trim('"');
            return Directory.Exists(path) && DetectGameRoot(path).Ok ? path : null;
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

            if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
            GamePathTextBox.Text = dialog.FolderName;
            GameCleared?.Invoke(this, EventArgs.Empty);
            SetStatus("已选择目录，请点击右侧「确定」校验是否为游戏根目录。");
        }

        /// <summary>
        /// 确定按钮：校验所选目录是否为《战地风云6》游戏根目录。
        /// </summary>
        private void Detect_Click(object sender, RoutedEventArgs e)
        {
            var path = (GamePathTextBox.Text ?? string.Empty).Trim().Trim('"');

            if (path.Length == 0 || !Directory.Exists(path))
            {
                GameCleared?.Invoke(this, EventArgs.Empty);
                SetStatus("路径错误", Brushes.Red);
                return;
            }

            try
            {
                var (ok, _) = DetectGameRoot(path);
                if (!ok)
                {
                    GameCleared?.Invoke(this, EventArgs.Empty);
                    SetStatus("路径错误", Brushes.Red);
                    return;
                }

                var games = SteamGameLocator.FindBattlefield6();
                var game = games.FirstOrDefault(g => SamePath(g.GameRoot, path));
                GameConfirmed?.Invoke(this, new GameConfirmedEventArgs(path, game));
                SetStatus("路径正确，已加载游戏信息并标记已安装配音包。", Brushes.Green);
            }
            catch (Exception ex)
            {
                AppLog.Error("校验游戏目录时出错", ex);
                GameCleared?.Invoke(this, EventArgs.Empty);
                SetStatus("路径错误", Brushes.Red);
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

                GameCleared?.Invoke(this, EventArgs.Empty);

                // 启动自动扫描未命中：保持与手动一致的可操作提示，但不显示为红色错误。
                SetStatus(auto
                    ? "未自动找到《战地风云6》，请点击「扫描」重试或手动选择游戏根目录。"
                    : "未在 Steam / EA 平台找到《战地风云6》，请手动选择游戏根目录，或确认游戏已安装。");
            }
            catch (Exception ex)
            {
                AppLog.Error("扫描游戏目录时出错", ex);
                GameCleared?.Invoke(this, EventArgs.Empty);

                // 启动自动扫描失败时不打断用户，仅提示可手动操作。
                SetStatus(auto ? "自动扫描未能完成，请点击「扫描」重试或手动选择游戏根目录。" : $"扫描出错：{ex.Message}");
            }
        }

        /// <summary>
        /// 扫描阶段只把探测到的目录写入路径框并清空派生信息，提示用户点击「确定」后再检查游戏内容。
        /// </summary>
        private void FillScannedPath(string directory, string prefix)
        {
            GamePathTextBox.Text = directory;
            GameCleared?.Invoke(this, EventArgs.Empty);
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
    }
}