// The Party owner's links to the network and the chat: attach, detach, texts, claims and remote chat players.

using System;
using NetRumble.Adapters.PlayFab.Chat;
using NetRumble.Adapters.PlayFab.Privacy;
using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;

namespace NetRumble.Adapters.PlayFab.Networking
{
    public sealed partial class PartyOwner
    {
        // Sends typed text to the remote players whose decision allows text.
        // Party has no permission for sending text, because each send names its recipients (Party.h, lines 2206-2214).
        // When no player may receive the text, the owner sends nothing and returns NoTextRecipient.
        [HotPath]
        internal KitResult SendText(string text)
        {
            PartyOwnerState state = _state.Current;
            if (state == PartyOwnerState.ShuttingDown || state == PartyOwnerState.ShutDown)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            if (state != PartyOwnerState.LocalPlayerReady)
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            if (string.IsNullOrEmpty(text))
            {
                return KitResult.Failure(KitErrorCode.InvalidText);
            }

            if (ChatTextRules.Utf8ByteCount(text) > ChatTextRules.MaxUtf8Bytes)
            {
                return KitResult.Failure(KitErrorCode.TextTooLong);
            }

            KitResult selected = _players.SelectTextRecipients(out PARTY_CHAT_CONTROL_HANDLE[] recipients);
            if (selected.Failed)
            {
                return selected;
            }

            uint error;
            try
            {
                error = PartyCalls.SendText(_localChatControl, recipients, text);
            }
            finally
            {
                _players.ReleaseTextRecipients(recipients);
            }

            return error == PartyCalls.Success
                ? KitResult.Success
                : KitResult.PartyFailure(KitErrorCode.SdkError, error, false);
        }

        // Takes another player's XUID claim from the PlayFab adapter's own messages.
        // The sender is the entity that Party authenticated for the message, never an ID that the message states.
        [HotPath]
        internal KitResult ReceiveXboxIdClaim(in EntityId sender, XboxUserId claimedXboxUserId)
        {
            KitResult allowed = CheckHasSession();
            if (allowed.Failed)
            {
                return allowed;
            }

            if (sender.IsEmpty || claimedXboxUserId.IsEmpty)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            _players.ReceiveXboxIdClaim(sender, claimedXboxUserId);
            UpdateChat();
            return KitResult.Success;
        }

        // The local chat control of the session, or null.
        // The owner keeps one wrapper for each session, so a new wrapper means a new session.
        internal PARTY_CHAT_CONTROL_HANDLE LocalChatControl
        {
            [HotPath]
            get => _localChatControl;
        }

        internal bool IsChatAllowed
        {
            [HotPath]
            get => _chatAllowed;
        }

        internal int RemoteChatPlayerCount
        {
            [HotPath]
            get => _players.Count;
        }

        // True when the local player is ready and a remote player may receive typed text.
        internal bool HasTextRecipient
        {
            [HotPath]
            get => _state.Current == PartyOwnerState.LocalPlayerReady && _players.HasTextRecipient();
        }

        // Takes the player's chat, which reads Party's state changes
        // after the owner and the network. One chat at a time.
        internal KitResult AttachChat(IPartyStateChangeHandler chat)
        {
            KitResult allowed = CheckCanAttach(chat, _chat);
            if (allowed.Failed)
            {
                return allowed;
            }

            _chat = chat;
            return KitResult.Success;
        }

        // Stops giving state changes to the chat. The chat calls it at its shutdown,
        // which comes before the shutdown of the owner.
        internal void DetachChat(IPartyStateChangeHandler chat)
        {
            if (ReferenceEquals(_chat, chat))
            {
                _chat = null;
            }
        }

        // Takes the Party network, which reads Party's state changes after
        // the owner and before the chat. One network feature at a time.
        internal KitResult AttachNetwork(IPartyStateChangeHandler network)
        {
            KitResult allowed = CheckCanAttach(network, _network);
            if (allowed.Failed)
            {
                return allowed;
            }

            _network = network;
            return KitResult.Success;
        }

        // Stops giving state changes to the network.
        // The network calls it when its shutdown has ended, before the shutdown of the owner.
        internal void DetachNetwork(IPartyStateChangeHandler network)
        {
            if (ReferenceEquals(_network, network))
            {
                _network = null;
            }
        }

        // The Party handle of the session, or null when Party is not initialized.
        // The Party network uses it to create and join networks.
        internal PARTY_HANDLE PartyHandle
        {
            [HotPath]
            get => _party;
        }

        // The Party local user of the session, or null.
        // The owner makes one wrapper for each session, so a new wrapper means a new session.
        internal PARTY_LOCAL_USER_HANDLE LocalUser
        {
            [HotPath]
            get => _localUser;
        }

        [HotPath]
        internal RemoteChatPlayer RemoteChatPlayerAt(int index) => _players.At(index);

        // The tracked player of a remote chat control, through the custom context that the owner set, or null.
        [HotPath]
        internal RemoteChatPlayer FindRemoteChatPlayer(PARTY_CHAT_CONTROL_HANDLE chatControl)
        {
            if (chatControl is null || !_contextsTrusted)
            {
                return null;
            }

            uint error = PartyCalls.GetCustomContext(chatControl, out object context);
            return error == PartyCalls.Success ? context as RemoteChatPlayer : null;
        }

        // Allows chat or stops it. Each player decides again at once, and Party's settings follow the decisions.
        [HotPath]
        internal void SetChatAllowed(bool allowed)
        {
            if (_chatAllowed == allowed)
            {
                return;
            }

            _chatAllowed = allowed;
            _players.RequestAllDecisions();
            UpdateChat();
        }

        // Sets the local player's own mute of a remote player's voice. Party's settings follow at once.
        [HotPath]
        internal KitResult SetMutedByPlayer(in EntityId player, bool muted)
        {
            KitResult allowed = CheckHasSession();
            if (allowed.Failed)
            {
                return allowed;
            }

            if (!_players.SetMutedByPlayer(player, muted))
            {
                return KitResult.Failure(KitErrorCode.NotFound);
            }

            UpdateChat();
            return KitResult.Success;
        }

        // Runs the checks of every remote player again, for example after the account of the local player changed.
        [HotPath]
        internal KitResult CheckRemotePlayersAgain()
        {
            KitResult allowed = CheckHasSession();
            if (allowed.Failed)
            {
                return allowed;
            }

            _policy.CheckAgain(_players);
            UpdateChat();
            return KitResult.Success;
        }

        // The networks of the local device. The SDK makes a new array.
        [HotPath]
        internal KitResult GetNetworks(out PARTY_NETWORK_HANDLE[] networks)
        {
            networks = null;
            if (_party is null)
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            uint error = PartyCalls.GetNetworks(_party, out networks);
            return error == PartyCalls.Success
                ? KitResult.Success
                : KitResult.PartyFailure(KitErrorCode.SdkError, error, false);
        }

        private static IXboxPrivacy CreateGdkXboxPrivacy(PartySettings settings)
        {
            if (settings is null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            return new GdkXboxPrivacy(settings.MaxRemoteChatPlayers);
        }
    }
}
