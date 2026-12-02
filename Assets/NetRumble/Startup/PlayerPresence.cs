// The player's rich presence: what the player does, from the play and online flows, with its publisher and its lines.
// Ported from Godot NetRumble services.gd, platform_session.gd and net_manager.gd,
// and MonoGame NetRumble PresencePublisher.cs.
#nullable enable

using System;
using NetRumble.Adapters.Xbox;
using NetRumble.Core.Matchmaking;
using NetRumble.Core.Net;
using NetRumble.Core.Online;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Social;
using NetRumble.Screens.Flow;

namespace NetRumble.Startup
{
    /// <summary>
    /// The signed-in player's rich presence. At each frame, it takes the state of what the player does from the play
    /// flow and the online flows, and it gives that state to XBOX services.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The states.</b> They follow the points where Godot NetRumble sets its presence.
    /// Practice gives <see cref="PresenceState.PracticeMatch"/>. The session of Host Match gives
    /// <see cref="PresenceState.HostingMatch"/> on the host, and <see cref="PresenceState.InMatch"/> on a player who
    /// joined it. A Quick Match gives <see cref="PresenceState.InMatchmakingGroup"/> from the open of its group,
    /// and <see cref="PresenceState.InMatch"/> when an invitation brought the player into a later round.
    /// The first match that runs in a session gives <see cref="PresenceState.PlayingMatch"/>
    /// until the session ends, as Godot keeps its text of a match until the player leaves.
    /// With no session, the player is in the menus (<see cref="PresenceState.InMenus"/>).
    /// </para>
    /// <para>
    /// <b>The writes.</b> The publisher writes only a change, one write at a time.
    /// It ticks only for a signed-in player. A change of the signed-in
    /// player makes the publisher forget the earlier account, so the next player's first state writes at once.
    /// A suspend needs no step: the start-up does no work while the game is suspended,
    /// and after the resume the state of the play that remains writes when it differs.
    /// </para>
    /// <para>
    /// <b>The end.</b> At a quit, the presence retires before the online flows: no write starts after it,
    /// because the platform drops the presence of a game that ends, and the quit's drain waits for a write
    /// to XBOX services that still runs, so XBOX services clean up after it. At the end of the game,
    /// one line counts the writes to XBOX services, and the adapter drops the answers that are left.
    /// </para>
    /// <para>Use it on the main thread only.</para>
    /// </remarks>
    internal sealed class PlayerPresence
    {
        private readonly XboxPresence _xboxWriter;
        private readonly PresencePublisher _xbox;
        private readonly SignInServices _signIn;
        private readonly PlayFlowRunner _play;
        private readonly HostAndJoin? _hostAndJoin;
        private readonly QuickMatch? _quickMatch;
        private PlatformUser? _player;

        // True from the first match that runs in the play flow until that flow ends.
        private bool _played;

        /// <param name="xboxWriter">The adapter of XBOX rich presence, which this object updates and ends.</param>
        /// <param name="signIn">The sign-in services, which give the signed-in player.</param>
        /// <param name="play">The play flow, which runs Practice and the play of each online session.</param>
        /// <param name="online">The online play, after its start:
        /// Host Match with Join Match, and Quick Match, when it has them.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public PlayerPresence(XboxPresence xboxWriter, SignInServices signIn, PlayFlowRunner play, OnlinePlay online)
        {
            _xboxWriter = xboxWriter ?? throw new ArgumentNullException(nameof(xboxWriter));
            _signIn = signIn ?? throw new ArgumentNullException(nameof(signIn));
            _play = play ?? throw new ArgumentNullException(nameof(play));

            if (online is null)
            {
                throw new ArgumentNullException(nameof(online));
            }

            _hostAndJoin = online.HostAndJoin;
            _quickMatch = online.QuickMatch;
            _xbox = new PresencePublisher(xboxWriter);
            _xbox.WriteEnded += PresenceOutcomes.XboxWriteEnded;
        }

        /// <summary>True while a write to XBOX services runs. The quit's drain waits while it is true.</summary>
        public bool HasWorkLeft => _xbox.HasWorkLeft;

        /// <summary>
        /// Takes the answers of the writes, follows the signed-in player and the play, and brings the presence
        /// of that player toward what the player does now. Call it once a frame, after the play flow's update.
        /// </summary>
        public void Update()
        {
            _xboxWriter.Update();
            FollowPlayer();
            FollowMatch();

            if (_player is not null)
            {
                _xbox.Tick(StateNow());
            }
        }

        /// <summary>
        /// The quit's stage of the presence: no write starts from now on, and a write that runs still ends.
        /// </summary>
        public void Retire()
        {
            _xbox.Retire();
        }

        /// <summary>
        /// At the end of the game: one line counts the writes to XBOX services,
        /// no write starts any more, and the adapter drops the answers that are left.
        /// </summary>
        public void EndOfGame()
        {
            PresenceOutcomes.WritesCounted(_xbox.WritesBegun, _xbox.WritesEnded);
            Retire();
            _xboxWriter.Dispose();
        }

        // A Quick Match is open from the open of its group, or from the entry of an invitation, until it leaves.
        private static bool IsGroupOpen(GroupFlowPhase phase)
            => phase != GroupFlowPhase.Idle
                && phase != GroupFlowPhase.CreatingStaging
                && phase != GroupFlowPhase.Leaving
                && phase != GroupFlowPhase.Quarantined;

        // An invitation into a later round of a matched or a private
        // match brings the player into the match's own lobby.
        private static bool JoinedLaterRound(QuickMatchEntry entry)
            => entry == QuickMatchEntry.ArrangedRematch || entry == QuickMatchEntry.PrivateRematch;

        // Another signed-in player, or none: the presence of the earlier account is out of reach.
        private void FollowPlayer()
        {
            var player = _signIn.SignedInPlayer;

            if (ReferenceEquals(player, _player))
            {
                return;
            }

            _player = player;
            _xbox.ForgetAccount();
        }

        // A session whose match has run stays "playing" until its play flow ends.
        private void FollowMatch()
        {
            if (!_play.IsRunning)
            {
                _played = false;
            }
            else if (_play.HasRunningMatch)
            {
                _played = true;
            }
        }

        // What the player does now: the state of the session that runs,
        // "playing" once a match of it has run, or the menus.
        private PresenceState StateNow()
        {
            var session = SessionState();
            return session != PresenceState.InMenus && _played ? PresenceState.PlayingMatch : session;
        }

        // The state of the session that runs before its first match:
        // Practice, a hosted session or a Quick Match; else the menus.
        private PresenceState SessionState()
        {
            if (_play.RunsPractice)
            {
                return PresenceState.PracticeMatch;
            }

            if (_hostAndJoin is { Phase: HostAndJoinPhase.InSession } hosted)
            {
                return hosted.Kind == OpeningKind.Host ? PresenceState.HostingMatch : PresenceState.InMatch;
            }

            if (_quickMatch?.View is { } view && IsGroupOpen(view.Phase))
            {
                return JoinedLaterRound(view.Entry) ? PresenceState.InMatch : PresenceState.InMatchmakingGroup;
            }

            return PresenceState.InMenus;
        }
    }
}
