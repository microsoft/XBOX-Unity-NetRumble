// The screens of Host Match and Join Match from the main menu: an attempt's progress, the join code entry, the lobby.
// Ported from Godot NetRumble main_menu_screen.gd.
#nullable enable

using System;
using NetRumble.Core.Online;
using NetRumble.Platform.Identity;
using NetRumble.Screens.Dialogs;
using NetRumble.Screens.Flow;
using NetRumble.Screens.Menus;
using NetRumble.Text;

namespace NetRumble.Screens.Online
{
    /// <summary>Why the player's choice of Host Match or Join Match started no attempt.</summary>
    /// <remarks>Zero is not a reason, so an unset value never reads as one.</remarks>
    public enum OnlineAttemptRefusal : byte
    {
        /// <summary>
        /// This session of the game has no online play: the PlayFab adapter or its multiplayer side did not start.
        /// </summary>
        NoOnlinePlay = 1,

        /// <summary>Another online entry runs, such as the join of an invitation.</summary>
        AttemptRuns = 2,
    }

    /// <summary>
    /// The screens of Host Match and Join Match that the main menu opens: the progress of an attempt,
    /// with Cancel, the entry of a join code, and the online lobby once the attempt opened its session.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The start-up makes it once, and the rows of Host Match and Lobby Code start through it, after the play gate.
    /// Each attempt runs the online entry and the opening, and then shows the lobby, or the words of its end.
    /// One attempt runs at a time: the progress screen covers the menu and the entry of a
    /// code until the attempt and its cleanup have ended, so no second choice reaches them.
    /// </para>
    /// <para>
    /// The screens write no outcome line. The list tells the start-up when a choice started no attempt
    /// (<see cref="AttemptNotStarted"/>), and the flows tell it the rest.
    /// </para>
    /// </remarks>
    public sealed class OnlineScreens
    {
        private readonly ScreenStack _stack;
        private readonly PlayFlowRunner _play;
        private readonly OnlinePlayParts? _parts;
        private readonly PlayMode _practice;

        /// <param name="stack">The screens. The screens of an attempt go on top of the main menu.</param>
        /// <param name="play">The play flow's runner,
        /// which shows the online lobby once an attempt opened its session.</param>
        /// <param name="parts">The parts of online play,
        /// or null when this session of the game has no online play.</param>
        /// <param name="practice">The Practice mode, which the notice of
        /// a failed Host Match offers instead, as Godot does.</param>
        public OnlineScreens(ScreenStack stack, PlayFlowRunner play, OnlinePlayParts? parts, PlayMode practice)
        {
            _stack = stack ?? throw new ArgumentNullException(nameof(stack));
            _play = play ?? throw new ArgumentNullException(nameof(play));
            _practice = practice ?? throw new ArgumentNullException(nameof(practice));
            _parts = parts;
        }

        /// <summary>
        /// The player's choice of Host Match or of a join started no attempt. Raised on the main thread.
        /// </summary>
        public event Action<OpeningKind, OnlineAttemptRefusal>? AttemptNotStarted;

        /// <summary>The screens. The screens of an attempt go on top of the main menu.</summary>
        internal ScreenStack Stack => _stack;

        /// <summary>The parts of online play, or null when this session of the game has no online play.</summary>
        internal OnlinePlayParts? Parts => _parts;

        public void Update() => _stack.Find<OnlineAttemptScreen>()?.Advance();

        /// <summary>
        /// The player chose Host Match: shows the progress of a new attempt over the main menu,
        /// or says that this session of the game has no online play. Call it after the play gate.
        /// </summary>
        public void HostMatch(PlatformUser player)
        {
            if (player is null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            if (_parts is null)
            {
                Refuse(OpeningKind.Host, OnlineAttemptRefusal.NoOnlinePlay, player);
                return;
            }

            _stack.Push(OnlineAttemptScreen.ForHost(this, _parts, player));
        }

        /// <summary>
        /// The player chose Lobby Code: shows the entry of a join code over the main menu,
        /// or says that this session of the game has no online play. Call it after the play gate.
        /// </summary>
        public void LobbyCode(PlatformUser player)
        {
            if (player is null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            if (_parts is null)
            {
                Refuse(OpeningKind.Join, OnlineAttemptRefusal.NoOnlinePlay, player);
                return;
            }

            _stack.Push(new JoinCodeScreen(this, _parts, player));
        }

        /// <summary>
        /// The notice of a Host Match that failed, with Godot's offer of Practice instead.
        /// OK starts Practice through the play gate.
        /// </summary>
        internal Screen OfferPractice(FailureMessage failure, PlatformUser player)
            => new PracticeOfferNotice(failure, () => _practice.Start(player));

        /// <summary>Tells the start-up that a choice started no attempt.</summary>
        internal void ReportNotStarted(OpeningKind kind, OnlineAttemptRefusal refusal)
            => AttemptNotStarted?.Invoke(kind, refusal);

        /// <summary>
        /// Shows the lobby of the session that an attempt of <paramref name="player"/> opened,
        /// in place of the attempt's screens from <paramref name="first"/> on.
        /// </summary>
        internal void ShowLobby(OnlinePlayParts parts, OpeningKind kind, PlatformUser player, Screen first)
            => _play.StartOnline(parts, player, kind == OpeningKind.Host ? TextId.HostMatch : TextId.JoinMatch, first);

        // Without online play, Host Match offers Practice,
        // as Godot's "Online play is unavailable." does; a join says only why.
        private void Refuse(OpeningKind kind, OnlineAttemptRefusal refusal, PlatformUser player)
        {
            ReportNotStarted(kind, refusal);
            var failure = FailureMessages.ForOnlinePlayUnavailable();

            if (kind == OpeningKind.Host)
            {
                _stack.Push(OfferPractice(failure, player));
                return;
            }

            _stack.Push(new FailureNotice(TextId.CannotJoin, failure, _ => { }));
        }
    }
}
