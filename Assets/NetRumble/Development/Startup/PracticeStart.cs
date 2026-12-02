#nullable enable

using NetRumble.Platform.Identity;
using NetRumble.Screens.Flow;

namespace NetRumble.Development.Startup
{
    internal static class PracticeStart
    {
        /// <summary>
        /// Starts Practice as <see cref="PlayFlowRunner.StartPractice"/> does, and then makes the
        /// local player ready in its first lobby, with the lobby's own request, as the ready key does.
        /// So the first match starts with no person at the keys. Only the quick start of the development argument
        /// <c>--practice</c> starts Practice this way. Each later lobby waits for the player, as always.
        /// </summary>
        /// <exception cref="System.InvalidOperationException">A play flow runs already.</exception>
        public static void StartPracticeReady(this PlayFlowRunner play, PlatformUser player)
        {
            play.StartPractice(player);

            // No flow runs when the content did not load: then the failure notice shows, and nothing is ready.
            play.Flow?.ToggleReady();
        }
    }
}