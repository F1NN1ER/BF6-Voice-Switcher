using System.IO;
using System.Windows;
using BF6_Voice_Switcher.Services.Locator;

namespace BF6_Voice_Switcher.Services
{
    /// <summary>
    /// 主窗口三个步骤共享的游戏上下文。第一步作为数据生产者写入，第二、三步作为消费者读取。
    /// </summary>
    internal sealed class GameSession
    {
        /// <summary>点击「确定」后匹配到的《战地风云6》Steam/EA 信息；未确认为 null。</summary>
        public SteamGameInfo? CurrentGame { get; set; }

        /// <summary>已确认的游戏根目录；未确认或已重置为 null。</summary>
        public string? GameRoot { get; set; }

        /// <summary>第一步「确定」是否已成功加载游戏信息（用于约束第二、三步的操作）。</summary>
        public bool GameDetailsLoaded { get; set; }

        /// <summary>
        /// 未确认时回退到第一步路径框的校验结果（保持旧行为：允许直接使用已填写的有效目录）。
        /// </summary>
        public Func<string?>? GameRootResolver { get; set; }

        /// <summary>取当前可用的游戏根目录；已确认优先，否则回退到第一步路径框。</summary>
        public string? ResolveGameRoot()
        {
            if (!string.IsNullOrWhiteSpace(GameRoot) && Directory.Exists(GameRoot))
            {
                return GameRoot;
            }

            return GameRootResolver?.Invoke();
        }

        /// <summary>清空所有已确认的游戏上下文。</summary>
        public void Clear()
        {
            CurrentGame = null;
            GameRoot = null;
            GameDetailsLoaded = false;
        }
    }

    /// <summary>第一步「确定」成功时携带的路径与游戏信息。</summary>
    internal sealed class GameConfirmedEventArgs : EventArgs
    {
        public GameConfirmedEventArgs(string gameRoot, SteamGameInfo? game)
        {
            GameRoot = gameRoot;
            Game = game;
        }

        public string GameRoot { get; }

        public SteamGameInfo? Game { get; }
    }

    /// <summary>组件请求主窗口弹出提示，并同步到第三步提示行（保持原有行为）。</summary>
    public sealed class InfoRequestedEventArgs : EventArgs
    {
        public InfoRequestedEventArgs(string message, string title, MessageBoxImage icon)
        {
            Message = message;
            Title = title;
            Icon = icon;
        }

        public string Message { get; }

        public string Title { get; }

        public MessageBoxImage Icon { get; }
    }
}