// A pilot that flies the local ship of a match in place of the player's input.
#nullable enable

namespace NetRumble.Game.Gameplay
{
    /// <summary>
    /// A pilot that flies the local ship of a match in place of the player's input (<see cref="MatchSession.Pilot"/>).
    /// </summary>
    public interface IShipPilot
    {
        /// <summary>
        /// Sets the local ship's input for one step. The match session calls it once a step,
        /// after the player's input and before the director's tick, while no screen covers the match.
        /// </summary>
        /// <param name="delta">The seconds of the step.</param>
        void Step(float delta);
    }
}