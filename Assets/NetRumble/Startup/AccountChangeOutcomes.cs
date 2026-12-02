// The outcome lines of changes to the online player's XBOX account and of the game's reactions. Fixed words only.
#nullable enable

using NetRumble.Platform.Identity;
using NetRumble.Screens;

namespace NetRumble.Startup
{
    /// <summary>
    /// Writes the outcome lines of the changes that the system makes to the online player's XBOX account,
    /// and of what the game does about them, through <see cref="OutcomeLog"/>.
    /// </summary>
    /// <remarks>
    /// The online account takes its own steps for a change first, and their lines come first:
    /// the release of the saves, the sign-out of PlayFab, the check of a privilege. Then the game hears of the change,
    /// and these lines come in that order: the change, then the reaction. They name the kind of the change
    /// and the reaction, never the player. The line of a new gamertag counts the characters of the new name,
    /// as the line of the main menu's name does.
    /// </remarks>
    internal static class AccountChangeOutcomes
    {
        private const string Area = "account";

        /// <summary>
        /// The game has heard of a change of the player's account, such as <c>account change signing-out</c>. For a new
        /// gamertag, the line also counts the characters of the name that <paramref name="player"/> has now, such as
        /// <c>account change gamertag-changed characters=12</c>.
        /// </summary>
        /// <param name="player">The signed-in player after the change, or null.</param>
        public static void ChangeTaken(AccountChange change, PlatformUser? player)
        {
            var word = OutcomeLog.WordOf(change.ToString());

            if (change == AccountChange.GamertagChanged && player is not null)
            {
                OutcomeLog.Write(
                    Area,
                    "change",
                    word,
                    OutcomeFact.Count("characters", ScreenText.CharacterCount(player.DisplayName)));
                return;
            }

            OutcomeLog.Write(Area, "change", word);
        }

        /// <summary>
        /// The game has ended the play of the player who signed out, and it shows the sign-in screen with its notice.
        /// </summary>
        public static void ReturnedToSignIn() => OutcomeLog.Write(Area, "reaction", "return-to-sign-in");
    }
}
