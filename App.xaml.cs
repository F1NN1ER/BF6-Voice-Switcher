using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace BF6_Voice_Switcher
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            AppLog.Info("==== 应用启动 ====");

            DispatcherUnhandledException += OnDispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
            TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

            base.OnStartup(e);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            AppLog.Info($"==== 应用退出（代码 {e.ApplicationExitCode}）====");
            base.OnExit(e);
        }

        /// <summary>UI 线程未处理异常：记录日志 + 弹窗提示，并阻止进程直接崩溃。</summary>
        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            AppLog.Error("UI 线程未处理异常", e.Exception);
            try
            {
                MessageBox.Show(
                    "程序遇到未处理的错误，已写入日志：\n"
                    + AppLog.DirectoryPath
                    + "\n\n"
                    + e.Exception.Message,
                    "发生错误",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            catch
            {
                // 忽略提示失败
            }

            e.Handled = true;
        }

        /// <summary>非 UI 线程未处理异常：进程可能随后终止，至少把原因写进日志。</summary>
        private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            AppLog.Error("非 UI 线程未处理异常", e.ExceptionObject as Exception);
        }

        /// <summary>未被观察的 Task 异常：记录并标记为已观察。</summary>
        private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            AppLog.Error("未观察的后台任务异常", e.Exception);
            e.SetObserved();
        }
    }
}
