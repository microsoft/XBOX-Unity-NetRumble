// The player's activity and recent players: the one activity publisher, each session's recent players, their lines.
// Ported from Godot NetRumble platform_session.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Adapters.PlayFab;
using NetRumble.Adapters.Xbox;
using NetRumble.Core.Matchmaking;
using NetRumble.Core.Online;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Networking;

namespace NetRumble.Startup
{
    /// <summary>
    /// The player's activity on the platform and the player's recent players.
    /// It gives the one publisher of the activity the offer of the session that runs at each fixed step,
    /// tells the recent players when a session starts a match and when it ends, and writes their outcome lines.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The offer.</b> A Quick Match offers what its view says: its group to followers while it gathers,
    /// or its play lobby to invited players while a later round gathers. A session of Host Match or Join Match offers
    /// its lobby to followers while it is in its lobby. Either offers it only while the host takes new players,
    /// also on a guest, whose network mirrors the host's admission. Practice and the menus offer nothing.
    /// The publisher reads the offered lobby itself, so a locked lobby offers no join.
    /// </para>
    /// <para>
    /// <b>The recent players.</b> From the first match of a session to the session's end,
    /// the recent players read the keys of the session's players at each fixed step,
    /// and take each other player whose Xbox ID the services confirmed.
    /// </para>
    /// <para>
    /// <b>The steps of the game.</b> A suspend stops the writes until the resume.
    /// A sign-out and a change of account forget the earlier account's activity and its batch of recent players.
    /// The quit retires the activity and sends the batch, and the quit's drain waits while the publisher
    /// still has work. At the end of the game, one line counts the writes that began and that ended.
    /// </para>
    /// <para>Use it on the main thread only.</para>
    /// </remarks>
    internal sealed class PlayerActivity
    {
        private readonly XboxActivity _adapter;
        private readonly ActivityPublisher _publisher;
        private readonly RecentPlayers _recent;
        private readonly HostAndJoin _hostAndJoin;
        private readonly QuickMatch _quickMatch;
        private readonly List<PlayerKey> _sessionPlayers = new List<PlayerKey>();

        // The flow whose session started a match, so its players count as recent players; none between sessions.
        private PlayKind _playedSession;
        private string? _accountId;

        /// <param name="adapter">The adapter of the activity, the recent players and the look-up.</param>
        /// <param name="multiplayer">The multiplayer side of the PlayFab adapter:
        /// the lobbies, their connection strings, and the names of other players.</param>
        /// <param name="flows">Host Match with Join Match, and Quick Match.</param>
        /// <param name="clock">The clock of the online flows.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public PlayerActivity(
            XboxActivity adapter,
            PlayFabMultiplayer multiplayer,
            OnlineFlows flows,
            IMonotonicClock clock)
        {
            _adapter = adapter ?? throw new ArgumentNullException(nameof(adapter));

            if (multiplayer is null)
            {
                throw new ArgumentNullException(nameof(multiplayer));
            }

            if (flows is null)
            {
                throw new ArgumentNullException(nameof(flows));
            }

            _publisher = new ActivityPublisher(adapter, multiplayer.Lobbies, multiplayer.ConnectionStrings, clock);
            _recent = new RecentPlayers(adapter, multiplayer.Names, clock);
            _hostAndJoin = flows.HostAndJoin;
            _quickMatch = flows.QuickMatch;
            _publisher.WriteEnded += ActivityOutcomes.WriteEnded;
            _recent.PlayersAdded += ActivityOutcomes.RecentPlayersAdded;
            _recent.FlushEnded += ActivityOutcomes.RecentPlayersFlushEnded;
            _hostAndJoin.MatchCommitted += _ => OnMatchStarted(PlayKind.HostAndJoin);
            _hostAndJoin.SessionEnded += _ => OnSessionEnded(PlayKind.HostAndJoin);
            _quickMatch.MatchCommitted += _ => OnMatchStarted(PlayKind.QuickMatch);
            _quickMatch.Ended += _ => OnSessionEnded(PlayKind.QuickMatch);
        }

        /// <summary>
        /// True while the publisher still works toward the wanted state. The quit's drain waits while it is true.
        /// </summary>
        public bool HasWorkLeft => _publisher.HasWorkLeft;

        public bool OffersJoin => _publisher.OffersJoin;

        public bool IsInviteReady => _publisher.IsInviteReady;

        /// <summary>
        /// Brings the activity toward the offer of the session that runs, and gives the recent players
        /// the keys of the session's players. Call it once at each fixed step, after the flows' tick.
        /// Allocates nothing, except the text of a new lobby's connection string and a new confirmed ID.
        /// </summary>
        public void Tick()
        {
            _publisher.Tick(OfferNow());
            CollectSessionPlayers();
            _recent.Tick(_sessionPlayers);
        }

        /// <summary>The step of a suspend: no write starts until the resume, and the service's state is kept.</summary>
        public SuspendStepResult Suspend()
        {
            _publisher.Suspend();
            return SuspendStepResult.Done("the activity's writes wait for the resume");
        }

        /// <summary>The resume: the writes start again.</summary>
        public void Resume() => _publisher.Resume();

        /// <summary>
        /// The signed-in player changed. A sign-out or another account forgets the earlier account's
        /// activity and its batch of recent players, because they are out of the new account's reach.
        /// </summary>
        public void AccountChanged(PlatformUser? player)
        {
            var earlier = _accountId;
            _accountId = player?.LocalId;

            if (earlier is null || string.Equals(earlier, _accountId, StringComparison.Ordinal))
            {
                return;
            }

            _publisher.ForgetAccount();
            _recent.ForgetAccount();
            _adapter.ForgetAccount();
            _playedSession = default;
        }

        /// <summary>
        /// The quit's stage of the activity: the activity offers no
        /// join from now on, and the batch of recent players goes.
        /// </summary>
        public void Retire()
        {
            _publisher.Retire();
            _recent.Flush();
        }

        /// <summary>
        /// At the end of the game: one line counts the writes of the activity that began and that ended.
        /// </summary>
        public void WriteCounts() => ActivityOutcomes.WritesCounted(_publisher.WritesBegun, _publisher.WritesEnded);

        // A Quick Match offers what its view says; else a hosted session offers its lobby while it is in its lobby.
        private ActivityOffer OfferNow()
            => _quickMatch.View is { } view
                ? ActivityOffer.From(view.Activity)
                : ActivityOffer.ForFollowers(_hostAndJoin.ActivityLobby);

        // The keys of the players of the session that started a match,
        // from the session's network; none between sessions.
        private void CollectSessionPlayers()
        {
            _sessionPlayers.Clear();
            IOnlineRoster? roster = _playedSession switch
            {
                PlayKind.HostAndJoin => _hostAndJoin,
                PlayKind.QuickMatch => _quickMatch,
                _ => null,
            };

            if (roster?.Network is not { } network)
            {
                return;
            }

            foreach (var player in network.Players)
            {
                if (roster.TryGetPlayerKey(player.PeerId, out var key))
                {
                    _sessionPlayers.Add(key);
                }
            }
        }

        private void OnMatchStarted(PlayKind session)
        {
            _playedSession = session;
            _recent.MatchStarted();
        }

        private void OnSessionEnded(PlayKind session)
        {
            if (_playedSession == session)
            {
                _playedSession = default;
            }

            _recent.SessionEnded();
        }
    }
}
