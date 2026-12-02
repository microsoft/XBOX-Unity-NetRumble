// The match screen: the HUD, the roster, the chat log, the captions, the menu and chat keys, and the end dialog.
// Ported from Godot NetRumble gameplay_screen.gd, gameplay_screen.tscn and nr_chat_entry.gd,
// and from MonoGame NetRumble SttOverlay.cs.
#nullable enable

using System;
using NetRumble.Game.Gameplay;
using NetRumble.Game.Input;
using NetRumble.Screens.Flow;
using NetRumble.Screens.Online;
using NetRumble.Screens.Options;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Gameplay
{
    /// <summary>The screen of a match, while the match loads, runs and shows its results.</summary>
    /// <remarks>
    /// <para>
    /// The match draws itself. This screen draws the HUD and the roster over it, and it reads only the Match actions:
    /// the game menu key opens the game menu. It takes no Menu actions, so the stack turns them off while this screen
    /// is on top, and a key that is on both maps, such as Space, reaches only the match.
    /// </para>
    /// <para>
    /// The roster shows only while the player's setting Show Roster Overlay is on.
    /// The screen follows the setting in each frame, so a change in the options of the game menu shows at once.
    /// </para>
    /// <para>
    /// A popup over the match, such as the game menu or the results, covers the match: the ship reads no input, and
    /// the system pointer shows instead of the aiming reticle, so the player can point at the popup. The match runs on
    /// under the game menu, as it does for every player of an online match.
    /// </para>
    /// <para>
    /// When the match ends, its results show over it, and their OK goes back to the lobby. A match that did not start
    /// shows a notice instead, and its OK leaves for the main menu.
    /// </para>
    /// <para>
    /// The chat key (Match/VoiceChat: T, or Y on a gamepad) opens the entry of a chat message, as Godot's does.
    /// When the entry cannot open, a notice says why: in Practice, typed text is only for an online match.
    /// Online, the chat log shows the last four texts at the bottom right, and the roster shows each
    /// player's microphone mark, which follows the chat in each frame, so a player who talks shows at once.
    /// </para>
    /// <para>
    /// Online, the captions of the voice chat show the last six phrases of the other
    /// players at the bottom left, each for six seconds, as MonoGame NetRumble's do.
    /// The player's caption setting turns them on or off; it never hides a typed text.
    /// </para>
    /// </remarks>
    internal sealed class GameplayScreen : PlayFlowScreen
    {
        private readonly MatchSession _match;
        private readonly GameInputActions.MatchActions _controls;
        private readonly PlayerOptions _options;
        private MatchHud? _hud;
        private MatchControlsHint? _controlsHint;
        private RosterOverlay? _roster;
        private ChatLogView? _chatLog;
        private CaptionOverlayView? _captions;
        private bool _rosterChanged = true;
        private bool _endShown;

        /// <param name="flow">The play flow, which runs the match.</param>
        /// <param name="match">The match that the flow runs.</param>
        /// <param name="controls">The Match actions:
        /// the game menu key opens the game menu, and the chat key the chat entry.</param>
        /// <param name="options">The player's settings and controls:
        /// the roster follows a setting, and the game menu shows the options.</param>
        public GameplayScreen(
            PlayFlow flow,
            MatchSession match,
            GameInputActions.MatchActions controls,
            PlayerOptions options)
            : base(flow)
        {
            _match = match ?? throw new ArgumentNullException(nameof(match));
            _controls = controls ?? throw new ArgumentNullException(nameof(controls));
            _options = options ?? throw new ArgumentNullException(nameof(options));
        }

        public override bool UsesMenuActions => false;

        protected override Selectable? FirstFocus => null;

        /// <summary>
        /// Shows the flow again: the roster, whose names and microphone marks can change, the chat log,
        /// the captions, and the dialog at the end, once, when the flow shows the end of the match.
        /// </summary>
        internal override void ShowFlow()
        {
            _rosterChanged = true;
            _chatLog?.Show(Flow.Chat, _match.Network.Players);
            _captions?.Show(Flow.Chat, _match.Network.Players);

            if (_endShown || Flow.State != PlayFlowState.Results || !(Flow.Outcome is { } outcome))
            {
                return;
            }

            _endShown = true;
            Stack.Push(ResultsDialog.For(Text, outcome, _match.Network.Players, Flow));
        }

        protected override void Build(RectTransform root)
        {
            var hud = ScreenShapes.Area(root, "HUD");
            _hud = new MatchHud(hud, Text, _match);
            _controlsHint = new MatchControlsHint(hud, Text, _controls, _options.OptionsKey);
            _roster = new RosterOverlay(hud, Text);
            _chatLog = new ChatLogView(hud, Text);
            _chatLog.Show(Flow.Chat, _match.Network.Players);
            _captions = new CaptionOverlayView(hud, Text);
            _captions.Show(Flow.Chat, _match.Network.Players);

            _match.Director.ScoreChanged += OnScoreChanged;
            _match.Network.RosterChanged += OnRosterChanged;
            _match.Network.PlayerLeft += OnPlayerLeft;

            hud.gameObject.AddComponent<HudRefresh>().Follow(Refresh);
            Refresh();
        }

        protected override void OnFrame(float deltaSeconds)
        {
            _controlsHint?.Advance(deltaSeconds);

            if (_controls.GameMenu.WasPressedThisFrame())
            {
                Stack.Push(new GameMenuScreen(Flow, _controls, _options, _match.Network.PlayersByScore()));
            }
            else if (_controls.VoiceChat.WasPressedThisFrame())
            {
                OpenChat();
            }
        }

        protected override void OnCovered() => _match.Cover();

        protected override void OnRevealed() => _match.Uncover();

        protected override void OnClosed()
        {
            _match.Director.ScoreChanged -= OnScoreChanged;
            _match.Network.RosterChanged -= OnRosterChanged;
            _match.Network.PlayerLeft -= OnPlayerLeft;
            _hud?.Dispose();
        }

        private void Refresh()
        {
            _hud?.Refresh();

            var showsRoster = _options.Settings.ShowRosterOverlay;
            _roster?.SetShown(showsRoster);

            if (!showsRoster || _roster == null)
            {
                return;
            }

            // The roster changes only with a score or a player, so it is made again only then,
            // and only while it shows. The microphone marks change each time that a
            // player starts or stops talking, so they follow the chat in each frame.
            if (_rosterChanged)
            {
                _rosterChanged = false;
                _roster.Show(_match.Network.PlayersByScore(), Flow.Chat);
            }
            else
            {
                _roster.ShowMarks(Flow.Chat);
            }
        }

        /// <summary>
        /// The chat key: opens the entry of a chat message, or the notice of why it cannot open.
        /// The entry covers this screen, so it opens once.
        /// </summary>
        internal void OpenChat()
        {
            if (Flow.Chat is not { } chat || Flow.Keyboard is not { } keyboard)
            {
                Stack.Push(ChatNotice.OnlyInMatch());
                return;
            }

            if (chat.TryOpenEntry(out var refusal))
            {
                Stack.Push(new ChatEntryScreen(chat, keyboard));
                return;
            }

            Stack.Push(ChatNotice.Unavailable(refusal));
        }

        private void OnScoreChanged(int peerId, int score) => _rosterChanged = true;

        private void OnRosterChanged() => _rosterChanged = true;

        private void OnPlayerLeft(int peerId) => _rosterChanged = true;
    }
}