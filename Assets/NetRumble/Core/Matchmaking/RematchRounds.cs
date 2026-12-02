// The later rounds of a Quick Match play session: the round, the host's return, the open and close, and who it admits.
// Ported from Godot NetRumble matchmaking_flow.gd, net_manager.gd,
// lobby_screen.gd and matchmaking.md.
#nullable enable

using System;
using System.Globalization;
using NetRumble.Core.Net;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Matchmaking
{
    /// <summary>
    /// The rounds of a play session after its first match: the round, whether its host came back to
    /// the lobby, the controls that open and close a round, and who a round admits.
    /// </summary>
    /// <remarks>
    /// <para>
    /// After its first match, a play session is an ordinary hosted session, in the same lobby and on
    /// the same network, matched or private (Godot's <c>docs/matchmaking.md</c>). No round makes a
    /// ticket or searches. When the match ends and its host is back in the lobby, the host opens the
    /// next round: it publishes the round's phase, and then it unlocks the lobby. Each other player
    /// waits for the host's return, and may leave at any moment. A round starts as soon as it holds
    /// two to four current players and each one is ready (<see cref="StartRule"/>, which Host Match
    /// shares): the host closes the round, publishing the phase of play and locking the lobby, and
    /// then it starts the match.
    /// </para>
    /// <para>
    /// An open round takes only players that someone invited into the lobby: the lobby is private,
    /// and the network admits only its members on this build's protocol version, and in a private
    /// match only players of this session.
    /// </para>
    /// <para>
    /// The rounds keep the facts and answer questions about them. They change no phase and call no
    /// service: the state machine of the Quick Match does both.
    /// </para>
    /// </remarks>
    internal sealed class RematchRounds
    {
        private readonly PlaySession _session;
        private readonly FlowContext _context;

        /// <param name="session">The play session.</param>
        /// <param name="context">The services and the sizes.</param>
        /// <param name="round">The round that the session plays or gathers now: 0 for the first match.</param>
        /// <param name="hostReturned">True when the host of the session
        /// is in the lobby for <paramref name="round"/>.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public RematchRounds(PlaySession session, FlowContext context, int round, bool hostReturned)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _context = context ?? throw new ArgumentNullException(nameof(context));
            Round = round;
            HostReturned = hostReturned;
        }

        /// <summary>The round: 0 for the first match, then one more at each return of the host to the lobby.</summary>
        public int Round { get; private set; }

        /// <summary>True once the host of the session is back in the lobby for <see cref="Round"/>.</summary>
        public bool HostReturned { get; private set; }


        // --- The host ----------------------------------------------------------

        /// <summary>The host is back in the lobby after a match: the next round begins.</summary>
        public void BeginNextRound()
        {
            Round++;
            HostReturned = true;
        }

        /// <summary>
        /// The one checked update of the round's control: <see cref="SessionPhase.RematchGathering"/>
        /// opens the round, and <see cref="SessionPhase.Gameplay"/> closes it for its match.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">The phase is
        /// not a phase of a later round, or the round is 0.</exception>
        public LobbyChange Control(SessionPhase phase)
        {
            var entries = _session.Origin == PlayOrigin.Matchmade
                ? ArrangedControl.LaterRound(_session.MatchId, Round, phase).Entries()
                : PrivateControl.LaterRound(_session.SessionId, Round, phase).Entries();
            return new LobbyChange(null, Array.Empty<LobbyProperty>(), entries, Array.Empty<LobbyEntry>());
        }

        /// <summary>
        /// The host's verdict on a newcomer to an open round: a connected member of the lobby on this
        /// build's protocol version, which no other peer holds, and in a private match a player of
        /// this session. A newcomer whose key or marks are not known yet waits.
        /// </summary>
        public Admission JudgeNewcomer(int peerId)
        {
            var services = _context.Services;
            if (!services.Networks.TryGetPeerKey(_session.Lobby, peerId, out var key)
                || !services.Lobbies.TryRead(_session.Lobby, out var lobby)
                || !lobby.TryFindMember(key, out var member)
                || !member.IsConnected
                || !member.TryGetProperty(LobbyControls.ProtocolKey, out var protocol))
            {
                return Admission.Wait;
            }

            if (!NetProtocol.IsCompatible(protocol))
            {
                return Admission.Refuse(JoinRefusalReason.ProtocolMismatch);
            }

            if (IsHeldByAnotherPeer(lobby, peerId, key) || !IsOfThisSession(member))
            {
                return Admission.Refuse(JoinRefusalReason.MatchInProgress);
            }

            return Admission.Admit;
        }

        // --- A player who is not the host --------------------------------------

        /// <summary>
        /// This player is back in the lobby after a match, before its host: it waits for the host's return.
        /// </summary>
        public void AwaitHost() => HostReturned = false;

        /// <summary>
        /// Reads whether the host opened a round after the one that this player played: the lobby's
        /// control shows the phase of a gathering round, for this round or a later one. True when it
        /// did; then <see cref="Round"/> is that round.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="lobby"/> is null.</exception>
        public bool TryReadHostReturn(LobbyView lobby)
        {
            if (lobby is null)
            {
                throw new ArgumentNullException(nameof(lobby));
            }

            var tuning = _context.Tuning;
            int round;
            SessionPhase phase;
            if (_session.Origin == PlayOrigin.Matchmade)
            {
                if (!ArrangedControl.TryRead(lobby.Setup, tuning, out var arranged)
                    || !string.Equals(arranged.MatchId, _session.MatchId, StringComparison.Ordinal))
                {
                    return false;
                }

                round = arranged.Round;
                phase = arranged.Phase;
            }
            else
            {
                if (!PrivateControl.TryRead(lobby.Setup, tuning, out var control)
                    || control.SessionId != _session.SessionId)
                {
                    return false;
                }

                round = control.Round;
                phase = control.Phase;
            }

            if (phase != SessionPhase.RematchGathering || round < Round)
            {
                return false;
            }

            Round = round;
            HostReturned = true;
            return true;
        }

        /// <summary>
        /// The host started a round. A player who did not read the host's return first knows of it
        /// now, and the round is the one after the round that it played.
        /// </summary>
        public void FollowStart()
        {
            if (HostReturned)
            {
                return;
            }

            Round++;
            HostReturned = true;
        }

        /// <summary>The rounds for a log line: no ID and no key.</summary>
        public override string ToString()
            => "round " + Round.ToString(CultureInfo.InvariantCulture) + (HostReturned ? string.Empty : ", host away");

        // A private match takes a player who carries this session's ID in its own lobby entry, as its invitation
        // wrote it, or one of the four that the session started with, which joined before the session had an ID.
        // A matched lobby takes any member on this build's protocol version, as Godot does.
        private bool IsOfThisSession(LobbyMember member)
        {
            if (_session.Origin == PlayOrigin.Matchmade)
            {
                return true;
            }

            return member.TryGetProperty(LobbyControls.SessionIdKey, out var session)
                ? string.Equals(session, _session.SessionId.ToString(), StringComparison.Ordinal)
                : _session.InGroup(member.Player);
        }

        // Another peer of the network holds the same player. The host's own key is the lobby's local player.
        private bool IsHeldByAnotherPeer(LobbyView lobby, int peerId, PlayerKey player)
        {
            var network = _session.Network;
            foreach (var row in network.Players)
            {
                if (row.PeerId == peerId)
                {
                    continue;
                }

                var key = row.PeerId == network.LocalPeerId
                    ? lobby.LocalPlayer
                    : _context.Services.Networks.TryGetPeerKey(_session.Lobby, row.PeerId, out var peerKey)
                        ? peerKey
                        : PlayerKey.None;
                if (key == player)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
