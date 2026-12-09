using System;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using DepotDownloader;
using SteamKit2.Authentication;

namespace BF6_Voice_Switcher
{
    /// <summary>
    /// 独立登录窗口：支持「扫码登录」与「账号密码登录（含 Steam Guard）」，
    /// 复用并入项目的 DepotDownloader Steam3 会话，登录后供下载窗口复用。
    /// </summary>
    public partial class LoginWindow : Window
    {
        private static readonly Regex QrLineRegex =
            new(@"^[\s█▀▄▌▐]+$", RegexOptions.Compiled);

        private const string QrMarker = "Use the Steam Mobile App to sign in with this QR code:";

        private bool _running;
        private bool _loggedIn;
        private bool _qrCollecting;
        private volatile bool _cancelRequested;
        private TaskCompletionSource<string>? _guardCodeTcs;

        public LoginWindow()
        {
            InitializeComponent();
            Loaded += OnLoaded;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            StartButton.Content = QrModeRadio.IsChecked == true ? "开始扫码登录" : "账号密码登录";
            StatusText.Text = QrModeRadio.IsChecked == true
                ? "选择「开始扫码登录」，然后用 Steam 手机 App 扫描二维码。"
                : "请输入 Steam 用户名和密码，然后点击「账号密码登录」。";
        }

        private void Mode_Changed(object sender, RoutedEventArgs e)
        {
            if (QrPanel == null || PasswordPanel == null)
            {
                return;
            }

            var qr = QrModeRadio.IsChecked == true;
            QrPanel.Visibility = qr ? Visibility.Visible : Visibility.Collapsed;
            PasswordPanel.Visibility = qr ? Visibility.Collapsed : Visibility.Visible;
            StartButton.Content = qr ? "开始扫码登录" : "账号密码登录";
            if (!_running)
            {
                StatusText.Text = qr ? "扫码登录：请用 Steam 手机 App 扫描二维码。" : "请输入 Steam 用户名和密码。";
            }
        }

        private async void Start_Click(object sender, RoutedEventArgs e)
        {
            if (_running)
            {
                return;
            }

            var useQr = QrModeRadio.IsChecked == true;
            if (!useQr)
            {
                if (string.IsNullOrWhiteSpace(UsernameBox.Text) || string.IsNullOrEmpty(PasswordBox.Password))
                {
                    StatusText.Text = "请输入 Steam 用户名和密码。";
                    return;
                }
            }

            await StartLoginAsync(useQr);
        }

        private async Task StartLoginAsync(bool useQr)
        {
            if (_running)
            {
                return;
            }

            _running = true;
            _cancelRequested = false;
            _loggedIn = false;
            _qrCollecting = false;
            _guardCodeTcs = null;
            QrModeRadio.IsEnabled = false;
            PasswordModeRadio.IsEnabled = false;
            UsernameBox.IsEnabled = false;
            PasswordBox.IsEnabled = false;
            UseCodeLoginCheckBox.IsEnabled = false;
            StartButton.IsEnabled = false;
            CancelButton.IsEnabled = true;
            GuardPanel.Visibility = Visibility.Collapsed;
            StatusText.Text = "正在连接 Steam…";
            if (useQr)
            {
                QrTextBox.Clear();
            }

            LogBox.Clear();
            var username = (UsernameBox.Text ?? string.Empty).Trim();
            var password = PasswordBox.Password ?? string.Empty;
            var forceCodeLogin = !useQr && UseCodeLoginCheckBox.IsChecked == true;

            var writer = new ConsoleLineWriter(OnOutputLine);
            var oldOut = Console.Out;
            var oldErr = Console.Error;
            Console.SetOut(writer);
            Console.SetError(writer);
            ConsoleAuthenticator.Override = new UiAuthenticator(this);

            try
            {
                var ok = await Task.Run(() =>
                {
                    try
                    {
                        ContentDownloader.ShutdownSteam3();
                    }
                    catch
                    {
                        // 忽略
                    }

                    if (AccountSettingsStore.Instance == null)
                    {
                        AccountSettingsStore.LoadFromFile("account.config");
                    }

                    ContentDownloader.Config.UseQrCode = useQr;
                    ContentDownloader.Config.RememberPassword = false;
                    // 账号密码模式下优先走“输入验证码”，而不是等待手机 App 确认。
                    ContentDownloader.Config.SkipAppConfirmation = forceCodeLogin;

                    return useQr
                        ? ContentDownloader.InitializeSteam3(null, null)
                        : ContentDownloader.InitializeSteam3(username, password);
                });

                if (_cancelRequested)
                {
                    AppLog.Info("Steam 登录已取消。");
                    StatusText.Text = "已取消。";
                    return;
                }

                if (!ok)
                {
                    AppLog.Warn($"Steam 登录失败（{(useQr ? "扫码" : "账号密码")}）。");
                    StatusText.Text = useQr
                        ? "扫码登录失败或超时，请重试。"
                        : "账号密码登录失败（用户名/密码/验证码可能不正确）。";
                    return;
                }

                _loggedIn = true;
                AppLog.Info($"Steam 登录成功（{(useQr ? "扫码" : "账号密码")}）。");
                DepotSession.MarkLoggedIn();
                DialogResult = true;
            }
            catch (Exception ex)
            {
                AppLog.Error($"Steam 登录异常（{(useQr ? "扫码" : "账号密码")}）", ex);
                StatusText.Text = "登录失败：" + ex.Message;
            }
            finally
            {
                Console.SetOut(oldOut);
                Console.SetError(oldErr);
                if (ConsoleAuthenticator.Override is UiAuthenticator)
                {
                    ConsoleAuthenticator.Override = null;
                }

                _running = false;
                QrModeRadio.IsEnabled = true;
                PasswordModeRadio.IsEnabled = true;
                UsernameBox.IsEnabled = true;
                PasswordBox.IsEnabled = true;
                UseCodeLoginCheckBox.IsEnabled = true;
                StartButton.IsEnabled = !_loggedIn;
                CancelButton.Content = _loggedIn ? "关闭" : "取消";
                CancelButton.IsEnabled = true;
                GuardPanel.Visibility = Visibility.Collapsed;
            }
        }

        private void OnOutputLine(string raw)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (string.IsNullOrEmpty(raw))
                {
                    return;
                }

                if (raw == QrMarker)
                {
                    _qrCollecting = true;
                    QrTextBox.Clear();
                    return;
                }

                if (_qrCollecting)
                {
                    if (raw.Length > 8 && QrLineRegex.IsMatch(raw))
                    {
                        QrTextBox.AppendText(raw + Environment.NewLine);
                        QrTextBox.ScrollToEnd();
                        return;
                    }

                    _qrCollecting = false;
                }

                LogBox.AppendText(raw + Environment.NewLine);
                if (LogBox.Text.Length > 20000)
                {
                    LogBox.Text = LogBox.Text.Substring(LogBox.Text.Length - 15000);
                }

                LogBox.ScrollToEnd();
                if (raw.Contains("Disconnected", StringComparison.OrdinalIgnoreCase))
                {
                    StatusText.Text = raw;
                }
            }));
        }

        /// <summary>由 SteamKit 登录回调（后台线程）调用：在界面显示 Steam Guard 输入框并等待用户输入。</summary>
        private Task<string> RequestGuardCodeAsync(string prompt)
        {
            var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _guardCodeTcs = tcs;
                GuardLabel.Text = prompt;
                GuardCodeBox.Text = string.Empty;
                GuardPanel.Visibility = Visibility.Visible;
                GuardCodeBox.Focus();
                StatusText.Text = "需要 Steam Guard 验证码。";
            }));

            return tcs.Task;
        }

        private void SubmitGuard_Click(object sender, RoutedEventArgs e)
        {
            var tcs = _guardCodeTcs;
            if (tcs == null)
            {
                return;
            }

            var code = (GuardCodeBox.Text ?? string.Empty).Trim();
            if (code.Length == 0)
            {
                return;
            }

            _guardCodeTcs = null;
            GuardPanel.Visibility = Visibility.Collapsed;
            StatusText.Text = "正在验证验证码…";
            tcs.TrySetResult(code);
        }

        private void GuardCodeBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                SubmitGuard_Click(sender, e);
            }
        }

        private void ShowDeviceConfirmation()
        {
            Dispatcher.BeginInvoke(new Action(() => StatusText.Text = "请在 Steam 手机 App 上确认本次登录…"));
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            if (_running)
            {
                _cancelRequested = true;
                _guardCodeTcs?.TrySetCanceled();
                _guardCodeTcs = null;
                CancelButton.IsEnabled = false;
                StatusText.Text = "正在取消…";
                DepotSession.Logout();
                return;
            }

            DialogResult = _loggedIn;
        }

        protected override void OnClosed(EventArgs e)
        {
            if (!_loggedIn)
            {
                _cancelRequested = true;
                _guardCodeTcs?.TrySetCanceled();
                _guardCodeTcs = null;
                DepotSession.Logout();
            }

            base.OnClosed(e);
        }

        /// <summary>把 SteamKit 的验证码回调桥接到本窗口。</summary>
        private sealed class UiAuthenticator : IAuthenticator
        {
            private readonly LoginWindow _owner;

            public UiAuthenticator(LoginWindow owner) => _owner = owner;

            public Task<string> GetDeviceCodeAsync(bool previousCodeWasIncorrect)
                => _owner.RequestGuardCodeAsync(previousCodeWasIncorrect
                    ? "验证码不正确，请重新输入 Steam 手机令牌验证码："
                    : "请输入 Steam 手机令牌验证码（Steam Guard）：");

            public Task<string> GetEmailCodeAsync(string email, bool previousCodeWasIncorrect)
                => _owner.RequestGuardCodeAsync(previousCodeWasIncorrect
                    ? $"验证码不正确，请重新输入发送到 {email} 的验证码："
                    : $"请输入发送到 {email} 的验证码：");

            public Task<bool> AcceptDeviceConfirmationAsync()
            {
                // 强制验证码模式下拒绝“手机确认”，让 SteamKit 走验证码输入。
                if (ContentDownloader.Config.SkipAppConfirmation)
                {
                    return Task.FromResult(false);
                }

                _owner.ShowDeviceConfirmation();
                return Task.FromResult(true);
            }
        }
    }
}
