// NetRumble's seam for the lobby service: make, join, change, lock and leave lobbies, and read them.
// Ported from Godot NetRumble party_service.gd and matchmaking.md.
#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace NetRumble.Platform.Networking
{
    /// <summary>Why a join of a lobby by a code or by a connection string failed.</summary>
    /// <remarks>
    /// The lobby adapter turns the service's answer into a kind, and the game words each kind from
    /// its string table. The service's own message is for developers, so it never reaches a player.
    /// Zero is no failure, so an answer that worked never reads as a failed join.
    /// </remarks>
    public enum LobbyJoinFailure : byte
    {
        /// <summary>No kind: the request worked, it timed out, or it was another call.</summary>
        None = 0,

        /// <summary>
        /// The search worked, and it found no lobby with the code and the required search properties.
        /// </summary>
        NotFound = 1,

        /// <summary>
        /// The search found the lobby, but the lobby had no room at the time of the search, so the join
        /// did not start.
        /// </summary>
        Full = 2,

        /// <summary>
        /// The search for the code did not run or failed, for a reason that no other kind names. A later
        /// attempt can work.
        /// </summary>
        SearchFailed = 3,

        /// <summary>The lobby does not exist any more.</summary>
        Ended = 4,

        /// <summary>The lobby takes no new members now, for example because it is locked.</summary>
        NotJoinable = 5,

        /// <summary>The player is a member of the lobby already.</summary>
        AlreadyIn = 6,

        /// <summary>The player is in as many lobbies as the service allows.</summary>
        InAnotherLobby = 7,

        /// <summary>The lobby does not let the player in again.</summary>
        Banned = 8,

        /// <summary>The service does not let the player join the lobby.</summary>
        NotAllowed = 9,

        /// <summary>The service no longer accepts the player's sign-in.</summary>
        SignedOut = 10,

        /// <summary>The player sent too many requests. A later attempt can work.</summary>
        Busy = 11,

        /// <summary>The service failed. A later attempt can work.</summary>
        ServiceError = 12,

        /// <summary>The join failed, and the service's answer names no other kind.</summary>
        Unknown = 13,
    }

    /// <summary>The answer to one request of <see cref="ILobbies"/>.</summary>
    public readonly struct LobbyResult
    {
        /// <summary>An answer with no kind of a failed join.</summary>
        public LobbyResult(PlatformResult outcome, LobbyHandle lobby)
            : this(outcome, lobby, LobbyJoinFailure.None)
        {
        }

        /// <summary>An answer, with the kind of a failed join or with none.</summary>
        /// <exception cref="ArgumentOutOfRangeException">
        /// The kind is not a value of <see cref="LobbyJoinFailure"/>.
        /// </exception>
        /// <exception cref="ArgumentException">
        /// A kind comes with an answer that worked or timed out, or with a lobby.
        /// </exception>
        public LobbyResult(PlatformResult outcome, LobbyHandle lobby, LobbyJoinFailure joinFailure)
        {
            if (joinFailure > LobbyJoinFailure.Unknown)
            {
                throw new ArgumentOutOfRangeException(nameof(joinFailure), "The kind is not a kind of a failed join.");
            }

            var hasKind = joinFailure != LobbyJoinFailure.None;
            if (hasKind && (outcome.Succeeded || outcome.Status == PlatformStatus.TimedOut))
            {
                throw new ArgumentException(
                    "Only a join that failed before its deadline has a kind.",
                    nameof(joinFailure));
            }

            if (hasKind && !lobby.IsNone)
            {
                throw new ArgumentException("A join that failed names no lobby.", nameof(lobby));
            }

            Outcome = outcome;
            Lobby = lobby;
            JoinFailure = joinFailure;
        }

        /// <summary>How the request ended.</summary>
        public PlatformResult Outcome { get; }

        /// <summary>
        /// The lobby that the request was about: the new lobby of a create or a join that worked, or
        /// the lobby that any other call named. <see cref="LobbyHandle.None"/> for a create or a join
        /// that failed.
        /// </summary>
        public LobbyHandle Lobby { get; }

        /// <summary>
        /// Why a join by a code or by a connection string failed. <see cref="LobbyJoinFailure.None"/>
        /// for an answer that worked, for an answer that timed out, and for the answers of the other
        /// calls.
        /// </summary>
        public LobbyJoinFailure JoinFailure { get; }
    }

    /// <summary>
    /// NetRumble's seam for the lobby service: it makes, joins, changes, locks and leaves lobbies,
    /// and it reads what they hold.
    /// </summary>
    /// <remarks>
    /// <para>
    /// NetRumble owns this interface. A thin adapter implements it over the PlayFab adapter's lobbies.
    /// Quick Match, Host Match and Join Match use it. Join Match joins by a code. The join of an
    /// invitation joins by a connection string, also for a friend from the list of friends to join.
    /// </para>
    /// <para>
    /// The rules of <see cref="IServiceRequests"/> apply to each call that returns a
    /// <see cref="RequestId"/>: one answer for each request, from the adapter's update; a deadline
    /// for each request; <see cref="IServiceRequests.Abandon"/>; and the cleanup debt. The answers
    /// come through <see cref="RequestCompleted"/>.
    /// </para>
    /// <para>
    /// <b>Leaving.</b> A caller leaves each lobby that it holds, also a lost one, so that the service
    /// frees it. A lobby is left once: a second <see cref="Leave"/> of the same lobby starts no
    /// native work, and its answer is the answer of the first leave. A leave that failed stays owed
    /// until a confirmed restart of the multiplayer services, because a failed answer does not prove
    /// that the lobby is gone. A leave that timed out stays owed until its late answer confirms it,
    /// or until such a restart.
    /// </para>
    /// <para>
    /// <b>A failed join.</b> The answer of a failed <see cref="JoinWithCode"/> or
    /// <see cref="JoinWithConnectionString"/> tells why in <see cref="LobbyResult.JoinFailure"/>, so
    /// that the game can word it. An answer that timed out has no kind: the caller words its own
    /// time-out. The answer's detail for the log never holds the code or the connection string.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread. The adapter raises every event
    /// there, from its own update, and never while a call into the adapter runs.
    /// </para>
    /// </remarks>
    public interface ILobbies : IServiceRequests
    {
        /// <summary>
        /// Makes a lobby with <paramref name="setup"/>. The local player becomes its owner and its first
        /// member, with <paramref name="memberProperties"/>. An Ok answer names the new lobby.
        /// </summary>
        /// <param name="setup">The size, the access and the properties of the new lobby.</param>
        /// <param name="memberProperties">The local member's own properties. Each key appears once.</param>
        /// <param name="deadline">When the request stops waiting.</param>
        RequestId Create(LobbySetup setup, IReadOnlyList<LobbyEntry> memberProperties, Deadline deadline);

        /// <summary>
        /// Joins the lobby of a match that a ticket found. The first player to join makes the lobby.
        /// That lobby is private and holds <paramref name="maxMembers"/> players, and it has the two
        /// settings that the adapter gives every lobby (see <see cref="LobbySetup"/>). The join carries
        /// no member properties: post them with <see cref="Update"/> after the join. An Ok answer
        /// names the lobby.
        /// </summary>
        /// <param name="arrangedLobby">
        /// The lobby of the match, from the view of a matched ticket that the caller holds
        /// (<c>TicketView.ArrangedLobby</c>). A reference of a ticket that is not matched, or that the
        /// caller released, ends with Failed.
        /// </param>
        /// <param name="maxMembers">The size of the lobby, if this join makes it.</param>
        /// <param name="deadline">When the request stops waiting.</param>
        RequestId JoinArranged(ArrangedLobbyReference arrangedLobby, int maxMembers, Deadline deadline);

        /// <summary>
        /// Finds the lobby of a join code with one search, and joins it. The search asks for a lobby
        /// that has the code and each required search property, and the join takes the first lobby
        /// that the search found. A lobby that had no room at the time of the search is not joined.
        /// The join carries no member properties: post them with <see cref="Update"/> after the join.
        /// An Ok answer names the lobby, and <see cref="TryRead"/> already shows its search
        /// properties, so the caller can check the lobby before it joins the lobby's network.
        /// </summary>
        /// <param name="code">
        /// The join code that the player typed, after the caller checked it. A code that no lobby can
        /// hold ends with Failed and <see cref="LobbyJoinFailure.NotFound"/>. Never write it to a log.
        /// </param>
        /// <param name="requiredSearchProperties">
        /// The search properties that the lobby must have exactly, besides the code, for example the
        /// game. Each key appears once. The list can be empty.
        /// </param>
        /// <param name="deadline">When the request stops waiting. The search and the join share it.</param>
        /// <exception cref="ArgumentNullException">The code or the list is null.</exception>
        RequestId JoinWithCode(string code, IReadOnlyList<LobbyProperty> requiredSearchProperties, Deadline deadline);

        /// <summary>
        /// Joins the lobby that a connection string names, for example the lobby of an invitation.
        /// The join carries no member properties: post them with <see cref="Update"/> after the join.
        /// An Ok answer names the lobby, and <see cref="TryRead"/> already shows its search
        /// properties, so the caller can check the lobby before it joins the lobby's network.
        /// </summary>
        /// <param name="connectionString">
        /// The lobby's connection string. It comes from another device, so the adapter checks it. A
        /// connection string that is not valid ends with Failed and
        /// <see cref="LobbyJoinFailure.Unknown"/>. Never write it to a log.
        /// </param>
        /// <param name="deadline">When the request stops waiting.</param>
        /// <exception cref="ArgumentNullException">The connection string is null.</exception>
        RequestId JoinWithConnectionString(string connectionString, Deadline deadline);

        /// <summary>
        /// Changes the lobby, and checks the change. An Ok answer means that the service accepted the
        /// whole change, and that <see cref="TryRead"/> already shows it. A change that only the owner
        /// may make ends with Failed when another member asks for it.
        /// </summary>
        RequestId Update(LobbyHandle lobby, LobbyChange change, Deadline deadline);

        /// <summary>
        /// The owner closes the lobby to new members. An Ok answer means that <see cref="TryRead"/>
        /// already shows the lobby locked. From another member, the request ends with Failed.
        /// </summary>
        RequestId Lock(LobbyHandle lobby, Deadline deadline);

        /// <summary>
        /// The owner opens the lobby to new members again. An Ok answer means that
        /// <see cref="TryRead"/> already shows the lobby open. From another member, the request ends
        /// with Failed.
        /// </summary>
        RequestId Unlock(LobbyHandle lobby, Deadline deadline);

        /// <summary>
        /// Leaves the lobby through its own handle, and leaves no other lobby. An Ok answer means that
        /// the service confirmed the leave, and that no other native work on the lobby runs: the
        /// lobby is settled. An open request of this seam on the same lobby counts as abandoned when
        /// the leave starts. A leave of a lobby that the adapter does not hold ends with Ok.
        /// </summary>
        RequestId Leave(LobbyHandle lobby, Deadline deadline);

        /// <summary>
        /// Gets the latest view of the lobby. Returns false from the start of its leave, after its
        /// loss, and for a lobby that the adapter does not hold. Allocates nothing.
        /// </summary>
        bool TryRead(LobbyHandle lobby, [MaybeNullWhen(false)] out LobbyView view);

        /// <summary>
        /// True when the adapter holds nothing for the lobby any more: its leave was confirmed and no
        /// native work on it runs, or a confirmed restart ended it. True for a lobby that the adapter
        /// never held.
        /// </summary>
        bool IsSettled(LobbyHandle lobby);

        /// <summary>A request ended. Raised once for each request that was not abandoned.</summary>
        event Action<RequestId, LobbyResult>? RequestCompleted;

        /// <summary>The lobby changed, and <see cref="TryRead"/> shows the new view.</summary>
        event Action<LobbyHandle>? LobbyChanged;

        /// <summary>
        /// The service dropped the lobby, or dropped this player from it. Raised once, and not for a
        /// lobby that the caller is leaving. The caller still leaves the lobby.
        /// </summary>
        event Action<LobbyHandle>? LobbyLost;
    }
}
