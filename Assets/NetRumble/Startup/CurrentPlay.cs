// What the player plays now, for an invitation: Practice, a session or a Quick Match, and its end with no message.
// Ported from Godot NetRumble invite_router.gd and net_manager.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Core.Online;
using NetRumble.Platform.Networking;
using NetRumble.Screens.Flow;

namespace NetRumble.Startup
{
    /// <summary>The kinds of play that an invitation ends.</summary>
    /// <remarks>Zero is not a kind, so an unset value never reads as one.</remarks>
    internal enum PlayKind
    {
        /// <summary>Practice, through the play flow.</summary>
        Practice = 1,

        /// <summary>An attempt or a session of Host Match or Join Match.</summary>
        HostAndJoin,

        /// <summary>A Quick Match.</summary>
        QuickMatch,
    }

    /// <summary>
    /// What the player plays now, as an invitation sees it: Practice, a session of Host
    /// Match or Join Match, or a Quick Match. It tells whether another flow's join runs and
    /// whether the player holds the invited lobby, and it ends the play with no message.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The end of the play.</b> Practice leaves through the play flow, as the player's own leave does.
    /// A hosted session ends with the player's leave, and a Quick Match with its replacement,
    /// so none of them shows a message. Each one closes its own seat and hands its lobbies and
    /// networks to the shared cleanup, and the invitation waits for that cleanup before its join.
    /// </para>
    /// <para>
    /// <b>The same lobby.</b> The class compares the invitation's connection string,
    /// exactly, with the connection string of each lobby that the player's sessions hold now:
    /// the hosted session's lobby, and the group's, the found match's and the play session's lobby of a Quick Match.
    /// A lobby that the shared cleanup still leaves is not the player's any more.
    /// The copies go into a buffer that the class owns, so a check allocates nothing, and no copy outlives it.
    /// </para>
    /// <para>Use it on the main thread only.</para>
    /// </remarks>
    internal sealed class CurrentPlay
    {
        private readonly PlayFlowRunner _practice;
        private readonly OnlineFlows _flows;
        private readonly ILobbyConnectionStrings _connectionStrings;
        private readonly char[] _connectionBuffer;
        private readonly List<LobbyHandle> _lobbies = new List<LobbyHandle>(4);

        /// <param name="practice">The play flow, which runs Practice.</param>
        /// <param name="flows">Host Match with Join Match, and Quick Match.</param>
        /// <param name="connectionStrings">The connection strings of the lobbies that the player is in.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public CurrentPlay(PlayFlowRunner practice, OnlineFlows flows, ILobbyConnectionStrings connectionStrings)
        {
            _practice = practice ?? throw new ArgumentNullException(nameof(practice));
            _flows = flows ?? throw new ArgumentNullException(nameof(flows));
            _connectionStrings = connectionStrings ?? throw new ArgumentNullException(nameof(connectionStrings));
            _connectionBuffer = new char[Math.Max(1, connectionStrings.MaxLength)];
        }

        /// <summary>
        /// True while the player plays: Practice, or an online flow that holds its seat or makes its entry.
        /// </summary>
        public bool IsRunning
            => _practice.IsRunning || _flows.HostAndJoin.HasOnlineSession || _flows.QuickMatch.HasOnlineSession;

        /// <summary>
        /// True while a join of another flow runs: the entry or the opening of Host Match or Join Match,
        /// or the entry of a Quick Match start. No join of an invitation starts then.
        /// </summary>
        public bool OtherJoinRuns
            => _flows.HostAndJoin.Phase == HostAndJoinPhase.Entering
                || _flows.HostAndJoin.Phase == HostAndJoinPhase.Opening
                || _flows.QuickMatch.IsEntering;

        /// <summary>
        /// True when a lobby that the player's sessions hold now has exactly this connection string. Allocates nothing.
        /// </summary>
        public bool HoldsLobby(string connectionString)
        {
            if (string.IsNullOrEmpty(connectionString))
            {
                return false;
            }

            _flows.QuickMatch.CollectHeldLobbies(_lobbies);
            var hosted = _flows.HostAndJoin.SessionLobby;

            if (!hosted.IsNone)
            {
                _lobbies.Add(hosted);
            }

            var wanted = connectionString.AsSpan();

            for (var index = 0; index < _lobbies.Count; index++)
            {
                if (_connectionStrings.TryCopy(_lobbies[index], _connectionBuffer, out var length)
                    && wanted.SequenceEqual(new ReadOnlySpan<char>(_connectionBuffer, 0, length)))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Ends what the player plays now, with no message, and writes one line for each play that it ends.
        /// </summary>
        public void End()
        {
            // The play flow also runs the online sessions, which end through their own flows below.
            if (_practice.RunsPractice)
            {
                _practice.Leave();
                InviteOutcomes.PlayEnded(PlayKind.Practice);
            }

            var hostAndJoin = _flows.HostAndJoin;

            if (hostAndJoin.HasOnlineSession)
            {
                // A session ends with the player's leave;
                // an attempt that has not reached its session ends as a replaced one.
                if (hostAndJoin.Phase == HostAndJoinPhase.InSession)
                {
                    hostAndJoin.Leave();
                }
                else
                {
                    hostAndJoin.Replace();
                }

                InviteOutcomes.PlayEnded(PlayKind.HostAndJoin);
            }

            if (_flows.QuickMatch.HasOnlineSession)
            {
                _flows.QuickMatch.Replace();
                InviteOutcomes.PlayEnded(PlayKind.QuickMatch);
            }
        }
    }
}
