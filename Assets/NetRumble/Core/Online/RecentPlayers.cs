// The player's recent players: each other player whose Xbox ID the services confirmed, sent once to the platform.
// Ported from Godot NetRumble platform_session.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Networking;
using NetRumble.Platform.Social;

namespace NetRumble.Core.Online
{
    /// <summary>
    /// The player's recent players: each other player of an online session whose Xbox ID the services confirmed. The
    /// platform keeps them in the player's list of recent players, also a player who left the match early.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Who counts.</b> The players count once the session has started a match: before that, they have not played
    /// together. From then on until the session's end, each other player whose Xbox ID the services confirmed
    /// goes to the platform's batch once, also a player who joins later or whose ID the services confirm later.
    /// An ID that a player claims about itself never counts, and the names give no ID for the local player.
    /// </para>
    /// <para>
    /// <b>One send for many adds.</b> The first add after a send asks for the next send
    /// two seconds later, so a match whose players all arrive at its start costs one send.
    /// The session's end sends the rest at once, so a short match loses no player.
    /// XBOX services limit each send, so a send has no deadline here, and a failed send is not tried again.
    /// </para>
    /// <para>
    /// <b>Life.</b> The start-up makes one for the signed-in player, tells it when a session starts a
    /// match and when the session ends, and gives it the keys of the session's players at each fixed step.
    /// A sign-out and a change of account forget the session's players and the planned send.
    /// </para>
    /// <para>
    /// <b>Privacy.</b> An Xbox ID names a player. The class keeps the IDs of the session only to send each one once,
    /// and it forgets them at the session's end. Its events carry counts and statuses, never an ID.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread.
    /// </para>
    /// </remarks>
    public sealed class RecentPlayers
    {
        private const long NotScheduled = -1;

        // The first add after a send waits this long for the next send,
        // so that the players of one match start cost one send.
        private const long FlushDelayMilliseconds = 2000;

        private readonly IRecentPlayers _platform;
        private readonly IPlayerNames _names;
        private readonly IMonotonicClock _clock;

        // The confirmed IDs that this session put in the batch, so each goes once. Never write them to a log.
        private readonly HashSet<string> _added = new HashSet<string>(StringComparer.Ordinal);
        private bool _matchStarted;
        private long _flushAt = NotScheduled;

        /// <param name="platform">The platform's list of recent players.</param>
        /// <param name="names">The names of the session's other players, which give the confirmed Xbox IDs.</param>
        /// <param name="clock">The clock of the online flows, which times the send.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public RecentPlayers(IRecentPlayers platform, IPlayerNames names, IMonotonicClock clock)
        {
            _platform = platform ?? throw new ArgumentNullException(nameof(platform));
            _names = names ?? throw new ArgumentNullException(nameof(names));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _platform.FlushCompleted += OnFlushCompleted;
        }

        /// <summary>Players went into the batch, with the count of one pass. Never an ID.</summary>
        public event Action<int>? PlayersAdded;

        /// <summary>A send of the batch ended, with its result. Raised once for each send.</summary>
        public event Action<PlatformResult>? FlushEnded;

        /// <summary>The session started a match: from now on until the session's end, its players count.</summary>
        public void MatchStarted() => _matchStarted = true;

        /// <summary>
        /// Puts each other player of the session whose ID the services confirmed into the batch once,
        /// after the session started a match, and sends the batch when its two seconds have passed.
        /// Call it once at each fixed step, with the keys of the session's players,
        /// or with no keys while no session runs. Allocates nothing, except to keep a new ID.
        /// </summary>
        public void Tick(IReadOnlyList<PlayerKey> sessionPlayers)
        {
            if (sessionPlayers is null)
            {
                throw new ArgumentNullException(nameof(sessionPlayers));
            }

            if (_matchStarted)
            {
                AddConfirmed(sessionPlayers);
            }

            if (_flushAt != NotScheduled && _clock.NowMilliseconds >= _flushAt)
            {
                Flush();
            }
        }

        /// <summary>The session ended: the batch goes at once, and the session's players are forgotten.</summary>
        public void SessionEnded()
        {
            _matchStarted = false;
            _added.Clear();
            Flush();
        }

        /// <summary>
        /// A sign-out or a change of account: forgets the session's players and
        /// the planned send, and sends nothing. The adapter drops its own batch.
        /// </summary>
        public void ForgetAccount()
        {
            _matchStarted = false;
            _added.Clear();
            _flushAt = NotScheduled;
        }

        /// <summary>Sends the batch now, for example at a quit. Sends nothing while the batch is empty.</summary>
        public void Flush()
        {
            _flushAt = NotScheduled;
            _ = _platform.Flush();
        }

        private void AddConfirmed(IReadOnlyList<PlayerKey> sessionPlayers)
        {
            var added = 0;

            for (var index = 0; index < sessionPlayers.Count; index++)
            {
                if (_names.TryGetXboxUserId(sessionPlayers[index], out var xboxUserId) && _added.Add(xboxUserId))
                {
                    _platform.Add(xboxUserId);
                    added++;
                }
            }

            if (added == 0)
            {
                return;
            }

            if (_flushAt == NotScheduled)
            {
                _flushAt = _clock.NowMilliseconds + FlushDelayMilliseconds;
            }

            PlayersAdded?.Invoke(added);
        }

        private void OnFlushCompleted(RequestId request, PlatformResult result) => FlushEnded?.Invoke(result);
    }
}
