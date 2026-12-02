using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;

namespace NetRumble.Adapters.PlayFab.Chat
{
    // The remote chat players of the current session in a fixed-size table,
    // and the XUID claims that arrived before the chat control of their player.
    // Use it on the main thread only.
    internal sealed class RemoteChatPlayers
    {
        // The live players are in _players[0 .. _count - 1]. The free items follow them.
        private readonly RemoteChatPlayer[] _players;
        private readonly PendingClaim[] _pendingClaims;

        // Party's send takes an array of exactly the targets, so each count has its own reused array.
        private readonly PARTY_CHAT_CONTROL_HANDLE[][] _textRecipients;
        private int _count;
        private int _nextPendingClaim;
        private int _rosterVersion;

        // Allocates every item and array here, at setup.
        internal RemoteChatPlayers(int capacity)
        {
            _players = new RemoteChatPlayer[capacity];
            for (int index = 0; index < capacity; index++)
            {
                _players[index] = new RemoteChatPlayer();
            }

            _pendingClaims = new PendingClaim[capacity];
            _textRecipients = new PARTY_CHAT_CONTROL_HANDLE[capacity + 1][];
            for (int count = 1; count <= capacity; count++)
            {
                _textRecipients[count] = new PARTY_CHAT_CONTROL_HANDLE[count];
            }
        }

        internal int Count
        {
            [HotPath]
            get => _count;
        }

        // Changes when a player joins or leaves, so that failed checks run again.
        internal int RosterVersion
        {
            [HotPath]
            get => _rosterVersion;
        }

        [HotPath]
        internal RemoteChatPlayer At(int index) => _players[index];

        [HotPath]
        internal KitResult Add(PARTY_CHAT_CONTROL_HANDLE chatControl, in EntityId entity, out RemoteChatPlayer player)
        {
            if (_count == _players.Length)
            {
                player = null;
                return KitResult.Failure(KitErrorCode.PoolFull);
            }

            player = _players[_count];
            _count++;
            player.Attach(chatControl, entity);
            AdoptPendingClaim(player);
            _rosterVersion++;
            return KitResult.Success;
        }

        [HotPath]
        internal void Remove(RemoteChatPlayer player)
        {
            int index = IndexOf(player);
            if (index < 0)
            {
                return;
            }

            _count--;
            _players[index] = _players[_count];
            _players[_count] = player;
            player.Detach();
            _rosterVersion++;
        }

        // Frees every item and drops every pending claim.
        // The caller frees the custom context of each chat control first.
        [HotPath]
        internal void Clear()
        {
            for (int index = 0; index < _count; index++)
            {
                _players[index].Detach();
            }

            _count = 0;
            for (int index = 0; index < _pendingClaims.Length; index++)
            {
                _pendingClaims[index] = default;
            }

            _nextPendingClaim = 0;
            _rosterVersion++;
        }

        // The sender is the entity that Party authenticated for the message that carried the claim.
        [HotPath]
        internal void ReceiveXboxIdClaim(in EntityId sender, XboxUserId claimedXboxUserId)
        {
            bool matched = false;
            for (int index = 0; index < _count; index++)
            {
                RemoteChatPlayer player = _players[index];
                if (player.Entity != sender)
                {
                    continue;
                }

                matched = true;
                if (!player.HasClaimed(claimedXboxUserId))
                {
                    player.Claim(claimedXboxUserId);
                }
            }

            if (!matched)
            {
                StorePendingClaim(sender, claimedXboxUserId);
            }
        }

        [HotPath]
        internal bool TryGetVerifiedXboxUserId(in EntityId entity, out XboxUserId xboxUserId)
        {
            for (int index = 0; index < _count; index++)
            {
                RemoteChatPlayer player = _players[index];
                if (player.Entity == entity && player.TryGetVerifiedXboxUserId(out xboxUserId))
                {
                    return true;
                }
            }

            xboxUserId = default;
            return false;
        }

        // True when a live player has this confirmed XUID.
        [HotPath]
        internal bool HasVerified(XboxUserId xboxUserId)
        {
            for (int index = 0; index < _count; index++)
            {
                if (_players[index].IsVerifiedAs(xboxUserId))
                {
                    return true;
                }
            }

            return false;
        }

        [HotPath]
        internal void RetryFailedChecks()
        {
            for (int index = 0; index < _count; index++)
            {
                _players[index].RetryFailedChecks();
            }
        }

        [HotPath]
        internal void RequestAllDecisions()
        {
            for (int index = 0; index < _count; index++)
            {
                _players[index].RequestDecision();
            }
        }

        // Every claim is checked again, so chat with each player
        // who claimed an XUID stops until the check answers again.
        [HotPath]
        internal void CheckClaimsAgain()
        {
            for (int index = 0; index < _count; index++)
            {
                _players[index].CheckClaimAgain();
            }
        }

        // Sets the local player's own mute of each live player with this entity. False when no live player has it.
        [HotPath]
        internal bool SetMutedByPlayer(in EntityId entity, bool muted)
        {
            bool found = false;
            for (int index = 0; index < _count; index++)
            {
                RemoteChatPlayer player = _players[index];
                if (player.Entity == entity)
                {
                    player.SetMutedByPlayer(muted);
                    found = true;
                }
            }

            return found;
        }

        // True when a live player may receive the local player's typed text.
        [HotPath]
        internal bool HasTextRecipient()
        {
            for (int index = 0; index < _count; index++)
            {
                if (_players[index].Decision.TextAllowed)
                {
                    return true;
                }
            }

            return false;
        }

        // Gives the reused array of the players whose decision allows text. Give it back with ReleaseTextRecipients.
        [HotPath]
        internal KitResult SelectTextRecipients(out PARTY_CHAT_CONTROL_HANDLE[] recipients)
        {
            int recipientCount = 0;
            for (int index = 0; index < _count; index++)
            {
                if (_players[index].Decision.TextAllowed)
                {
                    recipientCount++;
                }
            }

            if (recipientCount == 0)
            {
                recipients = null;
                return KitResult.Failure(KitErrorCode.NoTextRecipient);
            }

            recipients = _textRecipients[recipientCount];
            int next = 0;
            for (int index = 0; index < _count; index++)
            {
                RemoteChatPlayer player = _players[index];
                if (player.Decision.TextAllowed)
                {
                    recipients[next] = player.ChatControl;
                    next++;
                }
            }

            return KitResult.Success;
        }

        // Drops the references, so that the array keeps no chat control that Party destroys later.
        [HotPath]
        internal void ReleaseTextRecipients(PARTY_CHAT_CONTROL_HANDLE[] recipients)
        {
            for (int index = 0; index < recipients.Length; index++)
            {
                recipients[index] = null;
            }
        }

        private int IndexOf(RemoteChatPlayer player)
        {
            for (int index = 0; index < _count; index++)
            {
                if (ReferenceEquals(_players[index], player))
                {
                    return index;
                }
            }

            return -1;
        }

        // A newer claim of the same sender replaces the older one. When every place is in use, the oldest claim goes.
        private void StorePendingClaim(in EntityId sender, XboxUserId claimedXboxUserId)
        {
            for (int index = 0; index < _pendingClaims.Length; index++)
            {
                if (_pendingClaims[index].Sender == sender)
                {
                    _pendingClaims[index] = new PendingClaim(sender, claimedXboxUserId);
                    return;
                }
            }

            _pendingClaims[_nextPendingClaim] = new PendingClaim(sender, claimedXboxUserId);
            _nextPendingClaim = (_nextPendingClaim + 1) % _pendingClaims.Length;
        }

        private void AdoptPendingClaim(RemoteChatPlayer player)
        {
            EntityId entity = player.Entity;
            for (int index = 0; index < _pendingClaims.Length; index++)
            {
                PendingClaim pending = _pendingClaims[index];
                if (!pending.Sender.IsEmpty && pending.Sender == entity)
                {
                    player.Claim(pending.XboxUserId);
                    _pendingClaims[index] = default;
                    return;
                }
            }
        }

        // The default value is a free place.
        private readonly struct PendingClaim
        {
            internal PendingClaim(EntityId sender, XboxUserId xboxUserId)
            {
                Sender = sender;
                XboxUserId = xboxUserId;
            }

            internal EntityId Sender { get; }

            internal XboxUserId XboxUserId { get; }
        }
    }
}
