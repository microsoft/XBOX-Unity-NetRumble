using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;

namespace NetRumble.Adapters.PlayFab.Networking
{
    // A part of the PlayFab adapter that reads Party's state changes through the Party owner:
    // the Party network or the player's chat. Party gives its state changes to one reader only,
    // so the owner reads them in its pump and gives each one to the handlers, after its own handling.
    // The owner has one slot for the network and one for the chat, and it calls the network first.
    // The data is valid only during the call. A handler must not throw: it guards each call into game code itself.
    internal interface IPartyStateChangeHandler
    {
        [HotPath]
        void OnStateChange(PARTY_STATE_CHANGE stateChange);

        // The owner cleans Party up right after this call, on every path.
        // Party's handles are still valid now, and Party gives no state change after its cleanup.
        // So the handler clears each custom context that it set in Party now, and the SDK frees its GC handle.
        [HotPath]
        void OnPartyCleaningUp();
    }
}
