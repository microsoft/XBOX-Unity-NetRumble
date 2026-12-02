// The matchmaking commands: create or join a ticket, read the match, join its lobby, and restart the library.

using System;
using NetRumble.Adapters.PlayFab.Lobby;
using NetRumble.Adapters.PlayFab.Runtime;
using PF = global::PlayFab;
using PFMultiplayer = global::PlayFab.Multiplayer;

namespace NetRumble.Adapters.PlayFab.Matchmaking
{
    public sealed partial class PlayerMatchmaking
    {
        /// <summary>
        /// Creates a ticket for the local player alone, or for a group that the local player leads.
        /// </summary>
        /// <param name="options">The queue, the time limit, the attributes and the group.
        /// The PlayFab adapter reads them at once, so the game can reuse them.</param>
        /// <param name="ticket">The handle of the new ticket, or the default handle when the command failed.</param>
        /// <param name="operation">The handle of the search, or the default handle when the command failed.</param>
        /// <returns>
        /// Success when the search started. <see cref="KitErrorCode.InvalidArgument"/> for null options, a queue name
        /// that is not valid, or a time limit outside the range. For a group: <see cref="KitErrorCode.InvalidHandle"/>
        /// or <see cref="KitErrorCode.InvalidState"/> when the group's lobby is not a joined lobby,
        /// and <see cref="KitErrorCode.NotFound"/> when a member that the options name is not in it.
        /// <see cref="KitErrorCode.InvalidState"/> when no player is signed in, or when another component started the
        /// PlayFab Multiplayer library. The same code with a retry hint while the last ticket searches or cleans up,
        /// while the lobbies and tickets of an earlier sign-in still end, or while a restart of the multiplayer
        /// services keeps the library stopped (<see cref="KitRuntime.RestartMultiplayerServices"/>). Without a retry
        /// hint while the last ticket is <see cref="MatchTicketState.CleanupOverdue"/>: restart the library first.
        /// <see cref="KitErrorCode.Offline"/> with a retry hint when the PlayFab Multiplayer library must start,
        /// for example after a suspend, and the connectivity gate says that the networking stack of the device is
        /// not ready. <see cref="KitErrorCode.PoolFull"/> when <see cref="MatchmakingSettings.MaxOperations"/>
        /// operation handles are live. <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun.
        /// <see cref="KitErrorCode.SdkError"/> when the PlayFab SDK refused the call, with its HRESULT.
        /// </returns>
        /// <remarks>
        /// <para>
        /// The operation succeeds when PlayFab finds a match, and the ticket is then
        /// <see cref="MatchTicketState.Matched"/>. It ends with <see cref="KitErrorCode.SdkError"/>
        /// and the HRESULT of PlayFab when PlayFab ends the ticket without a match,
        /// for example when the ticket's own time limit passes, or when the queue refuses the group.
        /// </para>
        /// <para>
        /// A group ticket waits in <see cref="MatchTicketState.WaitingForPlayers"/> until each
        /// other member has joined it. Read the ticket ID with <see cref="CopyTicketId"/> when the
        /// state is <see cref="MatchTicketState.WaitingForPlayers"/>, and share it with the group.
        /// </para>
        /// </remarks>
        [HotPath]
        public KitResult CreateTicket(
            MatchTicketOptions options,
            out MatchTicketHandle ticket,
            out OperationHandle operation)
        {
            ticket = default;
            operation = default;
            KitResult ready = CheckNewTicket(options);
            if (ready.Failed)
            {
                return ready;
            }

            ready = _lobbies.CheckPlayer(out PF.PFPlayerEntity entity, out _);
            if (ready.Failed)
            {
                return ready;
            }

            ready = _request.PrepareCreate(options, entity, _lobbies);
            if (ready.Succeeded)
            {
                ready = _operations.Start(SearchDeadline(options), out operation);
            }

            if (ready.Failed)
            {
                _request.Clear();
                return ready;
            }

            _library.ClearLastError();
            KitResult called = MatchmakingCalls.CreateTicket(
                _request.LocalUsers,
                options.QueueName,
                _request.OtherMembers,
                (uint)options.TimeoutSeconds,
                out PFMultiplayer.MatchmakingTicket started);
            _request.Clear();
            return BeginTicket(called, started, entity, ref operation, out ticket);
        }

        /// <summary>
        /// Adds the local player to the ticket of the group's leader.
        /// </summary>
        /// <param name="ticketId">
        /// The leader's ticket ID, from <see cref="CopyTicketId"/> on the leader's device:
        /// 1 to <see cref="MaxIdLength"/> printable ASCII characters. It comes from another player,
        /// so the PlayFab adapter checks it first. The PlayFab adapter gives the game's string to PlayFab unchanged.
        /// </param>
        /// <param name="options">The leader's queue, the time limit and
        /// the local player's attributes. They name no group.</param>
        /// <param name="ticket">The handle of the ticket, or the default handle when the command failed.</param>
        /// <param name="operation">The handle of the search, or the default handle when the command failed.</param>
        /// <returns>
        /// The results of <see cref="CreateTicket"/>. <see cref="KitErrorCode.InvalidArgument"/> also for
        /// a null ticket ID, and for options that name a group. <see cref="KitErrorCode.InvalidText"/>
        /// or <see cref="KitErrorCode.TextTooLong"/> for a ticket ID that is not valid.
        /// </returns>
        /// <remarks>
        /// The time limit of the options is the deadline of this player's search. The leader's ticket keeps its
        /// own time limit in PlayFab. The operation succeeds when PlayFab finds a match for the whole group.
        /// </remarks>
        [HotPath]
        public KitResult JoinTicket(
            string ticketId,
            MatchTicketOptions options,
            out MatchTicketHandle ticket,
            out OperationHandle operation)
        {
            ticket = default;
            operation = default;
            KitResult ready = CheckNewTicket(options);
            if (ready.Failed)
            {
                return ready;
            }

            ready = options.GroupMemberCount > 0 ? KitResult.Failure(KitErrorCode.InvalidArgument) : CheckId(ticketId);
            if (ready.Failed)
            {
                return ready;
            }

            ready = _lobbies.CheckPlayer(out PF.PFPlayerEntity entity, out _);
            if (ready.Failed)
            {
                return ready;
            }

            ready = _request.PrepareJoin(options, entity);
            if (ready.Succeeded)
            {
                ready = _operations.Start(SearchDeadline(options), out operation);
            }

            if (ready.Failed)
            {
                _request.Clear();
                return ready;
            }

            _library.ClearLastError();
            KitResult called = MatchmakingCalls.JoinTicket(
                _request.LocalUsers,
                ticketId,
                options.QueueName,
                _request.OtherMembers,
                out PFMultiplayer.MatchmakingTicket started);
            _request.Clear();
            return BeginTicket(called, started, entity, ref operation, out ticket);
        }

        /// <summary>
        /// Copies the ticket ID into a buffer that the game owns,
        /// so that the group's leader can share it with the other members.
        /// </summary>
        /// <param name="ticket">The handle of the ticket.</param>
        /// <param name="destination">The buffer.
        /// A buffer of <see cref="MaxIdLength"/> characters always has room.</param>
        /// <param name="charsWritten">The number of characters copied.</param>
        /// <returns>
        /// Success. <see cref="KitErrorCode.InvalidHandle"/> when the handle is not valid.
        /// <see cref="KitErrorCode.InvalidState"/> with a retry hint while PlayFab creates the ticket.
        /// <see cref="KitErrorCode.NotFound"/> for a ticket that ended before PlayFab gave it an ID.
        /// <see cref="KitErrorCode.BufferTooSmall"/> when the buffer is too small.
        /// </returns>
        /// <remarks>The ID lets another player join the ticket, so give it only to the members of the group.</remarks>
        [HotPath]
        public KitResult CopyTicketId(MatchTicketHandle ticket, Span<char> destination, out int charsWritten)
        {
            charsWritten = 0;
            if (!IsCurrent(ticket))
            {
                return KitResult.Failure(KitErrorCode.InvalidHandle);
            }

            string ticketId = _ticket.TicketId;
            if (ticketId == null)
            {
                return _ticket.IsSearching
                    ? KitResult.Failure(KitErrorCode.InvalidState, 0, retryMayHelp: true)
                    : KitResult.Failure(KitErrorCode.NotFound);
            }

            return PlayerText.CopyTo(ticketId, destination, out charsWritten);
        }

        /// <summary>
        /// Gets the number of the match's members whose entity IDs the PlayFab adapter keeps.
        /// </summary>
        /// <param name="ticket">The handle of a <see cref="MatchTicketState.Matched"/> ticket.</param>
        /// <param name="count">The number, or 0 when the query failed.</param>
        /// <returns>
        /// Success. <see cref="KitErrorCode.InvalidHandle"/> when the handle is not valid.
        /// <see cref="KitErrorCode.InvalidState"/> when the ticket is not matched. A retry may help while it searches.
        /// </returns>
        /// <remarks>
        /// The PlayFab adapter keeps at most <see cref="LobbySettings.MaxMembers"/> members, because the match's
        /// lobby holds every member. The members of the match are the players whom PlayFab chose.
        /// The members of the match's lobby are the players who have arrived:
        /// read them with <see cref="PlayerLobbies.GetMember"/> after <see cref="JoinMatchLobby"/>.
        /// </remarks>
        [HotPath]
        public KitResult GetMatchMemberCount(MatchTicketHandle ticket, out int count)
        {
            count = 0;
            KitResult matched = CheckMatched(ticket);
            if (matched.Failed)
            {
                return matched;
            }

            count = _ticket.KeptMemberCount;
            return KitResult.Success;
        }

        /// <summary>
        /// Gets the entity ID of a member of the match.
        /// </summary>
        /// <param name="ticket">The handle of a <see cref="MatchTicketState.Matched"/> ticket.</param>
        /// <param name="index">The index of the member,
        /// from 0 to the count of <see cref="GetMatchMemberCount"/> minus 1.</param>
        /// <param name="member">The ID of the member's entity, or the default value when the query failed.</param>
        /// <returns>
        /// The results of <see cref="GetMatchMemberCount"/>,
        /// and <see cref="KitErrorCode.InvalidArgument"/> for an index outside the members.
        /// </returns>
        [HotPath]
        public KitResult GetMatchMember(MatchTicketHandle ticket, int index, out EntityId member)
        {
            member = default;
            KitResult matched = CheckMatched(ticket);
            if (matched.Failed)
            {
                return matched;
            }

            if (index < 0 || index >= _ticket.KeptMemberCount)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            member = _ticket.Members[index];
            return KitResult.Success;
        }

        /// <summary>
        /// Copies the ID of the match into a buffer that the game owns,
        /// for example to check that the members of the match's lobby came from the same match.
        /// </summary>
        /// <param name="ticket">The handle of a <see cref="MatchTicketState.Matched"/> ticket.</param>
        /// <param name="destination">The buffer.
        /// A buffer of <see cref="MaxIdLength"/> characters always has room.</param>
        /// <param name="charsWritten">The number of characters copied.</param>
        /// <returns>
        /// The results of <see cref="GetMatchMemberCount"/>. <see cref="KitErrorCode.NotFound"/> when PlayFab
        /// gave no valid match ID. <see cref="KitErrorCode.BufferTooSmall"/> when the buffer is too small.
        /// </returns>
        [HotPath]
        public KitResult CopyMatchId(MatchTicketHandle ticket, Span<char> destination, out int charsWritten)
        {
            charsWritten = 0;
            KitResult matched = CheckMatched(ticket);
            if (matched.Failed)
            {
                return matched;
            }

            string matchId = _ticket.MatchId;
            return matchId == null
                ? KitResult.Failure(KitErrorCode.NotFound)
                : PlayerText.CopyTo(matchId, destination, out charsWritten);
        }

        /// <summary>
        /// Joins the lobby of a match that PlayFab found:
        /// the arranged lobby of the match, which every matched player joins.
        /// </summary>
        /// <param name="ticket">The handle of a <see cref="MatchTicketState.Matched"/> ticket.</param>
        /// <param name="maxMembers">
        /// The largest number of members of the lobby, if the local player is the first member and so makes the lobby.
        /// Give the same number on each member, for example the capacity of the game's sessions.
        /// From the number of the match's members to <see cref="LobbySettings.MaxMembers"/>.
        /// </param>
        /// <param name="lobby">The handle of the lobby, or the default handle when the command failed.</param>
        /// <param name="operation">The handle of the join, an operation of
        /// <see cref="PlayerLobbies"/>, or the default handle when the command failed.</param>
        /// <returns>
        /// Success when the join started. <see cref="KitErrorCode.InvalidHandle"/> when the handle is not valid.
        /// <see cref="KitErrorCode.InvalidState"/> when the ticket is not matched, or when the player who made the
        /// ticket signed out. After a suspend, the ticket is <see cref="MatchTicketState.Suspended"/>, so its match
        /// gives this result too. <see cref="KitErrorCode.InvalidArgument"/> for a <paramref name="maxMembers"/>
        /// outside the range. The other results are those of <see cref="PlayerLobbies.JoinLobby"/>.
        /// </returns>
        /// <remarks>
        /// <para>
        /// The lobby is a lobby of <see cref="PlayerLobbies"/>: follow it with its listener,
        /// read it with its queries, and leave it with <see cref="PlayerLobbies.LeaveLobby"/>.
        /// PlayFab makes it when its first member joins. Only the members of the match can join it,
        /// so it is private, and it uses automatic owner migration, so it keeps an owner while members stay.
        /// The join sends no member properties: send them with <see cref="PlayerLobbies.UpdateMember"/> after the join.
        /// </para>
        /// <para>
        /// The ticket stays <see cref="MatchTicketState.Matched"/>, so the game can join again after a failed join.
        /// </para>
        /// </remarks>
        [HotPath]
        public KitResult JoinMatchLobby(
            MatchTicketHandle ticket,
            int maxMembers,
            out LobbyHandle lobby,
            out OperationHandle operation)
        {
            lobby = default;
            operation = default;
            if (_state != ServiceState.Running)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            KitResult matched = CheckMatched(ticket);
            if (matched.Failed)
            {
                return matched;
            }

            // The match belongs to the player who made the ticket.
            // A player who signed in again is another player for PlayFab.
            if (!BelongsToSignedInPlayer())
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            if (maxMembers < _ticket.MatchMemberCount)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            return _lobbies.JoinArrangedLobby(_ticket.ArrangementString, maxMembers, out lobby, out operation);
        }

        /// <summary>
        /// Restarts the PlayFab Multiplayer library, the only part of PlayFab that lobbies and matchmaking use.
        /// </summary>
        /// <returns>
        /// Success when the library stopped. <see cref="KitErrorCode.InvalidState"/> with a retry hint
        /// inside a lobby event, where the library must not stop. <see cref="KitErrorCode.SdkError"/>
        /// when the PlayFab SDK threw in the stop, or still reports the library as started.
        /// The ticket and the lobbies end anyway. <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun.
        /// </returns>
        /// <remarks>
        /// <para>
        /// Call it when a ticket is <see cref="MatchTicketState.CleanupOverdue"/>: PlayFab never answered the
        /// stop of its search. Leave your lobbies first, when you can. The stop of the library reclaims every
        /// ticket and lobby of the player at once. The ticket ends with <see cref="MatchTicketState.Ended"/>,
        /// each lobby ends with <see cref="LobbyEndReason.Lost"/>, and the operations that still run end
        /// with <see cref="KitErrorCode.Canceled"/>. The other members see the player lose the connection.
        /// </para>
        /// <para>
        /// The next lobby or matchmaking command starts the library again.
        /// The restart does not touch PlayFab services, the sign-in, Party or saves.
        /// To restart Party too, call <see cref="KitRuntime.RestartMultiplayerServices"/> instead.
        /// </para>
        /// </remarks>
        [HotPath]
        public KitResult RestartMultiplayerLibrary()
        {
            if (_state != ServiceState.Running)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            KitResult stopped = _lobbies.StopLibrary(KitResult.Failure(KitErrorCode.Canceled));
            if (stopped.Succeeded)
            {
                _log.Write(LogLevel.Info, RestartMessage);
            }

            return stopped;
        }
    }
}
