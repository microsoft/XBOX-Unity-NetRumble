// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/PlayerState.cs at ff49202 (MIT).
#nullable enable

using NetRumble.Core.Tuning;

namespace NetRumble.Core
{
    /// <summary>
    /// Per-player lobby and match state, ported from <c>scripts/gameplay/player_state.gd</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="PeerId"/> is the transport's peer id and is the authoritative key used by
    /// the match network.
    /// </para>
    /// <para>
    /// <b>No PlayFab entity id.</b> Nothing in the match ever read it, so it is not
    /// carried here.
    /// </para>
    /// <para>
    /// A row is a plain record of one player that the match network and the director update
    /// in place, so its setters stay public for the network and Unity layers.
    /// </para>
    /// </remarks>
    public sealed class PlayerState
    {
        public string DisplayName { get; set; } = string.Empty;

        /// <summary>XBOX user id; empty for offline play and any build without the GDK.</summary>
        /// <remarks>
        /// <b>NOT authenticated.</b> A modified client can claim someone else's. It is used
        /// only for recent-player reporting; do not treat it as proof of identity.
        /// </remarks>
        public string XboxUserId { get; set; } = string.Empty;

        public int PeerId { get; set; }

        public int ShipColorId { get; set; }

        public int ShipStyleId { get; set; }

        public bool InGame { get; set; }

        public int Score { get; set; }

        public bool IsReady { get; set; }

        /// <summary>Unique id of the ship this player currently controls, 0 when not spawned.</summary>
        public int ShipId { get; set; }

        /// <summary>Local-only; deliberately never replicated.</summary>
        public bool IsLocalPlayer { get; set; }

        /// <summary>
        /// True for an AI practice opponent rather than a person. Local-only: bots exist in
        /// offline practice matches only.
        /// </summary>
        public bool IsBot { get; set; }

        public bool IsValid => !string.IsNullOrEmpty(DisplayName);

        public RgbaColor Color => TuningLibrary.Palette.ColorAt(ShipColorId);
    }
}
