using System;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Matchmaking
{
    /// <summary>
    /// A handle to one matchmaking ticket of <see cref="PlayerMatchmaking"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="PlayerMatchmaking.CreateTicket"/> and <see cref="PlayerMatchmaking.JoinTicket"/> give the handle.
    /// Give it to the queries and commands of the ticket. The handle stays valid until the next
    /// ticket replaces its ticket. After that, <see cref="PlayerMatchmaking.GetState"/> returns
    /// <see cref="MatchTicketState.None"/> for it, because each use of the ticket's place has its own generation.
    /// </para>
    /// <para>
    /// The handle is a small value type, so a copy allocates nothing. The default value matches no ticket.
    /// </para>
    /// </remarks>
    public readonly struct MatchTicketHandle : IEquatable<MatchTicketHandle>
    {
        private readonly PlayerMatchmaking _owner;
        private readonly SlotId _slot;

        internal MatchTicketHandle(PlayerMatchmaking owner, SlotId slot)
        {
            _owner = owner;
            _slot = slot;
        }

        internal PlayerMatchmaking Owner => _owner;

        internal SlotId Slot => _slot;

        /// <summary>
        /// Tells whether two handles are equal.
        /// </summary>
        /// <param name="left">The first handle.</param>
        /// <param name="right">The second handle.</param>
        /// <returns>True when both handles refer to the same ticket.</returns>
        [HotPath]
        public static bool operator ==(MatchTicketHandle left, MatchTicketHandle right) => left.Equals(right);

        /// <summary>
        /// Tells whether two handles differ.
        /// </summary>
        /// <param name="left">The first handle.</param>
        /// <param name="right">The second handle.</param>
        /// <returns>True when the handles refer to different tickets.</returns>
        [HotPath]
        public static bool operator !=(MatchTicketHandle left, MatchTicketHandle right) => !left.Equals(right);

        /// <summary>
        /// Tells whether this handle equals another handle.
        /// </summary>
        /// <param name="other">The other handle.</param>
        /// <returns>True when both handles refer to the same ticket.</returns>
        [HotPath]
        public bool Equals(MatchTicketHandle other) => ReferenceEquals(_owner, other._owner)
            && _slot.Equals(other._slot);

        /// <summary>
        /// Tells whether this handle equals an object.
        /// </summary>
        /// <param name="obj">The object.</param>
        /// <returns>True when the object is an equal handle.</returns>
        [HotPath]
        public override bool Equals(object obj) => obj is MatchTicketHandle other && Equals(other);

        /// <summary>
        /// Gets a hash code for the handle.
        /// </summary>
        /// <returns>The hash code.</returns>
        [HotPath]
        public override int GetHashCode() => _slot.GetHashCode();
    }
}
