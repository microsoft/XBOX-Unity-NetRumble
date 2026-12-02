// The base of the play flow's screens, such as the lobby and the match: each shows the flow's state again on a change.
#nullable enable

using System;

namespace NetRumble.Screens.Flow
{
    /// <summary>The base of a screen that shows a state of the play flow, such as the lobby or the match.</summary>
    /// <remarks>
    /// The screen reads the flow and sends it the player's requests. It never shows another play
    /// screen itself: the flow's runner shows the screen that the flow's state asks for, and calls
    /// <see cref="ShowFlow"/> when the flow changes while this screen stays.
    /// </remarks>
    internal abstract class PlayFlowScreen : Screen
    {
        /// <param name="flow">The flow that the screen shows.</param>
        protected PlayFlowScreen(PlayFlow flow)
        {
            Flow = flow ?? throw new ArgumentNullException(nameof(flow));
        }

        /// <summary>The flow that this screen shows.</summary>
        protected PlayFlow Flow { get; }

        /// <summary>Shows the flow's state again, after the flow changed.</summary>
        internal abstract void ShowFlow();
    }
}
