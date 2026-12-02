// What opening a hosted match or a join gives: one result, and on success the lobby, the network and the seat.
// Ported from Godot NetRumble net_manager.gd and party_service.gd.
#nullable enable

using System;
using NetRumble.Core.Net;
using NetRumble.Platform;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Online
{
    /// <summary>Which opening it was.</summary>
    /// <remarks>Zero is not a kind, so an unset value never reads as one.</remarks>
    public enum OpeningKind : byte
    {
        /// <summary>Host Match: the player opens a match that others join with its code.</summary>
        Host = 1,

        /// <summary>Join Match: the player joins a hosted match by its code.</summary>
        Join = 2,
    }

    /// <summary>How an opening ended.</summary>
    /// <remarks>
    /// Three ends are silent: <see cref="Canceled"/>, <see cref="Replaced"/> and <see cref="Retired"/>.
    /// The two successes show no message either. Every other end has words in the string table. Zero is
    /// not an end, so an unset value never reads as one.
    /// </remarks>
    public enum OpeningEnd : byte
    {
        /// <summary>The host's match is open: its lobby and its network take players.</summary>
        Hosted = 1,

        /// <summary>The host admitted the player.</summary>
        Joined = 2,

        /// <summary>The player canceled.</summary>
        Canceled = 3,

        /// <summary>
        /// A newer join took this opening's place. The opening ended first, and the newer join
        /// waits until the shared cleanup is clear, then passes the entry with its own seat.
        /// </summary>
        Replaced = 4,

        /// <summary>
        /// A suspend, a sign-out, a quit or a change of account ended the opening. That event shows its own message.
        /// </summary>
        Retired = 5,

        /// <summary>The opening did not end within its budget.</summary>
        TimedOut = 6,

        /// <summary>The device became surely offline. <see cref="OpeningResult.Connectivity"/> says how.</summary>
        Offline = 7,

        /// <summary>A call of a service failed. <see cref="OpeningResult.Status"/> says how.</summary>
        ServiceFailed = 8,

        /// <summary>The typed code is not five characters of the code's alphabet. No service call was made.</summary>
        BadCode = 9,

        /// <summary>The join of the lobby failed. <see cref="OpeningResult.JoinFailure"/> says why.</summary>
        JoinFailed = 10,

        /// <summary>
        /// The lobby belongs to another game or to another protocol version, so the player left it before
        /// its network. <see cref="OpeningResult.Check"/> says which.
        /// </summary>
        Incompatible = 11,

        /// <summary>The host turned the player away. <see cref="OpeningResult.Refusal"/> says why.</summary>
        Refused = 12,

        /// <summary>The lobby's owner changed before the host admitted the player.</summary>
        HostChangedBeforeJoin = 13,

        /// <summary>The host left, or its lobby is gone, before it admitted the player.</summary>
        HostLeftBeforeJoin = 14,

        /// <summary>
        /// The match network ended for another reason before the opening ended.
        /// <see cref="OpeningResult.Connection"/> says why.
        /// </summary>
        NetworkLost = 15,

        /// <summary>
        /// The lobby showed no Party network within the wait for its descriptor: the host left, or never published its
        /// network. The player left the lobby.
        /// </summary>
        NoNetwork = 16,
    }

    /// <summary>
    /// The one result of an opening: how it ended, with the value that words a failure, and on success
    /// the new session.
    /// </summary>
    /// <remarks>
    /// The result carries no words. A screen words a failure from the string table. <see cref="ToString"/>
    /// gives the log line, which names no player and no code.
    /// </remarks>
    public readonly struct OpeningResult
    {
        private OpeningResult(
            OpeningKind kind,
            OpeningEnd end,
            PlatformStatus status = PlatformStatus.Ok,
            JoinCode code = default,
            LobbyJoinFailure joinFailure = LobbyJoinFailure.None,
            LobbyCheck check = default,
            JoinRefusal refusal = default,
            ConnectionEnd connection = default,
            ConnectivityStatus connectivity = ConnectivityStatus.Unknown,
            OpenedSession? session = null)
        {
            Kind = kind;
            End = end;
            Status = status;
            Code = code;
            JoinFailure = joinFailure;
            Check = check;
            Refusal = refusal;
            Connection = connection;
            Connectivity = connectivity;
            Session = session;
        }

        /// <summary>Which opening it was.</summary>
        public OpeningKind Kind { get; }

        /// <summary>How the opening ended.</summary>
        public OpeningEnd End { get; }

        /// <summary>For <see cref="OpeningEnd.ServiceFailed"/>: the status of the call that failed.</summary>
        public PlatformStatus Status { get; }

        /// <summary>
        /// The code of the match: the host's, or the one that the player typed. Never write it to a log.
        /// </summary>
        public JoinCode Code { get; }

        /// <summary>For <see cref="OpeningEnd.JoinFailed"/>: why the join of the lobby failed.</summary>
        public LobbyJoinFailure JoinFailure { get; }

        /// <summary>For <see cref="OpeningEnd.Incompatible"/>: what the check found about the lobby.</summary>
        public LobbyCheck Check { get; }

        /// <summary>For <see cref="OpeningEnd.Refused"/>: the host's refusal.</summary>
        public JoinRefusal Refusal { get; }

        /// <summary>For <see cref="OpeningEnd.NetworkLost"/>: how the match network ended.</summary>
        public ConnectionEnd Connection { get; }

        /// <summary>
        /// For <see cref="OpeningEnd.Offline"/>: the device's connection, which says which words to show.
        /// </summary>
        public ConnectivityStatus Connectivity { get; }

        /// <summary>
        /// For <see cref="OpeningEnd.Hosted"/> and <see cref="OpeningEnd.Joined"/>: the new session. The
        /// receiver of the result owns it from then on. Null for every other end.
        /// </summary>
        public OpenedSession? Session { get; }

        /// <summary>True for <see cref="OpeningEnd.Hosted"/> and <see cref="OpeningEnd.Joined"/>.</summary>
        public bool Succeeded => End == OpeningEnd.Hosted || End == OpeningEnd.Joined;

        internal static OpeningResult Of(OpeningKind kind, OpeningEnd end) => new OpeningResult(kind, end);

        internal static OpeningResult ServiceFailed(OpeningKind kind, PlatformStatus status)
            => new OpeningResult(
                kind,
                OpeningEnd.ServiceFailed,
                status == PlatformStatus.Ok ? PlatformStatus.Failed : status);

        internal static OpeningResult Offline(OpeningKind kind, ConnectivityStatus connectivity)
            => new OpeningResult(kind, OpeningEnd.Offline, connectivity: connectivity);

        internal static OpeningResult NetworkLost(OpeningKind kind, ConnectionEnd connection)
            => new OpeningResult(kind, OpeningEnd.NetworkLost, connection: connection);

        internal static OpeningResult BadCode() => new OpeningResult(OpeningKind.Join, OpeningEnd.BadCode);

        internal static OpeningResult JoinFailed(JoinCode code, LobbyJoinFailure joinFailure)
            => new OpeningResult(OpeningKind.Join, OpeningEnd.JoinFailed, code: code, joinFailure: joinFailure);

        internal static OpeningResult Incompatible(LobbyCheck check)
            => new OpeningResult(OpeningKind.Join, OpeningEnd.Incompatible, check: check);

        internal static OpeningResult Refused(JoinRefusal refusal)
            => new OpeningResult(OpeningKind.Join, OpeningEnd.Refused, refusal: refusal);

        internal static OpeningResult Established(OpenedSession session)
            => new OpeningResult(
                session.Kind,
                session.Kind == OpeningKind.Host ? OpeningEnd.Hosted : OpeningEnd.Joined,
                code: session.Code,
                session: session);

        /// <summary>
        /// The result as one log line: the kind, the end, and the value of a failure. No player and no code.
        /// </summary>
        public override string ToString()
        {
            var line = (Kind == OpeningKind.Host ? "host " : "join ") + End;
            return End switch
            {
                OpeningEnd.ServiceFailed => line + " (" + Status + ")",
                OpeningEnd.JoinFailed => line + " (" + JoinFailure + ")",
                OpeningEnd.Incompatible => line + " (" + Check.Compatibility + ")",
                OpeningEnd.Refused => line + " (" + Refusal.Reason + ")",
                OpeningEnd.NetworkLost => line + " (" + Connection.Reason + ")",
                OpeningEnd.Offline => line + " (" + Connectivity + ")",
                _ => line,
            };
        }
    }

    /// <summary>
    /// What an opening that worked hands on: the lobby, the match network and the seat of the new
    /// session, the match's code, and for a guest the host that its join pinned.
    /// </summary>
    /// <remarks>
    /// The receiver of the result owns all of it from then on: the session that it starts closes the
    /// seat at every end, with the lobby and the network in its hand-over. The opening holds no request
    /// that is still open.
    /// </remarks>
    public sealed class OpenedSession
    {
        internal OpenedSession(
            OpeningKind kind,
            LobbyHandle lobby,
            PartyMatchNetwork network,
            OnlineSeat seat,
            JoinCode code,
            HostAuthority? authority)
        {
            Kind = kind;
            Lobby = lobby;
            Network = network ?? throw new ArgumentNullException(nameof(network));
            Seat = seat ?? throw new ArgumentNullException(nameof(seat));
            Code = code;
            Authority = authority;
        }

        /// <summary>Which opening made the session.</summary>
        public OpeningKind Kind { get; }

        /// <summary>The lobby of the match.</summary>
        public LobbyHandle Lobby { get; }

        /// <summary>The match network: the host's, or the guest's, which the host admitted.</summary>
        public PartyMatchNetwork Network { get; }

        /// <summary>The seat of the session, which is still open.</summary>
        public OnlineSeat Seat { get; }

        /// <summary>The match's code, for the host's screen. Never write it to a log.</summary>
        public JoinCode Code { get; }

        /// <summary>For a guest: the host that its join pinned. Null for the host.</summary>
        internal HostAuthority? Authority { get; }
    }
}
