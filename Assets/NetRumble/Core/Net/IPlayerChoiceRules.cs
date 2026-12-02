// The host's rules for the choices that each player makes for itself: its Ready and the look of its ship.
// Ported from Godot NetRumble net_manager.gd.
#nullable enable

namespace NetRumble.Core.Net
{
    /// <summary>
    /// The host's rules for the choices that each player makes for itself: its Ready and the look of
    /// its ship. The host of a match network asks them for each such choice of another player.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A choice that a rule refuses changes nothing on the host. The player gets back what the host
    /// holds for it, because its own screen showed the choice already. An unready always counts, so
    /// a player can always take its consent back. The host's own choices do not ask the rules: the
    /// host's game decides them itself.
    /// </para>
    /// <para>
    /// The session that owns the network gives the rules, and they read that session's state. A
    /// network without rules takes every choice.
    /// </para>
    /// </remarks>
    public interface IPlayerChoiceRules
    {
        /// <summary>True when the Ready of the player with this peer ID counts now.</summary>
        bool CountsReady(int peerId);

        /// <summary>True when the player with this peer ID may change the look of its ship now.</summary>
        bool AllowsAppearance(int peerId);
    }
}
