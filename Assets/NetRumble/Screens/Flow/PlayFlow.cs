// The play flow: the lobby, a match, its results, and the lobby again, until the player leaves for the main menu.
// Ported from Godot NetRumble lobby_screen.gd and gameplay_screen.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Core;
using NetRumble.Core.Net;
using NetRumble.Core.Tuning;
using NetRumble.Game.Content;
using NetRumble.Game.Gameplay;
using NetRumble.Game.Input;
using NetRumble.Screens.Online;
using NetRumble.Text;

namespace NetRumble.Screens.Flow
{
    /// <summary>
    /// The play flow of one session: the lobby, a match, its results, and the lobby again, until the
    /// player leaves. The screens show its state and send it the player's requests.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The flow runs apart from the screens. A screen reads the flow's state, its lobby and its
    /// match, and asks the flow for a change: a ship, a colour, the number of bots, ready, back to
    /// the lobby, or leave. The flow decides. When its session starts a match, the flow starts the
    /// match itself.
    /// </para>
    /// <para>
    /// The flow changes its state only in <see cref="Update"/>, once a frame, before the screens
    /// read input. The requests of the screens, the end of a match, which the director reports
    /// during a simulation step, and the changes of an online session take effect there. Then the
    /// flow raises <see cref="Changed"/> once. So no screen changes during the command of another
    /// screen, and no match ends during its own step.
    /// </para>
    /// <para>
    /// The flow runs one session (<see cref="IPlaySession"/>): Practice, the local player against
    /// bots, the online session of Host Match or Join Match, or a Quick Match. Each one drives the
    /// same states, the same lobby facts and the same requests. An online session can also end by
    /// itself, for example when the host leaves; then the flow ends, and the main menu shows again.
    /// </para>
    /// <para>
    /// The flow turns the Match actions on while a match runs, and off again in the lobby. After the
    /// results, the scores clear and each player is not ready again, so the next match starts only
    /// when its players are ready.
    /// </para>
    /// <para>
    /// Each match starts with the player's power-up frequency, and the flow gives the match each change of it, from the
    /// options of the game menu, in its next update. The match reads it at each new wait for a pickup, as Godot does.
    /// Online, only the host's match drops pickups, so the host's setting rules there.
    /// </para>
    /// </remarks>
    public sealed class PlayFlow : IDisposable
    {
        private readonly IPlaySession _session;
        private readonly IOnlinePlaySession? _online;
        private readonly MatchStage _stage;
        private readonly MatchHost _host;
        private readonly GameInputActions.MatchActions _controls;
        private readonly MatchOutputs _outputs;
        private readonly Func<int> _seeds;
        private MatchRun? _match;
        private bool _externallyPaused;
        private bool _returnAsked;
        private bool _leaveAsked;
        private bool _changed;
        private bool _disposed;

        /// <param name="practice">The Practice session: the local player, the bots and the start rule.</param>
        /// <param name="stage">What outlives a match: the content, the sounds and the parent object.</param>
        /// <param name="host">The match host that drives each match.</param>
        /// <param name="controls">The local player's Match actions. The flow turns them on for a match.</param>
        /// <param name="outputs">Where each match leaves its breadcrumbs and
        /// reports its passing lights. The sound goes through the stage.</param>
        /// <param name="seeds">Gives the random seed of each match, so the flow reads no clock.</param>
        internal PlayFlow(
            PracticeSession practice,
            MatchStage stage,
            MatchHost host,
            GameInputActions.MatchActions controls,
            MatchOutputs outputs,
            Func<int> seeds)
            : this(practice, null, stage, host, controls, outputs, seeds)
        {
        }

        /// <param name="online">The online session of Host Match or Join Match
        /// after its opening, or the Quick Match after its group opened.</param>
        /// <param name="stage">What outlives a match: the content, the sounds and the parent object.</param>
        /// <param name="host">The match host that drives each match.</param>
        /// <param name="controls">The local player's Match actions. The flow turns them on for a match.</param>
        /// <param name="outputs">Where each match leaves its breadcrumbs and
        /// reports its passing lights. The sound goes through the stage.</param>
        /// <param name="seeds">Gives the random seed of each match, so the flow reads no clock.</param>
        internal PlayFlow(
            IOnlinePlaySession online,
            MatchStage stage,
            MatchHost host,
            GameInputActions.MatchActions controls,
            MatchOutputs outputs,
            Func<int> seeds)
            : this(online, online, stage, host, controls, outputs, seeds)
        {
        }

        private PlayFlow(
            IPlaySession session,
            IOnlinePlaySession? online,
            MatchStage stage,
            MatchHost host,
            GameInputActions.MatchActions controls,
            MatchOutputs outputs,
            Func<int> seeds)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _online = online;
            _stage = stage ?? throw new ArgumentNullException(nameof(stage));
            _host = host != null ? host : throw new ArgumentNullException(nameof(host));
            _controls = controls ?? throw new ArgumentNullException(nameof(controls));
            _outputs = outputs ?? throw new ArgumentNullException(nameof(outputs));
            _seeds = seeds ?? throw new ArgumentNullException(nameof(seeds));
            _session.Changed += OnSessionChanged;
        }

        /// <summary>The flow changed: its state, its lobby or its match. Read it again.</summary>
        /// <remarks>The flow raises it only from <see cref="Update"/>, and at most once a frame.</remarks>
        public event Action? Changed;

        /// <summary>Where the flow is.</summary>
        public PlayFlowState State { get; private set; } = PlayFlowState.Lobby;

        /// <summary>
        /// The rules of the matches, which the session gives: Deathmatch,
        /// in Practice with a shorter time limit when a development run asks for one.
        /// </summary>
        public GameModeConfig Rules => _session.Rules;

        /// <summary>
        /// The players in the order of the roster. In Practice, the local player comes first, then the bots.
        /// </summary>
        public IReadOnlyList<PlayerState> Players => _session.Players;

        /// <summary>
        /// The peer ID of the local player in the roster, or null when the roster has no local player.
        /// </summary>
        public int? LocalPeerId
        {
            get
            {
                foreach (var player in Players)
                {
                    if (player.IsLocalPlayer)
                    {
                        return player.PeerId;
                    }
                }

                return null;
            }
        }

        /// <summary>
        /// The number of roster slots that the lobby shows:
        /// in Practice, one for each player; online, the size of the lobby.
        /// </summary>
        public int Capacity => _session.Capacity;

        /// <summary>What the status line of the lobby says.</summary>
        public LobbyStatus Status => _session.Status;

        /// <summary>The whole seconds of the countdown, for <see cref="LobbyStatus.CountingDown"/>.</summary>
        public int CountdownSeconds => 0;

        /// <summary>
        /// The join code of a hosted match, or empty when the match takes no player by a code. Practice has none.
        /// </summary>
        public string JoinCode => _session.JoinCode;

        /// <summary>True when the player picks the number of bots: only Practice has bots.</summary>
        public bool PicksOpponents => _session.Bots is not null;

        /// <summary>The number of bots.</summary>
        public int Opponents => _session.Bots?.Count ?? 0;

        /// <summary>True when the player can add a bot.</summary>
        public bool CanAddOpponent => PicksOpponents && Opponents < MatchPeers.MaxPracticeBots;

        /// <summary>True when the player can take a bot away.</summary>
        public bool CanRemoveOpponent => PicksOpponents && Opponents > 0;

        /// <summary>The local player's ship style.</summary>
        public int ShipStyle => _session.Local.ShipStyleId;

        /// <summary>The local player's ship colour.</summary>
        public int ShipColour => _session.Local.ShipColorId;

        /// <summary>The running match, or null in the lobby.</summary>
        public MatchSession? Match => _match?.Session;

        /// <summary>How the last match ended, while the flow shows its results; otherwise null.</summary>
        public MatchOutcome? Outcome { get; private set; }

        /// <summary>The online session of Host Match or Join Match that the flow runs, or null.</summary>
        internal OnlinePlaySession? Online => _online as OnlinePlaySession;

        /// <summary>The Quick Match that the flow runs, or null.</summary>
        internal QuickMatchSession? QuickMatch => _online as QuickMatchSession;

        /// <summary>
        /// The chat of the online session: voice in the lobby, and typed text in a match. Practice has none.
        /// </summary>
        internal SessionChat? Chat => _online?.Chat;

        /// <summary>
        /// The profile cards and the reports of the other players of the online session.
        /// Practice has none: its other players are bots.
        /// </summary>
        internal SessionProfiles? Profiles => _online?.Profiles;

        /// <summary>
        /// The invitations to the online session, for the empty slots of the lobby.
        /// Practice has none: nobody can join it.
        /// </summary>
        internal ISessionInvitations? Invitations => _online?.Invitations;

        /// <summary>
        /// The system keyboard of the online session, for the chat entry
        /// of a player of a gamepad. Practice has none: it has no chat.
        /// </summary>
        internal SystemKeyboard? Keyboard => _online?.Keyboard;

        /// <summary>
        /// Gets the words that the main menu shows after the online session ended by itself, such as the host's leave.
        /// False in Practice, while the session runs, and for an end that shows no words.
        /// </summary>
        internal bool TryGetEndWords(out FailureMessage words)
        {
            if (_online is { } online)
            {
                return online.TryGetEndWords(out words);
            }

            words = default;
            return false;
        }

        /// <summary>True when another player has the colour, so the local player cannot take it.</summary>
        public bool IsColourTaken(int colour) => _session.IsColourTakenByOther(colour);

        /// <summary>Asks for another ship style. Only the lobby takes it.</summary>
        public void ChooseShip(int style)
        {
            if (State != PlayFlowState.Lobby || style < 0 || style >= GameContent.ShipStyleCount || style == ShipStyle)
            {
                return;
            }

            _session.ChooseLook(ShipColour, style);
            _changed = true;
        }

        /// <summary>
        /// Asks for another ship colour. Only the lobby takes it, and only a colour that nobody else has.
        /// </summary>
        public void ChooseColour(int colour)
        {
            if (State != PlayFlowState.Lobby
                || colour < 0
                || colour >= TuningLibrary.Palette.Size
                || colour == ShipColour
                || IsColourTaken(colour))
            {
                return;
            }

            _session.ChooseLook(colour, ShipStyle);
            _changed = true;
        }

        /// <summary>Asks for one more bot.</summary>
        public void AddOpponent()
        {
            if (State == PlayFlowState.Lobby && CanAddOpponent)
            {
                _session.Bots!.SetCount(Opponents + 1);
                _changed = true;
            }
        }

        /// <summary>Asks for one bot less.</summary>
        public void RemoveOpponent()
        {
            if (State == PlayFlowState.Lobby && CanRemoveOpponent)
            {
                _session.Bots!.SetCount(Opponents - 1);
                _changed = true;
            }
        }

        /// <summary>
        /// Makes the local player ready, or not ready. When the session then starts a match, the match starts.
        /// </summary>
        public void ToggleReady()
        {
            if (State == PlayFlowState.Lobby)
            {
                _session.ToggleReady();
                _changed = true;
            }
        }

        /// <summary>Asks to go back to the lobby after the results. The flow goes in its next update.</summary>
        public void ReturnToLobby()
        {
            if (State == PlayFlowState.Results)
            {
                _returnAsked = true;
            }
        }

        /// <summary>Asks to leave for the main menu. The flow ends in its next update.</summary>
        public void Leave()
        {
            if (State != PlayFlowState.Left)
            {
                _leaveAsked = true;
            }
        }

        /// <summary>
        /// Freezes the match from outside the flow, or thaws it: while the game is constrained,
        /// a Practice match freezes, because Practice is offline. An online match goes on for every player,
        /// so it never freezes. A match that starts while the freeze holds starts frozen.
        /// </summary>
        public void SetExternallyPaused(bool paused)
        {
            _externallyPaused = paused && _session.PausesWhenConstrained;
            _match?.SetExternallyPaused(_externallyPaused);
        }

        /// <summary>
        /// Ends the match, if one runs. The objects of the session belong to the code that made the flow.
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _session.Changed -= OnSessionChanged;
            EndMatch();
        }

        /// <summary>
        /// Takes the requests of the screens, the end of a match and the changes of the session,
        /// starts a match when the session starts one, and raises <see cref="Changed"/>
        /// once when anything changed. Call it once a frame, before the screens read input.
        /// </summary>
        internal void Update()
        {
            if (_disposed || State == PlayFlowState.Left)
            {
                return;
            }

            // A change in the options of the game menu reaches the running match.
            _match?.SetPowerUpFrequency(_session.PowerUpFrequency);

            if (_leaveAsked)
            {
                EndMatch();
                _session.Leave();
                State = PlayFlowState.Left;
                _changed = true;
            }
            else if (_session.HasEnded)
            {
                // The session ended by itself, for example because the host left: there is nothing left to play.
                EndMatch();
                State = PlayFlowState.Left;
                _changed = true;
            }
            else if (_returnAsked)
            {
                _returnAsked = false;
                EndMatch();
                Outcome = null;
                _session.ReturnToLobby();
                State = PlayFlowState.Lobby;
                _changed = true;
            }
            else
            {
                Advance();
            }

            if (!_changed)
            {
                return;
            }

            _changed = false;

            // Last, because a handler can end the flow.
            Changed?.Invoke();
        }

        /// <summary>
        /// Follows the start of a match from the session, and the states and the end of the running match.
        /// </summary>
        private void Advance()
        {
            if (State == PlayFlowState.Lobby)
            {
                if (_session.TryTakeMatchStart(out var network, out var firstMatchCohort))
                {
                    StartMatch(network, firstMatchCohort);
                    State = PlayFlowState.Loading;
                    _changed = true;
                }

                return;
            }

            if (_match is null || State == PlayFlowState.Results)
            {
                return;
            }

            if (_match.Outcome is { } outcome)
            {
                Outcome = outcome;
                State = PlayFlowState.Results;
                _changed = true;
            }
            else if (State == PlayFlowState.Loading && _match.HasLoaded)
            {
                State = PlayFlowState.Playing;
                _changed = true;
            }
        }

        // The gate of the chosen players goes only to the host of a Quick
        // Match's first match, so that match starts with exactly them.
        private void StartMatch(IMatchNetwork network, IFirstMatchCohort? firstMatchCohort)
        {
            _controls.Enable();

            try
            {
                var setup = new MatchSetup(network, Rules, _seeds(), _outputs.Diagnostics)
                {
                    RenderEvidence = _outputs.Lights,
                    EffectEvidence = _outputs.Effects,
                    PowerUpFrequency = _session.PowerUpFrequency,
                    FirstMatchCohort = firstMatchCohort,
                    EventDropRule = _outputs.EventDropRule,
                };
                _match = new MatchRun(_host, setup, _stage, _controls);

                // A match that starts while the game is constrained starts frozen.
                _match.SetExternallyPaused(_externallyPaused);
            }
            catch
            {
                // The match did not start: the session hears it, so the next update does not try at once.
                _controls.Disable();
                _session.MatchDidNotBegin();
                _changed = true;
                throw;
            }
        }

        private void EndMatch()
        {
            var match = _match;
            _match = null;
            match?.Dispose();
            _controls.Disable();
        }

        private void OnSessionChanged() => _changed = true;
    }
}
