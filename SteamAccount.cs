using System;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace WorkshopManager
{
    /// <summary>
    /// Signing SteamCMD in with the user's own Steam account, for mods of
    /// games that cannot be downloaded anonymously.
    ///
    /// The app never sees or stores the password. The user signs in once in
    /// a SteamCMD window of their own; SteamCMD keeps that sign-in in its own
    /// folder, and the scripts the app writes then name only the account.
    /// Valve's wiki: the Steam Guard code is needed "only the first time you
    /// log in (as well as when you delete the files where SteamCMD stores the
    /// login information)". Tried on Vijabei's computer on 2026-12-24: after
    /// one sign-in, "login &lt;name&gt;" with @NoPromptForPassword 1 answered
    /// "Logged in OK", and neither the Steam client nor the web sign-in was
    /// signed out.
    /// </summary>
    public static class SteamAccount
    {
        /// <summary>Settings values for when the account is used.</summary>
        public const string UseForFailed = "Retry", UseAlways = "Always";

        // Steam account names are letters, digits and underscores. Anything
        // else is refused, so nothing but a name can end up in a script line.
        private static readonly Regex validName = new("^[A-Za-z0-9_]{2,64}$");
        private static readonly Regex steamId = new(@"\[U:\d+:\d+\]");

        public static bool IsValidName(string name) => !string.IsNullOrEmpty(name) && validName.IsMatch(name);

        /// <summary>The script line that signs SteamCMD in: the account if one is given, else anonymous.</summary>
        public static string LoginLine(string account) =>
            IsValidName(account) ? $"login {account}" : "login anonymous";

        /// <summary>
        /// True for SteamCMD's answer when the sign-in did not work - expired,
        /// never done, or refused. Without a password in the script SteamCMD
        /// says so instead of asking, because the scripts set
        /// @NoPromptForPassword.
        /// </summary>
        public static bool IsSignInFailure(string line)
        {
            if (string.IsNullOrEmpty(line)) return false;
            if (line.IndexOf("Logging in user", StringComparison.OrdinalIgnoreCase) >= 0 &&
                (line.IndexOf("FAILED", StringComparison.Ordinal) >= 0 || line.IndexOf("ERROR", StringComparison.Ordinal) >= 0))
                return true;
            return line.IndexOf("Login Failure", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   line.IndexOf("No cached credentials", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   line.IndexOf("Invalid Password", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // Success. Downloaded item 3366531095 to "...\content\294100\3366531095" (29927 bytes)
        // ERROR! Download item 450814997 failed (Failure).
        private static readonly Regex downloaded = new(@"Downloaded item (\d+) to ");
        private static readonly Regex refused = new(@"Download item (\d+) failed \((?:Failure|Access Denied)\)", RegexOptions.IgnoreCase);

        /// <summary>The id of the mod a line of SteamCMD reports as downloaded, or null.</summary>
        public static string DownloadedItem(string line) => IdIn(downloaded, line);

        /// <summary>
        /// The id of the mod a line of SteamCMD reports as refused, or null.
        /// "Failure" is the answer for games that have to be owned (Arma 3 and
        /// DayZ, 2026-12-30). A timeout, a lost connection or a mod that is
        /// gone reads differently and says nothing about the account.
        /// </summary>
        public static string RefusedItem(string line) => IdIn(refused, line);

        private static string IdIn(Regex pattern, string line)
        {
            var match = pattern.Match(line ?? "");
            return match.Success ? match.Groups[1].Value : null;
        }

        /// <summary>True for SteamCMD's answer when the sign-in worked.</summary>
        public static bool IsSignedIn(string line) =>
            !string.IsNullOrEmpty(line) && line.IndexOf("Logged in OK", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>
        /// Asks SteamCMD, without a window and without a password, whether it
        /// is still signed in to the account: true on "Logged in OK". Takes a
        /// few seconds, longer when SteamCMD updates itself first.
        /// </summary>
        public static async Task<bool> CheckAsync(string steamCmdPath, string account, CancellationToken cancellationToken)
        {
            if (!IsValidName(account) || !File.Exists(steamCmdPath)) return false;

            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = steamCmdPath,
                    Arguments = $"+@NoPromptForPassword 1 +login {account} +quit",
                    WorkingDirectory = Path.GetDirectoryName(steamCmdPath),
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true
                }
            };

            var signedIn = false;
            var failed = false;
            process.OutputDataReceived += (s, e) =>
            {
                if (IsSignedIn(e.Data)) signedIn = true;
                if (IsSignInFailure(e.Data)) failed = true;
            };

            process.Start();
            process.BeginOutputReadLine();
            try
            {
                await process.WaitForExitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                throw;
            }
            process.WaitForExit();   // lets the last output lines arrive
            return signedIn && !failed;
        }

        /// <summary>
        /// Opens SteamCMD in a window of its own to sign in to the account:
        /// the user types the password and, if asked, the Steam Guard code
        /// there - the app never sees them. SteamCMD closes once signed in.
        /// </summary>
        public static Process OpenSignInWindow(string steamCmdPath, string account) =>
            Process.Start(new ProcessStartInfo
            {
                FileName = steamCmdPath,
                Arguments = $"+login {account} +quit",
                WorkingDirectory = Path.GetDirectoryName(steamCmdPath),
                UseShellExecute = true
            });

        /// <summary>
        /// The line with the account name replaced by "&lt;account&gt;", so a log
        /// can be shown to others - in an issue, say - without it.
        /// </summary>
        public static string Mask(string line, string account)
        {
            if (string.IsNullOrEmpty(line) || !IsValidName(account)) return line;
            line = Regex.Replace(line, Regex.Escape(account), "<account>", RegexOptions.IgnoreCase);

            // SteamCMD also names the account's Steam ID - "[U:1:9472823]" -
            // which identifies it just as well (seen 2026-12-24)
            return steamId.Replace(line, "[U:1:<id>]");
        }
    }
}
