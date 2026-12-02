// The gate that the host of a Quick Match play session's first match asks: are the chosen players all still here.
// Ported from Godot NetRumble match_director.gd and net_manager.gd.
#nullable enable

namespace NetRumble.Core
{
    /// <summary>
    /// The players that the first match of a Quick Match play session starts with, as the host of
    /// that match asks about them, from their choice until the match runs.
    /// </summary>
    /// <remarks>
    /// <para>
    /// That first match starts only with exactly its chosen players, each one loaded. A chosen
    /// player lost before the match runs cancels the match: it never starts with fewer players. So
    /// the host's <see cref="MatchDirector"/> asks this gate at each step while the players load,
    /// when a player leaves, and again just before the match runs. Then it ends the hold.
    /// </para>
    /// <para>
    /// Every other match has no gate: a match of Practice or of Host Match, and
    /// each later round of a play session. There a player who leaves only leaves.
    /// </para>
    /// <para>
    /// The gate reads its facts again at each question, from the lobby and the network, never from
    /// what it read before. A question allocates nothing, so the director can ask it at each step.
    /// </para>
    /// </remarks>
    public interface IFirstMatchCohort
    {
        /// <summary>
        /// True while the first match holds its chosen players: from their choice until the match runs
        /// or the director reports a loss. A Quick Match that ended first keeps it true and never
        /// intact, so that the match cannot start.
        /// </summary>
        bool IsPending { get; }

        /// <summary>
        /// True when each chosen player is still here, connected and proven, and nobody else is. Allocates nothing.
        /// </summary>
        bool IsIntact();

        /// <summary>
        /// The first match runs with its chosen players. The hold ends: from now on, a player who leaves only leaves.
        /// </summary>
        void Consume();

        /// <summary>
        /// A chosen player was lost before the first match ran,
        /// so the director cancelled the match. The Quick Match ends with that reason.
        /// </summary>
        void Fail();
    }
}
