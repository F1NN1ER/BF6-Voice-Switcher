using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DepotDownloader;

namespace BF6_Voice_Switcher
{
    /// <summary>
    /// 下载窗口：复用已登录的进程内 DepotDownloader 会话下载指定 Depot，
    /// 通过重定向 Console 输出把进度转发到界面，完成后合并到游戏目录。
    /// </summary>
    public partial class DownloadWindow : Window
    {
        private static readonly Regex PercentRegex =
            new(@"^\s*(?<pct>\d+(?:[.,]\d+)?)\s*%\s+(?<file>.+)$", RegexOptions.Compiled);

        private static readonly Regex ProgressRegex =
            new(@"^\[PROGRESS\]\s+(?<done>\d+)\s+(?<total>\d+)(?:\s+(?<compressed>\d+))?$", RegexOptions.Compiled);

        private readonly uint _appId;
        private readonly uint _depotId;
        private readonly string _gameRoot;
        private readonly string _stagingDirectory;

        private CancellationTokenSource? _cts;
        private DispatcherTimer? _statsTimer;
        private bool _running;
        private bool _success;
        private volatile bool _cancelRequested;

        private double _percent;
        private long _reportedDownloaded;
        private long _reportedTotal;
        private long _reportedCompressed;
        private long _lastSpeedBytes;
        private double _speedEma;
        private DateTime _lastStatsAt = DateTime.UtcNow;
        private int _completedFiles;

        public DownloadWindow(uint appId, uint depotId, string gameRoot)
        {
            InitializeComponent();
            _appId = appId;
            _depotId = depotId;
            _gameRoot = gameRoot;
            // 直接把游戏根目录作为 DepotDownloader 的安装目录，实现“直接下载进游戏”并保留增量更新状态。
            _stagingDirectory = gameRoot;
            TargetText.Text = $"Depot {depotId} → {gameRoot}";
            StatusText.Text = "选择并发下载数，点击「开始下载」。文件会直接写入游戏目录（游戏根目录会生成 .DepotDownloader 增量记录）。";
        }

        private async void Start_Click(object sender, RoutedEventArgs e)
        {
            if (_running)
            {
                return;
            }

            StartButton.IsEnabled = false;
            StartButton.Content = "下载中…";
            ConcurrencyComboBox.IsEnabled = false;
            UseLancacheCheckBox.IsEnabled = false;
            await StartDownloadAsync();
        }

        private async Task StartDownloadAsync()
        {
            _cts?.Cancel();
            _cts = new CancellationTokenSource();

            _running = true;
            _success = false;
            _cancelRequested = false;
            _percent = 0;
            _reportedDownloaded = 0;
            _reportedTotal = 0;
            _reportedCompressed = 0;
            _lastSpeedBytes = 0;
            _speedEma = 0;
            _completedFiles = 0;
            _lastStatsAt = DateTime.UtcNow;
            DownloadProgressBar.Value = 0;
            LogBox.Clear();
            HeadlineText.Text = "正在下载配音包";
            StatusText.Text = "正在准备下载…";

            var writer = new ConsoleLineWriter(OnOutputLine);
            var oldOut = Console.Out;
            var oldErr = Console.Error;
            Console.SetOut(writer);
            Console.SetError(writer);

            try
            {
                if (!DepotSession.IsAlive)
                {
                    throw new InvalidOperationException("登录状态已失效，请重新登录后再下载。");
                }

                Directory.CreateDirectory(_stagingDirectory);

                // 在 UI 线程读取控件值，避免后台线程访问 WPF 对象。
                var concurrency = GetPreferredConcurrency();
                var useLancache = UseLancacheCheckBox.IsChecked == true;
                AppLog.Info($"开始下载 Depot {_depotId} → {_gameRoot}（并发 {concurrency}，Lancache={useLancache}）。");
                StartStatsTimer();

                await Task.Run(async () =>
                {
                    ContentDownloader.Config.InstallDirectory = _gameRoot;
                    ContentDownloader.Config.MaxDownloads = concurrency;
                    ContentDownloader.Config.VerifyAll = false;
                    ContentDownloader.Config.CellID = 0;
                    ContentDownloader.Config.DownloadManifestOnly = false;

                    if (useLancache)
                    {
                        try
                        {
                            await SteamKit2.CDN.Client.DetectLancacheServerAsync();
                        }
                        catch
                        {
                            // 检测失败按直连处理
                        }
                    }

                    // 同一个进程内多次下载时，DepotConfigStore 是静态单例，必须每次重新加载。
                    DepotConfigStore.Instance = null;

                    await ContentDownloader.DownloadAppAsync(
                        _appId,
                        new List<(uint depotId, ulong manifestId)>
                        {
                            (_depotId, ContentDownloader.INVALID_MANIFEST_ID),
                        },
                        "public", null, null, null, false, false);
                }, CancellationToken.None);

                if (_cancelRequested)
                {
                    StatusText.Text = "已取消。";
                    return;
                }

                StatusText.Text = "下载完成（直接写入游戏目录）。";
                _success = true;
                AppLog.Info($"下载完成：Depot {_depotId} → {_gameRoot}。");
                _percent = 100;
                DownloadProgressBar.Value = 1;
                HeadlineText.Text = "下载完成";
                StatusText.Text = "配音包已下载到游戏目录：\n" + _gameRoot
                    + "\n（未变文件会自动校验跳过；下次更新为增量更新）";
            }
            catch (Exception ex)
            {
                StatusText.Text = _cancelRequested ? "已取消。" : "下载失败：" + ex.Message;
                if (_cancelRequested)
                {
                    AppLog.Info($"下载已取消：Depot {_depotId}。");
                }
                else
                {
                    AppLog.Error($"下载失败：Depot {_depotId}", ex);
                    AppendLog("[错误] " + ex);
                }
            }
            finally
            {
                Console.SetOut(oldOut);
                Console.SetError(oldErr);
                StopStatsTimer();
                UpdateStats();
                _running = false;
                CancelButton.Content = "关闭";
                CancelButton.IsEnabled = true;
                StartButton.IsEnabled = !_success;
                StartButton.Content = _success ? "已完成" : "开始下载";
                ConcurrencyComboBox.IsEnabled = !_success;
                UseLancacheCheckBox.IsEnabled = !_success;
            }
        }

        /// <summary>处理 DepotDownloader 的一行输出：字节进度或文件完成百分比。</summary>
        private void OnOutputLine(string raw)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (string.IsNullOrEmpty(raw))
                {
                    return;
                }

                var progressMatch = ProgressRegex.Match(raw);
                if (progressMatch.Success
                    && long.TryParse(progressMatch.Groups["done"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var doneBytes)
                    && long.TryParse(progressMatch.Groups["total"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var totalBytes))
                {
                    _reportedDownloaded = doneBytes;
                    _reportedTotal = totalBytes;
                    _reportedCompressed = progressMatch.Groups["compressed"].Success
                        ? long.Parse(progressMatch.Groups["compressed"].Value, CultureInfo.InvariantCulture)
                        : doneBytes;
                    if (totalBytes > 0)
                    {
                        _percent = Math.Clamp(doneBytes * 100.0 / totalBytes, 0, 100);
                        DownloadProgressBar.Value = _percent / 100.0;
                    }

                    return;
                }

                AppendLog(raw);

                var match = PercentRegex.Match(raw);
                if (match.Success
                    && double.TryParse(
                        match.Groups["pct"].Value.Replace(",", "."),
                        NumberStyles.Any,
                        CultureInfo.InvariantCulture,
                        out var pct))
                {
                    if (_reportedTotal <= 0)
                    {
                        _percent = Math.Clamp(pct, 0, 100);
                        DownloadProgressBar.Value = _percent / 100.0;
                    }

                    _completedFiles++;
                    var file = match.Groups["file"].Value.Trim();
                    StatusText.Text = file.Length > 0
                        ? $"进度：{_percent:0.0}%  {file}"
                        : $"进度：{_percent:0.0}%";
                }
            }));
        }

        private void AppendLog(string line)
        {
            LogBox.AppendText(line + Environment.NewLine);
            if (LogBox.Text.Length > 40000)
            {
                LogBox.Text = LogBox.Text.Substring(LogBox.Text.Length - 30000);
            }

            LogBox.ScrollToEnd();
        }

        private void StartStatsTimer()
        {
            StopStatsTimer();
            _statsTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _statsTimer.Tick += (_, _) => UpdateStats();
            _statsTimer.Start();
        }

        private void StopStatsTimer()
        {
            if (_statsTimer != null)
            {
                _statsTimer.Stop();
                _statsTimer = null;
            }
        }

        private void UpdateStats()
        {
            var now = DateTime.UtcNow;
            var dt = (now - _lastStatsAt).TotalSeconds;

            if (dt > 0)
            {
                var deltaBytes = _reportedCompressed - _lastSpeedBytes;
                if (deltaBytes > 0)
                {
                    var instant = deltaBytes / dt;
                    _speedEma = _speedEma <= 0 ? instant : _speedEma * 0.7 + instant * 0.3;
                }

                _lastSpeedBytes = _reportedCompressed;
                _lastStatsAt = now;
            }

            var fileText = _completedFiles.ToString();
            var progressText = _reportedTotal > 0
                ? $"{_percent:0.0}%（{FormatBytes(_reportedDownloaded)} / {FormatBytes(_reportedTotal)}）"
                : (_percent > 0 ? $"{_percent:0.0}%" : "—");
            StatsText.Text =
                $"进度：{progressText}\n"
                + $"速度：{FormatSpeed(_speedEma)}\n"
                + $"文件：{fileText}";
        }

        private int GetPreferredConcurrency()
        {
            try
            {
                if (ConcurrencyComboBox.SelectedItem is ComboBoxItem item
                    && int.TryParse(item.Content?.ToString(), out var value)
                    && value >= 1)
                {
                    return value;
                }
            }
            catch
            {
                // 读取失败用 DepotDownloader 默认值
            }

            return 8;
        }

        private static string FormatSpeed(double bytesPerSecond)
        {
            if (bytesPerSecond <= 0)
            {
                return "—";
            }

            if (bytesPerSecond >= 1024d * 1024)
            {
                return $"{bytesPerSecond / (1024d * 1024):0.0} MB/s";
            }

            if (bytesPerSecond >= 1024d)
            {
                return $"{bytesPerSecond / 1024d:0.0} KB/s";
            }

            return $"{bytesPerSecond:0} B/s";
        }

        private static string FormatBytes(double bytes)
        {
            if (bytes >= 1024d * 1024 * 1024)
            {
                return $"{bytes / (1024d * 1024 * 1024):0.00} GB";
            }

            if (bytes >= 1024d * 1024)
            {
                return $"{bytes / (1024d * 1024):0.00} MB";
            }

            if (bytes >= 1024d)
            {
                return $"{bytes / 1024d:0.00} KB";
            }

            return $"{bytes:0} B";
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            if (_running)
            {
                _cancelRequested = true;
                CancelButton.IsEnabled = false;
                StatusText.Text = "正在取消…";
                _cts?.Cancel();
                // DepotDownloader 没有公开的分块级取消；断开会话即可中止本次下载（下次需重新登录）。
                DepotSession.Logout();
                return;
            }

            DialogResult = _success;
        }

        protected override void OnClosed(EventArgs e)
        {
            if (_running)
            {
                _cancelRequested = true;
                _cts?.Cancel();
                DepotSession.Logout();
            }

            StopStatsTimer();
            _cts?.Dispose();
            base.OnClosed(e);
        }
    }
}
