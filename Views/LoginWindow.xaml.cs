using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using BF6_Voice_Switcher.Services;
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
        private bool _running;
        private bool _loggedIn;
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
            _guardCodeTcs = null;
            QrModeRadio.IsEnabled = false;
            PasswordModeRadio.IsEnabled = false;
            UsernameBox.IsEnabled = false;
            PasswordBox.IsEnabled = false;
            StartButton.IsEnabled = false;
            CancelButton.IsEnabled = true;
            GuardPanel.Visibility = Visibility.Collapsed;
            StatusText.Text = "正在连接 Steam…";
            if (useQr)
            {
                QrImage.Source = null;
            }

            LogBox.Clear();
            var username = (UsernameBox.Text ?? string.Empty).Trim();
            var password = PasswordBox.Password ?? string.Empty;

            var writer = new ConsoleLineWriter(OnOutputLine);
            var oldOut = Console.Out;
            var oldErr = Console.Error;
            Console.SetOut(writer);
            Console.SetError(writer);
            ConsoleAuthenticator.Override = new UiAuthenticator(this);

            if (useQr)
            {
                Steam3Session.QrCodeReady += OnQrCodeReady;
            }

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
                    // 账号密码登录时不再二选一：同时等待手机确认，也允许直接输入验证码。
                    ContentDownloader.Config.SkipAppConfirmation = false;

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
                Steam3Session.QrCodeReady -= OnQrCodeReady;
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

        /// <summary>由 SteamKit 登录回调（后台线程）触发：把二维码 PNG 字节转成位图居中显示。</summary>
        private void OnQrCodeReady(byte[] png)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    var image = new BitmapImage();
                    using (var stream = new MemoryStream(png))
                    {
                        image.BeginInit();
                        image.CacheOption = BitmapCacheOption.OnLoad;
                        image.StreamSource = stream;
                        image.EndInit();
                    }

                    image.Freeze();
                    QrImage.Source = image;
                    StatusText.Text = "请用 Steam 手机 App 扫描二维码完成登录。";
                }
                catch (Exception ex)
                {
                    AppLog.Error("显示二维码图像失败", ex);
                    StatusText.Text = "二维码显示失败：" + ex.Message;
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

        private async void SubmitGuard_Click(object sender, RoutedEventArgs e)
        {
            var code = (GuardCodeBox.Text ?? string.Empty).Trim();
            if (code.Length == 0)
            {
                return;
            }

            var tcs = _guardCodeTcs;
            if (tcs != null)
            {
                // SteamKit 正在等待 GetDeviceCodeAsync / GetEmailCodeAsync 的返回值。
                _guardCodeTcs = null;
                GuardPanel.Visibility = Visibility.Collapsed;
                StatusText.Text = "正在验证验证码…";
                tcs.TrySetResult(code);
                return;
            }

            // 当前处于“等待手机确认”的轮询中：直接把验证码提交给 Steam，
            // 与手机确认并行，谁先完成都能登录成功。
            var session = ContentDownloader.CurrentSteam3;
            if (session == null)
            {
                return;
            }

            SubmitGuardButton.IsEnabled = false;
            StatusText.Text = "正在验证验证码…";
            try
            {
                await session.SubmitSteamGuardCodeAsync(code);
                GuardCodeBox.Text = string.Empty;
                StatusText.Text = "验证码已提交，等待 Steam 确认";
            }
            catch (AuthenticationException ex)
            {
                StatusText.Text = $"验证码无效或已过期（{ex.Result}），请重新输入。";
                GuardCodeBox.SelectAll();
                GuardCodeBox.Focus();
            }
            catch (Exception ex)
            {
                StatusText.Text = "提交验证码失败：" + ex.Message;
            }
            finally
            {
                SubmitGuardButton.IsEnabled = true;
            }
        }

        private void GuardCodeBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                SubmitGuard_Click(sender, e);
            }
        }

        /// <summary>等待手机确认的同时，显示验证码输入框（两条路并行）。</summary>
        private void ShowDeviceConfirmationAndCodeInput()
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                StatusText.Text = "请在 Steam 手机 App 上确认登录，或在下方输入 Steam 令牌验证码。";
                GuardLabel.Text = "可输入 Steam 手机令牌验证码；也可以直接在手机 App 上确认：";
                GuardCodeBox.Text = string.Empty;
                GuardPanel.Visibility = Visibility.Visible;
                GuardCodeBox.Focus();
            }));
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
                // 同时等待手机确认，并允许用户直接输入验证码（不再二选一）。
                _owner.ShowDeviceConfirmationAndCodeInput();
                return Task.FromResult(true);
            }
        }
    }
}