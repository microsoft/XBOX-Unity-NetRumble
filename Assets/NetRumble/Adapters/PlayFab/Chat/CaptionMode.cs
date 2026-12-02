namespace NetRumble.Adapters.PlayFab.Chat
{
    /// <summary>
    /// Whether the <see cref="PlayerChat"/> asks Party for captions of the voices that the local player may hear.
    /// </summary>
    /// <remarks>
    /// Set it with <see cref="PlayerChat.SetCaptionMode"/>.
    /// The chat does not save it, so keep the player's choice in your game's settings.
    /// </remarks>
    public enum CaptionMode
    {
        /// <summary>
        /// No captions. The chat starts with this mode.
        /// </summary>
        Off = 0,

        /// <summary>
        /// Captions of the voice of each remote player whom the local player may hear.
        /// </summary>
        On = 1,

        /// <summary>
        /// Captions when the player's speech-to-text setting of the platform is on.
        /// </summary>
        /// <remarks>
        /// This version cannot read that setting, so this mode turns captions on, as MonoGame NetRumble does.
        /// On Xbox, the GDK gives the setting only through the Party Xbox Live helper
        /// library (<c>PartyXblLocalChatUser::GetAccessibilitySettings</c> in the GDK
        /// header <c>PartyXboxLive.h</c>), and the PlayFab adapter does not use that library.
        /// </remarks>
        PlatformSetting = 2,
    }
}
