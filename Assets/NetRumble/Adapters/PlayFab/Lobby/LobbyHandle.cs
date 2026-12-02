using System;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    /// <summary>
    /// A handle to one lobby of <see cref="PlayerLobbies"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="PlayerLobbies.CreateLobby"/> and the join commands give the handle.
    /// Give it to the queries and the commands of the lobby. The handle stays valid until its lobby ends.
    /// <see cref="ILobbyListener.OnLobbyEnded"/> tells the game when that happens.
    /// After that, <see cref="PlayerLobbies.GetState"/> returns <see cref="LobbyState.None"/> for the handle,
    /// and a later lobby never matches it, because each use of a slot has its own generation.
    /// </para>
    /// <para>
    /// The handle is a small value type, so a copy allocates nothing. The default value matches no lobby.
    /// </para>
    /// </remarks>
    public readonly struct LobbyHandle : IEquatable<LobbyHandle>
    {
        private readonly PlayerLobbies _owner;
        private readonly SlotId _slot;

        internal LobbyHandle(PlayerLobbies owner, SlotId slot)
        {
            _owner = owner;
            _slot = slot;
        }

        internal PlayerLobbies Owner => _owner;

        internal SlotId Slot => _slot;

        /// <summary>
        /// Tells whether two handles are equal.
        /// </summary>
        /// <param name="left">The first handle.</param>
        /// <param name="right">The second handle.</param>
        /// <returns>True when both handles refer to the same lobby.</returns>
        [HotPath]
        public static bool operator ==(LobbyHandle left, LobbyHandle right) => left.Equals(right);

        /// <summary>
        /// Tells whether two handles differ.
        /// </summary>
        /// <param name="left">The first handle.</param>
        /// <param name="right">The second handle.</param>
        /// <returns>True when the handles refer to different lobbies.</returns>
        [HotPath]
        public static bool operator !=(LobbyHandle left, LobbyHandle right) => !left.Equals(right);

        /// <summary>
        /// Tells whether this handle equals another handle.
        /// </summary>
        /// <param name="other">The other handle.</param>
        /// <returns>True when both handles refer to the same lobby.</returns>
        [HotPath]
        public bool Equals(LobbyHandle other) => ReferenceEquals(_owner, other._owner) && _slot.Equals(other._slot);

        /// <summary>
        /// Tells whether this handle equals an object.
        /// </summary>
        /// <param name="obj">The object.</param>
        /// <returns>True when the object is an equal handle.</returns>
        [HotPath]
        public override bool Equals(object obj) => obj is LobbyHandle other && Equals(other);

        /// <summary>
        /// Gets a hash code for the handle.
        /// </summary>
        /// <returns>The hash code.</returns>
        [HotPath]
        public override int GetHashCode() => _slot.GetHashCode();
    }
}
