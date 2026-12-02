using NetRumble.Adapters.PlayFab.Chat;
using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;

namespace NetRumble.Adapters.PlayFab.Privacy
{
    // The chat rules of a session with Xbox users.
    internal interface IChatPolicy
    {
        // The local player's XUID, which the PlayFab adapter's own messages carry
        // to the other players as a claim. Empty without an Xbox user.
        XboxUserId LocalXboxUserId
        {
            [HotPath]
            get;
        }

        [HotPath]
        void SelectVoiceDevices(PARTY_CHAT_CONTROL_HANDLE localChatControl, out uint inputError, out uint outputError);

        // Moves the checks forward. When an answer can change decisions, it asks the players to decide again.
        [HotPath]
        void Update(RemoteChatPlayers players, MonotonicTime now);

        [HotPath]
        ChatDecision Decide(RemoteChatPlayer player);

        // Drops every answer of the session and runs the checks of every remote player again, for example after
        // the account of the local player changed. Chat with each player stays off until the new checks answer.
        [HotPath]
        void CheckAgain(RemoteChatPlayers players);

        // Drops the running checks and closes what the session opened.
        [HotPath]
        void End();
    }
}
