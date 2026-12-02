// The Quick Match of the signed-in player as the play flow sees it: the group's lobby, requests, matches and the end.
// Ported from Godot NetRumble lobby_screen.gd and net_manager.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using NetRumble.Core;
using NetRumble.Core.Matchmaking;
using NetRumble.Core.Net;
using NetRumble.Core.Tuning;
using NetRumble.Game.Profile;
using NetRumble.Screens.Flow;
using NetRumble.Text;

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// The Quick Match of the signed-in player as the play flow sees it, from the group's lobby to the end of the Quick
    /// Match: the lobby's facts and its status line, the player's requests, the start of each match, and the end.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="QuickMatch"/> runs the group and its play session,
    /// and this class only reads its view and its network and passes the player's requests on.
    /// The lobby shows the network that the group reads now: the group's while it gathers and searches,
    /// then the play session's. Quick Match commits to each match once, and this class keeps the start,
    /// with the gate of the chosen players for the host of the first match, until the flow takes it in its next update.
    /// When the Quick Match ends by itself, the flow ends, and the main menu says why (<see cref="TryGetEndWords"/>).
    /// </para>
    /// <para>
    /// The status line follows Godot's lobby: one line for each step of the group, and in a later
    /// round the lines of a hosted match, with the host's line of a round that takes no new players.
    /// The players line of the rules follows Godot's too (<see cref="PlayersLine"/>).
    /// Ready tries the group's restore again after it failed, as in Godot. A stop's reason shows once for each attempt
    /// (<see cref="TryTakeReasonToShow"/>). The player's own match freezes for nobody: the other players play on.
    /// </para>
    /// <para>
    /// The local player's row starts with the look of the player's settings,
    /// which the start-up gives each new match network, and each choice of the look
    /// that Quick Match takes goes back into the settings, as in Practice and in Godot.
    /// </para>
    /// <para>
    /// Call every member on the game's main thread.
    /// </para>
    /// </remarks>
    internal sealed class QuickMatchSession : IOnlinePlaySession
    {
        // The row of the look while the group's network has no local row yet.
        private static readonly PlayerState NoLocalRow = new PlayerState();

        private readonly QuickMatch _quickMatch;
        private readonly OnlinePlayParts _parts;
        private readonly PlayerSettings _settings;
        private readonly StartRule _roundRule;
        private readonly List<PlayerState> _players = new List<PlayerState>();
        private MatchStart? _start;
        private QuickMatchEndRecord? _end;
        private bool _playersRead;
        private bool _disposed;

        /// <param name="parts">The parts of online play, whose Quick Match runs a group now.</param>
        /// <param name="settings">The local player's settings: the power-up frequency of the matches,
        /// and the look of the ship, which each choice of the lobby goes back into.</param>
        /// <exception cref="InvalidOperationException">No Quick Match runs.</exception>
        public QuickMatchSession(OnlinePlayParts parts, PlayerSettings settings)
        {
            _parts = parts ?? throw new ArgumentNullException(nameof(parts));
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _quickMatch = parts.QuickMatch;

            if (_quickMatch.View is null)
            {
                throw new InvalidOperationException("Quick Match has no group to play.");
            }

            _roundRule = StartRule.ForQuickMatch(_quickMatch.Tuning);
            Chat = new SessionChat(parts.Chat, _quickMatch);
            Profiles = new SessionProfiles(_quickMatch, parts.Names, parts.ProfileCards, parts.Reports);
            _quickMatch.Changed += OnQuickMatchChanged;
            _quickMatch.RosterChanged += OnRosterChanged;
            _quickMatch.MatchCommitted += OnMatchCommitted;
            _quickMatch.Ended += OnEnded;
            _parts.Names.NamesChanged += OnNamesChanged;
            _parts.Chat.Changed += OnChatChanged;
        }

        /// <inheritdoc />
        public event Action? Changed;

        /// <summary>
        /// The chat of the group and of its matches: the microphone marks,
        /// the voice key, the mutes, the chat log and typed text.
        /// </summary>
        public SessionChat Chat { get; }

        /// <inheritdoc />
        public SessionProfiles Profiles { get; }

        /// <inheritdoc />
        public ISessionInvitations Invitations => _parts.Invitations;

        /// <inheritdoc />
        public SystemKeyboard Keyboard => _parts.Keyboard;

        /// <inheritdoc />
        public GameModeConfig Rules => _quickMatch.Rules;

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
                // The roster changes only with a player, a choice or a move
                // into another network, so the order is made again only then.
                if (!_playersRead)
                {
                    _players.Clear();

                    if (_quickMatch.Network is { } network)
                    {
                        _players.AddRange(network.SortedPlayers());
                    }

                    _playersRead = true;
                }

                return _players;
            }
        }

        /// <inheritdoc />
        public int Capacity => _quickMatch.View?.Capacity ?? _quickMatch.Tuning.Capacity;

        /// <inheritdoc />
        public LobbyStatus Status
        {
            get
            {
                if (_quickMatch.View is not { } view)
                {
                    return LobbyStatus.LeavingGroup;
                }

                if (view.RestoreFailed)
                {
                    return LobbyStatus.GroupNotReopened;
                }

                switch (view.Phase)
                {
                    case GroupFlowPhase.Idle:
                    case GroupFlowPhase.CreatingStaging:
                        return LobbyStatus.GroupOpening;
                    case GroupFlowPhase.Gathering:
                        return GatheringStatus(view);
                    case GroupFlowPhase.Freezing:
                        return LobbyStatus.Freezing;
                    case GroupFlowPhase.CreatingTicket:
                    case GroupFlowPhase.JoiningTicket:
                        return LobbyStatus.StartingSearch;
                    case GroupFlowPhase.Searching:
                        return LobbyStatus.Searching;
                    case GroupFlowPhase.Cancelling:
                        return view.CancelUnanswered ? LobbyStatus.StillCancellingSearch : LobbyStatus.CancellingSearch;
                    case GroupFlowPhase.RestoringStaging:
                        return LobbyStatus.ReturningToGroup;
                    case GroupFlowPhase.PrivatePreparing:
                        return LobbyStatus.StartingPrivateMatch;
                    case GroupFlowPhase.CommittingStart when view.IsPrivateRoute:
                        return LobbyStatus.StartingPrivateMatch;
                    case GroupFlowPhase.Matched:
                    case GroupFlowPhase.JoiningArranged:
                    case GroupFlowPhase.ArmingHandoff:
                    case GroupFlowPhase.SwitchingTransport:
                    case GroupFlowPhase.AdmittingCohort:
                    case GroupFlowPhase.CommittingStart:
                        return LobbyStatus.MatchFound;
                    case GroupFlowPhase.Gameplay:
                    case GroupFlowPhase.RematchGathering:
                        return view.HostReturned ? RoundStatus(view) : LobbyStatus.WaitingForHost;
                    default:
                        // The group leaves, or it waits in quarantine for the shared cleanup.
                        return view.RestartRequired ? LobbyStatus.CleanupFailed : LobbyStatus.LeavingGroup;
                }
            }
        }

        /// <summary>Quick Match shows no join code: friends come in by an invitation.</summary>
        public string JoinCode => string.Empty;

        /// <inheritdoc />
        public PlayerState Local => _quickMatch.Network?.LocalPlayer ?? NoLocalRow;

        /// <summary>An online session has no bots.</summary>
        public IPlayBots? Bots => null;

        /// <summary>An online match goes on for every player, so it never freezes.</summary>
        public bool PausesWhenConstrained => false;

        /// <inheritdoc />
        public bool HasEnded => _end.HasValue;

        /// <summary>
        /// The fewest players of a match that the group searches for, for the status line of the search.
        /// </summary>
        public int FewestPlayers => _quickMatch.Tuning.MinMatchSize;

        /// <summary>
        /// The most players of a match that the group searches for, for the status line of the search.
        /// </summary>
        public int MostPlayers => _quickMatch.Tuning.Capacity;

        /// <summary>
        /// True when the player can cancel now: the owner's search, or the start of the full group's private match.
        /// </summary>
        public bool IsCancellable => Runs && _quickMatch.View is { IsCancellable: true };

        /// <summary>True while the full group starts its private match, so a cancel stops that start.</summary>
        public bool IsStartingPrivateMatch => _quickMatch.View is { Phase: GroupFlowPhase.PrivatePreparing };

        /// <summary>
        /// The players line of the lobby's rules, as Godot's lobby gives it: the group and the match that
        /// it searches for, or its private match, while the group gathers; the players that the first
        /// match starts with, once its host chose them; and the players of the play session after that.
        /// </summary>
        public QuickMatchPlayersLine PlayersLine
        {
            get
            {
                if (_quickMatch.View is not { } view)
                {
                    return Line(TextId.LobbyPlayerCount, Capacity);
                }

                var count = Players.Count;

                switch (view.Phase)
                {
                    case GroupFlowPhase.AdmittingCohort:
                    case GroupFlowPhase.CommittingStart:
                        return view.SelectedCount > 0
                            ? Line(TextId.LobbyPlayersStartingWith, view.SelectedCount)
                            : Line(TextId.LobbyPlayersOf, count);
                    case GroupFlowPhase.Gameplay:
                    case GroupFlowPhase.RematchGathering:
                        return Line(TextId.LobbyPlayersOf, count);
                    default:
                        // A full group plays a private match of its own, and a smaller one searches for a match.
                        return view.Phase == GroupFlowPhase.PrivatePreparing || count >= view.Capacity
                            ? Line(TextId.LobbyPlayersGroupPrivate, count)
                            : Line(TextId.LobbyPlayersGroupSearch, count);
                }
            }
        }

        // A request reaches Quick Match only while this session runs, so it never reaches a newer group.
        private bool Runs => !_disposed && _end is null;

        /// <inheritdoc />
        public bool IsColourTakenByOther(int colour)
        {
            if (_quickMatch.Network is not { } network)
            {
                return false;
            }

            foreach (var player in network.Players)
            {
                if (!player.IsLocalPlayer && player.ShipColorId == colour)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Gives the local player a ship colour and a style while the player may change the look,
        /// and keeps them in the player's settings, which the play flow's runner saves,
        /// as Godot's <c>set_local_appearance</c> keeps a look that it takes in the profile.
        /// </summary>
        public void ChooseLook(int colour, int style)
        {
            if (Runs && _quickMatch.View is { AllowsCustomization: true })
            {
                _quickMatch.SetAppearance(colour, style);
                _settings.SetShipColour(colour);
                _settings.SetShipStyle(style);
            }
        }

        /// <summary>
        /// Ready: after the restore of the group failed, it tries the restore again, as in Godot;
        /// else it makes the local player ready or not ready, while the player may change it.
        /// A frozen group keeps its Ready until its search stopped.
        /// </summary>
        public void ToggleReady()
        {
            if (!Runs || _quickMatch.View is not { } view)
            {
                return;
            }

            if (view.RestoreFailed)
            {
                _quickMatch.RetryRestore();
                return;
            }

            if (view.AllowsCustomization)
            {
                _quickMatch.SetReady(!Local.IsReady);
            }
        }

        /// <summary>
        /// Takes the start that Quick Match committed to, once: the network that it names and, for the host
        /// of the first match only, the gate of its chosen players, so that match starts with exactly them.
        /// </summary>
        public bool TryTakeMatchStart(
            [MaybeNullWhen(false)] out IMatchNetwork network,
            out IFirstMatchCohort? firstMatchCohort)
        {
            if (_start is not { } start)
            {
                network = null;
                firstMatchCohort = null;
                return false;
            }

            _start = null;
            network = start.Network;
            firstMatchCohort = start.FirstMatchCohort;
            return true;
        }

        /// <summary>
        /// The match could not be made on this device, so the player cannot play it: the player leaves the group.
        /// </summary>
        public void MatchDidNotBegin() => Leave();

        /// <summary>
        /// The player is back in the lobby after a match:
        /// the host opens the next round, and another player waits for it.
        /// </summary>
        public void ReturnToLobby()
        {
            if (Runs)
            {
                _quickMatch.ReturnToLobby();
            }
        }

        /// <inheritdoc />
        public void Leave()
        {
            if (Runs)
            {
                _quickMatch.Leave();
            }
        }

        /// <summary>
        /// The owner's cancel of the search, or of the start of the private match.
        /// The group gathers again once the service answers.
        /// </summary>
        public void Cancel()
        {
            if (Runs)
            {
                _quickMatch.Cancel();
            }
        }

        /// <summary>
        /// Takes the reason of the last stop of the group's search or private start, once for each attempt,
        /// while the group gathers again, as Godot shows it: the words of the reason and the title of the notice.
        /// Quick Match then knows that a screen showed it, so no screen shows it again.
        /// </summary>
        public bool TryTakeReasonToShow(out TextId title, out TextId words)
        {
            title = default;
            words = default;

            if (!Runs || _quickMatch.View is not { Phase: GroupFlowPhase.Gathering, HasReasonToShow: true } view
                || !QuickMatchTexts.TryForStop(view.Reason, out words))
            {
                return false;
            }

            title = view.IsPrivateOutcome ? TextId.PrivateMatchNotStarted : TextId.SearchEnded;
            _quickMatch.MarkReasonPresented(view.ReasonAttempt);
            return true;
        }

        /// <inheritdoc />
        public bool TryGetEndWords(out FailureMessage words)
        {
            if (_end is { } record)
            {
                return FailureMessages.TryFor(record.Result, out words);
            }

            words = default;
            return false;
        }

        /// <summary>Stops following Quick Match. The flow's runner calls it when the flow ends.</summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _quickMatch.Changed -= OnQuickMatchChanged;
            _quickMatch.RosterChanged -= OnRosterChanged;
            _quickMatch.MatchCommitted -= OnMatchCommitted;
            _quickMatch.Ended -= OnEnded;
            _parts.Names.NamesChanged -= OnNamesChanged;
            _parts.Chat.Changed -= OnChatChanged;
        }

        // While the group gathers: a player who joined and does not know the owner's state yet,
        // the local player's Ready, a full group, and the end of the last attempt.
        private LobbyStatus GatheringStatus(QuickMatchView view)
        {
            if (!view.IsSynced)
            {
                return LobbyStatus.GroupJoining;
            }

            if (Local.IsReady)
            {
                return LobbyStatus.WaitingForGroup;
            }

            if (Players.Count >= view.Capacity)
            {
                return LobbyStatus.GroupFull;
            }

            if (view.Reason == GroupFlowReason.None)
            {
                return LobbyStatus.PressReadyToSearch;
            }

            return view.IsPrivateOutcome ? LobbyStatus.PrivateNotStarted : LobbyStatus.SearchEnded;
        }

        // A later round, once the host is back in the lobby: the lines of a hosted match,
        // with the start rule of a round. The host's round takes no new players while it opens or closes.
        private LobbyStatus RoundStatus(QuickMatchView view)
        {
            if (!Local.IsReady)
            {
                return LobbyStatus.PressReady;
            }

            if (view.IsClosedToNewPlayers)
            {
                return LobbyStatus.Closed;
            }

            if (_quickMatch.Network is not { } network || network.Players.Count < _roundRule.Minimum)
            {
                return LobbyStatus.WaitingForPlayers;
            }

            foreach (var player in network.Players)
            {
                if (!player.IsReady)
                {
                    return LobbyStatus.WaitingForReady;
                }
            }

            return LobbyStatus.StartingMatch;
        }

        private QuickMatchPlayersLine Line(TextId text, int count)
            => new QuickMatchPlayersLine(text, count, _quickMatch.Tuning);

        // Quick Match's one start event: the flow starts the match
        // on the network that the start names, in its next update.
        private void OnMatchCommitted(MatchStart start)
        {
            _start = start;
            Changed?.Invoke();
        }

        private void OnEnded(QuickMatchEndRecord record)
        {
            _end = record;
            _start = null;
            Changed?.Invoke();
        }

        // A change of the view can also move the lobby into another network, so the roster is read again.
        private void OnQuickMatchChanged()
        {
            _playersRead = false;
            Changed?.Invoke();
        }

        private void OnRosterChanged()
        {
            _playersRead = false;
            Changed?.Invoke();
        }

        private void OnNamesChanged() => Changed?.Invoke();

        // The chat's microphone and its players show in the lobby and the match.
        private void OnChatChanged() => Changed?.Invoke();
    }

    /// <summary>
    /// The players line of a Quick Match's lobby: its text, the players that it counts,
    /// and the sizes of Quick Match: the places of the group and of its matches,
    /// and the fewest and the most players of a match that the group searches for.
    /// </summary>
    internal sealed class QuickMatchPlayersLine
    {
        private readonly TextId _text;
        private readonly int _count;
        private readonly MatchmakingTuning _sizes;

        /// <param name="text">The text of the line.</param>
        /// <param name="count">The players that the line counts.</param>
        /// <param name="sizes">The sizes of Quick Match.</param>
        public QuickMatchPlayersLine(TextId text, int count, MatchmakingTuning sizes)
        {
            _text = text;
            _count = count;
            _sizes = sizes ?? throw new ArgumentNullException(nameof(sizes));
        }

        /// <summary>The line in words. Each text names only some of the numbers.</summary>
        public string Words(ScreenText text)
            => (text ?? throw new ArgumentNullException(nameof(text))).Words(
                _text,
                TextArgument.Number("count", _count),
                TextArgument.Number("capacity", _sizes.Capacity),
                TextArgument.Number("fewest", _sizes.MinMatchSize),
                TextArgument.Number("most", _sizes.Capacity));
    }
}
