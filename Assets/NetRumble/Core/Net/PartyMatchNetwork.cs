// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Net/PartyMatchNetwork.cs at ff49202 (MIT).
// Ported from Godot NetRumble net_manager.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Numerics;
using NetRumble.Core.Diagnostics;
using NetRumble.Core.Net.Wire;
using NetRumble.Core.Tuning;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Net
{
    /// <summary>
    /// The online <see cref="IMatchNetwork"/>: MonoGame NetRumble's Party match network,
    /// over NetRumble's own transport interface.
    /// </summary>
    /// <remarks>
    /// <para>
    /// MonoGame mixed these rules with the Party session glue. Here the glue belongs to
    /// the PlayFab adapter, behind <see cref="IMatchTransport"/>, and this class keeps only
    /// NetRumble's rules: the identity handshake, admission, the roster, the match
    /// lifecycle, and the routing of the world and group messages.
    /// </para>
    /// <para>
    /// <b>Every message passes the gate first</b> (<see cref="MessageGate"/>): the header,
    /// the version, the one allowed sender of its type, the roster and the length.
    /// A host message counts only from the host. A player's message counts only on
    /// the host, and it is about its sender: the host takes the sender from the transport,
    /// never from the payload. Input names its sender too, and the host drops a packet whose
    /// name differs from the transport's sender.
    /// </para>
    /// <para>
    /// <b>Admission</b> follows Godot. The host greets a new peer with the game mode and an
    /// identity request. On the identity it admits the peer, replays the roster and the mode
    /// to it, sends its row to everyone, and then accepts it. A peer that arrives while the
    /// host takes nobody, or when the session is full, is refused with a reason and removed.
    /// A match in progress takes nobody. The host can take admission rules from the session
    /// that owns the network (<see cref="IAdmissionRules"/>): they admit a newcomer, let it wait
    /// until the session asks again, or refuse it. Without rules, each newcomer that passes the
    /// handshake joins.
    /// </para>
    /// <para>
    /// <b>Ready and the ship's look.</b> The host can take rules for the choices that each player
    /// makes for itself (<see cref="IPlayerChoiceRules"/>). A Ready or a look that the rules refuse
    /// changes nothing, and the player gets back what the host holds for it, because its own screen
    /// showed the choice already. An unready always counts.
    /// </para>
    /// </remarks>
    public sealed partial class PartyMatchNetwork : IMatchNetwork, IDisposable
    {
        private readonly IMatchTransport _transport;
        private readonly IMatchDiagnostics _diagnostics;
        private readonly BuildId _buildId;
        private readonly PlayerState _localPlayer;
        private readonly PlayerRoster _players = new PlayerRoster();
        private readonly MatchMessenger _messenger;
        private readonly IPlayerChoiceRules? _choiceRules;
        private readonly IAdmissionRules? _admissionRules;

        // Host: the newcomers that passed the handshake and wait for
        // the admission rules, with what each one said of itself.
        private readonly Dictionary<int, IdentityClaim> _waitingPeers = new Dictionary<int, IdentityClaim>();
        private readonly List<int> _waitingBuffer = new List<int>();
        private readonly int _capacity;
        private bool _acceptingJoins;
        private bool _connectionLost;
        private bool _disposed;

        /// <summary>Creates the match network for a network that this device hosts or joined.</summary>
        /// <param name="transport">The network. Its <see cref="IMatchTransport.LocalPeerId"/> is known already.</param>
        /// <param name="localPlayer">The local player's row. Its peer id is set from the transport.</param>
        /// <param name="buildId">This build, for the handshake and for refusals.</param>
        /// <param name="gameMode">The game mode. A host's session holds at most its player count.</param>
        /// <param name="diagnostics">Where the network leaves its breadcrumbs.</param>
        /// <param name="choiceRules">
        /// Host: the rules for each other player's Ready and look, or null when every choice counts.
        /// A Quick Match group's owner gives its rules of consent and of the frozen group here.
        /// </param>
        /// <param name="admissionRules">
        /// Host: the rules for each newcomer, or null when each newcomer that passes the handshake
        /// joins. A Quick Match gives the rules of its play session here.
        /// </param>
        public PartyMatchNetwork(
            IMatchTransport transport,
            PlayerState localPlayer,
            BuildId buildId,
            GameModeConfig gameMode,
            IMatchDiagnostics diagnostics,
            IPlayerChoiceRules? choiceRules = null,
            IAdmissionRules? admissionRules = null)
        {
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
            _localPlayer = localPlayer ?? throw new ArgumentNullException(nameof(localPlayer));
            _diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
            _choiceRules = choiceRules;
            _admissionRules = admissionRules;

            if (gameMode is null)
            {
                throw new ArgumentNullException(nameof(gameMode));
            }

            if (buildId.IsEmpty)
            {
                throw new ArgumentException("The match network needs this build's ID.", nameof(buildId));
            }

            _buildId = buildId;
            _capacity = gameMode.PlayerCount;
            GameMode = gameMode.ModeType;

            localPlayer.PeerId = transport.LocalPeerId;
            localPlayer.IsLocalPlayer = true;
            _players.Set(localPlayer);

            _messenger = new MatchMessenger(transport, _players, diagnostics);
            WorldChannel = new WorldChannel(_messenger, diagnostics);
            GroupFlow = new GroupFlowChannel(_messenger, diagnostics, transport.IsHost);

            // The host takes players from the moment it creates the network. A client learns
            // the host's state when the host accepts it.
            _acceptingJoins = transport.IsHost;
            IsAdmitted = transport.IsHost;

            transport.MessageReceived += OnMessageReceived;
            transport.PeerJoined += OnPeerJoined;
            transport.PeerLeft += OnPeerLeft;
            transport.NetworkLost += OnNetworkLost;
        }

        /// <inheritdoc />
        public event Action<MatchState>? MatchStateChanged;

        /// <inheritdoc />
        public event Action<int>? CountdownChanged;

        /// <inheritdoc />
        public event Action<float>? MatchClockReceived;

        /// <inheritdoc />
        public event Action<MatchResult>? MatchCompletedReceived;

        /// <inheritdoc />
        public event Action? MatchCanceledReceived;

        /// <inheritdoc />
        public event Action<int, int, int>? ScoreUpdatedReceived;

        /// <inheritdoc />
        public event Action<int, Vector2, Vector2, bool, int>? ShipInputReceived;

        /// <inheritdoc />
        public event Action<int>? PlayerLeft;

        /// <inheritdoc />
        public event Action? RosterChanged;

        /// <inheritdoc />
        public event Action<ConnectionEnd>? ConnectionLost;

        /// <summary>
        /// Client: the host admitted this player. This, not the transport connecting, ends a
        /// join, as Godot NetRumble's protocol reference
        /// (https://github.com/microsoft/XBOX-Godot-NetRumble/blob/6db9e8e/docs/protocol.md) says.
        /// </summary>
        public event Action? JoinAccepted;

        /// <summary>
        /// Client: the host refused this player and removes it. The refusal names the host's
        /// version and build, so that the player can report a version refusal.
        /// </summary>
        public event Action<JoinRefusal>? JoinRefused;

        /// <summary>
        /// The host's admission opened or closed. A client mirrors it, to retire or publish
        /// its own XBOX activity, as Godot NetRumble's protocol reference
        /// (https://github.com/microsoft/XBOX-Godot-NetRumble/blob/6db9e8e/docs/protocol.md) says.
        /// </summary>
        public event Action<bool>? JoinAdmissionChanged;

        /// <summary>Client: the host published its game mode.</summary>
        public event Action<GameModeType>? GameModeChanged;

        /// <summary>A player finished loading into the match.</summary>
        public event Action<int>? PlayerLoaded;

        /// <inheritdoc />
        public bool IsHost => _transport.IsHost;

        /// <inheritdoc />
        public bool IsOffline => false;

        /// <inheritdoc />
        public int LocalPeerId => _transport.LocalPeerId;

        /// <inheritdoc />
        public PlayerRoster Players => _players;

        /// <inheritdoc />
        public PlayerState? LocalPlayer => _localPlayer;

        /// <inheritdoc />
        public WorldChannel? WorldChannel { get; }

        /// <summary>The matchmaking group messages.</summary>
        public GroupFlowChannel GroupFlow { get; }

        /// <summary>The session's game mode: the host's own, or the one the host published.</summary>
        public GameModeType GameMode { get; private set; }

        /// <summary>True while the host takes new players.</summary>
        public bool IsAcceptingJoins => _acceptingJoins;

        /// <summary>True once the host has accepted this player. Always true on the host.</summary>
        public bool IsAdmitted { get; private set; }

        /// <inheritdoc />
        public IReadOnlyList<PlayerState> SortedPlayers()
        {
            var sorted = new List<PlayerState>(_players);
            sorted.Sort(RosterOrder.Instance);
            return sorted;
        }

        /// <inheritdoc />
        public IReadOnlyList<PlayerState> PlayersByScore()
        {
            var ranked = new List<PlayerState>(_players);
            ranked.Sort(ScoreOrder.Instance);
            return ranked;
        }

        /// <summary>
        /// Host: opens or closes the session to new players, and tells every player. The
        /// lobby opens it when everyone is back in the lobby, and closes it when the lobby
        /// commits to a start.
        /// </summary>
        public void SetAcceptingJoins(bool open)
        {
            if (IsHost)
            {
                SetAdmission(open);
            }
        }

        /// <summary>
        /// Host: makes every player unready, and tells everyone. A Quick Match group asks its players
        /// to consent again this way when the players of the group change.
        /// </summary>
        public void ResetReadiness()
        {
            if (!IsHost)
            {
                return;
            }

            // The peers first: each change raises RosterChanged, and its handlers read the roster.
            var ready = new List<int>(_players.Count);
            foreach (var player in _players)
            {
                if (player.IsReady && !player.IsBot)
                {
                    ready.Add(player.PeerId);
                }
            }

            foreach (var peerId in ready)
            {
                ApplyReady(peerId, false);
            }
        }

        /// <summary>
        /// Host: makes every player ready on its behalf, and tells everyone. The host of a Quick
        /// Match's first match does this once, when it chose the players, because those players
        /// could not change their own Ready while their group was frozen.
        /// </summary>
        public void ReadyEveryone()
        {
            if (!IsHost)
            {
                return;
            }

            // The peers first: each change raises RosterChanged, and its handlers read the roster.
            var unready = new List<int>(_players.Count);
            foreach (var player in _players)
            {
                if (!player.IsReady && !player.IsBot)
                {
                    unready.Add(player.PeerId);
                }
            }

            foreach (var peerId in unready)
            {
                ApplyReady(peerId, true);
            }
        }

        /// <summary>
        /// Host: asks the admission rules again about each newcomer that waits, because the facts
        /// that they read changed. Each one is admitted, refused, or waits on.
        /// </summary>
        public void ReconsiderWaitingPeers()
        {
            if (!IsHost || _waitingPeers.Count == 0)
            {
                return;
            }

            // A copy, because each decision changes the waiting peers.
            _waitingBuffer.Clear();
            _waitingBuffer.AddRange(_waitingPeers.Keys);
            foreach (var peerId in _waitingBuffer)
            {
                if (_waitingPeers.TryGetValue(peerId, out var claim))
                {
                    _waitingPeers.Remove(peerId);
                    Consider(peerId, claim);
                }
            }
        }

        /// <inheritdoc />
        /// <remarks>
        /// A match that has begun takes no newcomers, so the host closes admission
        /// here too, in case the lobby has not.
        /// </remarks>
        public void SetMatchState(MatchState state)
        {
            if (!IsHost)
            {
                return;
            }

            SetAdmission(false);

            var writer = _messenger.Begin(MessageType.MatchState);
            writer.WriteByte((byte)state);
            _messenger.SendToPlayers(ref writer);
        }

        /// <inheritdoc />
        /// <remarks>
        /// Every peer clears its own rows, and the host tells the clients (Godot
        /// <c>reset_for_next_match</c>). It does not reopen admission: players read the results
        /// at their own pace, and the lobby reopens the session on arrival.
        /// </remarks>
        public void ResetForNextMatch()
        {
            ApplyMatchReset();

            if (IsHost)
            {
                SendToPlayers(MessageType.MatchReset);
            }
        }

        /// <inheritdoc />
        public void BroadcastCountdown(int secondsRemaining)
        {
            if (!IsHost)
            {
                return;
            }

            var writer = _messenger.Begin(MessageType.Countdown);
            writer.WriteInt(secondsRemaining);
            _messenger.SendToPlayers(ref writer);
        }

        /// <inheritdoc />
        public void BroadcastMatchClock(float elapsed)
        {
            if (!IsHost)
            {
                return;
            }

            var writer = _messenger.Begin(MessageType.MatchClock);
            writer.WriteFloat(elapsed);
            _messenger.SendToPlayers(ref writer);
        }

        /// <inheritdoc />
        public void BroadcastScoreUpdated(int peerId, int score, int delta)
        {
            // The host keeps its own roster right even with nobody to tell.
            if (_players.TryGetValue(peerId, out var player))
            {
                player.Score = score;
                RosterChanged?.Invoke();
            }

            if (!IsHost)
            {
                return;
            }

            var writer = _messenger.Begin(MessageType.ScoreUpdated);
            SessionCodec.WriteScore(ref writer, peerId, score, delta);
            _messenger.SendToPlayers(ref writer);
        }

        /// <inheritdoc />
        public void BroadcastMatchCompleted(MatchResult result)
        {
            if (!IsHost)
            {
                return;
            }

            var writer = _messenger.Begin(MessageType.MatchCompleted);
            SessionCodec.WriteMatchCompleted(ref writer, result);
            _messenger.SendToPlayers(ref writer);
        }

        /// <inheritdoc />
        public void BroadcastMatchCanceled()
        {
            if (!IsHost)
            {
                return;
            }

            SendToPlayers(MessageType.MatchCanceled);
        }

        /// <inheritdoc />
        public void PublishLocalReady(bool ready)
        {
            if (IsHost)
            {
                ApplyReady(LocalPeerId, ready);
                return;
            }

            _localPlayer.IsReady = ready;

            var writer = _messenger.Begin(MessageType.SubmitReady);
            writer.WriteBool(ready);
            _messenger.SendToHost(ref writer);
            RosterChanged?.Invoke();
        }

        /// <inheritdoc />
        public void PublishLocalAppearance(int colorId, int styleId)
        {
            if (!SessionCodec.IsValidAppearance(colorId, styleId))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(colorId),
                    "The colour or the style names no palette entry or ship style.");
            }

            if (IsHost)
            {
                ApplyAppearance(LocalPeerId, colorId, styleId);
                return;
            }

            _localPlayer.ShipColorId = colorId;
            _localPlayer.ShipStyleId = styleId;

            var writer = _messenger.Begin(MessageType.SubmitAppearance);
            SessionCodec.WriteAppearance(ref writer, colorId, styleId);
            _messenger.SendToHost(ref writer);
            RosterChanged?.Invoke();
        }

        /// <inheritdoc />
        /// <remarks>
        /// MonoGame's <c>SendLoaded</c>. The host applies its own flag and tells everyone; a
        /// client tells the host, as in Godot.
        /// </remarks>
        public void PublishLocalLoaded()
        {
            if (IsHost)
            {
                ApplyLoaded(LocalPeerId);
                return;
            }

            _localPlayer.InGame = true;
            SendToHost(MessageType.SubmitLoaded);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _transport.MessageReceived -= OnMessageReceived;
            _transport.PeerJoined -= OnPeerJoined;
            _transport.PeerLeft -= OnPeerLeft;
            _transport.NetworkLost -= OnNetworkLost;
        }

        // --- Shared -------------------------------------------------------------

        /// <summary>
        /// Clears what belongs to one match: scores, ready flags, ship ids and the in-game
        /// flag. Bots keep theirs, as in Godot, but online sessions have none.
        /// </summary>
        private void ApplyMatchReset()
        {
            foreach (var player in _players)
            {
                player.InGame = player.IsBot;
                player.IsReady = player.IsBot;
                player.Score = 0;
                player.ShipId = 0;
            }

            RosterChanged?.Invoke();
        }

        /// <summary>The single writer of the admission state, as in Godot.</summary>
        private void SetAdmission(bool open)
        {
            if (_acceptingJoins == open)
            {
                return;
            }

            _acceptingJoins = open;

            if (IsHost)
            {
                var writer = _messenger.Begin(MessageType.JoinAdmission);
                writer.WriteBool(open);
                _messenger.SendToPlayers(ref writer);
            }

            JoinAdmissionChanged?.Invoke(open);

            // A session that takes nobody turns each waiting newcomer away.
            if (!open)
            {
                ReconsiderWaitingPeers();
            }
        }

        private bool RemovePlayer(int peerId)
        {
            if (peerId == LocalPeerId || !_players.Remove(peerId))
            {
                return false;
            }

            PlayerLeft?.Invoke(peerId);
            RosterChanged?.Invoke();
            return true;
        }

        private void SendGameModeTo(int peerId)
        {
            var writer = _messenger.Begin(MessageType.GameMode);
            writer.WriteByte((byte)GameMode);
            _messenger.SendTo(peerId, ref writer);
        }

        private void SendRosterEntry(int peerId, PlayerState player)
        {
            var writer = _messenger.Begin(MessageType.RosterEntry);
            SessionCodec.WriteRosterEntry(ref writer, player);
            _messenger.SendTo(peerId, ref writer);
        }

        /// <summary>Sends a message that has no payload to one peer.</summary>
        private void SendTo(int peerId, MessageType type)
        {
            var writer = _messenger.Begin(type);
            _messenger.SendTo(peerId, ref writer);
        }

        private void SendToHost(MessageType type)
        {
            var writer = _messenger.Begin(type);
            _messenger.SendToHost(ref writer);
        }

        private void SendToPlayers(MessageType type)
        {
            var writer = _messenger.Begin(type);
            _messenger.SendToPlayers(ref writer);
        }
    }
}
