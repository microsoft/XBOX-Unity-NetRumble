// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Tuning/PlayerPalette.cs at ff49202 (MIT).
#nullable enable

using System;
using System.Collections.Generic;

namespace NetRumble.Core.Tuning
{
    /// <summary>
    /// The selectable ship tints and their display names, ported from
    /// <c>scripts/gameplay/tuning/player_palette.gd</c>.
    /// </summary>
    /// <remarks>
    /// <see cref="Colors"/> and <see cref="Names"/> are parallel lists; keep them the same
    /// length. Instances are immutable.
    /// </remarks>
    public sealed class PlayerPalette
    {
        public IReadOnlyList<RgbaColor> Colors { get; init; } = Array.Empty<RgbaColor>();

        public IReadOnlyList<string> Names { get; init; } = Array.Empty<string>();

        /// <summary>Number of selectable ship colours.</summary>
        public int Size => Colors.Count;

        /// <summary>
        /// Colour for an id, wrapping out-of-range ids so a stale saved colour id can never
        /// crash the game. Uses Godot <c>posmod</c> semantics, so negative ids wrap.
        /// </summary>
        public RgbaColor ColorAt(int index)
            => Colors.Count == 0 ? RgbaColor.White : Colors[PosMod(index, Colors.Count)];

        /// <summary>Display name for an id, wrapping as <see cref="ColorAt"/> does.</summary>
        public string NameAt(int index)
            => Names.Count == 0 ? string.Empty : Names[PosMod(index, Names.Count)];

        private static int PosMod(int value, int modulus) => ((value % modulus) + modulus) % modulus;
    }
}
