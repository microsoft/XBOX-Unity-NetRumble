// Turns the result of a Party state change into a PlayFab adapter result with Party's error code and a retry hint.
// The Party owner and the Party network share it, so both give the same retry hint for the same result of Party.

using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;

namespace NetRumble.Adapters.PlayFab.Networking
{
    internal static class PartyStateChangeResults
    {
        // A retry may help after the results that Party's header names as worth a later try (Party.h,
        // CreateNewNetwork and ConnectToNetwork, "Retrying on failure").
        // The PlayFab adapter never retries by itself, so a later try is the game's choice.
        [HotPath]
        internal static KitResult ToFailure(PARTY_STATE_CHANGE_RESULT result, uint errorDetail)
        {
            bool retryMayHelp = result
                == PARTY_STATE_CHANGE_RESULT.PARTY_STATE_CHANGE_RESULT_INTERNET_CONNECTIVITY_ERROR
                || result == PARTY_STATE_CHANGE_RESULT.PARTY_STATE_CHANGE_RESULT_PARTY_SERVICE_ERROR
                || result == PARTY_STATE_CHANGE_RESULT.PARTY_STATE_CHANGE_RESULT_NO_SERVERS_AVAILABLE
                || result == PARTY_STATE_CHANGE_RESULT.PARTY_STATE_CHANGE_RESULT_USER_CREATE_NETWORK_THROTTLED
                || result == PARTY_STATE_CHANGE_RESULT.PARTY_STATE_CHANGE_RESULT_NETWORK_LIMIT_REACHED;
            return KitResult.PartyFailure(KitErrorCode.SdkError, errorDetail, retryMayHelp);
        }
    }
}
