// The lobby: the ship and colour, the rules, the bots or the join code, the roster, a status line, and Ready and Leave.
// Ported from Godot NetRumble lobby_screen.gd and lobby_screen.tscn, and from MonoGame NetRumble LobbyScreen.cs.
// The panels are MonoGame NetRumble's LobbyBackground
// textures at UiTheme.PanelTexture (UI/Screens/LobbyScreen.cs:1951-2105, 2278-2282),
// the rules use the Small font (:2107-2125), the game type and the join code sit in the middle
// of their rows (:2085-2091, 2159-2165), and the hint takes the neutral colour (:2218-2226).
#nullable enable

using System;
using NetRumble.Core;
using NetRumble.Game.Content;
using NetRumble.Game.Input;
using NetRumble.Screens.Flow;
using NetRumble.Screens.Online;
using NetRumble.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NetRumble.Screens.Lobby
{
    /// <summary>
    /// The lobby: the ship and its colour, the rules, the bots of Practice or the join code of a
    /// hosted match, the roster and a status line. It shows the play flow's lobby, and sends the flow
    /// the player's choices.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The layout is Godot NetRumble's, at fixed places in the 1920 by 1080 design frame, with MonoGame's
    /// textured panels. The roster has eight slots, made once, and the lobby binds the players to them
    /// again after each change.
    /// </para>
    /// <para>
    /// The lobby has no buttons for Ready and Leave, as in Godot. The ready key (Menu/ToggleReady:
    /// Space, or X on a gamepad) makes the player ready or not ready, and Back leaves after a
    /// question. The line at the bottom names both controls, of the device of the player's last
    /// press. Space is also a key of Submit, so in a frame of the ready key no control of the lobby
    /// acts: Space only toggles ready, and Enter or A presses the control with the focus.
    /// </para>
    /// <para>
    /// The focus starts on the chosen ship. Up and down move between the ship tabs, the colour tabs
    /// and, in Practice, the buttons that pick the number of bots. Left and right move along a row.
    /// The bumpers (Menu/PagePrevious and PageNext: Q and E) jump between the areas, as in MonoGame:
    /// the next one to the roster, the previous one between the ship tabs and the colour tabs.
    /// </para>
    /// <para>
    /// Online, the lobby is voice only, as in Godot. While the player may chat, the line also names the
    /// voice key (Menu/ToggleMicrophone: T, or Y on a gamepad), which mutes or unmutes the microphone.
    /// The roster shows each player's microphone mark, which the lobby reads in each frame
    /// while it is on top, so a player who talks shows at once, as MonoGame's lobby shows it.
    /// A slot of another player whom the player can mute opens the player's actions;
    /// right from the end of the tabs moves to the first such slot. While the player's activity offers the session,
    /// each empty slot invites friends, as in Godot: its press opens the platform's window of game invitations.
    /// </para>
    /// <para>
    /// In a Quick Match, the status line follows the group's steps, as Godot's lobby does,
    /// and the players line of the rules names the group and the match that it searches for.
    /// Back asks to cancel the owner's search or private start while the player can cancel, else to leave the group.
    /// The reason of a stopped search or private start shows once, in its own notice, while the group gathers again.
    /// </para>
    /// </remarks>
    internal sealed class LobbyScreen : PlayFlowScreen
    {
        private static readonly DesignBox StatusBox = new DesignBox(360f, 60f, 1560f, 100f);
        private static readonly DesignBox ShipTitleBox = new DesignBox(156f, 140f, 516f, 194f);
        private static readonly DesignBox ShipPanelBox = new DesignBox(142f, 194f, 762f, 746f);
        private static readonly DesignBox ShipTabsBox = new DesignBox(142f, 194f, 762f, 294f);
        private static readonly DesignBox ShipPreviewBox = new DesignBox(356f, 424f, 548f, 616f);
        private static readonly DesignBox ColourTitleBox = new DesignBox(156f, 756f, 516f, 810f);
        private static readonly DesignBox ColourTabsBox = new DesignBox(142f, 821f, 742f, 921f);
        private static readonly DesignBox GameTypeTitleBox = new DesignBox(826f, 194f, 1186f, 255f);
        private static readonly DesignBox GameTypePanelBox = new DesignBox(826f, 255f, 1186f, 316f);
        private static readonly DesignBox GameTypeBox = new DesignBox(846f, 267f, 1186f, 316f);
        private static readonly DesignBox RulesTitleBox = new DesignBox(826f, 377f, 1186f, 438f);
        private static readonly DesignBox RulesPanelBox = new DesignBox(826f, 438f, 1186f, 568f);
        private static readonly DesignBox RulesBox = new DesignBox(846f, 450f, 1166f, 568f);

        // The join code and the bots of Practice share one place, because a match never has both.
        private static readonly DesignBox SharedTitleBox = new DesignBox(826f, 580f, 1186f, 641f);
        private static readonly DesignBox SharedPanelBox = new DesignBox(826f, 641f, 1186f, 702f);
        private static readonly DesignBox JoinCodeBox = new DesignBox(846f, 653f, 1186f, 702f);

        private static readonly DesignBox RosterTitleBox = new DesignBox(1293f, 140f, 1653f, 194f);
        private static readonly DesignBox RosterBox = new DesignBox(1279f, 194f, 1799f, 706f);
        private static readonly DesignBox HintBox = new DesignBox(360f, 985f, 1560f, 1025f);

        /// <summary>
        /// The slots of the roster: one for each player of the largest Practice, the local player and seven bots.
        /// </summary>
        private const int SlotCount = MatchPeers.MaxPracticeBots + 1;

        /// <summary>
        /// The lines of the rules, each in a row of its own: the score to win, the time limit and the players.
        /// </summary>
        private const int RulesLineCount = 3;

        /// <summary>
        /// The turn of the preview ship: MonoGame turns it 0.6 radians clockwise (LobbyScreen.cs:2003-2022).
        /// </summary>
        private const float PreviewTurn = -0.6f * Mathf.Rad2Deg;

        private readonly GameContent _content;
        private readonly GameInputActions.MenuActions _menu;
        private readonly RosterSlot[] _slots = new RosterSlot[SlotCount];
        private ShipTabs? _ships;
        private ColourTabs? _colours;
        private OpponentPicker? _opponents;
        private Image? _previewBase;
        private Image? _previewOverlay;
        private TextMeshProUGUI? _status;
        private TextMeshProUGUI? _gameType;
        private TextMeshProUGUI? _scoreToWin;
        private TextMeshProUGUI? _timeLimit;
        private TextMeshProUGUI? _playersLine;
        private TextMeshProUGUI? _joinCode;
        private TextMeshProUGUI? _hint;
        private RectTransform? _joinCodeGroup;
        private RectTransform? _opponentsGroup;
        private bool _dialogOpen;

        // The device whose controls the line at the bottom names.
        private ControlDevice _hintDevice;

        // Whether the empty slots of the roster invite friends now.
        private bool _invites;

        /// <param name="flow">The play flow, which owns the lobby.</param>
        /// <param name="content">The game content, for the ships' sprites.</param>
        /// <param name="menu">
        /// The Menu actions: the ready key, and Back and the device
        /// of the last press for the line that names the controls.
        /// </param>
        public LobbyScreen(PlayFlow flow, GameContent content, GameInputActions.MenuActions menu)
            : base(flow)
        {
            _content = content ?? throw new ArgumentNullException(nameof(content));
            _menu = menu ?? throw new ArgumentNullException(nameof(menu));
        }

        protected override Selectable? FirstFocus => _ships?.Tab(Flow.ShipStyle);

        /// <summary>
        /// Runs a command of a control of the lobby, such as a tab, while input may reach the lobby,
        /// and not in a frame of the ready key, which is also a key of Submit. The command plays the
        /// select sound, as each press of a lobby control does in MonoGame NetRumble (UI/Screens/LobbyScreen.cs:364,
        /// 385, 528, 564, 780; UI/Elements/RosterRow.cs:114, 124); a frame of the ready key plays nothing.
        /// </summary>
        internal void RunControl(Action command)
        {
            if (!_menu.ToggleReady.WasPressedThisFrame())
            {
                RunCommand(command);
            }
        }

        internal override void ShowFlow()
        {
            if (_ships is null || _colours is null || _opponents is null)
            {
                return;
            }

            ShowStatus();
            _ships.Show(Flow.ShipStyle);
            ShowPreview();
            _colours.Show(Flow, _content);
            ShowRules();
            ShowJoinCodeOrOpponents();
            ShowRoster();
            ShowHint();
            Relink();
        }

        protected override void Build(RectTransform root)
        {
            ScreenShapes.Fill(root, "Background", ScreenColours.ScreenBackground);

            _status = ValueLabel(root, "Status", StatusBox, TextAlignmentOptions.Center);
            _status.color = ScreenColours.Accent;

            BuildShip(root);
            BuildColours(root);
            BuildGameTypeAndRules(root);
            BuildJoinCode(root);
            BuildOpponents(root);
            BuildRoster(root);
            BuildHint(root);
            ShowFlow();
        }

        protected override void OnFrame(float deltaSeconds)
        {
            if (_menu.ToggleReady.WasPressedThisFrame())
            {
                Flow.ToggleReady();
            }
            else
            {
                JumpFocus();
            }

            // The voice key mutes or unmutes the microphone only while the player may chat. The chat tells its change.
            if (_menu.ToggleMicrophone.WasPressedThisFrame() && Flow.Chat is { IsChatAllowed: true } chat)
            {
                chat.ToggleMicrophone();
            }

            ShowLobbyChangeDialog();
            ShowStopReason();
            ShowInvitations();
            ShowVoiceMarks();
            FollowLastPressDevice();
        }

        // The bumpers jump between the areas, as MonoGame's lobby does (LobbyScreen.cs:592-603): the next one to the
        // roster, the previous one from the ship tabs to the colour tabs, and from anywhere else to the ship tabs.
        private void JumpFocus()
        {
            var events = EventSystem.current;

            if (events == null || events.alreadySelecting)
            {
                return;
            }

            Selectable? target = null;

            if (_menu.PageNext.WasPressedThisFrame())
            {
                target = FirstRosterControl();
            }
            else if (_menu.PagePrevious.WasPressedThisFrame())
            {
                target = _ships!.Holds(events.currentSelectedGameObject)
                    ? _colours!.FocusTarget(Flow.ShipColour)
                    : _ships.Tab(Flow.ShipStyle);
            }

            if (target != null && LobbyButton.TakesFocus(target))
            {
                events.SetSelectedGameObject(target.gameObject);
            }
        }

        private Selectable? FirstRosterControl()
            => Array.Find(_slots, slot => LobbyButton.TakesFocus(slot.Control))?.Control;

        protected override void OnBack()
            => Stack.Push(
                Flow.QuickMatch is { } quickMatch
                    ? QuickMatchDialogs.Back(Text, quickMatch, Flow)
                    : LeaveQuestion.Ask(Text, Flow));

        // The empty slots invite friends while the player's activity offers the session.
        // The offer follows the activity's own steps, not the flow's,
        // so the lobby reads it in each frame, and shows the roster again only when it changes.
        private void ShowInvitations()
        {
            var invites = Flow.Invitations is { CanInvite: true };

            if (invites == _invites)
            {
                return;
            }

            _invites = invites;
            ShowRoster();
            Relink();
        }

        // The host's dialog after a lock or an unlock of its lobby failed,
        // while the lobby is on top: one dialog at a time.
        private void ShowLobbyChangeDialog()
        {
            if (_dialogOpen || Flow.Online is not { } online)
            {
                return;
            }

            if (LobbyChangeDialog.For(online, Flow, () => _dialogOpen = false) is { } dialog)
            {
                _dialogOpen = true;
                Stack.Push(dialog);
            }
        }

        // The reason of a stopped search or private start of a Quick Match,
        // once for each attempt, while the lobby is on top.
        private void ShowStopReason()
        {
            if (_dialogOpen
                || Flow.QuickMatch is not { } quickMatch
                || !quickMatch.TryTakeReasonToShow(out var title, out var words))
            {
                return;
            }

            _dialogOpen = true;
            Stack.Push(QuickMatchDialogs.StopReason(Text, title, words, () => _dialogOpen = false));
        }

        // A slot of another player opens the player's actions;
        // an empty slot opens the platform's window of game invitations.
        private void PressSlot(int slot)
        {
            if (slot < Flow.Players.Count)
            {
                OpenPlayerActions(slot);
                return;
            }

            if (Flow.Invitations is { CanInvite: true } invitations)
            {
                invitations.Invite();
            }
        }

        // A slot of another player opens the player's actions while the player can act on that player.
        private void OpenPlayerActions(int slot)
        {
            var players = Flow.Players;

            if (slot < players.Count
                && Flow.Chat is { } chat
                && Flow.Profiles is { } profiles
                && OffersActions(players[slot]))
            {
                Stack.Push(new PlayerActionsScreen(chat, profiles, players[slot]));
            }
        }

        // The player's actions offer a mute, or a report and the profile card of a player whose Xbox ID XBOX services
        // confirmed. A slot is a control only then.
        private bool OffersActions(PlayerState player)
            => (Flow.Chat?.CanMute(player) ?? false) || (Flow.Profiles?.CanAct(player) ?? false);

#pragma warning disable CS8524 // A value outside the enumeration has no words. A missing value still shows as CS8509.
        private static TextId StatusWords(LobbyStatus status) => status switch
        {
            LobbyStatus.PressReady => TextId.LobbyPressReady,
            LobbyStatus.StartingPractice => TextId.LobbyStartingPractice,
            LobbyStatus.WaitingForPlayers => TextId.LobbyWaitingForPlayers,
            LobbyStatus.WaitingForReady => TextId.LobbyWaitingForReady,
            LobbyStatus.StartingMatch => TextId.LobbyStartingMatch,
            LobbyStatus.Closing => TextId.LobbyClosing,
            LobbyStatus.Reopening => TextId.LobbyReopening,
            LobbyStatus.Closed => TextId.LobbyClosed,
            LobbyStatus.StartFailed => TextId.LobbyStartFailed,
            LobbyStatus.CountingDown => TextId.LobbyCountdown,
            LobbyStatus.GroupOpening => TextId.LobbyGroupOpening,
            LobbyStatus.GroupJoining => TextId.LobbyGroupJoining,
            LobbyStatus.PressReadyToSearch => TextId.LobbyPressReadyToSearch,
            LobbyStatus.GroupFull => TextId.LobbyGroupFull,
            LobbyStatus.SearchEnded => TextId.LobbySearchEnded,
            LobbyStatus.PrivateNotStarted => TextId.LobbyPrivateNotStarted,
            LobbyStatus.WaitingForGroup => TextId.LobbyWaitingForGroup,
            LobbyStatus.Freezing => TextId.LobbyFreezing,
            LobbyStatus.StartingSearch => TextId.LobbyStartingSearch,
            LobbyStatus.Searching => TextId.LobbySearching,
            LobbyStatus.CancellingSearch => TextId.LobbyCancellingSearch,
            LobbyStatus.StillCancellingSearch => TextId.LobbyStillCancellingSearch,
            LobbyStatus.ReturningToGroup => TextId.LobbyReturningToGroup,
            LobbyStatus.GroupNotReopened => TextId.LobbyGroupNotReopened,
            LobbyStatus.StartingPrivateMatch => TextId.LobbyStartingPrivateMatch,
            LobbyStatus.MatchFound => TextId.LobbyMatchFound,
            LobbyStatus.LeavingGroup => TextId.LobbyLeavingGroup,
            LobbyStatus.CleanupFailed => TextId.LobbyCleanupFailed,
            LobbyStatus.WaitingForHost => TextId.LobbyWaitingForHost,
        };
#pragma warning restore CS8524

        private void BuildShip(RectTransform root)
        {
            Title(root, TextId.LobbyShipTitle, ShipTitleBox, TextAlignmentOptions.BottomLeft);
            Panel(root, "Ship Panel", ShipPanelBox, UiArt.LobbySpaceship);

            var preview = ScreenShapes.Child(root, "Ship Preview");
            ShipPreviewBox.Place(preview);
            _previewBase = PreviewLayer(preview, "Ship");
            _previewOverlay = PreviewLayer(preview, "Ship Overlay");

            var tabs = ScreenShapes.Child(root, "Ship Tabs");
            ShipTabsBox.Place(tabs);
            _ships = ShipTabs.Build(tabs, this, _content, Flow.ChooseShip);
        }

        private void BuildColours(RectTransform root)
        {
            Title(root, TextId.LobbyColorTitle, ColourTitleBox, TextAlignmentOptions.BottomLeft);

            var tabs = ScreenShapes.Child(root, "Colour Tabs");
            ColourTabsBox.Place(tabs);
            _colours = ColourTabs.Build(tabs, this, Flow.ChooseColour);
        }

        private void BuildGameTypeAndRules(RectTransform root)
        {
            Title(root, TextId.LobbyGameTypeTitle, GameTypeTitleBox, TextAlignmentOptions.Left);
            Panel(root, "Game Type Panel", GameTypePanelBox, UiArt.LobbyGameType);
            _gameType = ValueLabel(root, "Game Type", GameTypeBox, TextAlignmentOptions.Left);

            Title(root, TextId.LobbyRulesTitle, RulesTitleBox, TextAlignmentOptions.Left);
            Panel(root, "Rules Panel", RulesPanelBox, UiArt.LobbyRules);

            // Godot's one label holds the three lines of the rules.
            // Here each line is a label of its own, so that each label can be as high as its line.
            var rules = ScreenShapes.Child(root, "Rules");
            RulesBox.Place(rules);
            _scoreToWin = RulesLine(rules, "Score To Win");
            _timeLimit = RulesLine(rules, "Time Limit");
            _playersLine = RulesLine(rules, "Players");
        }

        private void BuildJoinCode(RectTransform root)
        {
            var group = ScreenShapes.Area(root, "Join Code");
            Title(group, TextId.LobbyJoinCodeTitle, SharedTitleBox, TextAlignmentOptions.Left);
            // MonoGame has no texture of the join code's own, and backs it with the game type's.
            Panel(group, "Join Code Panel", SharedPanelBox, UiArt.LobbyGameType);
            _joinCode = ValueLabel(group, "Code", JoinCodeBox, TextAlignmentOptions.Left);

            // A code is not the game's text, so it shows as it is.
            _joinCode.richText = false;
            _joinCodeGroup = group;
        }

        private void BuildOpponents(RectTransform root)
        {
            var group = ScreenShapes.Area(root, "Opponents");
            Title(group, TextId.LobbyOpponentsTitle, SharedTitleBox, TextAlignmentOptions.Left);
            Panel(group, "Opponents Panel", SharedPanelBox, UiArt.LobbyGameType);
            _opponents = OpponentPicker.Build(group, this, Text, Flow);
            _opponentsGroup = group;
        }

        private void BuildRoster(RectTransform root)
        {
            Title(root, TextId.LobbyRosterTitle, RosterTitleBox, TextAlignmentOptions.BottomLeft);

            var list = ScreenShapes.Child(root, "Roster");
            RosterBox.Place(list);

            for (var index = 0; index < _slots.Length; index++)
            {
                _slots[index] = RosterSlot.Build(list, index, this, PressSlot);
            }
        }

        private void BuildHint(RectTransform root)
        {
            // The prompts are rich text (ControlPrompt): icons, and the names of controls as plain words.
            _hint = ValueLabel(root, "Hint", HintBox, TextAlignmentOptions.Center);
            _hint.color = ScreenColours.Neutral;
        }

        // The voice key shows only while the player may chat online, with what it does now (Godot drops
        // it in Practice). The prompts name the controls of the device of the player's last press.
        private void ShowHint()
        {
            _hintDevice = _menu.LastPressDevice;
            var customize = TextArgument.Text("customize", ControlPrompt.For(_menu.PagePrevious, _hintDevice, Text));
            var roster = TextArgument.Text("roster", ControlPrompt.For(_menu.PageNext, _hintDevice, Text));
            var ready = TextArgument.Text("ready", ControlPrompt.For(_menu.ToggleReady, _hintDevice, Text));
            var leave = TextArgument.Text("leave", ControlPrompt.For(_menu.Back, _hintDevice, Text));

            _hint!.text = Flow.Chat is { IsChatAllowed: true } chat
                ? Text.Words(
                    TextId.LobbyHintVoice,
                    customize,
                    roster,
                    ready,
                    TextArgument.Text("voice", ControlPrompt.For(_menu.ToggleMicrophone, _hintDevice, Text)),
                    TextArgument.Text("toggle", Text.Words(chat.IsMicrophoneMuted ? TextId.Unmute : TextId.Mute)),
                    leave)
                : Text.Words(TextId.LobbyHint, customize, roster, ready, leave);
        }

        // The line at the bottom names the controls of the device of
        // the player's last press, so it changes with that device.
        private void FollowLastPressDevice()
        {
            if (_hint != null && _menu.LastPressDevice != _hintDevice)
            {
                ShowHint();
            }
        }

        private void ShowStatus()
        {
            var status = Flow.Status;

            if (status == LobbyStatus.CountingDown)
            {
                _status!.text =
                    Text.Words(TextId.LobbyCountdown, TextArgument.Number("seconds", Flow.CountdownSeconds));
            }
            else if (status == LobbyStatus.Searching && Flow.QuickMatch is { } quickMatch)
            {
                // The search names the sizes of the matches that the group can join.
                _status!.text = Text.Words(
                    TextId.LobbySearching,
                    TextArgument.Number("fewest", quickMatch.FewestPlayers),
                    TextArgument.Number("most", quickMatch.MostPlayers));
            }
            else
            {
                _status!.text = Text.Words(StatusWords(status));
            }
        }

        private void ShowPreview()
        {
            _previewBase!.sprite = _content.GetShipSprite(Flow.ShipStyle, ShipPart.Base);

            // Only the base takes the player's colour. The overlay's marks stay white on every colour.
            _previewBase.color = ShipColours.Of(Flow.ShipColour);
            _previewOverlay!.sprite = _content.GetShipSprite(Flow.ShipStyle, ShipPart.Overlay);
        }

        private void ShowRules()
        {
            _gameType!.text = Text.Words(GameModeWords.For(Flow.Rules.ModeType));

            _scoreToWin!.text =
                Text.Words(TextId.LobbyScoreToWin, TextArgument.Number("score", Flow.Rules.TargetScore));
            _timeLimit!.text =
                Text.Words(TextId.LobbyTimeLimit, TextArgument.Number("minutes", (int)(Flow.Rules.TimeLimit / 60f)));

            // A Quick Match names its group and the match that it searches for,
            // as Godot's lobby does; else the size of the lobby.
            _playersLine!.text = Flow.QuickMatch is { } quickMatch
                ? quickMatch.PlayersLine.Words(Text)
                : Text.Words(TextId.LobbyPlayerCount, TextArgument.Number("count", Flow.Capacity));

            PlaceRulesLine(_scoreToWin, 0);
            PlaceRulesLine(_timeLimit, 1);
            PlaceRulesLine(_playersLine, 2);
        }

        private void ShowJoinCodeOrOpponents()
        {
            var code = Flow.JoinCode;
            _joinCodeGroup!.gameObject.SetActive(code.Length > 0);
            _joinCode!.text = code;

            _opponentsGroup!.gameObject.SetActive(Flow.PicksOpponents);
            _opponents!.Show(Flow, Text);
        }

        private void ShowRoster()
        {
            var players = Flow.Players;
            var chat = Flow.Chat;
            var capacity = Math.Min(Flow.Capacity, _slots.Length);

            for (var index = 0; index < _slots.Length; index++)
            {
                if (index >= capacity)
                {
                    _slots[index].Hide();
                }
                else if (index < players.Count)
                {
                    var player = players[index];
                    _slots[index].Show(player, _content, Text);

                    if (chat != null)
                    {
                        _slots[index].ShowVoice(chat.LobbyMarkOf(player, index), OffersActions(player));
                    }
                }
                else if (_invites)
                {
                    _slots[index].ShowInvitable(Text);
                }
                else
                {
                    _slots[index].ShowEmpty(Text);
                }
            }
        }

        // The microphone marks change each time that a player starts or stops talking,
        // so the lobby shows them again in each frame, on the slots that show a player. Allocates nothing.
        private void ShowVoiceMarks()
        {
            if (Flow.Chat is not { } chat)
            {
                return;
            }

            var players = Flow.Players;
            var shown = Math.Min(players.Count, Math.Min(Flow.Capacity, _slots.Length));

            for (var index = 0; index < shown; index++)
            {
                _slots[index].ShowMark(chat.LobbyMarkOf(players[index], index));
            }
        }

        /// <summary>
        /// Links the rows: the ship tabs, the colour tabs, and the buttons that pick the number of bots when they show;
        /// and online, the slots of the roster that offer a player's actions or invite friends, right of the tabs.
        /// </summary>
        private void Relink()
        {
            var shipTarget = _ships!.Tab(Flow.ShipStyle);
            var colourTarget = _colours!.FocusTarget(Flow.ShipColour);
            var pickerTarget = _opponentsGroup!.gameObject.activeSelf ? _opponents!.FocusTarget : null;
            var rosterTarget = LinkRoster(left: shipTarget);

            _ships.Link(below: colourTarget != null ? colourTarget : pickerTarget, right: rosterTarget);
            _colours.Link(above: shipTarget, below: pickerTarget, right: rosterTarget);
            _opponents!.Link(above: colourTarget != null ? colourTarget : shipTarget);
        }

        // Links the slots that are controls up and down among themselves, and left to the tabs. Returns the first.
        private Selectable? LinkRoster(Selectable left)
        {
            Selectable? first = null;
            Selectable? previous = null;

            foreach (var slot in _slots)
            {
                var control = slot.Control;

                if (!LobbyButton.TakesFocus(control))
                {
                    LobbyButton.Link(control, null, null, null, null);
                    continue;
                }

                if (previous != null)
                {
                    var above = previous.navigation;
                    above.selectOnDown = control;
                    previous.navigation = above;
                }

                LobbyButton.Link(control, up: previous, down: null, left: left, right: null);

                if (first == null)
                {
                    first = control;
                }

                previous = control;
            }

            return first;
        }

        private TextMeshProUGUI Title(RectTransform parent, TextId words, DesignBox box, TextAlignmentOptions alignment)
        {
            var title = Text.Label(parent, words.ToString(), Text.Words(words), TextStyles.LobbyPanelHeader);
            title.alignment = alignment;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            box.Place(title.rectTransform);
            return title;
        }

        // Each line of the rules takes one row of Godot's label, at least as high as its line and in
        // the middle of its row. The rows reach the right edge of the panel, as the join code does:
        // at the minimum text size, the longest players line of a Quick Match is wider than Godot's label.
        private static void PlaceRulesLine(TMP_Text line, int row)
        {
            var rowHeight = (RulesBox.Bottom - RulesBox.Top) / RulesLineCount;
            ScreenShapes.PlaceLineInParent(line, 0f, rowHeight * row, RulesPanelBox.Right - RulesBox.Left, rowHeight);
        }

        private TextMeshProUGUI RulesLine(RectTransform rules, string name)
        {
            var line = Text.Label(rules, name, string.Empty, TextStyles.Fine);
            line.alignment = TextAlignmentOptions.Left;
            line.textWrappingMode = TextWrappingModes.NoWrap;
            return line;
        }

        private TextMeshProUGUI ValueLabel(
            RectTransform parent,
            string name,
            DesignBox box,
            TextAlignmentOptions alignment)
        {
            var words = Text.Label(parent, name, string.Empty, TextStyles.Body);
            words.alignment = alignment;
            words.textWrappingMode = TextWrappingModes.NoWrap;
            box.Place(words.rectTransform);
            return words;
        }

        /// <summary>
        /// A panel of the texture at <paramref name="texture"/>,
        /// one of <see cref="UiArt"/>'s paths, stretched over <paramref name="box"/>.
        /// </summary>
        private static void Panel(RectTransform parent, string name, DesignBox box, string texture)
        {
            var panel = ScreenShapes.Child(parent, name);
            box.Place(panel);
            UiArt.Image(panel, "Texture", texture, ScreenColours.PanelTexture).preserveAspect = false;
        }

        private static Image PreviewLayer(RectTransform preview, string name)
        {
            var layer = ScreenShapes.Area(preview, name).gameObject.AddComponent<Image>();
            layer.rectTransform.localRotation = Quaternion.Euler(0f, 0f, PreviewTurn);
            layer.preserveAspect = true;
            layer.raycastTarget = false;
            return layer;
        }
    }
}
