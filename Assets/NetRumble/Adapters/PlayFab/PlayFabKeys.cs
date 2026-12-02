// The keys of NetRumble's players in the PlayFab adapter: a title player account and its entity ID.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Platform.Networking;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>Turns the PlayFab entity of a player into NetRumble's <see cref="PlayerKey"/>, and back.</summary>
    /// <remarks>
    /// The PlayFab adapter names each player by the ID of the player's title player account.
    /// Every adapter over the PlayFab adapter makes the key in this one place, so a lobby member and a Party peer of
    /// the same player have the same key on every device. The ID names a player: never write it to a log.
    /// </remarks>
    internal static class PlayFabKeys
    {
        /// <summary>The entity type of every player that the PlayFab adapter names: the title player account.</summary>
        public const string EntityType = "title_player_account";

        /// <summary>
        /// The key of a player's entity, or <see cref="PlayerKey.None"/> for an empty entity. It makes one string.
        /// </summary>
        public static PlayerKey Of(in EntityId entity)
            => entity.IsEmpty || !PlayerKey.TryCreate(EntityType, entity.CopyToString(), out var key)
                ? PlayerKey.None
                : key;

        /// <summary>
        /// The entity of a player's key. False for a key of another type, or an ID that is not an entity ID.
        /// </summary>
        public static bool TryGetEntity(PlayerKey player, out EntityId entity)
        {
            entity = default;
            return !player.IsNone
                && player.Type == EntityType
                && EntityId.FromText(player.Id.AsSpan(), out entity).Succeeded;
        }
    }
}
