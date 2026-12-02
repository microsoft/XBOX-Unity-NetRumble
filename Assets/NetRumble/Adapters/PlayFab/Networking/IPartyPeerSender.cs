// The send of the PlayFab adapter's Party network to one remote player, so the match transport's tests can give a test
// double.

using System;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Networking
{
    /// <summary>The send of the <see cref="PartyNetwork"/> to one remote player.</summary>
    internal interface IPartyPeerSender
    {
        /// <inheritdoc cref="PartyNetwork.SendTo"/>
        [HotPath]
        KitResult SendTo(int peerId, ReadOnlySpan<byte> bytes, PartyMessageDelivery delivery);
    }
}
