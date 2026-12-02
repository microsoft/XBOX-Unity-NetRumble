// How long each online step may take, such as hosting or joining a match, before the game stops waiting.
// Ported from Godot NetRumble nr_const.gd, party_service.gd, net_manager.gd, main.gd and invite_router.gd;
// the limits of a chat send and of a report are the PlayFab adapter's, the limit of a gamer picture is MonoGame
// NetRumble's (GamerPictureCache.cs), and the limit of a privilege window is new.
#nullable enable

namespace NetRumble.Core
{
    /// <summary>
    /// The time budgets of the online steps: how long the game waits for each one.
    /// </summary>
    public static class OnlineTimeBudgets
    {
        /// <summary>
        /// Budget to establish a match: host it, or join it by code. Absolute, not renewed at
        /// each step of the flow.
        /// </summary>
        public const float MatchEstablishmentSeconds = 45.0f;

        /// <summary>Budget to clean up after a match, also absolute.</summary>
        public const float MatchCleanupSeconds = 15.0f;

        /// <summary>Budget to join a match by code: the same as <see cref="MatchEstablishmentSeconds"/>.</summary>
        public const float JoinCodeTimeoutSeconds = MatchEstablishmentSeconds;

        /// <summary>
        /// Budget for each wait on a lobby's Party descriptor, which Party finishes after it
        /// creates the network. The start-up gives it to the Party networks: a guest's join waits
        /// this long for the host's descriptor in the lobby, inside the join's own budget.
        /// </summary>
        public const float DescriptorWaitSeconds = 20.0f;

        /// <summary>
        /// Budget for each lock and each unlock of a hosted match's lobby: the host waits this long for
        /// the service to confirm that the lobby takes no new players, or takes them again.
        /// </summary>
        public const float LobbyLockSeconds = 15.0f;

        /// <summary>
        /// How long the device must stay offline before an online match ends. A short
        /// drop does not end a match.
        /// </summary>
        public const float ConnectivityGraceSeconds = 8.0f;

        /// <summary>
        /// Budget for the whole shutdown when the title closes. Platform calls still running
        /// after it do not hold the exit.
        /// </summary>
        public const float ShutdownDrainSeconds = 8.0f;

        /// <summary>
        /// Budget for one send of typed text: the text check of XBOX services, then the send. Godot
        /// NetRumble gives the send no limit. This is the default limit of the PlayFab adapter's text check
        /// (<c>PlayerChatSettings.DefaultTextCheckTimeoutSeconds</c>). The chat adapter gives the PlayFab
        /// adapter this value, so the limit has one source.
        /// </summary>
        public const float ChatSendSeconds = 10.0f;

        /// <summary>
        /// The limit of each wait for the platform's window of a privilege, which the player answers: five
        /// minutes, the same limit as the window of the save sync at sign-in. Godot NetRumble waits for the
        /// window with no limit. The start-up gives this value to <see cref="Online.PrivilegeStep"/>. At the
        /// limit, the step gives the window back, and the first denial stands.
        /// </summary>
        public const float PrivilegeWindowSeconds = 300.0f;

        /// <summary>
        /// The longest wait of an invitation that the game keeps until it can act on it: for the sign-in after a
        /// launch of the game from the invitation, for the saves, for another join, or for the cleanup of earlier
        /// online work. Godot NetRumble keeps an invitation this long. After it, the game drops the invitation and
        /// tells the player why.
        /// </summary>
        public const float InvitationKeepSeconds = 300.0f;

        public const float InvitationNetworkWaitSeconds = 15.0f;

        /// <summary>
        /// Budget for one report of another player, from the press of its reason to the answer of XBOX services.
        /// Godot NetRumble gives a report no limit. This is the default limit of one
        /// operation of the PlayFab adapter (<c>PlayerSignIn.DefaultOperationTimeoutSeconds</c>),
        /// so the game waits for a report as long as for each of its other online calls.
        /// </summary>
        public const float ReportSeconds = 30.0f;

        /// <summary>
        /// Budget for one read of a player's gamer picture: the download of another player's picture,
        /// or the platform's read of the signed-in player's own. MonoGame NetRumble waits
        /// this long for each download of a picture; Godot NetRumble shows no pictures.
        /// A read that runs out of time gives the row no picture, and the row shows the player's name alone.
        /// </summary>
        public const float GamerPictureSeconds = 10.0f;
    }
}
