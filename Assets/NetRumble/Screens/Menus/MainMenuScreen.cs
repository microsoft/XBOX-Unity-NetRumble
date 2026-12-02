// The main menu: the play modes, Join Match, match history, leaderboards, controls, options, Quit, and the build line.
// Ported from Godot NetRumble main_menu_screen.gd and main_menu_screen.tscn.
// The look is MonoGame NetRumble's: UI/Screens/MainMenuScreen.cs:43-48 (the rows, unboxed, with no gap), :106-125 (the
// background, the logos, the gamertag and the build line) and :142-157 (the rows).
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Core.Net;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Networking;
using NetRumble.Screens.Dialogs;
using NetRumble.Screens.Focus;
using NetRumble.Screens.Options;
using NetRumble.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Menus
{
    /// <summary>
    /// The main menu: a row for each play mode of this build, the match history and the leaderboards, the controls, the
    /// options, Quit where the platform offers it, the signed-in player's name, and the build line.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The rows follow the play-mode list. The ways to join a match share one row, Join Match,
    /// which shows their rows in place of the main rows, with Back at the end, as Godot
    /// NetRumble does. Back leaves those rows. The main rows are the start of the menus, so
    /// there Back does nothing.
    /// </para>
    /// <para>
    /// A row of a mode that this build does not have yet answers with the message that this
    /// build does not have the feature. A console has no Quit row: the player leaves through
    /// the system.
    /// </para>
    /// <para>
    /// Match History and Leaderboards come after the play modes, as in Godot NetRumble. They open
    /// the player's records, and they stay on while the device is offline.
    /// </para>
    /// <para>
    /// The build line names the build and the protocol version. Two players on the same commit
    /// can still be on different protocols, and a match then refuses the join, so the line
    /// shows both.
    /// </para>
    /// <para>
    /// The player's name goes through <see cref="ScreenText.PlayerName"/>, so a run that masks identities
    /// shows no name. For the start-up's outcome lines, the menu tells the screen list when it has shown,
    /// with the number of the name's characters that it draws, and when it shows the rows of Join Match.
    /// The name follows the account: when the gamertag changes during play, the account reads it again,
    /// and the menu shows the new name in its next frame that takes input.
    /// </para>
    /// <para>
    /// After a resume, when the suspend ended a match, the menu opens with a notice over it that
    /// says so, as Godot NetRumble does. While an invitation waits for the player, the menu shows no
    /// such notice, because the invitation is why the player came back, and its join comes next.
    /// </para>
    /// <para>
    /// While the device is surely offline, the rows of the online modes and Join Match are off, and
    /// the line under the player's name says "No connection - online play unavailable". A row that
    /// turns off gives the focus to the first row that is on. When the device is online again, the
    /// rows are on, and the line says "Connection restored" for 3 seconds. A menu that opens, or
    /// that shows its main rows again, says nothing about a change that the player never saw. The
    /// line is outside the rows, so the rows never move.
    /// </para>
    /// <para>
    /// The rows are only a hint. Each online mode runs the one online entry check, which refuses a
    /// device that is surely offline, so the rows of Join Match stay as they are. The menu reads
    /// the connection in each frame while it is on top, so it holds no subscription that could
    /// outlive it.
    /// </para>
    /// </remarks>
    internal sealed class MainMenuScreen : Screen
    {
        /// <summary>The width of the build line, in design pixels.</summary>
        private const float BuildLineWidth = 568f;

        /// <summary>The height of the build line, in design pixels.</summary>
        private const float BuildLineHeight = 37f;

        /// <summary>The space between the right end of the build line and the right edge of the window.</summary>
        private const float BuildLineRight = 24f;

        /// <summary>The space between the middle of the build line and the bottom edge of the window.</summary>
        private const float BuildLineBottom = 24f;

        /// <summary>How long the connection line says that the connection came back.</summary>
        private const float RestoredNoteSeconds = 3f;

        // The main menu puts no gap between its main rows, or between the rows of Join Match.
        private const float RowGap = 0f;

        private readonly GameScreens _screens;
        private readonly PlatformUser _player;
        private readonly PlayModes _playModes;
        private readonly GameExit _exit;
        private readonly BuildId _build;
        private readonly IConnectivity _connectivity;
        private readonly PlayerOptions _options;

        // The rows that need a connection: the online modes and Join Match.
        // They are off while the device is surely offline.
        private readonly List<MenuRow> _onlineRows = new List<MenuRow>();
        private TextMeshProUGUI? _connectionNote;
        private TextMeshProUGUI? _playerName;
        private bool _showsOffline;
        private float _restoredNoteSeconds;

        // A notice that the menu shows over itself in its first frame
        // that takes input, such as the end of a match at a suspend.
        private MenuNotice? _notice;
        private RectTransform? _mainArea;
        private RectTransform? _joinArea;
        private MenuList? _mainRows;
        private MenuList? _joinRows;
        private bool _showsJoinRows;

        /// <param name="screens">The screen list, which the menu tells when it has shown.</param>
        /// <param name="player">The signed-in player.</param>
        /// <param name="parts">What every main menu shows besides the player:
        /// the play modes, the build line, the device's connection and the options.</param>
        /// <param name="exit">Quit, where the platform offers it.</param>
        /// <param name="opensJoinMatchRows">True when the menu shows
        /// the rows of Join Match at once, for a quick start.</param>
        /// <param name="notice">A notice that the menu shows over itself when it opens, or null.</param>
        public MainMenuScreen(
            GameScreens screens,
            PlatformUser player,
            MainMenuParts parts,
            GameExit exit,
            bool opensJoinMatchRows,
            MenuNotice? notice = null)
        {
            if (parts is null)
            {
                throw new ArgumentNullException(nameof(parts));
            }

            _screens = screens ?? throw new ArgumentNullException(nameof(screens));
            _player = player ?? throw new ArgumentNullException(nameof(player));
            _playModes = parts.PlayModes;
            _build = parts.Build;
            _connectivity = parts.Connectivity;
            _options = parts.Options;
            _exit = exit ?? throw new ArgumentNullException(nameof(exit));
            _showsJoinRows = opensJoinMatchRows;
            _notice = notice;
        }

        protected override Selectable? FirstFocus
            => _showsJoinRows ? _joinRows?.FirstFocus : _mainRows?.FirstFocus;

        protected override void Build(RectTransform root)
        {
            MenuBackdrop.BuildFlat(root);
            var playerName = BuildPlayerName(root);
            _playerName = playerName;
            BuildRows(root);
            _connectionNote = BuildConnectionNote(root);
            BuildBuildLine(root);
            ShowConnection(announce: false);
            _screens.ReportMainMenuShown(_player, ScreenText.DrawnCharacters(playerName));

            if (_showsJoinRows)
            {
                _screens.ReportJoinMatchRowsShown();
            }
        }

        protected override void OnBack()
        {
            if (_showsJoinRows)
            {
                ShowMainRows();
            }
        }

        protected override void OnFrame(float deltaSeconds)
        {
            FollowPlayerName();

            if (_screens.NeedsRegistrationWarning)
            {
                var words = new DialogWords(
                    Text.Words(TextId.PackageIdentityWarningTitle),
                    Text.Words(TextId.PackageIdentityWarningMessage),
                    Text.Words(TextId.Close));
                Stack.Push(new DialogBox(words, _ => { }));
                _screens.MarkRegistrationWarningShown();
                return;
            }

            // The first frame that takes input, so the notice opens over a menu that the stack has finished showing. An
            // invitation that waits takes the place of the notice.
            if (_notice is { } notice)
            {
                _notice = null;

                if (!_screens.InvitationWaits)
                {
                    Stack.Push(notice.MakeDialog());
                    return;
                }
            }

            // The rows of Join Match stay as they are, and Back to the main rows shows the connection again.
            if (!_showsJoinRows && _connectivity.IsSurelyOffline != _showsOffline)
            {
                ShowConnection(announce: true);
            }

            CountDownRestoredNote(deltaSeconds);
        }

        private TextMeshProUGUI BuildPlayerName(RectTransform root)
        {
            var name = Text.Label(root, "Player", Text.PlayerName(_player), TextStyles.Body);

            // A name is not the game's text, so it shows as it is.
            name.richText = false;
            name.alignment = TextAlignmentOptions.Left;
            name.textWrappingMode = TextWrappingModes.NoWrap;
            name.overflowMode = TextOverflowModes.Ellipsis;
            PlacePlayerName(name);
            return name;
        }

        /// <summary>Places the line of the player's name, which grows to the height of its words.</summary>
        private static void PlacePlayerName(TextMeshProUGUI name)
        {
            ScreenShapes.PlaceLineInDesignFrame(name, 192f, 108f, 892f, 145f);
        }

        /// <summary>
        /// Shows the player's name again when it changed, such as after a new gamertag:
        /// the account reads the gamertag again, and the player's name gives the new one.
        /// </summary>
        private void FollowPlayerName()
        {
            if (_playerName is not { } label)
            {
                return;
            }

            var shown = Text.PlayerName(_player);

            if (string.Equals(label.text, shown, StringComparison.Ordinal))
            {
                return;
            }

            label.text = shown;
            PlacePlayerName(label);
        }

        /// <summary>
        /// Builds the connection line under the player's name. It stays out of the rows, because MonoGame's
        /// menu frame holds only the rows, and an empty line there would push the last row past the frame.
        /// </summary>
        private TextMeshProUGUI BuildConnectionNote(RectTransform root)
        {
            var note = Text.Label(root, "Connection", string.Empty, TextStyles.Body);
            note.color = ScreenColours.Accent;
            note.alignment = TextAlignmentOptions.Left;
            note.textWrappingMode = TextWrappingModes.NoWrap;
            ScreenShapes.PlaceLineInDesignFrame(note, 192f, 150f, 892f, 187f);
            return note;
        }

        private void BuildRows(RectTransform root)
        {
            var rows = ScreenShapes.Child(root, "Rows");
            ScreenShapes.PlaceInDesignFrame(rows, 768f, 540f, 1152f, 1026f);

            var mainArea = ScreenShapes.Area(rows, "Main Rows");
            var joinArea = ScreenShapes.Area(rows, "Join Rows");
            var mainRows = MenuList.VerticalBare(mainArea, this, RowGap);
            var joinRows = MenuList.VerticalBare(joinArea, this, RowGap);

            var hasJoinMatchRow = false;
            var joinNeedsConnection = true;
            MenuRow? joinMatchRow = null;

            for (var i = 0; i < _playModes.Count; i++)
            {
                var mode = _playModes[i];

                if (mode.Group == PlayModeGroup.Join)
                {
                    joinRows.AddButton(mode.Name, () => Choose(mode));
                    joinNeedsConnection &= mode.Connection == PlayModeConnection.Online;

                    // Join Match takes the place of the first way to join.
                    if (!hasJoinMatchRow)
                    {
                        joinMatchRow = mainRows.AddButton(TextId.JoinMatch, ShowJoinRows);
                        hasJoinMatchRow = true;
                    }
                }
                else
                {
                    var row = mainRows.AddButton(mode.Name, () => Choose(mode));

                    if (mode.Connection == PlayModeConnection.Online)
                    {
                        _onlineRows.Add(row);
                    }
                }
            }

            // Join Match needs a connection when every way to join does.
            if (joinMatchRow is not null && joinNeedsConnection)
            {
                _onlineRows.Add(joinMatchRow);
            }

            joinRows.AddButton(TextId.Back, ShowMainRows);

            // The player's records stay on while the device is offline: the history needs no connection, and the
            // leaderboards say themselves why a read failed.
            mainRows.AddButton(TextId.MatchHistory, () => Stack.Push(_screens.MatchHistory(_player)));
            mainRows.AddButton(TextId.Leaderboards, () => Stack.Push(_screens.Leaderboards()));
            mainRows.AddButton(TextId.OptionsControls, () => Stack.Push(ControlsScreen.FullScreen(_options)));
            mainRows.AddButton(TextId.Options, () => Stack.Push(new OptionsScreen(_options)));

            if (_exit.IsOffered)
            {
                mainRows.AddButton(TextId.Quit, () => Stack.Push(QuitQuestion.Ask(Text, _exit)));
            }

            mainArea.gameObject.SetActive(!_showsJoinRows);
            joinArea.gameObject.SetActive(_showsJoinRows);
            _mainArea = mainArea;
            _joinArea = joinArea;
            _mainRows = mainRows;
            _joinRows = joinRows;
        }

        /// <summary>
        /// Turns the online rows off while the device is surely offline, and on again after, and words the first line.
        /// A change that the player sees on the open menu is announced; the state when the menu opens is not.
        /// </summary>
        private void ShowConnection(bool announce)
        {
            _showsOffline = _connectivity.IsSurelyOffline;
            _restoredNoteSeconds = 0f;

            foreach (var row in _onlineRows)
            {
                if (_showsOffline)
                {
                    row.Disable();
                }
                else
                {
                    row.Enable();
                }
            }

            if (_showsOffline)
            {
                SetNote(Text.Words(TextId.MenuNoConnection));
            }
            else if (announce)
            {
                SetNote(Text.Words(TextId.MenuConnectionRestored));
                _restoredNoteSeconds = RestoredNoteSeconds;
            }
            else
            {
                SetNote(string.Empty);
            }
        }

        private void CountDownRestoredNote(float deltaSeconds)
        {
            if (_restoredNoteSeconds <= 0f)
            {
                return;
            }

            _restoredNoteSeconds -= deltaSeconds;

            if (_restoredNoteSeconds <= 0f)
            {
                SetNote(string.Empty);
            }
        }

        private void SetNote(string words)
        {
            if (_connectionNote != null)
            {
                _connectionNote.text = words;
            }
        }

        private void BuildBuildLine(RectTransform root)
        {
            var words = Text.Words(
                TextId.BuildLine,
                TextArgument.Text("build", _build.Value),
                TextArgument.Text("protocol", NetProtocol.VersionString));

            var line = Text.Label(root, "Build", words, TextStyles.Fine);
            line.color = ScreenColours.DisabledText;
            line.alignment = TextAlignmentOptions.Right;
            line.textWrappingMode = TextWrappingModes.NoWrap;

            // At the bottom right corner of the window: MonoGame ends the line
            // 24 from the right edge, with its middle 24 above the bottom edge.
            var rectangle = line.rectTransform;
            rectangle.anchorMin = new Vector2(1f, 0f);
            rectangle.anchorMax = new Vector2(1f, 0f);
            rectangle.pivot = new Vector2(1f, 0.5f);
            rectangle.sizeDelta = new Vector2(BuildLineWidth, BuildLineHeight);
            rectangle.anchoredPosition = new Vector2(-BuildLineRight, BuildLineBottom);
        }

        private void Choose(PlayMode mode)
        {
            if (mode.IsAvailable)
            {
                mode.Start(_player);
                return;
            }

            if (FailureMessages.TryFor(PlatformStatus.Unavailable, out var notInThisBuild))
            {
                // The only choice is Back, and the stack gives the focus back to the row.
                Stack.Push(new FailureNotice(mode.Name, notInThisBuild, _ => { }));
            }
        }

        private void ShowJoinRows()
        {
            _showsJoinRows = true;
            ShowRows();
            _screens.ReportJoinMatchRowsShown();
        }

        private void ShowMainRows()
        {
            _showsJoinRows = false;

            // The main rows show the connection as it is now, without an announcement, as when the menu opens.
            // Before the focus goes to the first row, so it goes to a row that is on.
            ShowConnection(announce: false);
            ShowRows();
        }

        private void ShowRows()
        {
            if (_mainArea == null || _joinArea == null)
            {
                return;
            }

            _mainArea.gameObject.SetActive(!_showsJoinRows);
            _joinArea.gameObject.SetActive(_showsJoinRows);
            FocusFirst();
        }
    }
}
