// The names of the texts that a player can see. EnglishText gives each name its words.
#nullable enable

namespace NetRumble.Text
{
    /// <summary>
    /// Names the texts that a player can see. <see cref="EnglishText"/> gives each name its
    /// words, and <see cref="TextFormatter"/> fills its placeholders.
    /// </summary>
    /// <remarks>
    /// Screens, the HUD and dialogs show only these texts. The game rules and the adapters
    /// pass values, never words, so the words stay in one table, ready for other languages.
    /// The table does not hold every text of the game yet. Zero is not a text, so an unset
    /// value never shows as one.
    /// </remarks>
    public enum TextId
    {
        // --- Menu choices --------------------------------------------------------

        /// <summary>The play mode that finds other players by matchmaking.</summary>
        Matchmaking = 1,

        /// <summary>The play mode that hosts a match for others to join.</summary>
        HostMatch,

        /// <summary>The main menu's choice that opens the ways to join a match.</summary>
        JoinMatch,

        /// <summary>The way to join the match of a friend.</summary>
        JoinFriend,

        /// <summary>The way to join a match with its lobby code.</summary>
        LobbyCode,

        /// <summary>The play mode of a match against bots.</summary>
        Practice,

        // --- Failed platform calls ----------------------------------------------

        /// <summary>The platform has no identity for NetRumble's title, so it cannot sign a player in.</summary>
        NoPackageIdentity,

        /// <summary>The device is not in the sandbox of NetRumble's title.</summary>
        /// <remarks>Placeholder: <c>{sandbox}</c>, the sandbox to use.</remarks>
        WrongSandbox,

        /// <summary>The account does not have the privilege that the action needs.</summary>
        NoPrivilege,

        /// <summary>The game cannot reach the network or the service.</summary>
        Offline,

        /// <summary>A service did not answer in time.</summary>
        TimedOut,

        /// <summary>A service call failed for another reason.</summary>
        ServiceError,

        /// <summary>The action needs a signed-in player.</summary>
        NotSignedIn,

        /// <summary>This build does not have the feature.</summary>
        NotInThisBuild,

        /// <summary>The game content did not load, so a match cannot start. The log names the file.</summary>
        ContentNotLoaded,

        // --- Join refusals ------------------------------------------------------

        /// <summary>The match has started, so it takes nobody.</summary>
        JoinRefusedMatchInProgress,

        /// <summary>The match holds all the players that its game mode allows.</summary>
        JoinRefusedSessionFull,

        /// <summary>The matchmaking group has started its search.</summary>
        JoinRefusedGroupSearching,

        /// <summary>The arranged or private match is starting or under way.</summary>
        JoinRefusedMatchAlreadyStarted,

        /// <summary>The match publishes no protocol version, so it is older than this build.</summary>
        /// <remarks>Placeholder: <c>{yourVersion}</c>, this build's protocol version.</remarks>
        JoinRefusedOlderVersion,

        /// <summary>The match is on another protocol version, and its build is not known.</summary>
        /// <remarks>
        /// Placeholders: <c>{matchVersion}</c>, the match's protocol version, and
        /// <c>{yourVersion}</c>, this build's protocol version.
        /// </remarks>
        JoinRefusedDifferentVersion,

        /// <summary>The match is on another protocol version, and the host's build is known.</summary>
        /// <remarks>
        /// Placeholders: <c>{matchVersion}</c>, the match's protocol version,
        /// <c>{yourVersion}</c>, this build's protocol version, and <c>{hostBuild}</c>, the
        /// host's build, so that the player can report the refusal.
        /// </remarks>
        JoinRefusedDifferentVersionAndBuild,

        // --- Ended match connections --------------------------------------------

        /// <summary>The host left the match.</summary>
        ConnectionHostLeft,

        /// <summary>This device could not connect to the host.</summary>
        ConnectionCouldNotConnect,

        /// <summary>The match connection was lost.</summary>
        ConnectionLost,

        /// <summary>The network under the match failed.</summary>
        ConnectionFailed,

        /// <summary>This device could not open a network port for the match.</summary>
        ConnectionNoPort,

        // --- Buttons and captions of the screens ---------------------------------

        /// <summary>The caption of the loading screen while its work runs.</summary>
        Loading,

        /// <summary>The caption of the loading screen after the player asked to stop its work.</summary>
        Canceling,

        /// <summary>The button that stops the work of a loading screen, or that says no to a question.</summary>
        Cancel,

        /// <summary>The button that closes a popup whose work has ended, such as a report that went.</summary>
        Close,

        /// <summary>The button that tries a failed action again.</summary>
        Retry,

        /// <summary>The button that goes back to the screen before.</summary>
        Back,

        /// <summary>The button that quits the game, and the title of the question before the game quits.</summary>
        Quit,

        /// <summary>The button that goes back to the main menu.</summary>
        MainMenu,

        /// <summary>The button that says yes to a question.</summary>
        Ok,

        /// <summary>The question before the game quits.</summary>
        QuitQuestion,

        // --- The sign-in screen --------------------------------------------------

        /// <summary>The prompt of the sign-in screen before the sign-in starts.</summary>
        PressAnyKey,

        /// <summary>The sign-in screen's line while the sign-in runs.</summary>
        SigningIn,

        /// <summary>The sign-in screen's line when one step of the sign-in takes long.</summary>
        StillSigningIn,

        /// <summary>The detail when one step of the sign-in takes long.</summary>
        /// <remarks>Placeholder: <c>{step}</c>, the words of the step, such as "Signing in to XBOX".</remarks>
        SignInStepSlow,

        /// <summary>The words of the step in <see cref="SignInStepSlow"/> when the sign-in names no step.</summary>
        SignInStepUnnamed,

        /// <summary>The sign-in screen's line after the sign-in failed.</summary>
        AccountNotReady,

        /// <summary>The sign-in screen's line after the sign-in worked.</summary>
        /// <remarks>Placeholder: <c>{player}</c>, the player's name.</remarks>
        SignedInAs,

        /// <summary>
        /// The sign-in screen's notice after the XBOX account of the signed-in player signed out of the system.
        /// </summary>
        SignedOutOfXbox,

        // --- The steps of a sign-in, one for each step that the screen names ---

        /// <summary>The sign-in has started.</summary>
        SignInStarting,

        /// <summary>The previous sign-in ends first.</summary>
        SignInFinishingPreviousSession,

        /// <summary>The Microsoft GDK starts.</summary>
        SignInStartingGdk,

        /// <summary>The game looks for an XBOX account that is signed in on the device.</summary>
        SignInFindingXboxAccount,

        /// <summary>The game signs in the device's default XBOX account.</summary>
        SignInSigningInToXbox,

        /// <summary>The system's XBOX sign-in screen waits for the player.</summary>
        SignInWaitingForXboxSignIn,

        /// <summary>PlayFab starts.</summary>
        SignInStartingPlayFab,

        /// <summary>The XBOX account signs in to PlayFab.</summary>
        SignInSigningInToPlayFab,

        /// <summary>The game gives the player's gamertag to PlayFab.</summary>
        SignInPublishingGamertag,

        /// <summary>The game prepares the player's saves and reads them.</summary>
        SignInSyncingSaves,

        // --- The main menu -------------------------------------------------------

        /// <summary>
        /// The name of the game, which the menus keep in words as the accessible fallback for their art.
        /// </summary>
        GameTitle,

        /// <summary>The build and the protocol version, at the bottom of the main menu.</summary>
        /// <remarks>
        /// Placeholders: <c>{build}</c>, this build's build ID, and <c>{protocol}</c>, this
        /// build's protocol version. Two players can play together only on the same protocol.
        /// </remarks>
        BuildLine,

        // --- Quick Match: why a group ended ------------------------------------

        /// <summary>A Quick Match ended, and no more exact words fit.</summary>
        QuickMatchEnded,

        /// <summary>This build cannot start Quick Match.</summary>
        QuickMatchEndUnavailable,

        /// <summary>The group did not open in time.</summary>
        QuickMatchEndEntryTimedOut,

        /// <summary>The game mode no longer has the size of a Quick Match group.</summary>
        QuickMatchEndProfileChanged,

        /// <summary>The connection to the lobby was lost.</summary>
        QuickMatchEndLobbyLost,

        /// <summary>The group's owner left, or nobody can reach the owner.</summary>
        QuickMatchEndGroupHostLeft,

        /// <summary>Another member became the group's owner.</summary>
        QuickMatchEndGroupHostChanged,

        /// <summary>The group's owner did not answer.</summary>
        QuickMatchEndGroupHostSilent,

        /// <summary>A match came just as the search stopped, so the group closed.</summary>
        QuickMatchEndMatchAbandoned,

        /// <summary>The join of the match did not work, and the match can have started.</summary>
        QuickMatchEndMatchJoinUnproven,

        /// <summary>The match was full.</summary>
        QuickMatchEndMatchFull,

        /// <summary>The match's host changed before the match began.</summary>
        QuickMatchEndMatchHostChanged,

        /// <summary>The match's host left before the match began.</summary>
        QuickMatchEndMatchHostLeftBeforeStart,

        /// <summary>A player of the match has another version of the game.</summary>
        QuickMatchEndMatchIncompatible,

        /// <summary>A player left before the match began.</summary>
        QuickMatchEndMatchMemberLost,

        /// <summary>The other players did not arrive in time.</summary>
        QuickMatchEndMatchLate,

        /// <summary>The match could not be locked.</summary>
        QuickMatchEndMatchUnsealed,

        /// <summary>The match did not include this player's group.</summary>
        QuickMatchEndMatchMismatch,

        /// <summary>The match's lobby changed in a way that the move does not allow.</summary>
        QuickMatchEndArrangedChanged,

        /// <summary>The player could not mark that it is done with its old group.</summary>
        QuickMatchEndGroupNotRetired,

        /// <summary>The player could not leave the old group's connection.</summary>
        QuickMatchEndOldNetworkNotLeft,

        /// <summary>The first match did not start in time.</summary>
        QuickMatchEndCommitTimedOut,

        /// <summary>The private match of a full group could not start.</summary>
        QuickMatchEndPrivateNotStarted,

        /// <summary>The match's host left after this player was admitted, or nobody can reach the host.</summary>
        QuickMatchEndMatchHostLeft,

        /// <summary>The match's host changed after this player was admitted.</summary>
        QuickMatchEndMatchOwnerChanged,

        /// <summary>The match's host did not come back to the lobby.</summary>
        QuickMatchEndHostDidNotReturn,

        /// <summary>The host of a rematch left, or nobody can reach the host.</summary>
        QuickMatchEndRematchHostLeft,

        /// <summary>The host of a rematch changed before this player could join.</summary>
        QuickMatchEndRematchHostChanged,

        /// <summary>The rematch had already started.</summary>
        QuickMatchEndRematchMoved,

        /// <summary>The multiplayer services restarted to recover, and the Quick Match stopped.</summary>
        QuickMatchEndMultiplayerRecovered,

        // --- Quick Match: why a search or a private start stopped ---------------

        /// <summary>The owner cancelled the search.</summary>
        QuickMatchStopSearchCancelled,

        /// <summary>The players of the group changed during the search.</summary>
        QuickMatchStopGroupChanged,

        /// <summary>The group could not be frozen for the search.</summary>
        QuickMatchStopFreezeFailed,

        /// <summary>A player left the group during the search.</summary>
        QuickMatchStopMemberLeft,

        /// <summary>A player could not join the group's ticket.</summary>
        QuickMatchStopGuestJoinFailed,

        /// <summary>The search found no match in time.</summary>
        QuickMatchStopNoMatch,

        /// <summary>The search could not go on.</summary>
        QuickMatchStopSearchFailed,

        /// <summary>The players of the full group changed during its private start.</summary>
        QuickMatchStopPrivateGroupChanged,

        /// <summary>The private start of the full group failed.</summary>
        QuickMatchStopPrivateStartFailed,

        /// <summary>The owner cancelled the private start.</summary>
        QuickMatchStopPrivateStartCancelled,

        // --- Online entry: earlier online work ----------------------------------

        /// <summary>Earlier online work still owes cleanup, or the multiplayer services restart.</summary>
        OnlineCleanupPending,

        /// <summary>
        /// Earlier online work needs a restart of the multiplayer services, and the game has no limit for one.
        /// </summary>
        OnlineCleanupStuck,

        /// <summary>The multiplayer services could not recover, so online play needs a restart of the game.</summary>
        OnlineRestartRequired,

        // --- Quick Match: why it cannot start -----------------------------------

        /// <summary>A Quick Match group of this player runs already.</summary>
        QuickMatchGroupActive,

        /// <summary>The build has no matchmaking queue.</summary>
        QuickMatchQueueMissing,

        /// <summary>The game mode of Quick Match does not fit a full group.</summary>
        QuickMatchProfileMismatch,

        // --- Invitations into Quick Match lobbies -------------------------------

        /// <summary>The invited lobby does not have the size of a Quick Match group.</summary>
        InviteLobbyGone,

        /// <summary>The invited lobby takes no new players.</summary>
        InviteLobbyLocked,

        /// <summary>The invited lobby names a kind that no invitation can enter.</summary>
        InviteUnknownDestination,

        /// <summary>The invited matched lobby does not take players.</summary>
        InviteArrangedNotAccepting,

        /// <summary>The invited matched lobby does not gather players for a later round.</summary>
        InviteArrangedNotInRematch,

        /// <summary>The invited matched lobby has no owner.</summary>
        InviteArrangedNoOwner,

        /// <summary>A member of the invited matched lobby has marks of another version or of another match.</summary>
        InviteArrangedIncompatible,

        /// <summary>The owner of the invited matched lobby is not connected.</summary>
        InviteArrangedOwnerGone,

        /// <summary>The invited matched lobby changed while the player accepted the invitation.</summary>
        InviteArrangedChanged,

        /// <summary>The invited private match does not take players.</summary>
        InvitePrivateNotAccepting,

        /// <summary>The invited private match does not gather players for a later round.</summary>
        InvitePrivateNotInRematch,

        /// <summary>The invited private match has no owner.</summary>
        InvitePrivateNoOwner,

        /// <summary>A member of the invited private match has marks of another version.</summary>
        InvitePrivateIncompatible,

        /// <summary>The invitation names another session of the private match.</summary>
        InvitePrivateNotCurrent,

        /// <summary>The owner of the invited private match is not connected.</summary>
        InvitePrivateOwnerGone,

        /// <summary>The invited private match changed while the player accepted the invitation.</summary>
        InvitePrivateChanged,

        // --- Online entry: the device's connection -------------------------------

        /// <summary>The device's network is not ready, so online play cannot start.</summary>
        OfflineNoNetwork,

        /// <summary>The device has no connection, so online play cannot start or go on.</summary>
        OfflineNoInternet,

        // --- Online entry: privileges -------------------------------------------

        /// <summary>The account needs a subscription to play online.</summary>
        PrivilegeMultiplayerPurchaseRequired,

        /// <summary>The settings of the account, or of its family group, do not allow online play.</summary>
        PrivilegeMultiplayerRestricted,

        /// <summary>The account is suspended from XBOX services, so it cannot play online.</summary>
        PrivilegeMultiplayerBanned,

        /// <summary>The account cannot play online, for a reason that the platform did not name.</summary>
        PrivilegeMultiplayerOther,

        /// <summary>The account needs a subscription to use voice and text chat.</summary>
        PrivilegeCommunicationsPurchaseRequired,

        /// <summary>The settings of the account, or of its family group, do not allow voice and text chat.</summary>
        PrivilegeCommunicationsRestricted,

        /// <summary>The account is suspended from XBOX services, so it cannot use voice and text chat.</summary>
        PrivilegeCommunicationsBanned,

        /// <summary>The account cannot use voice and text chat, for a reason that the platform did not name.</summary>
        PrivilegeCommunicationsOther,

        /// <summary>
        /// The check of the privilege to play online failed,
        /// so the game does not know whether the account may play online.
        /// </summary>
        PrivilegeMultiplayerCheckFailed,

        /// <summary>
        /// The check of the privilege for voice and text chat failed, so chat is off for the session.
        /// </summary>
        PrivilegeCommunicationsCheckFailed,

        // --- Chat ----------------------------------------------------------------

        /// <summary>A typed text had only white space, or too many characters, so the chat did not send it.</summary>
        /// <remarks>Placeholder: <c>{count}</c>, the most characters of a typed text.</remarks>
        ChatTextLength,

        /// <summary>Typed text is only for an online match.</summary>
        ChatOnlyInMatch,

        /// <summary>Chat is off for the session, and the check of the privilege gave no reason.</summary>
        ChatNotAllowed,

        /// <summary>The local player's chat is in no network now.</summary>
        ChatUnavailable,

        /// <summary>No player may receive a typed text now.</summary>
        ChatNoRecipient,

        /// <summary>The text check refused the typed text.</summary>
        ChatTextRefused,

        /// <summary>The text check gave no answer, so the typed text did not go.</summary>
        ChatTextNotChecked,

        /// <summary>The chat, or what the player may do, changed during the send.</summary>
        ChatChanged,

        /// <summary>The match ended during the send.</summary>
        ChatMatchEnded,

        /// <summary>The send of a typed text failed for another reason.</summary>
        ChatSendFailed,

        /// <summary>
        /// Another online session holds the seat of the shared cleanup, so a new one waits until it ends.
        /// </summary>
        OnlineSessionBusy,

        // --- Host Match and Join Match -------------------------------------------

        /// <summary>The opening of a hosted match did not end within its budget.</summary>
        HostCreateTimedOut,

        /// <summary>The join of a match by its code did not end within its budget.</summary>
        JoinTimedOut,

        /// <summary>The typed code does not have the length of a join code, or holds other characters.</summary>
        /// <remarks>Placeholder: <c>{count}</c>, the characters of a join code.</remarks>
        JoinCodeLength,

        /// <summary>The search of the code worked, and it found no match.</summary>
        /// <remarks>Placeholder: <c>{code}</c>, the code that the player typed.</remarks>
        JoinCodeNotFound,

        /// <summary>The search of the code failed, for a reason that no other text names.</summary>
        JoinSearchFailed,

        /// <summary>The lobby of the code does not exist any more.</summary>
        JoinMatchEnded,

        /// <summary>
        /// The service refused the join, and the game cannot know why: the match can be full or can have
        /// started. Also for the join of an invitation or of a friend.
        /// </summary>
        JoinNotJoinable,

        /// <summary>The player is a member of the match's lobby already.</summary>
        JoinAlreadyIn,

        /// <summary>The player is in as many lobbies as the service allows.</summary>
        JoinInAnotherLobby,

        /// <summary>The match's lobby does not let the player in again.</summary>
        JoinBanned,

        /// <summary>The service does not let the player join the match.</summary>
        JoinNotAllowed,

        /// <summary>The service no longer accepts the player's sign-in.</summary>
        JoinSignedOut,

        /// <summary>The player sent too many requests.</summary>
        JoinBusy,

        /// <summary>The service failed during the join.</summary>
        JoinServiceUnavailable,

        /// <summary>The join failed, and the service's answer names no other reason.</summary>
        JoinFailedUnknown,

        /// <summary>The owner of the match's lobby changed before the host admitted the player.</summary>
        HostChangedBeforeJoin,

        /// <summary>The host left, or its lobby is gone, before it admitted the player.</summary>
        HostLeftBeforeJoin,

        // --- Host Match and Join Match: the end of a session ---------------------

        /// <summary>A guest's host left the session, or nothing proves the host any more.</summary>
        SessionHostLeft,

        /// <summary>The owner of a guest's lobby changed, so the guest left the session.</summary>
        SessionHostChanged,

        /// <summary>The host's lobby is gone, or another member owns it, so the session ended.</summary>
        SessionLobbyLost,

        /// <summary>A lock or an unlock of the host's lobby did not answer in time, so the session ended.</summary>
        SessionLobbyUnconfirmed,

        // --- Host Match and Join Match: the screens -------------------------------

        /// <summary>The title of a notice: Host Match did not start, or its opening failed.</summary>
        CannotHost,

        /// <summary>The title of a notice: the online entry of Lobby Code refused the player.</summary>
        CannotJoin,

        /// <summary>The title of a notice: the join of a match by its code failed.</summary>
        JoinFailed,

        /// <summary>
        /// This session of the game has no online play, because the PlayFab adapter or its multiplayer side did not
        /// start.
        /// </summary>
        OnlinePlayUnavailable,

        /// <summary>The question after Host Match failed: whether to play Practice instead.</summary>
        /// <remarks>Placeholder: <c>{reason}</c>, the words of the failure.</remarks>
        OfferPractice,

        /// <summary>A progress screen: the game creates the hosted match.</summary>
        CreatingMatch,

        /// <summary>A progress screen: the game joins the match of a code.</summary>
        /// <remarks>Placeholder: <c>{code}</c>, the join code that the player typed.</remarks>
        JoiningCode,

        /// <summary>The title of the entry of a join code.</summary>
        EnterJoinCode,

        /// <summary>The button of the entry of a join code that joins the match of the code.</summary>
        Join,

        /// <summary>The faint hint of the empty line of the entry of a join code: the form of a code.</summary>
        JoinCodePlaceholder,

        /// <summary>
        /// The note of the wait for the system keyboard over the entry of a join
        /// code or of a chat message: the player types in the platform's window.
        /// </summary>
        SystemKeyboardWait,

        /// <summary>The title of a notice: the online session of the player ended.</summary>
        Disconnected,

        /// <summary>The title of the host's dialog after a lock of its lobby failed.</summary>
        CouldNotStartMatch,

        /// <summary>The message of the host's dialog after a lock of its lobby failed.</summary>
        /// <remarks>Placeholder: <c>{reason}</c>, why the lock failed.</remarks>
        CouldNotStartMatchMessage,

        /// <summary>The title of the host's dialog after an unlock of its lobby failed.</summary>
        MatchStillClosed,

        /// <summary>The message of the host's dialog after an unlock of its lobby failed.</summary>
        /// <remarks>Placeholder: <c>{reason}</c>, why the unlock failed.</remarks>
        MatchStillClosedMessage,

        /// <summary>The choice that sends a lock or an unlock of the host's lobby again.</summary>
        TryAgain,

        /// <summary>The choice that keeps the host in the lobby after a lock that failed.</summary>
        StayInLobby,

        /// <summary>A lock or an unlock of the host's lobby gave no answer in time, with nothing in flight.</summary>
        LobbyChangeNotConfirmed,

        /// <summary>The match service refused a lock or an unlock of the host's lobby.</summary>
        LobbyChangeRefused,

        /// <summary>
        /// The neutral label of another player of an online session, until XBOX services confirm the player's gamertag.
        /// </summary>
        /// <remarks>
        /// Placeholder: <c>{number}</c>, the player's place among the players of the session, from 1.
        /// </remarks>
        PlayerLabel,

        // --- Host Match and Join Match: the chat and the player's actions -------

        /// <summary>
        /// The line under the online lobby while the player may chat:
        /// the bumpers, the ready key, the voice key and Back.
        /// </summary>
        /// <remarks>
        /// Placeholders: <c>{customize}</c>, <c>{roster}</c>, <c>{ready}</c>,
        /// <c>{voice}</c> and <c>{leave}</c>, the prompts of the keys; <c>{toggle}</c>,
        /// what the voice key does now: <see cref="Mute"/> or <see cref="Unmute"/>.
        /// </remarks>
        LobbyHintVoice,

        /// <summary>What the voice key does while the microphone is on.</summary>
        Mute,

        /// <summary>What the voice key does while the microphone is muted.</summary>
        Unmute,

        /// <summary>The title of the player's actions when the player has no name to show.</summary>
        PlayerActionsTitle,

        /// <summary>The action that mutes another player's voice.</summary>
        MutePlayer,

        /// <summary>The action that unmutes another player's voice.</summary>
        UnmutePlayer,

        /// <summary>The player's actions offer nothing for this player.</summary>
        NothingToDoForPlayer,

        LeaderboardProfileChecking,
        LeaderboardProfileMissing,
        LeaderboardProfileUnconfirmed,
        LeaderboardProfilesUnavailable,

        /// <summary>The action that opens the reasons of a report of another player.</summary>
        ReportPlayer,

        /// <summary>The action that opens the platform's profile card of another player.</summary>
        ViewProfile,

        /// <summary>The title of the reasons of a report, and of the report while it goes.</summary>
        /// <remarks>Placeholder: <c>{player}</c>, the name of the reported player.</remarks>
        ReportPlayerTitle,

        /// <summary>The reason of a report: the player's voice chat was abusive.</summary>
        ReportReasonAbusiveVoice,

        /// <summary>The reason of a report: the player's typed messages were inappropriate.</summary>
        ReportReasonInappropriateMessages,

        /// <summary>The reason of a report: the player's behavior was unsporting.</summary>
        ReportReasonUnsportingBehavior,

        /// <summary>The reason of a report: the player cheated.</summary>
        ReportReasonCheating,

        /// <summary>A report goes to the platform.</summary>
        SendingReport,

        /// <summary>The platform took a report.</summary>
        ReportSent,

        /// <summary>A report did not reach the platform.</summary>
        ReportNotSent,

        /// <summary>The title of the entry of a chat message.</summary>
        ChatMessage,

        /// <summary>The faint hint of the empty line of the entry of a chat message.</summary>
        ChatPlaceholder,

        /// <summary>The button of the entry of a chat message that sends it.</summary>
        Send,

        /// <summary>The title of the notice when the chat entry cannot open.</summary>
        ChatUnavailableTitle,

        /// <summary>The title of the notice when a chat message did not go.</summary>
        MessageNotSent,

        /// <summary>A row of the chat log of a match.</summary>
        /// <remarks>Placeholders: <c>{sender}</c>, the sender's name; <c>{text}</c>, the sender's text.</remarks>
        ChatLine,

        /// <summary>A row of the captions over a match: a phrase of another player's voice.</summary>
        /// <remarks>Placeholders: <c>{speaker}</c>, the speaker's name; <c>{text}</c>, the phrase.</remarks>
        CaptionLine,

        /// <summary>
        /// The notice that the captions of the voice chat are not available:
        /// a row of the captions over a match, and a note under their setting in the options.
        /// </summary>
        CaptionsUnavailable,

        // --- Invitations and Join Friend ------------------------------------------

        /// <summary>
        /// A kept invitation waited for its whole time, and its last wait was not for earlier online work.
        /// </summary>
        InviteExpired,

        /// <summary>
        /// The friend's match cannot be joined: the look-up of the friend's
        /// activity found no match, or the lobby of the invitation is not there.
        /// </summary>
        InviteMatchUnavailable,

        /// <summary>The prompt of the sign-in screen while an invitation waits for the sign-in.</summary>
        InviteSignInPrompt,

        /// <summary>
        /// The question when an invitation that the player has not accepted yet arrives while a play runs. Its title is
        /// <see cref="JoinMatch"/>, and its buttons are <see cref="Ok"/> and <see cref="Cancel"/>.
        /// </summary>
        InviteLeaveQuestion,

        /// <summary>A progress screen: the online entry checks the privileges of the account.</summary>
        CheckingOnlinePermissions,

        /// <summary>
        /// The progress screen of an invitation: the game reads the friend's activity to find the match.
        /// </summary>
        FindingFriendsMatch,

        /// <summary>A progress screen: the game joins the match.</summary>
        JoiningMatch,

        /// <summary>A progress screen: the game waits until earlier online work has ended.</summary>
        CleaningUpMatch,

        /// <summary>The list of Join Friend reads the activities of the player's friends.</summary>
        FriendListLoading,

        /// <summary>The list of Join Friend found no friend in a match that the player can join.</summary>
        FriendListEmpty,

        /// <summary>A row of the list of Join Friend, for a match whose activity gives its size.</summary>
        /// <remarks>
        /// Placeholders: <c>{player}</c>, the friend's name; <c>{current}</c> and <c>{max}</c>, the players
        /// in the match now and at most. A match whose activity gives no size shows the friend's name alone.
        /// </remarks>
        FriendListRow,

        /// <summary>The choice that reads a list again.</summary>
        Refresh,

        /// <summary>The choice of the list of Join Friend that opens the list of the friends' profile cards.</summary>
        ViewFriendProfile,

        /// <summary>The title of the list of the friends whose profile card the player can open.</summary>
        FriendProfilesTitle,

        /// <summary>The list of the friends' profile cards has no friend.</summary>
        FriendProfilesEmpty,

        // --- The platform flows --------------------------------------------------

        /// <summary>The title of the notice after a resume, when the suspend ended a match.</summary>
        MatchEnded,

        /// <summary>The notice after a resume, when the suspend ended a match.</summary>
        MatchLeftAtSuspend,

        /// <summary>The main menu's note while the device is surely offline: the online rows are off.</summary>
        MenuNoConnection,

        /// <summary>The main menu's note for a moment after the device is online again.</summary>
        MenuConnectionRestored,

        /// <summary>The title of the notice over every screen while the player has lost the controller.</summary>
        ControllerDisconnected,

        /// <summary>The notice over every screen while the player has lost the controller.</summary>
        ReconnectController,

        // --- The lobby -------------------------------------------------------------

        /// <summary>The title of the lobby's panel that picks the ship.</summary>
        LobbyShipTitle,

        /// <summary>The title of the lobby's panel that picks the ship's colour.</summary>
        LobbyColorTitle,

        /// <summary>The title of the lobby's panel that names the game mode.</summary>
        LobbyGameTypeTitle,

        /// <summary>The title of the lobby's panel of rules.</summary>
        LobbyRulesTitle,

        /// <summary>The title of the lobby's panel that shows the join code of a hosted match.</summary>
        LobbyJoinCodeTitle,

        /// <summary>The title of the lobby's panel that picks the number of bots in Practice.</summary>
        LobbyOpponentsTitle,

        /// <summary>The title of the lobby's roster.</summary>
        LobbyRosterTitle,

        /// <summary>The name of the game mode Deathmatch, the only mode.</summary>
        Deathmatch,

        /// <summary>The line of the rules panel that names the score that wins.</summary>
        /// <remarks>Placeholder: <c>{score}</c>, the score.</remarks>
        LobbyScoreToWin,

        /// <summary>The line of the rules panel that names the time limit.</summary>
        /// <remarks>Placeholder: <c>{minutes}</c>, the limit in whole minutes.</remarks>
        LobbyTimeLimit,

        /// <summary>The line of the rules panel that names the number of players.</summary>
        /// <remarks>Placeholder: <c>{count}</c>, the number of players.</remarks>
        LobbyPlayerCount,

        /// <summary>The number of bots in Practice when there is none.</summary>
        LobbyNoOpponents,

        /// <summary>A whole number on its own, such as a number of bots, a score or a second of a countdown.</summary>
        /// <remarks>Placeholder: <c>{number}</c>, the number.</remarks>
        WholeNumber,

        /// <summary>The button that takes one bot away in Practice.</summary>
        LobbyFewerOpponents,

        /// <summary>The button that adds one bot in Practice.</summary>
        LobbyMoreOpponents,

        /// <summary>An empty slot of the roster.</summary>
        LobbyEmptySlot,

        /// <summary>The local player's row of the roster.</summary>
        /// <remarks>Placeholder: <c>{player}</c>, the name that the row shows for the player.</remarks>
        LobbyLocalPlayer,

        /// <summary>The local player is not ready yet.</summary>
        LobbyPressReady,

        /// <summary>In Practice, the local player is ready, and the match starts.</summary>
        LobbyStartingPractice,

        /// <summary>A hosted match waits for a second player.</summary>
        LobbyWaitingForPlayers,

        /// <summary>A hosted match waits until every player is ready.</summary>
        LobbyWaitingForReady,

        /// <summary>Every player of a hosted match is ready, and the match starts.</summary>
        LobbyStartingMatch,

        /// <summary>The host closes the match to new players before the match starts.</summary>
        LobbyClosing,

        /// <summary>The host opens the match to new players again.</summary>
        LobbyReopening,

        /// <summary>The match takes no new players.</summary>
        LobbyClosed,

        /// <summary>The host could not start the match, and Ready tries again.</summary>
        LobbyStartFailed,

        /// <summary>The match starts after a countdown.</summary>
        /// <remarks>Placeholder: <c>{seconds}</c>, the whole seconds left.</remarks>
        LobbyCountdown,

        /// <summary>
        /// The line at the bottom of the lobby that names the controls of Customize, Roster, Ready and Leave.
        /// </summary>
        /// <remarks>
        /// Placeholders: <c>{customize}</c>, <c>{roster}</c>,
        /// <c>{ready}</c> and <c>{leave}</c>, each the prompt of a control.
        /// </remarks>
        LobbyHint,

        /// <summary>A key of the keyboard in a prompt.</summary>
        /// <remarks>Placeholder: <c>{key}</c>, the name of the key.</remarks>
        KeyPrompt,

        /// <summary>The title of the question before the player leaves a match.</summary>
        LeaveMatch,

        /// <summary>The question before the player leaves a match.</summary>
        LeaveMatchQuestion,

        // --- Quick Match: the start, the lobby and its questions ----------------------

        /// <summary>The title of the notice when this session of the game cannot run Quick Match.</summary>
        MatchmakingUnavailable,

        /// <summary>The title of the notice when a start of Quick Match ended before its group's lobby.</summary>
        CannotStartMatchmaking,

        /// <summary>The progress of a start of Quick Match while its group's lobby and network open.</summary>
        OpeningGroup,

        /// <summary>Quick Match: the group's lobby and network open.</summary>
        LobbyGroupOpening,

        /// <summary>Quick Match: a player who joined the group waits for the state of the group's owner.</summary>
        LobbyGroupJoining,

        /// <summary>Quick Match: the local player is not ready, and the group searches once everyone is.</summary>
        LobbyPressReadyToSearch,

        /// <summary>
        /// Quick Match: the group is full, so it starts a private match without a search once everyone is ready.
        /// </summary>
        LobbyGroupFull,

        /// <summary>Quick Match: the last search ended, and Ready searches again.</summary>
        LobbySearchEnded,

        /// <summary>Quick Match: the last private start ended, and Ready searches for a match.</summary>
        LobbyPrivateNotStarted,

        /// <summary>Quick Match: the local player is ready, and the group waits for its other players.</summary>
        LobbyWaitingForGroup,

        /// <summary>Quick Match: the group gets ready for its search.</summary>
        LobbyFreezing,

        /// <summary>Quick Match: the search of the group starts.</summary>
        LobbyStartingSearch,

        /// <summary>Quick Match: the group searches for a match.</summary>
        /// <remarks>
        /// Placeholders: <c>{fewest}</c> and <c>{most}</c>, the fewest and the most players of a match, whole numbers.
        /// </remarks>
        LobbySearching,

        /// <summary>Quick Match: the owner cancels the search.</summary>
        LobbyCancellingSearch,

        /// <summary>Quick Match: the service has not answered the cancel yet, and the player can leave.</summary>
        LobbyStillCancellingSearch,

        /// <summary>Quick Match: the group gathers again after its search or its private start stopped.</summary>
        LobbyReturningToGroup,

        /// <summary>Quick Match: the group could not gather again; Ready tries again, and Back leaves.</summary>
        LobbyGroupNotReopened,

        /// <summary>Quick Match: the full group starts its private match.</summary>
        LobbyStartingPrivateMatch,

        /// <summary>Quick Match: the search found a match, and the players move into it.</summary>
        LobbyMatchFound,

        /// <summary>Quick Match: the player leaves the group.</summary>
        LobbyLeavingGroup,

        /// <summary>Quick Match: the cleanup of the group failed, so online play needs a restart of the game.</summary>
        LobbyCleanupFailed,

        /// <summary>
        /// Quick Match: a later round waits for the host of the play session to come back to the lobby.
        /// </summary>
        LobbyWaitingForHost,

        /// <summary>The title of the notice that says why the group's last search stopped.</summary>
        SearchEnded,

        /// <summary>The title of the notice that says why the full group's last private start stopped.</summary>
        PrivateMatchNotStarted,

        /// <summary>The title of the question before the group's owner cancels the search.</summary>
        CancelSearch,

        /// <summary>The question before the group's owner cancels the search.</summary>
        CancelSearchQuestion,

        /// <summary>
        /// The title of the question before the group's owner cancels the start of the private match.
        /// </summary>
        CancelPrivateMatch,

        /// <summary>The question before the group's owner cancels the start of the private match.</summary>
        CancelPrivateMatchQuestion,

        /// <summary>The title of the question before the player leaves a Quick Match group.</summary>
        LeaveGroup,

        /// <summary>The question before the player leaves a Quick Match group.</summary>
        LeaveGroupQuestion,

        /// <summary>
        /// The players line of a Quick Match group that searches:
        /// the group's players and the size of the match that it looks for.
        /// </summary>
        LobbyPlayersGroupSearch,

        /// <summary>The players line of a full Quick Match group, which plays a private match of its own.</summary>
        LobbyPlayersGroupPrivate,

        /// <summary>
        /// The players line of a Quick Match's play session: its players, out of the places of its lobby.
        /// </summary>
        LobbyPlayersOf,

        /// <summary>
        /// The players line of a Quick Match's first match, once its host chose the players that it starts with.
        /// </summary>
        LobbyPlayersStartingWith,

        // --- The match -------------------------------------------------------------

        /// <summary>The local player's score in a match.</summary>
        /// <remarks>Placeholder: <c>{score}</c>, a whole number.</remarks>
        HudScore,

        /// <summary>The time left in a match, as minutes and seconds.</summary>
        /// <remarks>Placeholders: <c>{minutes}</c>, a whole number, and <c>{seconds}</c>, always two digits.</remarks>
        HudClock,

        /// <summary>The line while the players of a match load.</summary>
        /// <remarks>Placeholders: <c>{loaded}</c> and <c>{total}</c>, whole numbers.</remarks>
        HudWaitingForPlayers,

        /// <summary>The weapon line of the local ship.</summary>
        /// <remarks>Placeholder: <c>{weapon}</c>, the weapon with its ammunition.</remarks>
        HudWeapon,

        /// <summary>The weapon line while the local ship is not in play.</summary>
        HudNoWeapon,

        /// <summary>A weapon with the ammunition that it has left.</summary>
        /// <remarks>Placeholders: <c>{weapon}</c>, the weapon's name, and <c>{ammo}</c>, a whole number.</remarks>
        HudWeaponAmmo,

        /// <summary>
        /// A buff that runs on the ship, with the seconds that it has left, in the line of the buffs.
        /// </summary>
        /// <remarks>Placeholders: <c>{buff}</c>, the buff's short name, and <c>{seconds}</c>, a whole number.</remarks>
        HudBuffTimer,

        /// <summary>The reminder of the controls at the bottom of the screen when a match starts.</summary>
        /// <remarks>
        /// Placeholders: <c>{fly}</c>, <c>{aim}</c>, <c>{mine}</c>, <c>{chat}</c> and <c>{menu}</c>, the prompts of the
        /// controls, as rich text.
        /// </remarks>
        MatchControlsHint,

        /// <summary>The keys that fly the ship, in the reminder of the controls.</summary>
        MatchControlsFlyKeys,

        /// <summary>The keys that aim and fire, in the reminder of the controls.</summary>
        MatchControlsAimKeys,

        /// <summary>The gamepad control that flies the ship, in the reminder of the controls.</summary>
        MatchControlsFlyStick,

        /// <summary>The gamepad control that aims and fires, in the reminder of the controls.</summary>
        MatchControlsAimStick,

        /// <summary>The name of a weapon.</summary>
        WeaponLaser,

        /// <summary>The name of a weapon.</summary>
        WeaponDoubleLaser,

        /// <summary>The name of a weapon.</summary>
        WeaponTripleLaser,

        /// <summary>The name of a weapon.</summary>
        WeaponRocket,

        /// <summary>The name of a weapon.</summary>
        WeaponQuadLaser,

        /// <summary>The name of a weapon.</summary>
        WeaponSpreadShot,

        /// <summary>The name of a weapon.</summary>
        WeaponScatterGun,

        /// <summary>The name of a weapon.</summary>
        WeaponBeamLance,

        /// <summary>The name of a weapon.</summary>
        WeaponPulseBeam,

        /// <summary>The name of a weapon.</summary>
        WeaponHomingMissile,

        /// <summary>The name of a weapon.</summary>
        WeaponSwarmMissiles,

        /// <summary>The name of a weapon.</summary>
        WeaponPlasmaCannon,

        /// <summary>The name of a weapon.</summary>
        WeaponRailgun,

        /// <summary>The name of a weapon.</summary>
        WeaponShotgun,

        /// <summary>The name of a weapon.</summary>
        WeaponFlakBurst,

        /// <summary>The name of a weapon.</summary>
        WeaponRicochetGun,

        /// <summary>The name of a weapon.</summary>
        WeaponChainLightning,

        /// <summary>The name of a weapon.</summary>
        WeaponVulcan,

        /// <summary>The name of a weapon.</summary>
        WeaponNovaBurst,

        /// <summary>The name of a weapon.</summary>
        WeaponSeekerMines,

        /// <summary>The name of a buff.</summary>
        BuffRapidFire,

        /// <summary>The name of a buff.</summary>
        BuffAfterburner,

        /// <summary>The name of a buff.</summary>
        BuffCloak,

        /// <summary>The name of a buff.</summary>
        BuffDoubleDamage,

        /// <summary>The name of a buff.</summary>
        BuffOvershield,

        /// <summary>The name of a buff.</summary>
        BuffRegeneration,

        /// <summary>The name of a buff.</summary>
        BuffQuickCharge,

        /// <summary>The name of a buff.</summary>
        BuffMultiShot,

        /// <summary>The name of a buff.</summary>
        BuffRicochet,

        /// <summary>The name of a buff.</summary>
        BuffVampiric,

        /// <summary>The title of the results of a match that ended.</summary>
        MatchComplete,

        /// <summary>One line of the results: a player's place, name and score.</summary>
        /// <remarks>
        /// Placeholders: <c>{placement}</c> and <c>{score}</c>, whole numbers, and <c>{player}</c>, the player's name.
        /// </remarks>
        MatchResultLine,

        /// <summary>The results of a match that ended with no standings.</summary>
        MatchNoStandings,

        /// <summary>The results of a match that ended because every other player left.</summary>
        /// <remarks>Placeholder: <c>{standings}</c>, the lines of the results.</remarks>
        MatchEveryoneElseLeft,

        /// <summary>The title of the notice of a match that did not start.</summary>
        MatchCanceled,

        /// <summary>The notice of a match that did not start because a player did not load.</summary>
        MatchCanceledMessage,

        /// <summary>The title of the game menu over a match.</summary>
        GameMenuTitle,

        /// <summary>The row of the game menu that closes it and goes back to the match.</summary>
        Resume,

        // --- The match history and the leaderboards --------------------------------

        /// <summary>The main menu's row of the match history, and the title of its screen.</summary>
        MatchHistory,

        /// <summary>The note of the match history before the player's first match.</summary>
        MatchHistoryEmpty,

        /// <summary>The note of the match history when the player's saves are not ready, so it cannot show.</summary>
        MatchHistoryNotReady,

        /// <summary>The note of the match history when its save could not be read.</summary>
        MatchHistoryNotRead,

        /// <summary>The part of a row of the match history with the player's score.</summary>
        /// <remarks>Placeholder: <c>{score}</c>, a whole number.</remarks>
        MatchHistoryScore,

        /// <summary>The part of a row of the match history with the player's place.</summary>
        /// <remarks>
        /// Placeholders: <c>{placement}</c>, the place, and <c>{players}</c>, the number of players with a place.
        /// </remarks>
        MatchHistoryPlacement,

        /// <summary>
        /// What goes between the parts of a row of the match history: its date, game mode, score and place.
        /// </summary>
        MatchHistoryPartSeparator,

        /// <summary>The main menu's row of the leaderboards, and the title of its screen.</summary>
        Leaderboards,

        /// <summary>The note of the leaderboards while their read runs.</summary>
        LeaderboardsLoading,

        /// <summary>One row of the leaderboards.</summary>
        /// <remarks>
        /// Placeholders: <c>{rank}</c>, the place, <c>{player}</c>,
        /// the player's name, and <c>{score}</c>, a whole number.
        /// </remarks>
        LeaderboardRow,

        /// <summary>
        /// The name that a row of the leaderboards shows when the leaderboard gives the player no name of its own.
        /// </summary>
        LeaderboardUnknownPlayer,

        /// <summary>The note of the leaderboards when the read worked and the leaderboard has no entry.</summary>
        LeaderboardEmpty,

        /// <summary>The notice of the leaderboards about the player's last score submission, above the rows.</summary>
        /// <remarks>Placeholder: <c>{submission}</c>, the words of the submission's state.</remarks>
        LeaderboardLastSubmission,

        /// <summary>
        /// The last score submission waits, or the game checks the player's best score, or the post runs.
        /// </summary>
        /// <remarks>Placeholder: <c>{score}</c>, a whole number.</remarks>
        LeaderboardSubmissionPending,

        /// <summary>The leaderboard took the last score submission. A read can take a moment to show it.</summary>
        /// <remarks>Placeholder: <c>{score}</c>, a whole number.</remarks>
        LeaderboardSubmissionSubmitted,

        /// <summary>
        /// The last score submission was not higher than the player's best score, so the game did not post it.
        /// </summary>
        /// <remarks>Placeholders: <c>{score}</c> and <c>{best}</c>, whole numbers.</remarks>
        LeaderboardSubmissionNotHigher,

        /// <summary>The last score submission did not reach the leaderboard.</summary>
        /// <remarks>Placeholder: <c>{score}</c>, a whole number.</remarks>
        LeaderboardSubmissionFailed,

        // --- The options -------------------------------------------------------------

        /// <summary>The row of the main menu and of the game menu that opens the options.</summary>
        Options,

        OptionsTitle,

        /// <summary>The note of the options while the player's saves are not ready, so no setting can change.</summary>
        OptionsNeedSignIn,

        /// <summary>The heading of the settings of the window.</summary>
        OptionsGraphics,

        /// <summary>The heading of the volumes.</summary>
        OptionsAudio,

        /// <summary>The heading of the settings of a match.</summary>
        OptionsGameplay,

        /// <summary>The heading of the accessibility settings.</summary>
        OptionsAccessibility,

        /// <summary>The heading of the controls that a player can change.</summary>
        OptionsControls,

        /// <summary>The setting of full screen or a window.</summary>
        OptionsFullscreen,

        /// <summary>The setting of the master volume.</summary>
        OptionsMasterVolume,

        /// <summary>The setting of the music volume.</summary>
        OptionsMusicVolume,

        /// <summary>The setting of the volume of the sound effects.</summary>
        OptionsEffectsVolume,

        /// <summary>The setting of the volume of the voice chat.</summary>
        OptionsVoiceChatVolume,

        /// <summary>The setting of how often a pickup drops.</summary>
        OptionsPowerUpFrequency,

        /// <summary>The setting of the roster over a match.</summary>
        OptionsShowRosterOverlay,

        /// <summary>The setting of the captions of the voice chat in a match.</summary>
        OptionsVoiceChatTranscription,

        /// <summary>The value of a setting that is off.</summary>
        OptionOff,

        /// <summary>The value of a setting that is on.</summary>
        OptionOn,

        /// <summary>
        /// The value of the caption setting that follows the player's speech-to-text setting of the platform.
        /// </summary>
        OptionPlatformDefault,

        /// <summary>The value of a volume.</summary>
        /// <remarks>Placeholder: <c>{percent}</c>, a whole number from 0 to 100.</remarks>
        OptionPercent,

        /// <summary>The value of the power-up frequency: the time between two drops.</summary>
        /// <remarks>Placeholder: <c>{seconds}</c>, a whole number of seconds.</remarks>
        OptionPowerUpInterval,

        /// <summary>The arrow on the left of a value: left makes it less, or goes to the one before.</summary>
        OptionLess,

        /// <summary>The arrow on the right of a value: right makes it more, or goes to the next one.</summary>
        OptionMore,

        /// <summary>The control that flies the ship up.</summary>
        ControlMoveUp,

        /// <summary>The control that flies the ship down.</summary>
        ControlMoveDown,

        /// <summary>The control that flies the ship left.</summary>
        ControlMoveLeft,

        /// <summary>The control that flies the ship right.</summary>
        ControlMoveRight,

        /// <summary>The control that aims and fires up.</summary>
        ControlFireUp,

        /// <summary>The control that aims and fires down.</summary>
        ControlFireDown,

        /// <summary>The control that aims and fires left.</summary>
        ControlFireLeft,

        /// <summary>The control that aims and fires right.</summary>
        ControlFireRight,

        /// <summary>The control that drops a mine.</summary>
        ControlDeployMine,

        /// <summary>The control that opens the game menu in a match.</summary>
        ControlGameMenu,

        /// <summary>The control of the voice chat.</summary>
        ControlVoiceChat,

        /// <summary>The control that aims and fires at the pointer while it is held.</summary>
        ControlAimAtPointer,

        /// <summary>The control that makes the player ready in the lobby, or not ready.</summary>
        ControlToggleReady,

        /// <summary>The value of a control: its key or mouse button, and its gamepad control.</summary>
        /// <remarks>Placeholders: <c>{keyboard}</c> and <c>{gamepad}</c>, the names of the bound controls.</remarks>
        ControlBindingPair,

        /// <summary>The name in place of a binding that a control does not have on a device.</summary>
        ControlNoBinding,

        /// <summary>The row of the options that gives every control its default binding again.</summary>
        ControlsReset,

        /// <summary>
        /// The title of the notice while a control waits for its new binding, and of the notice of a refused one.
        /// </summary>
        RebindTitle,

        /// <summary>The notice while a control waits for its new key or mouse button.</summary>
        /// <remarks>Placeholder: <c>{control}</c>, the name of the control.</remarks>
        RebindKeyboardPrompt,

        /// <summary>The notice while a control waits for its new gamepad control.</summary>
        /// <remarks>Placeholder: <c>{control}</c>, the name of the control.</remarks>
        RebindGamepadPrompt,

        /// <summary>The notice of a new binding that another control already uses.</summary>
        /// <remarks>Placeholder: <c>{control}</c>, the name of the other control.</remarks>
        RebindTaken,

        RebindReservedForOptions,

        // --- The saves ------------------------------------------------------------

        /// <summary>The title of the notice of a write of the player's saves that failed.</summary>
        SaveFailedTitle,

        /// <summary>The notice of a write of the player's saves that failed. The changes stay in the game.</summary>
        SaveFailed,

        OptionsHint,
        OptionsChangeKeys,
        OptionsChangeGamepad,
        PackageIdentityWarningTitle,
        PackageIdentityWarningMessage,
        UnregisteredCopyTitle,
        UnregisteredCopyMessage,
    }
}
