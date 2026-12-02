// Writes the lines of the player's controller: when the signed-in player loses the last one, and when it returns.
#nullable enable

namespace NetRumble.Startup
{
    /// <summary>
    /// Writes the outcome lines of the presence of the player's controller through <see cref="OutcomeLog"/>,
    /// so that a log reader can judge when the notice "Please reconnect your controller to continue."
    /// shows and when it goes, with no person who watches the screen.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The notice over every screen (<c>ControllerNotice</c>) shows exactly while the presence says
    /// that the player has lost the controller. So the line of the loss says that the notice shows,
    /// and the line of the return says that it goes: a controller came back,
    /// or nobody has lost one any more, because the player signed out or another player signed in.
    /// </para>
    /// <para>
    /// Every build writes the lines, also a release build, and only at a change of the presence, never in a frame.
    /// No line names a device or a player, because the name that the system gives a device can
    /// hold a person's name.
    /// </para>
    /// </remarks>
    internal static class ControllerOutcomes
    {
        private const string Area = "controller";
        private const string Step = "presence";

        /// <summary>Writes the line of a change of the presence of the player's controller.</summary>
        /// <param name="lost">True when the player lost the last controller,
        /// so the notice shows; false when the notice goes.</param>
        public static void PresenceChanged(bool lost) => OutcomeLog.Write(Area, Step, lost ? "lost" : "back");
    }
}
