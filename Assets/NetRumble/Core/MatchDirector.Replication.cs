// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/MatchDirector.cs at ff49202 (MIT).
#nullable enable

using System.Numerics;
using NetRumble.Core.Objects;

namespace NetRumble.Core
{
    /// <summary>
    /// The replication part of <see cref="MatchDirector"/>: it connects the world to the
    /// match network, and forwards the world messages that the director decides on.
    /// </summary>
    /// <remarks>
    /// An offline match has no <see cref="Net.IMatchNetwork.WorldChannel"/>, so nothing is
    /// connected and every forward does nothing.
    /// </remarks>
    public sealed partial class MatchDirector
    {
        partial void AttachWorldReplication()
        {
            if (_network.WorldChannel is { } channel)
            {
                World!.AttachReplication(channel);
            }
        }

        partial void DetachWorldReplication() => World?.DetachReplication();

        partial void ReplicateWorldSnapshot() => World?.SendSnapshot();

        partial void ReplicateShipDestroyed(Ship ship) => World?.SendShipDestroyed(ship);

        partial void ReplicateShipRespawned(Ship ship, Vector2 spawnPoint) => World?.SendShipSpawned(ship, spawnPoint);
    }
}
