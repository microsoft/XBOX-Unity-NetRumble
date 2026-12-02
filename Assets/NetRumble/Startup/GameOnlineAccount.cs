// The game's online account with its title check and XBOX saves, wired with their outcome lines as the game wires them.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab;
using NetRumble.Adapters.Xbox;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Networking;
using UnityEngine;

namespace NetRumble.Startup
{
    /// <summary>
    /// The game's online account: the title check, the player's XBOX saves and the account that signs the player in,
    /// with the outcome lines of each. The game's sign-in services and a scene that starts its own services
    /// (<see cref="OwnStartup"/>) make it the same way.
    /// </summary>
    /// <remarks>
    /// The title check reads the game configuration once. Its lines say where the configuration came from, and
    /// whether the running title, and in the Editor and development builds the sandbox of this device, match it.
    /// The XBOX saves take the SCID from that configuration. Use it on the main thread only.
    /// </remarks>
    public sealed class GameOnlineAccount
    {
        private GameOnlineAccount(TitleCheck titleCheck, XboxGameSaves saves, OnlineAccount account)
        {
            TitleCheck = titleCheck;
            Saves = saves;
            Account = account;
        }

        /// <summary>The title check, which the account runs again at the start of each sign-in.</summary>
        public TitleCheck TitleCheck { get; }

        /// <summary>The player's XBOX saves, which the account prepares at each sign-in.</summary>
        public XboxGameSaves Saves { get; }

        /// <summary>The account that signs the XBOX user in to XBOX and PlayFab.</summary>
        public OnlineAccount Account { get; }

        /// <summary>
        /// Makes the online account over hosts that have started (<see cref="PlatformHosts.Start"/>).
        /// </summary>
        /// <param name="hosts">The Gaming Runtime, the XBOX user and the PlayFab adapter.</param>
        /// <param name="onlineExit">What ends the online session of a
        /// player who signs out, before the PlayFab sign-out.</param>
        /// <param name="connectivity">The device's connection,
        /// which tells the account when to skip the PlayFab sign-in.</param>
        public static GameOnlineAccount Create(PlatformHosts hosts, IOnlineExit onlineExit, IConnectivity connectivity)
            => Create(hosts, onlineExit, connectivity, development: null);

        /// <param name="development">The development tools,
        /// which make the account of a development run, or null.</param>
        internal static GameOnlineAccount Create(
            PlatformHosts hosts,
            IOnlineExit onlineExit,
            IConnectivity connectivity,
            IDevelopmentStartup? development)
        {
            if (hosts is null)
            {
                throw new ArgumentNullException(nameof(hosts));
            }

            var titleCheck = TitleCheck.ReadGameConfig(hosts.Runtime);
            PlatformOutcomes.GameConfigFound(titleCheck.ConfigPlace);
            var check = titleCheck.Compare();
            PlatformOutcomes.TitleChecked(check);
            WarnTitleCheck(check.Result);

            var saves = new XboxGameSaves(hosts.Runtime, hosts.XboxUsers, titleCheck.Scid);
            saves.FolderEnded += SaveOutcomes.FolderEnded;
            saves.FileEnded += SaveOutcomes.FileEnded;
            saves.Released += SaveOutcomes.Released;
            saves.ShutDown += SaveOutcomes.ShutDown;

            // A development run can make the account in its own way.
            var account = development?.CreateOnlineAccount(
                titleCheck,
                hosts.XboxUsers,
                hosts.PlayFab,
                saves,
                onlineExit,
                connectivity)
                ?? new OnlineAccount(titleCheck, hosts.XboxUsers, hosts.PlayFab, saves, onlineExit, connectivity);
            account.StageChanged += PlatformOutcomes.SignInStageBegun;
            account.StepEnded += PlatformOutcomes.AccountStepEnded;
            return new GameOnlineAccount(titleCheck, saves, account);
        }

        /// <summary>
        /// Says in words when the title check did not pass. The outcome line has the part and the code.
        /// Neither line holds the raw detail of the result, which can name a title, a sandbox or a path.
        /// </summary>
        private static void WarnTitleCheck(PlatformResult result)
        {
            if (result.Succeeded)
            {
                return;
            }

            if (result.Status == PlatformStatus.Unavailable)
            {
                Debug.Log("NetRumble start-up: the title check did not run, because the Gaming Runtime does not run.");
            }
            else
            {
                Debug.LogError(
                    $"NetRumble start-up: the title check failed with the status {result.Status}, so the online sign-in stops before its first XBOX call.");
            }
        }
    }
}
