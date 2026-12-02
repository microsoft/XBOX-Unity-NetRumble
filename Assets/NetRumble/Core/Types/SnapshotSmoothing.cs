// How a client eases its bodies toward the host's snapshots, so that they move smoothly.
// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Types/NRConst.cs at ff49202 (MIT).
// Ported from Godot NetRumble world_network_sync.gd.
#nullable enable

using System;

namespace NetRumble.Core
{
    /// <summary>
    /// How a client corrects its bodies toward each snapshot from the host.
    /// </summary>
    /// <remarks>
    /// A lerp, short for linear interpolation, moves a value a fixed fraction of the way to
    /// its target. At each snapshot, a client moves each body that fraction of the way to
    /// the host's state.
    /// </remarks>
    public static class SnapshotSmoothing
    {
        /// <summary>
        /// How much of the snapshot correction to apply per snapshot; the rest is closed by
        /// local dead-reckoning between snapshots, which keeps remote objects smooth.
        /// </summary>
        public const float SnapshotLerp = 0.35f;

        /// <summary>
        /// The local ship is corrected far more gently than remote objects, because the
        /// player is already looking at their own prediction.
        /// </summary>
        public const float LocalSnapshotLerp = 0.12f;

        /// <summary>
        /// Past this much positional error, in pixels, the local prediction is abandoned and
        /// the host's position is taken outright.
        /// </summary>
        public const float LocalSnapshotSnapDistancePixels = 250.0f;

        /// <summary>
        /// How far the local ship's facing may drift from the host's before it is
        /// corrected. 25 degrees, in radians.
        /// </summary>
        public const float LocalSnapshotRotationToleranceRadians = 25.0f * MathF.PI / 180.0f;
    }
}
