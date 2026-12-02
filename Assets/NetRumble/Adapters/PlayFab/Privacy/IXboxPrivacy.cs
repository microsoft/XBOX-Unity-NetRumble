using System;
using NetRumble.Adapters.PlayFab.Runtime;
using XUserHandle = Unity.XGamingRuntime.XUserHandle;

namespace NetRumble.Adapters.PlayFab.Privacy
{
    // The Xbox privacy checks of Party chat, through Unity's GDK package. One check reads the mute list and the
    // avoid list, and it checks voice and text separately for a batch of players. One check runs at a time.
    // Its answers arrive on the thread that dispatches the GDK's task queue, and the Party owner reads
    // them in its pump. Each list reply that succeeds counts at once and for the rest of the session,
    // also while the rest of its check runs. ForgetLists drops the lists when the account of the local player changes.
    internal interface IXboxPrivacy
    {
        PrivacyCheckStatus Status
        {
            [HotPath]
            get;
        }

        // The result of the finished check: success, or the first failure of its three calls.
        KitResult CheckResult
        {
            [HotPath]
            get;
        }

        // Changes each time a list reply succeeds: while a check runs, when it finishes,
        // and after its time limit dropped it. It also changes when ForgetLists drops the lists.
        int ListsVersion
        {
            [HotPath]
            get;
        }

        // True while a GDK call that this object started can still call back into it. Thread-safe.
        bool HasPendingCallbacks
        {
            [HotPath]
            get;
        }

        // Reads the user's XUID and creates its Xbox services context. The game must have initialized Xbox services.
        [HotPath]
        KitResult Open(XUserHandle user, out XboxUserId localXboxUserId);

        // Ends the session: drops the running check with all of its replies,
        // forgets the lists, and closes the Xbox services context.
        [HotPath]
        void Close();

        [HotPath]
        KitResult StartCheck(ReadOnlySpan<XboxUserId> players);

        // Reads the answers for voice and text of one player from the finished check.
        // Returns false when the check has no such answers: its call for them failed, or a time limit dropped them.
        // When the check answered for other players only, the player counts as denied.
        [HotPath]
        bool TryReadPermissions(XboxUserId player, out bool voicePermitted, out bool textPermitted);

        // Reads the place of any player on the newest mute list and avoid list of the session.
        // A list that no check of the session could read gives Unknown.
        [HotPath]
        void ReadListMembership(XboxUserId player, out XboxListMembership muteList, out XboxListMembership avoidList);

        // Drops the answers for voice and text. A running check goes on: its list replies still count when they arrive,
        // and its answers for voice and text are dropped.
        [HotPath]
        void Release();

        // Forgets the lists of the session, so each player's place on them is Unknown until a
        // later check reads them again. The list replies of a running check are dropped too,
        // because they can be out of date. The context stays open.
        [HotPath]
        void ForgetLists();
    }
}
