// Whether a guest of a hosted match may trust peer 1 as its host: the lobby's owner, as the join pinned it.
// Ported from Godot NetRumble net_manager.gd.
#nullable enable

using System;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Online
{
    /// <summary>What a guest knows now about its host.</summary>
    /// <remarks>Zero is not a verdict, so an unset value never reads as one.</remarks>
    internal enum HostVerdict : byte
    {
        /// <summary>
        /// Peer 1 is the pinned host, and the lobby still shows it as its owner.
        /// Once the session started, also when the lobby can prove nothing new about the host:
        /// it cannot be read, or, while a match runs, it shows another owner or none.
        /// </summary>
        Proven = 1,

        /// <summary>
        /// Before the session starts: the network does not know the key of peer 1 yet, or the lobby
        /// shows no owner yet.
        /// </summary>
        Pending = 2,

        /// <summary>
        /// The lobby shows another owner, or peer 1 is another player. After the session started, a
        /// lobby that shows no owner has lost its host too.
        /// </summary>
        OwnerChanged = 3,

        /// <summary>
        /// Nothing proves the host any more: the lobby is gone, and the session had not started, or peer 1 is gone too.
        /// </summary>
        Lost = 4,
    }

    /// <summary>How far a guest is, for the judgement of its host.</summary>
    /// <remarks>Zero is not a stage, so an unset value never reads as one.</remarks>
    internal enum GuestStage : byte
    {
        /// <summary>
        /// The opening: the join has not proven the host yet, so facts that are still on their way are pending.
        /// </summary>
        Opening = 1,

        /// <summary>
        /// The session started, and the guest is in its lobby, where the host locks and unlocks each match.
        /// </summary>
        Lobby = 2,

        /// <summary>The session started, and a match runs over Party, or the guest reads its results.</summary>
        Match = 3,
    }

    /// <summary>
    /// Whether a guest of a hosted match may trust peer 1 as its host. The join pins the owner of the
    /// lobby that it joined. Peer 1 counts as the host only while its authenticated key is that owner,
    /// and while the lobby still shows that owner.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The lobby of a hosted match has automatic owner migration, so the service can give the lobby to
    /// another member. That member cannot lock or unlock the match, and it is not peer 1. So a change of
    /// the owner ends a guest's session in its lobby. While a match runs, the match goes on over Party,
    /// and nobody locks or unlocks the lobby until the players are back in it. The service moves the
    /// owner when the host's connection to the lobby's notifications drops, also while the host still
    /// runs the match. So while a match runs, another owner, or none, ends nothing as long as
    /// peer 1 is still the pinned host, and the session judges the lobby again when the guest is back in it.
    /// </para>
    /// <para>
    /// Before the guest's session starts, the facts can still be on their way: a key that the network
    /// does not know yet, or a lobby that shows no owner yet, is pending, and the join's budget bounds
    /// the wait. The opening proves the host before the session starts. From then on, a lobby with no
    /// owner has lost its host, and a guest whose own lobby is lost goes on only while peer 1 is still
    /// the pinned host: the match runs over Party, and the lobby only proved who the host is. A guest
    /// whose session has not started has nothing to go on with.
    /// </para>
    /// <para>
    /// The authority keeps the pinned owner and judges the facts. It calls no service: the guest reads
    /// the lobby and the peer's key, and gives them to <see cref="Judge"/>.
    /// </para>
    /// </remarks>
    internal sealed class HostAuthority
    {
        /// <param name="pinnedOwner">The lobby's owner when the guest joined.</param>
        /// <exception cref="ArgumentException">The owner is <see cref="PlayerKey.None"/>.</exception>
        public HostAuthority(PlayerKey pinnedOwner)
        {
            if (pinnedOwner.IsNone)
            {
                throw new ArgumentException("A guest pins the owner that its lobby shows.", nameof(pinnedOwner));
            }

            PinnedOwner = pinnedOwner;
        }

        /// <summary>The owner that the join pinned: the host. Never write it to a log.</summary>
        public PlayerKey PinnedOwner { get; }

        /// <summary>Judges the host now, and says which check decided.</summary>
        /// <param name="lobbyReadable">True while the guest can read its lobby.</param>
        /// <param name="lobbyOwner">The lobby's owner now, or <see cref="PlayerKey.None"/>.</param>
        /// <param name="hostKeyKnown">True when the network knows the authenticated key of peer 1.</param>
        /// <param name="hostKey">The authenticated key of peer 1, when it is known.</param>
        /// <param name="stage">How far the guest is: its opening, or its session, in the lobby or in a match.</param>
        /// <param name="check">The check that decided the verdict.</param>
        public HostVerdict Judge(
            bool lobbyReadable,
            PlayerKey lobbyOwner,
            bool hostKeyKnown,
            PlayerKey hostKey,
            GuestStage stage,
            out HostCheck check)
        {
            var sessionStarted = stage != GuestStage.Opening;
            if (!lobbyReadable)
            {
                // The lobby can prove nothing new. A started session goes on only under the host that it proved.
                if (!sessionStarted || !hostKeyKnown)
                {
                    check = hostKeyKnown ? HostCheck.LobbyUnread : HostCheck.HostKeyUnknown;
                    return HostVerdict.Lost;
                }

                check = hostKey == PinnedOwner ? HostCheck.LobbyUnread : HostCheck.HostKeyChanged;
                return hostKey == PinnedOwner ? HostVerdict.Proven : HostVerdict.OwnerChanged;
            }

            if (lobbyOwner != PinnedOwner && stage == GuestStage.Match && hostKeyKnown && hostKey == PinnedOwner)
            {
                // The match runs over Party under the host that the lobby proved.
                // The lobby's owner moved, or is not chosen yet.
                check = HostCheck.OwnerMovedInMatch;
                return HostVerdict.Proven;
            }

            if (lobbyOwner.IsNone)
            {
                check = HostCheck.OwnerNone;
                return sessionStarted ? HostVerdict.OwnerChanged : HostVerdict.Pending;
            }

            if (lobbyOwner != PinnedOwner)
            {
                check = HostCheck.OwnerChanged;
                return HostVerdict.OwnerChanged;
            }

            if (!hostKeyKnown)
            {
                check = HostCheck.HostKeyUnknown;
                return sessionStarted ? HostVerdict.Lost : HostVerdict.Pending;
            }

            check = hostKey == PinnedOwner ? HostCheck.Proven : HostCheck.HostKeyChanged;
            return hostKey == PinnedOwner ? HostVerdict.Proven : HostVerdict.OwnerChanged;
        }
    }
}
