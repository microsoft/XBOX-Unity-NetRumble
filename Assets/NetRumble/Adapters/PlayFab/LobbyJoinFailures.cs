// The kind of a failed lobby join, from the PlayFab adapter's result and known HRESULT codes, for the game's words.
// Ported from Godot NetRumble party_service.gd.
#nullable enable

using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Platform.Networking;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>
    /// Turns the result of a failed lobby join into the kind that the game words (<see cref="LobbyJoinFailure"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The PlayFab adapter has its own codes for a code that no lobby has (<see cref="KitErrorCode.NotFound"/>)
    /// and for a lobby that had no room at the time of the search (<see cref="KitErrorCode.LobbyFull"/>).
    /// A failure from PlayFab comes as <see cref="KitErrorCode.SdkError"/> with PlayFab's code, and the table below
    /// names the codes that the game words apart. The PlayFab adapter does not tell whether its search or its join gave
    /// the code, so a code outside the table is <see cref="LobbyJoinFailure.Unknown"/>, also when the search failed.
    /// </para>
    /// <para>The caller gives no kind to an answer that worked or that timed out.</para>
    /// </remarks>
    internal static class LobbyJoinFailures
    {
        // Known codes of a failed lobby join, as the unsigned value of their HRESULT.
        private const uint GodotLobbyDoesNotExist = 0x89236226;
        private const uint GodotLobbyNotJoinable = 0x89236227;
        private const uint GodotAlreadyMember = 0x89236225;
        private const uint GodotMaxLobbiesJoined = 0x89236233;
        private const uint GodotMemberBanned = 0x89236232;
        private const uint GodotNotAuthorized = 0x8923620E;
        private const uint GodotEntityNotSignedIn = 0x8923621A;
        private const uint GodotEntityTokenExpired = 0x8923620D;
        private const uint GodotLobbyRateLimit = 0x89236216;
        private const uint GodotRequestRateLimit = 0x8923640D;
        private const uint GodotUnexpectedServiceError = 0x8923620C;
        private const uint GodotUnknownServiceError = 0x89236212;
        private const uint GodotUnexpectedClientStatus = 0x89236409;
        private const uint GodotUnexpectedServerStatus = 0x8923640A;
        private const uint SdkNotAuthorized = 0x89235478;
        private const uint SdkNoEntityToken = 0x89235411;
        private const uint SdkUnknownErrorLegacy = 0x89235420;
        private const uint SdkUnknownError = 0x89235448;
        private const uint SdkInternalServerError = 0x89235485;

        /// <summary>
        /// The kind of a join that the PlayFab adapter refused, or whose operation ended with
        /// <paramref name="result"/>.
        /// </summary>
        public static LobbyJoinFailure Of(KitResult result) => result.Code switch
        {
            KitErrorCode.NotFound => LobbyJoinFailure.NotFound,
            KitErrorCode.LobbyFull => LobbyJoinFailure.Full,
            KitErrorCode.SdkError => OfPlayFabCode(unchecked((uint)result.HResult)),
            _ => LobbyJoinFailure.Unknown,
        };

        /// <summary>
        /// The kind of a search of a code that the PlayFab adapter refused to start. A refusal that a later attempt can
        /// overcome, such as an offline device, is a failed search. A refusal for a moment, <c>InvalidState</c> or
        /// <c>PoolFull</c> with a retry hint (another search that runs, or the PlayFab adapter's load of the library's
        /// file), never comes here: <c>PlayFabLobbies</c> tries the join again in the next update, until its deadline.
        /// </summary>
        public static LobbyJoinFailure OfCodeSearchStart(KitResult result)
            => result.RetryMayHelp ? LobbyJoinFailure.SearchFailed : Of(result);

        private static LobbyJoinFailure OfPlayFabCode(uint code) => code switch
        {
            GodotLobbyDoesNotExist => LobbyJoinFailure.Ended,
            GodotLobbyNotJoinable => LobbyJoinFailure.NotJoinable,
            GodotAlreadyMember => LobbyJoinFailure.AlreadyIn,
            GodotMaxLobbiesJoined => LobbyJoinFailure.InAnotherLobby,
            GodotMemberBanned => LobbyJoinFailure.Banned,
            GodotNotAuthorized => LobbyJoinFailure.NotAllowed,
            SdkNotAuthorized => LobbyJoinFailure.NotAllowed,
            GodotEntityNotSignedIn => LobbyJoinFailure.SignedOut,
            SdkNoEntityToken => LobbyJoinFailure.SignedOut,
            GodotEntityTokenExpired => LobbyJoinFailure.SignedOut,
            GodotLobbyRateLimit => LobbyJoinFailure.Busy,
            GodotRequestRateLimit => LobbyJoinFailure.Busy,
            GodotUnexpectedServiceError => LobbyJoinFailure.ServiceError,
            GodotUnknownServiceError => LobbyJoinFailure.ServiceError,
            GodotUnexpectedClientStatus => LobbyJoinFailure.ServiceError,
            GodotUnexpectedServerStatus => LobbyJoinFailure.ServiceError,
            SdkUnknownErrorLegacy => LobbyJoinFailure.ServiceError,
            SdkUnknownError => LobbyJoinFailure.ServiceError,
            SdkInternalServerError => LobbyJoinFailure.ServiceError,
            _ => LobbyJoinFailure.Unknown,
        };
    }
}
