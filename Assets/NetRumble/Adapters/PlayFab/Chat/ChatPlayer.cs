using NetRumble.Adapters.PlayFab.Privacy;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Chat
{
    /// <summary>
    /// What the chat knows now about one remote player. <see cref="PlayerChat.GetRemotePlayer"/> gives it.
    /// </summary>
    /// <remarks>
    /// It is a copy. It does not change when the chat changes, so read it again each time that you show it.
    /// </remarks>
    public readonly struct ChatPlayer
    {
        internal ChatPlayer(RemoteChatPlayer player, ChatIndicator indicator)
        {
            Entity = player.Entity;
            XboxIdStatus = player.XboxIdStatus;
            VerifiedXboxUserId = player.TryGetVerifiedXboxUserId(out XboxUserId verified) ? verified : default;
            ChatDecision decision = player.Decision;
            VoiceAllowed = decision.VoiceAllowed;
            TextAllowed = decision.TextAllowed;
            MutedByPlayer = player.MutedByPlayer;
            Indicator = indicator;
        }

        /// <summary>
        /// Gets the PlayFab entity that Party authenticated for the player.
        /// </summary>
        public EntityId Entity { get; }

        /// <summary>
        /// Gets how far the PlayFab adapter is with the player's Xbox ID claim.
        /// </summary>
        public XboxIdStatus XboxIdStatus { get; }

        /// <summary>
        /// Gets the player's Xbox user ID when the PlayFab adapter confirmed the claim, or the default value.
        /// </summary>
        /// <remarks>
        /// Use only this confirmed XUID for a privacy, privilege, profile, report or mute action.
        /// </remarks>
        public XboxUserId VerifiedXboxUserId { get; }

        /// <summary>
        /// Gets a value that is true when the chat rules allow voice with the player, in both directions.
        /// </summary>
        public bool VoiceAllowed { get; }

        /// <summary>
        /// Gets a value that is true when the chat rules allow typed text with the player, in both directions.
        /// </summary>
        public bool TextAllowed { get; }

        /// <summary>
        /// Gets a value that is true when the local player muted the
        /// player's voice with <see cref="PlayerChat.MutePlayer"/>.
        /// </summary>
        public bool MutedByPlayer { get; }

        /// <summary>
        /// Gets the voice state of the player for the local player, as Party gives it for a talking indicator.
        /// </summary>
        public ChatIndicator Indicator { get; }
    }
}
