namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// Says why a PlayFab adapter request failed.
    /// </summary>
    /// <remarks>
    /// Each code has fixed description text, a standard HRESULT and a retry hint.
    /// <see cref="KitResult"/> gives them to the game.
    /// </remarks>
    public enum KitErrorCode
    {
        /// <summary>
        /// No error. The request succeeded.
        /// </summary>
        None = 0,

        /// <summary>
        /// An argument is not valid.
        /// </summary>
        InvalidArgument = 1,

        /// <summary>
        /// The request is not allowed in the current state.
        /// </summary>
        InvalidState = 2,

        /// <summary>
        /// A fixed-size pool has no free item. A retry may help when an item comes back.
        /// </summary>
        PoolFull = 3,

        /// <summary>
        /// The operation did not end before its deadline.
        /// </summary>
        TimedOut = 4,

        /// <summary>
        /// The operation was canceled.
        /// </summary>
        Canceled = 5,

        /// <summary>
        /// The operation has already ended, so the request came too late.
        /// </summary>
        OperationEnded = 6,

        /// <summary>
        /// The handle does not refer to a live item. It was released, or it belongs to an older session.
        /// </summary>
        InvalidHandle = 7,

        /// <summary>
        /// The PlayFab adapter is shutting down, or it has shut down.
        /// </summary>
        ShutDown = 8,

        /// <summary>
        /// The text is longer than the type allows.
        /// </summary>
        TextTooLong = 9,

        /// <summary>
        /// The text is empty, or it has a character that the type does not allow.
        /// </summary>
        InvalidText = 10,

        /// <summary>
        /// The caller's buffer is too small for the data. Nothing was copied.
        /// </summary>
        BufferTooSmall = 11,

        /// <summary>
        /// The item is registered already.
        /// </summary>
        AlreadyExists = 12,

        /// <summary>
        /// The item was not found.
        /// </summary>
        NotFound = 13,

        /// <summary>
        /// The PlayFab SDK, Unity's GDK package or the PlayFab service reported an error.
        /// <see cref="KitResult.HResult"/> holds its HRESULT,
        /// or <see cref="KitResult.PartyErrorCode"/> holds the error code of Party.
        /// </summary>
        SdkError = 14,

        /// <summary>
        /// The PlayFab adapter found an internal error. This is a bug in the PlayFab adapter.
        /// </summary>
        InternalError = 15,

        /// <summary>
        /// No player may receive the typed text, so the PlayFab adapter sent nothing.
        /// A retry may help later, for example when a privacy check answers or a player joins.
        /// </summary>
        NoTextRecipient = 16,

        /// <summary>
        /// The feature is off in the settings, the settings lack a value that it needs, or this build cannot use it.
        /// For example, Xbox sign-in needs a build with "Build for GDK" on.
        /// </summary>
        FeatureUnavailable = 17,

        /// <summary>
        /// The lobby has no room for another member. A retry may help when a member leaves.
        /// </summary>
        LobbyFull = 19,

        /// <summary>
        /// The game's text check refused the text, so the PlayFab adapter did not send it or did not show it.
        /// Party chat does not send a refused text, and the lobbies do not send or show a refused lobby name.
        /// A retry of the same text does not help. The player can change the text. A lobby name whose check
        /// has not answered yet gives this code with a retry hint (<see cref="KitResult.RetryMayHelp"/>).
        /// </summary>
        TextRefused = 20,

        /// <summary>
        /// The game's text check threw an exception, so the PlayFab adapter did not send or show the text.
        /// Party chat gives it for a chat text check, and the lobbies give it for a lobby name check.
        /// <see cref="KitResult.HResult"/> holds the HRESULT of the exception.
        /// </summary>
        TextCheckFailed = 21,

        /// <summary>
        /// PlayFab refused the call, because the PlayFab title does not let game clients make it.
        /// An administrator of the title must allow client access to that API in Game Manager.
        /// A retry does not help before then. <see cref="KitResult.HResult"/> holds the
        /// HRESULT of PlayFab, for example <c>E_PF_API_NOT_ENABLED_FOR_GAME_CLIENT_ACCESS</c>.
        /// </summary>
        ClientAccessDenied = 22,

        /// <summary>
        /// The device is offline: the platform's connectivity hint is sure that the device has no network
        /// or no connectivity. A retry may help when the connection comes back. The PlayFab adapter's connectivity
        /// gate gives this code only when the hint is sure, so a wrong hint never locks a player out.
        /// </summary>
        Offline = 23,
    }
}
