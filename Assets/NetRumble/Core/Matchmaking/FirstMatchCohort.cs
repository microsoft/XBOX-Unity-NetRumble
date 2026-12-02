// The gate of a Quick Match play session's first match: its chosen players, read again from the lobby and the network.
// Ported from Godot NetRumble net_manager.gd.
#nullable enable

using System;
using NetRumble.Platform;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Matchmaking
{
    /// <summary>What became of a first match's hold on its chosen players.</summary>
    /// <remarks>Zero is not an outcome, so an unset value never reads as one.</remarks>
    internal enum CohortOutcome : byte
    {
        /// <summary>The hold runs: the first match has not run yet.</summary>
        Pending = 1,

        /// <summary>The first match ran with its chosen players, and the director ended the hold.</summary>
        Ran,

        /// <summary>
        /// A chosen player was lost before the first match ran, and the director cancelled the match.
        /// </summary>
        Lost,

        /// <summary>The Quick Match ended before the first match ran, so that match may not start any more.</summary>
        Closed,
    }

    /// <summary>
    /// The gate of a play session's first match, which its host's <see cref="MatchDirector"/> asks:
    /// the chosen players, each on the peer that it was admitted under.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The host of a matched lobby makes the gate when it chooses the players; the host of a
    /// private match makes it at the commit, with the four on the peers that they held when the
    /// group froze. Each question reads the facts again, from the lobby and the network, never from
    /// what the gate read before: the lobby's owner is still this host, the network holds exactly
    /// the chosen players, and each one is a connected member of the lobby, admitted under its
    /// peer, with the key that the network authenticated and the marks of this session. A question
    /// allocates nothing.
    /// </para>
    /// <para>
    /// The director reports what became of the match: it ran, or a chosen player was lost. The gate
    /// keeps the report and whether it came within the commit's budget; it changes no phase. The
    /// Quick Match reads the report at its next fixed step or input, so the match's own step never
    /// runs the end of the Quick Match. A Quick Match that ends first closes the gate: the match is
    /// then never whole, and the director cancels it.
    /// </para>
    /// </remarks>
    internal sealed class FirstMatchCohort : IFirstMatchCohort
    {
        private readonly PlaySession _session;
        private readonly FlowContext _context;
        private readonly AdmittedPlayer[] _chosen;
        private readonly Deadline _commitEnds;

        /// <param name="session">The play session whose first match the gate holds.</param>
        /// <param name="context">The services and the clock.</param>
        /// <param name="chosen">The chosen players, each with the peer that it was admitted under.</param>
        /// <param name="commitEnds">The end of the commit's budget.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public FirstMatchCohort(PlaySession session, FlowContext context, AdmittedPlayer[] chosen, Deadline commitEnds)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _chosen = (AdmittedPlayer[])(chosen ?? throw new ArgumentNullException(nameof(chosen))).Clone();
            _commitEnds = commitEnds;
        }

        /// <summary>What became of the hold.</summary>
        public CohortOutcome Outcome { get; private set; } = CohortOutcome.Pending;

        /// <summary>True when the outcome came before the commit's budget ended.</summary>
        public bool CameInTime { get; private set; }

        /// <summary>How many players the first match starts with.</summary>
        public int Count => _chosen.Length;

        /// <inheritdoc />
        public bool IsPending => Outcome == CohortOutcome.Pending || Outcome == CohortOutcome.Closed;

        /// <inheritdoc />
        public bool IsIntact() => Outcome == CohortOutcome.Pending && IsWhole();

        /// <inheritdoc />
        public void Consume() => Settle(CohortOutcome.Ran);

        /// <inheritdoc />
        public void Fail() => Settle(CohortOutcome.Lost);

        /// <summary>The Quick Match ended before the first match ran. From now on the match is never whole.</summary>
        public void Close()
        {
            if (Outcome == CohortOutcome.Pending)
            {
                Outcome = CohortOutcome.Closed;
            }
        }

        /// <summary>True when <paramref name="peerId"/> is the peer of a chosen player.</summary>
        public bool HoldsPeer(int peerId) => IndexOf(peerId) >= 0;

        /// <summary>
        /// True when <paramref name="peerId"/> is the peer of a chosen player, and that player is still
        /// here as the gate needs it: on the network, a connected member of the lobby, with its key
        /// and its marks.
        /// </summary>
        public bool IsPresent(int peerId)
        {
            var index = IndexOf(peerId);
            return index >= 0
                && _context.Services.Lobbies.TryRead(_session.Lobby, out var lobby)
                && IsPresent(lobby, _chosen[index]);
        }

        /// <summary>The keys of the chosen players, in a new array.</summary>
        public PlayerKey[] Players()
        {
            var players = new PlayerKey[_chosen.Length];
            for (var index = 0; index < players.Length; index++)
            {
                players[index] = _chosen[index].Player;
            }

            return players;
        }

        private void Settle(CohortOutcome outcome)
        {
            if (Outcome != CohortOutcome.Pending)
            {
                return;
            }

            CameInTime = !_commitEnds.HasPassed(_context.Clock);
            Outcome = outcome;
        }

        private int IndexOf(int peerId)
        {
            for (var index = 0; index < _chosen.Length; index++)
            {
                if (_chosen[index].PeerId == peerId)
                {
                    return index;
                }
            }

            return -1;
        }

        // The lobby is still this host's, the network holds exactly the chosen players, and each one is still here.
        private bool IsWhole()
        {
            if (_session.Network.Players.Count != _chosen.Length
                || !_context.Services.Lobbies.TryRead(_session.Lobby, out var lobby)
                || lobby.Owner != _session.Owner
                || !lobby.LocalPlayerIsOwner)
            {
                return false;
            }

            foreach (var chosen in _chosen)
            {
                if (!IsPresent(lobby, chosen))
                {
                    return false;
                }
            }

            return true;
        }

        // One chosen player, read now: on the network under its peer,
        // a connected member of the lobby, with the key that the network authenticated for that peer,
        // and the marks of this session. The host's own key is the lobby's local player.
        private bool IsPresent(LobbyView lobby, AdmittedPlayer chosen)
        {
            var network = _session.Network;
            if (!network.Players.Contains(chosen.PeerId)
                || !lobby.TryFindMember(chosen.Player, out var member)
                || !member.IsConnected
                || !_session.IsMemberProven(member))
            {
                return false;
            }

            if (chosen.PeerId == network.LocalPeerId)
            {
                return chosen.Player == lobby.LocalPlayer;
            }

            return _context.Services.Networks.TryGetPeerKey(_session.Lobby, chosen.PeerId, out var key)
                && key == chosen.Player;
        }
    }
}
