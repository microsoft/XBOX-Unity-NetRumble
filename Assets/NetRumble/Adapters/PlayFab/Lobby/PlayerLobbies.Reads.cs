// The lobby reads: the state, members and properties of a lobby, and the search results.

using System;
using NetRumble.Adapters.PlayFab.Runtime;
using PF = global::PlayFab;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    public sealed partial class PlayerLobbies
    {
        /// <summary>
        /// Gets the information of a lobby: its ID, join code, owner, members, access and lock.
        /// </summary>
        /// <param name="lobby">The handle of the lobby.</param>
        /// <param name="info">The information, or the default value when the query failed.</param>
        /// <returns>
        /// Success. <see cref="KitErrorCode.InvalidHandle"/> when the handle is not valid or its lobby has ended.
        /// <see cref="KitErrorCode.InvalidState"/> before the create or the join has succeeded. A retry may help.
        /// </returns>
        /// <remarks>
        /// The query reads the PlayFab adapter's copy of the lobby, so it allocates nothing.
        /// The copy stays readable while the lobby is <see cref="LobbyState.Leaving"/>.
        /// </remarks>
        [HotPath]
        public KitResult GetInfo(LobbyHandle lobby, out LobbyInfo info)
        {
            info = default;
            KitResult loaded = GetLoadedSlot(lobby, out LobbySlot slot);
            if (loaded.Failed)
            {
                return loaded;
            }

            info = slot.View.ToInfo(slot.LocalMember);
            return KitResult.Success;
        }

        /// <summary>
        /// Gets the entity ID of a member of a lobby.
        /// </summary>
        /// <param name="lobby">The handle of the lobby.</param>
        /// <param name="index">The index of the member, from 0 to <see cref="LobbyInfo.MemberCount"/> minus 1.
        /// Members keep the order in which they joined.</param>
        /// <param name="member">The ID of the member's entity, or the default value when the query failed.</param>
        /// <returns>
        /// The results of <see cref="GetInfo"/>,
        /// and <see cref="KitErrorCode.InvalidArgument"/> for an index outside the members.
        /// </returns>
        [HotPath]
        public KitResult GetMember(LobbyHandle lobby, int index, out EntityId member)
        {
            member = default;
            KitResult loaded = GetLoadedSlot(lobby, out LobbySlot slot);
            return loaded.Failed ? loaded : slot.View.GetMember(index, out member);
        }

        /// <summary>
        /// Gets whether a member of a lobby is connected to the lobby's updates, as PlayFab last reported it.
        /// </summary>
        /// <param name="lobby">The handle of the lobby.</param>
        /// <param name="index">The index of the member, as in <see cref="GetMember"/>.</param>
        /// <param name="isConnected">
        /// True while the member's connection to PlayFab's notification service, which brings each
        /// change of the lobby, is up. False while it is down or not up yet, and when the query failed.
        /// </param>
        /// <returns>The results of <see cref="GetMember"/>.</returns>
        /// <remarks>
        /// A member that is not connected stays a member, but it hears no change of the lobby. While the owner
        /// is not connected, PlayFab can make another member the owner of a lobby with automatic owner migration.
        /// A local member reads as not connected until its connection is up after its create or its join.
        /// Each change of a member's connection raises <see cref="ILobbyListener.OnMemberChanged"/>.
        /// The query reads the PlayFab adapter's copy of the lobby, so it allocates nothing.
        /// </remarks>
        [HotPath]
        public KitResult GetMemberConnection(LobbyHandle lobby, int index, out bool isConnected)
        {
            isConnected = false;
            KitResult loaded = GetLoadedSlot(lobby, out LobbySlot slot);
            return loaded.Failed ? loaded : slot.View.GetMemberConnection(index, out isConnected);
        }

        /// <summary>
        /// Copies the value of a search property of a lobby into a buffer that the game owns.
        /// </summary>
        /// <param name="lobby">The handle of the lobby.</param>
        /// <param name="key">The key, for example <c>string_key3</c>.</param>
        /// <param name="destination">The buffer. It needs room for the whole value.</param>
        /// <param name="charsWritten">The number of characters copied.</param>
        /// <returns>
        /// The results of <see cref="GetInfo"/>. <see cref="KitErrorCode.NotFound"/> when the lobby has
        /// no such property. <see cref="KitErrorCode.BufferTooSmall"/> when the buffer is too small.
        /// Then nothing is copied. For the name key, the results of <see cref="CopyName"/>.
        /// </returns>
        /// <remarks>
        /// The value comes from another player. Treat it as untrusted text.
        /// The name key passes the game's name check, as in <see cref="CopyName"/>.
        /// </remarks>
        [HotPath]
        public KitResult CopySearchProperty(LobbyHandle lobby, string key, Span<char> destination, out int charsWritten)
        {
            charsWritten = 0;
            KitResult loaded = GetLoadedSlot(lobby, out LobbySlot slot);
            if (loaded.Failed)
            {
                return loaded;
            }

            return IsNameKey(key)
                ? CopyCheckedName(slot.View.SearchProperties, destination, out charsWritten)
                : slot.View.SearchProperties.CopyValue(key, destination, out charsWritten);
        }

        /// <summary>
        /// Copies the value of a lobby property into a buffer that the game owns.
        /// Only members can read lobby properties.
        /// </summary>
        /// <param name="lobby">The handle of the lobby.</param>
        /// <param name="key">The key.</param>
        /// <param name="destination">The buffer. It needs room for the whole value.</param>
        /// <param name="charsWritten">The number of characters copied.</param>
        /// <returns>The results of <see cref="CopySearchProperty"/>.</returns>
        /// <remarks>The value comes from another player. Treat it as untrusted text.</remarks>
        [HotPath]
        public KitResult CopyLobbyProperty(LobbyHandle lobby, string key, Span<char> destination, out int charsWritten)
        {
            charsWritten = 0;
            KitResult loaded = GetLoadedSlot(lobby, out LobbySlot slot);
            return loaded.Failed ? loaded : slot.View.LobbyProperties.CopyValue(key, destination, out charsWritten);
        }

        /// <summary>
        /// Copies the value of a member property into a buffer that the game owns.
        /// Only members can read member properties.
        /// </summary>
        /// <param name="lobby">The handle of the lobby.</param>
        /// <param name="member">The ID of the member's entity.</param>
        /// <param name="key">The key, for example <c>party_descriptor</c>.</param>
        /// <param name="destination">The buffer. It needs room for the whole value.</param>
        /// <param name="charsWritten">The number of characters copied.</param>
        /// <returns>
        /// The results of <see cref="CopySearchProperty"/>.
        /// <see cref="KitErrorCode.NotFound"/> also when the member is not in the lobby.
        /// </returns>
        /// <remarks>The value comes from another player. Treat it as untrusted text.</remarks>
        [HotPath]
        public KitResult CopyMemberProperty(
            LobbyHandle lobby,
            in EntityId member,
            string key,
            Span<char> destination,
            out int charsWritten)
        {
            charsWritten = 0;
            KitResult loaded = GetLoadedSlot(lobby, out LobbySlot slot);
            return loaded.Failed ? loaded : slot.View.CopyMemberProperty(in member, key, destination, out charsWritten);
        }

        /// <summary>
        /// Copies the name of a lobby into a buffer that the game owns, after the game's name check allows it.
        /// </summary>
        /// <param name="lobby">The handle of the lobby.</param>
        /// <param name="destination">The buffer. It needs room for the whole name.</param>
        /// <param name="charsWritten">The number of characters copied.</param>
        /// <returns>
        /// The results of <see cref="CopySearchProperty"/>. <see cref="KitErrorCode.FeatureUnavailable"/> when the
        /// settings have no name key. <see cref="KitErrorCode.TextRefused"/> when the game's name check did not allow
        /// the name. A retry may help when the check has not answered yet. <see cref="KitErrorCode.TextCheckFailed"/>
        /// when the game's name check threw an exception. Then nothing is copied.
        /// </returns>
        [HotPath]
        public KitResult CopyName(LobbyHandle lobby, Span<char> destination, out int charsWritten)
        {
            charsWritten = 0;
            KitResult loaded = GetLoadedSlot(lobby, out LobbySlot slot);
            return loaded.Failed ? loaded : CopyCheckedName(slot.View.SearchProperties, destination, out charsWritten);
        }

        /// <summary>
        /// Copies the connection string of a lobby into a buffer that the game owns,
        /// for example for an Xbox invitation or activity.
        /// </summary>
        /// <param name="lobby">The handle of the lobby.</param>
        /// <param name="destination">The buffer. It needs room for the whole connection string.</param>
        /// <param name="charsWritten">The number of characters copied.</param>
        /// <returns>The results of <see cref="CopySearchProperty"/>.</returns>
        /// <remarks>Another player joins the lobby with this string and <see cref="JoinLobby"/>.</remarks>
        [HotPath]
        public KitResult CopyConnectionString(LobbyHandle lobby, Span<char> destination, out int charsWritten)
        {
            charsWritten = 0;
            KitResult loaded = GetLoadedSlot(lobby, out LobbySlot slot);
            return loaded.Failed ? loaded : slot.View.CopyConnectionString(destination, out charsWritten);
        }

        /// <summary>
        /// Gets what the last search found about one lobby.
        /// </summary>
        /// <param name="index">The index of the search result,
        /// from 0 to <see cref="SearchResultCount"/> minus 1.</param>
        /// <param name="summary">The summary, or the default value when the query failed.</param>
        /// <returns>Success, or <see cref="KitErrorCode.InvalidArgument"/> for an index outside the results.</returns>
        [HotPath]
        public KitResult GetSearchResult(int index, out LobbySearchSummary summary)
        {
            summary = default;
            if (index < 0 || index >= _results.Count)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            summary = _results.SummaryAt(index);
            return KitResult.Success;
        }

        /// <summary>
        /// Copies a search property of a lobby that the last search found into a buffer that the game owns.
        /// </summary>
        /// <param name="index">The index of the search result,
        /// from 0 to <see cref="SearchResultCount"/> minus 1.</param>
        /// <param name="key">The key, for example <c>string_key3</c>.</param>
        /// <param name="destination">The buffer. It needs room for the whole value.</param>
        /// <param name="charsWritten">The number of characters copied.</param>
        /// <returns>
        /// The results of <see cref="GetSearchResult"/> and of <see cref="CopySearchProperty"/>.
        /// For the name key, the results of <see cref="CopySearchResultName"/>.
        /// </returns>
        /// <remarks>
        /// The value comes from another player. Treat it as untrusted text. The name key passes the game's name check.
        /// </remarks>
        [HotPath]
        public KitResult CopySearchResultProperty(int index, string key, Span<char> destination, out int charsWritten)
        {
            charsWritten = 0;
            if (index < 0 || index >= _results.Count)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            return IsNameKey(key)
                ? CopyCheckedName(_results.PropertiesAt(index), destination, out charsWritten)
                : _results.PropertiesAt(index).CopyValue(key, destination, out charsWritten);
        }

        /// <summary>
        /// Copies the name of a lobby that the last search found, after the game's name check allows it.
        /// </summary>
        /// <param name="index">The index of the search result,
        /// from 0 to <see cref="SearchResultCount"/> minus 1.</param>
        /// <param name="destination">The buffer. It needs room for the whole name.</param>
        /// <param name="charsWritten">The number of characters copied.</param>
        /// <returns>The results of <see cref="GetSearchResult"/> and of <see cref="CopyName"/>.</returns>
        [HotPath]
        public KitResult CopySearchResultName(int index, Span<char> destination, out int charsWritten)
        {
            charsWritten = 0;
            if (index < 0 || index >= _results.Count)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            return CopyCheckedName(_results.PropertiesAt(index), destination, out charsWritten);
        }

        // Gives the SDK's entity key of another member of a joined lobby,
        // for a group ticket of PlayerMatchmaking. The key comes from the PlayFab adapter's copy of the lobby,
        // so the ticket needs no new string for the member. InvalidArgument for the local player,
        // who is the ticket's own user. NotFound when the member is not in the lobby.
        [HotPath]
        internal KitResult TryGetMemberKey(LobbyHandle lobby, in EntityId member, out PF.PFEntityKey key)
        {
            key = default;
            if (!TryGetSlot(lobby, out LobbySlot slot))
            {
                return KitResult.Failure(KitErrorCode.InvalidHandle);
            }

            if (slot.State != LobbyState.Joined)
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            if (member.IsEmpty || member == slot.LocalMember)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            return slot.View.TryGetMemberKey(in member, out key)
                ? KitResult.Success
                : KitResult.Failure(KitErrorCode.NotFound);
        }
    }
}
