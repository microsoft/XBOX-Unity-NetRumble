// The screens of Quick Match from the main menu: the start of the player's group with its entry checks, and its lobby.
// Ported from Godot NetRumble main_menu_screen.gd.
#nullable enable

using System;
using NetRumble.Core.Matchmaking;
using NetRumble.Platform.Identity;
using NetRumble.Screens.Dialogs;
using NetRumble.Screens.Flow;
using NetRumble.Text;

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// The screens of Quick Match that the main menu opens: the start of the player's group,
    /// with the check of the online permissions and the opening of the group, and the group's lobby once it opened.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The start-up makes it once, and the Matchmaking row starts through it, after the play gate.
    /// As in Godot, a build that cannot run Quick Match says why before any online work,
    /// with the title "Matchmaking Unavailable". Else the start runs the shared online entry and opens the group,
    /// and then the lobby shows, or the words of the start's end. One start runs at a time: its progress screen
    /// covers the menu until the start and its cleanup have ended, so no second choice reaches the menu.
    /// </para>
    /// <para>
    /// The screens write no outcome line. The list tells the start-up when a choice started nothing
    /// (<see cref="NotStarted"/> and <see cref="StartRefused"/>), and Quick Match tells it the rest.
    /// </para>
    /// </remarks>
    public sealed class QuickMatchScreens
    {
        private readonly ScreenStack _stack;
        private readonly PlayFlowRunner _play;
        private readonly OnlinePlayParts? _parts;

        /// <param name="stack">The screens. The start of a group goes on top of the main menu.</param>
        /// <param name="play">The play flow's runner, which shows the group's lobby once the group opened.</param>
        /// <param name="parts">The parts of online play,
        /// or null when this session of the game has no online play.</param>
        public QuickMatchScreens(ScreenStack stack, PlayFlowRunner play, OnlinePlayParts? parts)
        {
            _stack = stack ?? throw new ArgumentNullException(nameof(stack));
            _play = play ?? throw new ArgumentNullException(nameof(play));
            _parts = parts;
        }

        /// <summary>
        /// The player's choice of Quick Match started nothing,
        /// because this session of the game has no online play. Raised on the main thread.
        /// </summary>
        public event Action? NotStarted;

        /// <summary>
        /// The player's choice of Quick Match started nothing, for the refusal. Raised on the main thread.
        /// </summary>
        public event Action<QuickMatchRefusal>? StartRefused;

        public void Update() => _stack.Find<QuickMatchAttemptScreen>()?.Advance();

        /// <summary>
        /// The player chose Matchmaking: shows the start of a new group over the main menu,
        /// or says why Quick Match cannot start. Call it after the play gate.
        /// </summary>
        /// <param name="player">The signed-in player whom the play gate let through.
        /// Quick Match plays for the signed-in player.</param>
        public void QuickMatch(PlatformUser player)
        {
            if (player is null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            if (_parts is null)
            {
                NotStarted?.Invoke();
                _stack.Push(
                    new FailureNotice(
                        TextId.MatchmakingUnavailable,
                        FailureMessages.ForOnlinePlayUnavailable(),
                        _ => { }));
                return;
            }

            // A build without a queue, or with a game mode that does
            // not fit a full group, says why before any online work.
            var refusal = _parts.QuickMatch.Availability;

            if (FailureMessages.TryFor(refusal, out var words))
            {
                ReportRefused(refusal);
                _stack.Push(new FailureNotice(TextId.MatchmakingUnavailable, words, _ => { }));
                return;
            }

            _stack.Push(new QuickMatchAttemptScreen(this, _parts, player));
        }

        /// <summary>Tells the start-up that Quick Match refused a choice, and started nothing.</summary>
        internal void ReportRefused(QuickMatchRefusal refusal) => StartRefused?.Invoke(refusal);

        /// <summary>
        /// Shows the lobby of the group that a start of <paramref name="player"/> opened,
        /// in place of the start's screen <paramref name="first"/>.
        /// </summary>
        internal void ShowLobby(OnlinePlayParts parts, PlatformUser player, Screen first)
            => _play.StartQuickMatch(parts, player, first);
    }
}
