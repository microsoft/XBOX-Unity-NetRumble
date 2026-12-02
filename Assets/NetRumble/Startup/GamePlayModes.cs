// The play modes of this build, in the order of the main menu's rows.
// Ported from Godot NetRumble main_menu_screen.gd.
#nullable enable

using System;
using NetRumble.Platform.Identity;
using NetRumble.Screens.Menus;
using NetRumble.Text;

namespace NetRumble.Startup
{
    /// <summary>The play modes that the main menu of this build offers.</summary>
    /// <remarks>
    /// The rows follow Godot NetRumble's main menu: Matchmaking, Host Match, Join Match with Join
    /// Friend and Lobby Code, and Practice. Matchmaking starts through the screens of Quick Match,
    /// Host Match and Lobby Code through the screens of Host Match and Join Match, and Join Friend
    /// through the screens of invitations. Practice runs in every build, through the play flow. The
    /// play gate makes every mode, so every mode that starts goes through it, and a mode starts only
    /// for a player whose saves are ready.
    /// </remarks>
    internal static class GamePlayModes
    {
        /// <summary>The Practice mode of this build.</summary>
        /// <param name="gate">The play gate, which starts Practice only for a player with ready saves.</param>
        /// <param name="startPractice">Starts Practice for the signed-in player,
        /// or null when this build cannot.</param>
        public static PlayMode Practice(PlayGate gate, Action<PlatformUser>? startPractice)
            => (gate ?? throw new ArgumentNullException(nameof(gate)))
                .Mode(TextId.Practice, PlayModeGroup.Main, PlayModeConnection.None, startPractice);

        /// <summary>Every play mode of this build, in the order of the rows.</summary>
        /// <param name="gate">The play gate, which makes the modes.</param>
        /// <param name="practice">The Practice mode, from <see cref="Practice"/>.</param>
        /// <param name="quickMatch">Starts Quick Match for the signed-in player.</param>
        /// <param name="hostMatch">Starts Host Match for the signed-in player.</param>
        /// <param name="joinFriend">Shows the list of friends to join for the signed-in player.</param>
        /// <param name="lobbyCode">Starts the join of a match by its code for the signed-in player.</param>
        public static PlayModes Make(
            PlayGate gate,
            PlayMode practice,
            Action<PlatformUser> quickMatch,
            Action<PlatformUser> hostMatch,
            Action<PlatformUser> joinFriend,
            Action<PlatformUser> lobbyCode)
        {
            if (gate is null)
            {
                throw new ArgumentNullException(nameof(gate));
            }

            return new PlayModes(
                gate.Mode(
                    TextId.Matchmaking,
                    PlayModeGroup.Main,
                    PlayModeConnection.Online,
                    quickMatch ?? throw new ArgumentNullException(nameof(quickMatch))),
                gate.Mode(
                    TextId.HostMatch,
                    PlayModeGroup.Main,
                    PlayModeConnection.Online,
                    hostMatch ?? throw new ArgumentNullException(nameof(hostMatch))),
                gate.Mode(
                    TextId.JoinFriend,
                    PlayModeGroup.Join,
                    PlayModeConnection.Online,
                    joinFriend ?? throw new ArgumentNullException(nameof(joinFriend))),
                gate.Mode(
                    TextId.LobbyCode,
                    PlayModeGroup.Join,
                    PlayModeConnection.Online,
                    lobbyCode ?? throw new ArgumentNullException(nameof(lobbyCode))),
                practice ?? throw new ArgumentNullException(nameof(practice)));
        }
    }
}
