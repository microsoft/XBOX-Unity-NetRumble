// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Net/WorldMessages.cs at ff49202 (MIT).
#nullable enable

using System;
using System.Numerics;

namespace NetRumble.Core.Objects
{
    /// <summary>
    /// One fragment thrown off by a splitting asteroid, rolled entirely on the authority.
    /// </summary>
    /// <remarks>
    /// Everything random about a split - the id, the tier's texture variation, the launch
    /// angle and the speed - is decided once by the host and shipped verbatim rather than
    /// re-rolled per peer, so a split looks identical on every machine. MonoGame kept this
    /// type with the network messages; the simulation owns it here, so the replication
    /// layer can carry it without the simulation depending on the wire.
    /// </remarks>
    public readonly struct AsteroidFragment : IEquatable<AsteroidFragment>
    {
        public AsteroidFragment(
            int id,
            AsteroidSize size,
            int variation,
            Vector2 position,
            Vector2 velocity,
            float rotation)
        {
            Id = id;
            Size = size;
            Variation = variation;
            Position = position;
            Velocity = velocity;
            Rotation = rotation;
        }

        public int Id { get; }

        public AsteroidSize Size { get; }

        public int Variation { get; }

        public Vector2 Position { get; }

        public Vector2 Velocity { get; }

        public float Rotation { get; }

        public static bool operator ==(AsteroidFragment left, AsteroidFragment right) => left.Equals(right);

        public static bool operator !=(AsteroidFragment left, AsteroidFragment right) => !left.Equals(right);

        public bool Equals(AsteroidFragment other)
            => Id == other.Id
                && Size == other.Size
                && Variation == other.Variation
                && Position.Equals(other.Position)
                && Velocity.Equals(other.Velocity)
                && Rotation.Equals(other.Rotation);

        public override bool Equals(object? obj) => obj is AsteroidFragment other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Id, Size, Variation, Position, Velocity, Rotation);
    }
}
