// The sign-in services of this build: the online account.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab;
using NetRumble.Adapters.Xbox;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Networking;
using NetRumble.Platform.Storage;
using NetRumble.Screens.Menus;

namespace NetRumble.Startup
{
    /// <summary>The sign-in services of this build, and their update once a frame.</summary>
    /// <remarks>
    /// <para>
    /// The platform's sign-in of every build is the online account: the XBOX user, then the
    /// PlayFab sign-in, then the player's XBOX saves, as in Godot. In a build or a session without
    /// the Gaming Runtime, its sign-in answers that the build does not have the feature. With no
    /// connection, or when PlayFab cannot be reached, the sign-in goes on with the XBOX user and the
    /// saves alone, and the first online choice signs the player in to PlayFab
    /// (<see cref="OnlineSignIn"/>).
    /// </para>
    /// <para>
    /// The title check comes first. It reads the game configuration once, and its outcome line
    /// says whether the running title, and in the Editor and development builds the sandbox of
    /// this device, match it, and which part differs, never a value. The online account runs the
    /// check again at the start of each sign-in. In the Editor and development builds, the
    /// platform's way to sign in gives the sign-in screen the sandbox of the title, for the
    /// message of a wrong sandbox.
    /// </para>
    /// <para>
    /// The services write the outcome lines of the sign-ins (<see cref="PlatformOutcomes"/>): each
    /// step that begins, and how each step of the online account ends.
    /// </para>
    /// <para>
    /// In development builds and the Editor, the start-up's development tools make the online account, so a
    /// development run can change it.
    /// </para>
    /// <para>
    /// The services also tell the play gate whether the saves of a signed-in player are ready, and
    /// they give the game the saves of that player, for the player's settings and the match history.
    /// </para>
    /// <para>
    /// When the game ends, no update follows. So the start-up calls <see cref="Shutdown"/>, and
    /// every sign-in that runs then ends with its one result.
    /// </para>
    /// </remarks>
    internal sealed class SignInServices
    {
        private readonly OnlineAccount _online;
        private readonly XboxGameSaves _xboxSaves;

        /// <param name="hosts">The Gaming Runtime, the XBOX user and the PlayFab adapter, after their start.</param>
        /// <param name="onlineExit">What ends the online session of a
        /// player who signs out, before the PlayFab sign-out.</param>
        /// <param name="connectivity">The device's connection,
        /// which tells the online account when to skip the PlayFab sign-in.</param>
        /// <param name="development">The development tools,
        /// which make the online account of a development run, or null.</param>
        public SignInServices(
            PlatformHosts hosts,
            IOnlineExit onlineExit,
            IConnectivity connectivity,
            IDevelopmentStartup? development)
        {
            var account = GameOnlineAccount.Create(hosts, onlineExit, connectivity, development);
            var titleCheck = account.TitleCheck;
            Scid = titleCheck.Scid;
            _xboxSaves = account.Saves;
            _online = account.Account;
            PlatformRoute = new SignInRoute(_online, _online, titleCheck.TitleSandbox);
            Routes = new SignInRoutes(PlatformRoute);
        }

        /// <summary>The ways to sign in, for the sign-in screen.</summary>
        public SignInRoutes Routes { get; }

        /// <summary>
        /// The SCID of the game configuration that the title check read, or null when the configuration names none. The
        /// start-up starts XBOX services with it.
        /// </summary>
        public string? Scid { get; }

        /// <summary>
        /// The platform's way to sign in, the same way that <see cref="Routes"/> offers: the online account.
        /// </summary>
        public SignInRoute PlatformRoute { get; }

        /// <summary>The online account, whose player's XBOX account changes the game reacts to.</summary>
        public IIdentityService Online => _online;

        /// <summary>
        /// The online account's PlayFab sign-in of its player, which online play needs:
        /// an online choice asks for it when the player signed in without PlayFab.
        /// </summary>
        public IOnlineSignIn OnlineSignIn => _online;

        /// <summary>The signed-in player, or null.</summary>
        public PlatformUser? SignedInPlayer => _online.CurrentUser;

        /// <summary>
        /// The step of a suspend: the online sign-in that runs ends, with Canceled after the resume,
        /// and the online player's saves are released, because the GDK lets go of the save folder.
        /// The online player stays signed in.
        /// </summary>
        public SuspendStepResult Suspend()
            => SuspendStepResult.Done(_online.Suspend()
                ? "the online player's saves were released, and they load again after the resume"
                : "no online player had ready saves, and a sign-in that ran ends after the resume");

        /// <summary>
        /// The step of the sleep of a PC: the online sign-in that runs ends, with Canceled after the wake,
        /// and so does a later PlayFab sign-in that runs, as at a suspend. The online player's saves stay bound when
        /// they are ready, so play goes on after the wake with no new load.
        /// </summary>
        public SuspendStepResult Sleep()
            => SuspendStepResult.Done(_online.Sleep()
                ? "the online player's saves stay bound through the sleep"
                : "no online player had ready saves, and a sign-in that ran ends after the wake");

        /// <summary>
        /// The step of a resume: the online account checks in its next
        /// update that the player's XBOX account is still signed in.
        /// </summary>
        public void Resume() => _online.Resume();

        /// <summary>
        /// True when the saves of <paramref name="player"/> are ready, so that play can start for
        /// the player. Each way to sign in answers for its own player.
        /// </summary>
        public bool HasReadySaves(PlatformUser player) => ReadySavesOf(player) is not null;

        /// <summary>
        /// The saves of <paramref name="player"/> when they are ready, for the game's own data, such
        /// as the player's settings and the match history; or null when they are not. Each way to sign
        /// in answers for its own player.
        /// </summary>
        public IGameSaveService? ReadySavesOf(PlatformUser player)
        {
            if (player is null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            return _online.HasReadySaves(player) ? _xboxSaves : null;
        }

        /// <summary>
        /// Ends the sign-ins and raises their events. Call it once a frame, before the screens read input.
        /// </summary>
        /// <param name="now">The time since the game started, from a clock that
        /// never goes back, for the deadlines of the online sign-in.</param>
        public void Update(TimeSpan now)
        {
            _online.Update(now);
        }

        /// <summary>
        /// Ends each way to sign in when the game ends: it stops the sign-in that runs,
        /// and every sign-in task that is still open ends at once, because no update follows.
        /// Call it once, after the screens have closed and before the PlayFab adapter shuts down, because the online
        /// account signs the player out of PlayFab.
        /// </summary>
        public void Shutdown()
        {
            _online.Shutdown();
        }
    }
}
