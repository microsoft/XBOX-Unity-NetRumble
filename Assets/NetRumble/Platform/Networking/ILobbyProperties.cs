#nullable enable

using System.Diagnostics.CodeAnalysis;

namespace NetRumble.Platform.Networking
{
    /// <summary>
    /// The search properties of one lobby, as the lobby service returns them.
    /// </summary>
    /// <remarks>
    /// NetRumble owns this interface. A lobby adapter over the PlayFab adapter's lobbies will
    /// implement it for a lobby that a search
    /// found, and for a lobby that the player joined from an invitation. Both must be
    /// readable before the Party network connects, because NetRumble refuses a lobby of
    /// another game, or with a missing or different protocol version, at that point
    /// (<c>LobbySearch.Check</c> in NetRumble.Core).
    /// </remarks>
    public interface ILobbyProperties
    {
        /// <summary>
        /// Gets the value of one search property. Returns false when the lobby does not have
        /// the property.
        /// </summary>
        bool TryGetValue(string key, [MaybeNullWhen(false)] out string value);
    }
}
