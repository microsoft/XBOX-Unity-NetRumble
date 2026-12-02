// The online session of Host Match or Join Match as the play flow sees it: lobby facts, requests, matches and the end.
// Ported from Godot NetRumble lobby_screen.gd and gameplay_screen.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Core;
using NetRumble.Core.Net;
using NetRumble.Core.Online;
using NetRumble.Core.Tuning;
using NetRumble.Game.Profile;
using NetRumble.Platform;
using NetRumble.Screens.Flow;
using NetRumble.Text;

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// The online session of Host Match or Join Match as the play flow sees it, from the end of
    /// its opening to the end of the session: the lobby's facts and status, the player's requests,
    /// the start of each match, the host's two failure dialogs, and the end of the session.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="HostAndJoin"/> runs the session, and this class only reads it and passes the player's requests on.
    /// The session starts each match on its one start event, and this class keeps the start until the flow
    /// takes it in its next update. When the session ends by itself, for example because the host left,
    /// the flow ends, and the start-up's screens say why (<see cref="TryGetEndWords"/>).
    /// </para>
    /// <para>
    /// The status line follows Godot's lobby: the close or the reopen of the host's admission,
    /// a start that failed, the local player's Ready, a match that takes no new players, too few players,
    /// and players who are not ready yet. While the host closes or reopens its admission,
    /// its Ready does not change, as in Godot: the start rule is read again after the lock.
    /// </para>
    /// <para>
    /// The local player's row starts with the look of the player's settings, which the start-up gives each new
    /// match network, and each choice of the look goes back into the settings, as in Practice and in Godot.
    /// </para>
    /// <para>
    /// The player's own match freezes for nobody: the other players play on,
    /// so a constrained game does not freeze its online match. Call every member on the game's main thread.
    /// </para>
    /// </remarks>
    internal sealed class OnlinePlaySession : IOnlinePlaySession
    {
        // The row of the look while the network has no local row yet, as on a guest before its first roster.
        private static readonly PlayerState NoLocalRow = new PlayerState();

        private readonly HostAndJoin _flows;
        private readonly OnlinePlayParts _parts;
        private readonly PlayerSettings _settings;
        private readonly IMatchNetwork _network;
        private readonly bool _isHost;
        private readonly List<PlayerState> _players = new List<PlayerState>();
        private IMatchNetwork? _start;
        private HostedSessionResult? _end;
        private bool _playersRead;
        private bool _disposed;

        /// <param name="parts">The parts of online play, whose session runs now.</param>
        /// <param name="settings">The local player's settings: the power-up frequency of the matches,
        /// and the look of the ship, which each choice of the lobby goes back into.</param>
        /// <exception cref="InvalidOperationException">No session of Host Match or Join Match runs.</exception>
        public OnlinePlaySession(OnlinePlayParts parts, PlayerSettings settings)
        {
            _parts = parts ?? throw new ArgumentNullException(nameof(parts));
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _flows = parts.Flows;
            _network = _flows.Network
                ?? throw new InvalidOperationException("Host Match or Join Match has no session to play.");
            _isHost = _flows.Kind == OpeningKind.Host;
            Chat = new SessionChat(parts.Chat, _flows);
            Profiles = new SessionProfiles(_flows, parts.Names, parts.ProfileCards, parts.Reports);
            _flows.MatchCommitted += OnMatchCommitted;
            _flows.SessionEnded += OnSessionEnded;
            _flows.Changed += OnFlowsChanged;
            _network.RosterChanged += OnRosterChanged;
            _parts.Names.NamesChanged += OnNamesChanged;
            _parts.Chat.Changed += OnChatChanged;
        }

        /// <inheritdoc />
        public event Action? Changed;

        /// <summary>True on the host of the match.</summary>
        public bool IsHost => _isHost;

        /// <summary>
        /// The chat of the session: the microphone marks, the voice key, the mutes, the chat log and typed text.
        /// </summary>
        public SessionChat Chat { get; }

        /// <inheritdoc />
        public SessionProfiles Profiles { get; }

        /// <inheritdoc />
        public ISessionInvitations Invitations => _parts.Invitations;

        /// <inheritdoc />
        public SystemKeyboard Keyboard => _parts.Keyboard;

        /// <inheritdoc />
        public GameModeConfig Rules => _flows.Rules;

        /// <summary>
        /// The local player's power-up frequency, as each device of
        /// Godot reads its own: only the host's match drops pickups.
        /// </summary>
        public float PowerUpFrequency => _settings.PowerUpFrequency;

        /// <inheritdoc />
        public IReadOnlyList<PlayerState> Players
        {
            get
            {
                // The roster changes only with a player or a choice, so the lobby's order is made again only then.
                if (!_playersRead)
                {
                    _players.Clear();
                    _players.AddRange(_network.SortedPlayers());
                    _playersRead = true;
                }

                return _players;
            }
        }

        /// <inheritdoc />
        public int Capacity => _flows.Capacity;

        /// <inheritdoc />
        public LobbyStatus Status
        {
            get
            {
                switch (_flows.SessionStep)
                {
                    case HostedSessionStep.Locking:
                        return LobbyStatus.Closing;
                    case HostedSessionStep.AwaitingRequestsSettled:
                    case HostedSessionStep.Unlocking:
                        return LobbyStatus.Reopening;
                    case HostedSessionStep.LockFailed:
                        return LobbyStatus.StartFailed;
                }

                if (_flows.IsStartBlocked)
                {
                    return LobbyStatus.StartFailed;
                }

                if (!Local.IsReady)
                {
                    return LobbyStatus.PressReady;
                }

                // The host takes new players only in its lobby, after a confirmed unlock.
                if (_isHost && _flows.SessionStep != HostedSessionStep.Lobby)
                {
                    return LobbyStatus.Closed;
                }

                var players = _network.Players;

                if (players.Count < StartRule.HostMatchMinimum)
                {
                    return LobbyStatus.WaitingForPlayers;
                }

                foreach (var player in players)
                {
                    if (!player.IsReady)
                    {
                        return LobbyStatus.WaitingForReady;
                    }
                }

                return LobbyStatus.StartingMatch;
            }
        }

        /// <inheritdoc />
        public string JoinCode => _flows.Code is { IsEmpty: false } code ? code.Text : string.Empty;

        /// <inheritdoc />
        public PlayerState Local => _network.LocalPlayer ?? NoLocalRow;

        /// <summary>An online session has no bots.</summary>
        public IPlayBots? Bots => null;

        /// <summary>An online match goes on for every player, so it never freezes.</summary>
        public bool PausesWhenConstrained => false;

        /// <inheritdoc />
        public bool HasEnded => _end.HasValue;

        /// <summary>
        /// The host's failure dialog that the lobby shows now: the step <see cref="HostedSessionStep.LockFailed"/> or
        /// <see cref="HostedSessionStep.UnlockFailed"/>, or null when no dialog waits.
        /// </summary>
        public HostedSessionStep? FailureDialog
            => _flows.SessionStep is HostedSessionStep.LockFailed or HostedSessionStep.UnlockFailed
                ? _flows.SessionStep
                : null;

        /// <summary>For a failure dialog: the status of the lock or the unlock that failed.</summary>
        public PlatformStatus Failure => _flows.SessionFailure;

        // A request reaches the flows only while this session runs,
        // so it never reaches a newer session of the same flows.
        private bool Runs => !_disposed && _end is null;

        /// <inheritdoc />
        public bool IsColourTakenByOther(int colour)
        {
            foreach (var player in _network.Players)
            {
                if (!player.IsLocalPlayer && player.ShipColorId == colour)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Gives the local player a ship colour and a style, and keeps them in the player's settings,
        /// which the play flow's runner saves, as Godot's <c>set_local_appearance</c> keeps the look in the profile.
        /// </summary>
        public void ChooseLook(int colour, int style)
        {
            if (Runs)
            {
                _flows.SetAppearance(colour, style);
                _settings.SetShipColour(colour);
                _settings.SetShipStyle(style);
            }
        }

        /// <inheritdoc />
        public void ToggleReady()
        {
            // The host's Ready holds while it closes or reopens its admission,
            // as in Godot: the lock reads the rule again.
            if (!Runs
                || (_isHost
                    && _flows.SessionStep is HostedSessionStep.Locking
                        or HostedSessionStep.AwaitingRequestsSettled
                        or HostedSessionStep.Unlocking))
            {
                return;
            }

            _flows.SetReady(!Local.IsReady);
        }

        /// <summary>
        /// Takes the start that the session committed to, once, with the network that it names.
        /// A match of Host Match or Join Match has no gate of chosen players.
        /// </summary>
        public bool TryTakeMatchStart(out IMatchNetwork network, out IFirstMatchCohort? firstMatchCohort)
        {
            network = _network;
            firstMatchCohort = null;

            if (_start is null)
            {
                return false;
            }

            network = _start;
            _start = null;
            return true;
        }

        /// <summary>
        /// The match could not be made on this device, so the player cannot play it: the player leaves the session.
        /// </summary>
        public void MatchDidNotBegin() => Leave();

        /// <inheritdoc />
        public void ReturnToLobby()
        {
            if (Runs)
            {
                _flows.ReturnToLobby();
            }
        }

        /// <inheritdoc />
        public void Leave()
        {
            if (Runs)
            {
                _flows.Leave();
            }
        }

        /// <inheritdoc />
        public bool TryGetEndWords(out FailureMessage words)
        {
            if (_end is { } result)
            {
                return FailureMessages.TryFor(result, out words);
            }

            words = default;
            return false;
        }

        /// <summary>The host's Try Again in a failure dialog.</summary>
        public void TryAgain()
        {
            if (Runs)
            {
                _flows.TryAgain();
            }
        }

        /// <summary>The host's Stay In Lobby after a lock that failed.</summary>
        public void StayInLobby()
        {
            if (Runs)
            {
                _flows.StayInLobby();
            }
        }

        /// <summary>Stops following the session. The flow's runner calls it when the flow ends.</summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _flows.MatchCommitted -= OnMatchCommitted;
            _flows.SessionEnded -= OnSessionEnded;
            _flows.Changed -= OnFlowsChanged;
            _network.RosterChanged -= OnRosterChanged;
            _parts.Names.NamesChanged -= OnNamesChanged;
            _parts.Chat.Changed -= OnChatChanged;
        }

        // The session's one start event: the flow starts the match
        // on the network that the start names, in its next update.
        private void OnMatchCommitted(MatchStart start)
        {
            _start = start.Network;
            Changed?.Invoke();
        }

        private void OnSessionEnded(HostedSessionResult result)
        {
            _end = result;
            _start = null;
            Changed?.Invoke();
        }

        private void OnFlowsChanged() => Changed?.Invoke();

        private void OnRosterChanged()
        {
            _playersRead = false;
            Changed?.Invoke();
        }

        private void OnNamesChanged() => Changed?.Invoke();

        // The chat's log, its microphone and its players show in the lobby and the match.
        private void OnChatChanged() => Changed?.Invoke();
    }
}
