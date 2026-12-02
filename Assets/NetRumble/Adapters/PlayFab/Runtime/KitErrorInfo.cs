namespace NetRumble.Adapters.PlayFab.Runtime
{
    // The one table of fixed text, standard HRESULT and retry hint for each error code.
    // A switch keeps the table free of static state and of allocations.
    internal readonly struct KitErrorInfo
    {
        private const int EInvalidArg = unchecked((int)0x80070057);
        private const int ENotValidState = unchecked((int)0x8007139F);
        private const int ENotEnoughQuota = unchecked((int)0x80070718);
        private const int ETimeout = unchecked((int)0x800705B4);
        private const int ECancelled = unchecked((int)0x800704C7);
        private const int EHandle = unchecked((int)0x80070006);
        private const int EShutdownInProgress = unchecked((int)0x8007045B);
        private const int EInsufficientBuffer = unchecked((int)0x8007007A);
        private const int EAlreadyExists = unchecked((int)0x800700B7);
        private const int ENotFound = unchecked((int)0x80070490);
        private const int EFail = unchecked((int)0x80004005);
        private const int EUnexpected = unchecked((int)0x8000FFFF);
        private const int ENotSupported = unchecked((int)0x80070032);
        private const int EAccessDenied = unchecked((int)0x80070005);
        private const int ENetworkUnreachable = unchecked((int)0x800704CF);

        private KitErrorInfo(string description, int hresult, bool retryMayHelp)
        {
            Description = description;
            HResult = hresult;
            RetryMayHelp = retryMayHelp;
        }

        internal string Description { get; }

        internal int HResult { get; }

        internal bool RetryMayHelp { get; }

        internal static KitErrorInfo Of(KitErrorCode code)
        {
            switch (code)
            {
                case KitErrorCode.None:
                    return new KitErrorInfo("The request succeeded.", 0, false);
                case KitErrorCode.InvalidArgument:
                    return new KitErrorInfo("An argument is not valid.", EInvalidArg, false);
                case KitErrorCode.InvalidState:
                    return new KitErrorInfo("The request is not allowed in the current state.", ENotValidState, false);
                case KitErrorCode.PoolFull:
                    return new KitErrorInfo(
                        "The pool is full. Wait for an item to come back, or ask the pool to grow.",
                        ENotEnoughQuota,
                        true);
                case KitErrorCode.TimedOut:
                    return new KitErrorInfo("The operation did not end before its deadline.", ETimeout, true);
                case KitErrorCode.Canceled:
                    return new KitErrorInfo("The operation was canceled.", ECancelled, false);
                case KitErrorCode.OperationEnded:
                    return new KitErrorInfo("The operation has already ended.", ENotValidState, false);
                case KitErrorCode.InvalidHandle:
                    return new KitErrorInfo(
                        "The handle is not valid. It was released, or it belongs to an older session.",
                        EHandle,
                        false);
                case KitErrorCode.ShutDown:
                    return new KitErrorInfo(
                        "The PlayFab adapter is shutting down or has shut down.",
                        EShutdownInProgress,
                        false);
                case KitErrorCode.TextTooLong:
                    return new KitErrorInfo("The text is too long for this type.", EInvalidArg, false);
                case KitErrorCode.InvalidText:
                    return new KitErrorInfo(
                        "The text is empty or has a character that this type does not allow.",
                        EInvalidArg,
                        false);
                case KitErrorCode.BufferTooSmall:
                    return new KitErrorInfo("The buffer is too small for the data.", EInsufficientBuffer, false);
                case KitErrorCode.AlreadyExists:
                    return new KitErrorInfo("The item is already registered.", EAlreadyExists, false);
                case KitErrorCode.NotFound:
                    return new KitErrorInfo("The item was not found.", ENotFound, false);
                case KitErrorCode.SdkError:
                    return new KitErrorInfo(
                        "The PlayFab SDK or the GDK reported an error. "
                            + "The HRESULT or the Party error code holds its code.",
                        EFail,
                        false);
                case KitErrorCode.InternalError:
                    return new KitErrorInfo("The PlayFab adapter found an internal error.", EUnexpected, false);
                case KitErrorCode.NoTextRecipient:
                    return new KitErrorInfo(
                        "No player may receive the text, so nothing was sent. A retry may help later.",
                        ENotFound,
                        true);
                case KitErrorCode.FeatureUnavailable:
                    return new KitErrorInfo(
                        "The feature is off in the settings, or this build cannot use it.",
                        ENotSupported,
                        false);
                case KitErrorCode.LobbyFull:
                    return new KitErrorInfo(
                        "The lobby has no room for another member. A retry may help when a member leaves.",
                        ENotEnoughQuota,
                        true);
                case KitErrorCode.TextRefused:
                    return new KitErrorInfo(
                        "The game's text check refused the text, so nothing was sent or shown.",
                        EAccessDenied,
                        false);
                case KitErrorCode.TextCheckFailed:
                    return new KitErrorInfo(
                        "The game's text check threw an exception, so nothing was sent or shown.",
                        EFail,
                        false);
                case KitErrorCode.ClientAccessDenied:
                    return new KitErrorInfo(
                        "The PlayFab title does not let game clients make this call. Allow it in Game Manager.",
                        EAccessDenied,
                        false);
                case KitErrorCode.Offline:
                    return new KitErrorInfo(
                        "The device is offline. A retry may help when the connection is back.",
                        ENetworkUnreachable,
                        true);
                default:
                    return new KitErrorInfo("The PlayFab adapter does not know this error code.", EUnexpected, false);
            }
        }
    }
}
