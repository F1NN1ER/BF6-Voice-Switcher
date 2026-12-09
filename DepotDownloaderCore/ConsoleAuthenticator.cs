// This file is subject to the terms and conditions defined
// in file 'LICENSE', which is part of this source code package.

using System;
using System.Threading.Tasks;
using SteamKit2.Authentication;

namespace DepotDownloader
{
    // This is practically copied from https://github.com/SteamRE/SteamKit/blob/master/SteamKit2/SteamKit2/Steam/Authentication/UserConsoleAuthenticator.cs
    internal class ConsoleAuthenticator : IAuthenticator
    {
        /// <summary>宿主 GUI 可设置此实现，替代控制台输入（用于账号密码 + Steam Guard 登录）。</summary>
        internal static IAuthenticator? Override { get; set; }

        /// <inheritdoc />
        public Task<string> GetDeviceCodeAsync(bool previousCodeWasIncorrect)
        {
            if (Override != null)
            {
                return Override.GetDeviceCodeAsync(previousCodeWasIncorrect);
            }

            if (previousCodeWasIncorrect)
            {
                Console.Error.WriteLine("The previous 2-factor auth code you have provided is incorrect.");
            }

            string code;

            do
            {
                Console.Error.Write("STEAM GUARD! Please enter your 2-factor auth code from your authenticator app: ");
                code = Console.ReadLine()?.Trim();

                if (code == null)
                {
                    break;
                }
            }
            while (string.IsNullOrEmpty(code));

            return Task.FromResult(code!);
        }

        /// <inheritdoc />
        public Task<string> GetEmailCodeAsync(string email, bool previousCodeWasIncorrect)
        {
            if (Override != null)
            {
                return Override.GetEmailCodeAsync(email, previousCodeWasIncorrect);
            }

            if (previousCodeWasIncorrect)
            {
                Console.Error.WriteLine("The previous 2-factor auth code you have provided is incorrect.");
            }

            string code;

            do
            {
                Console.Error.Write($"STEAM GUARD! Please enter the auth code sent to the email at {email}: ");
                code = Console.ReadLine()?.Trim();

                if (code == null)
                {
                    break;
                }
            }
            while (string.IsNullOrEmpty(code));

            return Task.FromResult(code!);
        }

        /// <inheritdoc />
        public Task<bool> AcceptDeviceConfirmationAsync()
        {
            if (Override != null)
            {
                return Override.AcceptDeviceConfirmationAsync();
            }

            if (ContentDownloader.Config.SkipAppConfirmation)
            {
                return Task.FromResult(false);
            }

            Console.Error.WriteLine("STEAM GUARD! Use the Steam Mobile App to confirm your sign in...");

            return Task.FromResult(true);
        }
    }
}
