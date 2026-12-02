#nullable enable

using System;

namespace NetRumble.Core.Objects
{
    /// <summary>How many bodies the authority pools for each kind of projectile.</summary>
    /// <remarks>
    /// The authority sizes its pools once, from the players at setup, as Godot does. It
    /// keeps them whole for the match, also when a player leaves. It reuses each body under
    /// the same id. The layout states these sizes, so a client holds one body for every
    /// projectile id that the authority can use.
    /// </remarks>
    internal readonly struct ProjectilePoolSizes
    {
        /// <exception cref="ArgumentOutOfRangeException">A size is negative.</exception>
        public ProjectilePoolSizes(int lasers, int mines, int rockets)
        {
            Lasers = NonNegative(lasers, nameof(lasers));
            Mines = NonNegative(mines, nameof(mines));
            Rockets = NonNegative(rockets, nameof(rockets));
        }

        public int Lasers { get; }

        public int Mines { get; }

        public int Rockets { get; }

        /// <summary>The bodies in all three pools.</summary>
        public int Total => Lasers + Mines + Rockets;

        /// <summary>The pools for <paramref name="playerCount"/> players.</summary>
        public static ProjectilePoolSizes ForPlayers(int playerCount) => new ProjectilePoolSizes(
            ProjectileRules.MaxLasersPerPlayer * playerCount,
            ProjectileRules.MaxMinesPerPlayer * playerCount,
            ProjectileRules.MaxRocketsPerPlayer * playerCount);

        /// <summary>Whether each pool is no larger than the same pool in <paramref name="limit"/>.</summary>
        public bool FitsWithin(ProjectilePoolSizes limit)
            => Lasers <= limit.Lasers && Mines <= limit.Mines && Rockets <= limit.Rockets;

        private static int NonNegative(int size, string name)
            => size >= 0
                ? size
                : throw new ArgumentOutOfRangeException(
                    name,
                    size,
                    "A projectile pool cannot hold fewer than zero bodies.");
    }
}
