// What the screens of Quick Match read: one snapshot of the flow, and what the player's activity may offer.
// Ported from Godot NetRumble matchmaking_flow.gd.
#nullable enable

using NetRumble.Core.Net;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Matchmaking
{
    /// <summary>This player's role in the group.</summary>
    /// <remarks>Zero is not a role, so an unset value never reads as one.</remarks>
    public enum QuickMatchRole : byte
    {
        /// <summary>The group's owner: it decides the group's route, and it owns the ticket.</summary>
        Owner = 1,

        /// <summary>A member who follows the owner.</summary>
        Guest = 2,
    }

    /// <summary>How this Quick Match began.</summary>
    /// <remarks>
    /// Godot NetRumble calls the group lobby its staging lobby, so the first two names keep that
    /// word. Zero is not an entry, so an unset value never reads as one.
    /// </remarks>
    public enum QuickMatchEntry : byte
    {
        /// <summary>The player chose Quick Match and made the group lobby.</summary>
        StagingOwner = 1,

        /// <summary>The player joined a friend's group lobby by an invitation.</summary>
        StagingGuest = 2,

        /// <summary>The player joined a later round of a matched lobby by an invitation.</summary>
        ArrangedRematch = 3,

        /// <summary>The player joined a later round of a private match by an invitation.</summary>
        PrivateRematch = 4,
    }

    /// <summary>Where the lobby of the play session came from.</summary>
    public enum PlayOrigin : byte
    {
        /// <summary>No play session yet: the group gathers or searches.</summary>
        None = 0,

        /// <summary>The matchmaking service arranged the lobby.</summary>
        Matchmade = 1,

        /// <summary>A full group started a private match in its own lobby.</summary>
        Private = 2,
    }

    /// <summary>Who may join through this player's activity.</summary>
    public enum ActivityAudience : byte
    {
        /// <summary>Nobody: the activity offers no join.</summary>
        None = 0,

        /// <summary>The players who follow this player, while the group gathers.</summary>
        Followers = 1,

        /// <summary>Only the players that this player invites, while a play session gathers its next round.</summary>
        InviteOnly = 2,
    }

    /// <summary>What this player's activity may offer: a lobby to join, and who may join it.</summary>
    /// <remarks>
    /// The activity offers a join only while the group gathers, or while a play session gathers its
    /// next round. Every other phase offers none, also a handover from one lobby to another. The flow
    /// gives no offer while its match network takes no new players: the host's own admission, or the
    /// host's admission that a guest's network mirrors. The service that publishes the activity adds
    /// the lobby's connection text, and it offers nothing while the lobby is locked.
    /// </remarks>
    public readonly struct QuickMatchActivity
    {
        private QuickMatchActivity(ActivityAudience audience, LobbyHandle lobby)
        {
            Audience = audience;
            Lobby = lobby;
        }

        /// <summary>An activity that offers no join.</summary>
        public static QuickMatchActivity NotJoinable => default;

        /// <summary>Who may join.</summary>
        public ActivityAudience Audience { get; }

        /// <summary>The lobby to join, or <see cref="LobbyHandle.None"/> when the activity offers no join.</summary>
        public LobbyHandle Lobby { get; }

        /// <summary>True when the activity offers a join.</summary>
        public bool OffersJoin => Audience != ActivityAudience.None;

        /// <summary>
        /// The activity for a phase: the group lobby for followers while the group gathers and its
        /// last restore worked; the play lobby, invite only, while a play session gathers its next
        /// round; else no join.
        /// </summary>
        /// <param name="phase">The phase of the Quick Match.</param>
        /// <param name="restoreFailed">True while the restore of the group after a stop is not confirmed.</param>
        /// <param name="groupLobby">The group lobby, or <see cref="LobbyHandle.None"/>.</param>
        /// <param name="playLobby">The lobby of the play session, or <see cref="LobbyHandle.None"/>.</param>
        public static QuickMatchActivity For(
            GroupFlowPhase phase,
            bool restoreFailed,
            LobbyHandle groupLobby,
            LobbyHandle playLobby)
        {
            if (phase == GroupFlowPhase.Gathering && !restoreFailed && !groupLobby.IsNone)
            {
                return new QuickMatchActivity(ActivityAudience.Followers, groupLobby);
            }

            if (phase == GroupFlowPhase.RematchGathering && !playLobby.IsNone)
            {
                return new QuickMatchActivity(ActivityAudience.InviteOnly, playLobby);
            }

            return NotJoinable;
        }

        /// <summary>The activity for a log line.</summary>
        public override string ToString() => OffersJoin ? Audience + " (" + Lobby + ")" : "no join";
    }

    /// <summary>The phases of a Quick Match, grouped by what they allow.</summary>
    public static class QuickMatchPhases
    {
        /// <summary>True from the freeze of a search until the search ends.</summary>
        public static bool IsSearching(GroupFlowPhase phase)
            => phase == GroupFlowPhase.Freezing
                || phase == GroupFlowPhase.CreatingTicket
                || phase == GroupFlowPhase.JoiningTicket
                || phase == GroupFlowPhase.Searching
                || phase == GroupFlowPhase.Cancelling;

        /// <summary>
        /// True while the group is frozen: from the freeze or the private start until the first
        /// match starts, or until the group gathers again. Ready, the ship's look and the members
        /// stay as they are.
        /// </summary>
        public static bool IsFrozen(GroupFlowPhase phase)
            => IsSearching(phase)
                || phase == GroupFlowPhase.RestoringStaging
                || phase == GroupFlowPhase.Matched
                || phase == GroupFlowPhase.JoiningArranged
                || phase == GroupFlowPhase.ArmingHandoff
                || phase == GroupFlowPhase.SwitchingTransport
                || phase == GroupFlowPhase.AdmittingCohort
                || phase == GroupFlowPhase.CommittingStart
                || phase == GroupFlowPhase.PrivatePreparing;
    }

    /// <summary>What the screens of Quick Match read: one snapshot of the flow.</summary>
    /// <remarks>
    /// <para>
    /// The flow makes a new view each time something that a screen shows changes. The screens only
    /// read views and send the player's choices back to the flow; they never decide a step. A view
    /// never changes.
    /// </para>
    /// <para>
    /// The view carries the reason of a stop as a value. The screen words it from the string table,
    /// and it shows each reason once: a reason whose attempt is newer than
    /// <see cref="PresentedReasonAttempt"/>.
    /// </para>
    /// </remarks>
    public sealed record QuickMatchView
    {
        /// <summary>The phase of the Quick Match.</summary>
        public GroupFlowPhase Phase { get; init; }

        /// <summary>This player's role in the group.</summary>
        public QuickMatchRole Role { get; init; }

        /// <summary>How this Quick Match began.</summary>
        public QuickMatchEntry Entry { get; init; }

        /// <summary>True when this player hosts the play session of a matched lobby.</summary>
        public bool IsArrangedHost { get; init; }

        /// <summary>How many players the group and its matches hold.</summary>
        public int Capacity { get; init; }

        /// <summary>How many players the first match starts with, once its host chose them; else 0.</summary>
        public int SelectedCount { get; init; }

        /// <summary>
        /// The round of the play session: 0 for the first match, then one more at each return to the lobby.
        /// </summary>
        public int Round { get; init; }

        /// <summary>
        /// True when this player knows the owner's current state. The owner always does. A guest who
        /// joined by an invitation does once the owner answered its request.
        /// </summary>
        public bool IsSynced { get; init; }

        /// <summary>True when the host of the play session came back to the lobby for a rematch.</summary>
        public bool HostReturned { get; init; }

        /// <summary>Where the lobby of the play session came from.</summary>
        public PlayOrigin Origin { get; init; }

        /// <summary>True when this player can cancel now. The flow decides it from its step.</summary>
        public bool IsCancellable { get; init; }

        /// <summary>Why the last attempt stopped, or <see cref="GroupFlowReason.None"/>.</summary>
        public GroupFlowReason Reason { get; init; }

        /// <summary>The attempt that <see cref="Reason"/> belongs to, or 0.</summary>
        public int ReasonAttempt { get; init; }

        /// <summary>The newest attempt whose reason a screen has shown, or 0.</summary>
        public int PresentedReasonAttempt { get; init; }

        /// <summary>
        /// True when the restore of the group after a stop was not confirmed. The player can retry, or
        /// leave. The wait has no deadline, because nothing is in flight.
        /// </summary>
        public bool RestoreFailed { get; init; }

        /// <summary>
        /// True while the service has not answered the cancel of the ticket.
        /// The group stays closed, and the player can leave.
        /// </summary>
        public bool CancelUnanswered { get; init; }

        /// <summary>
        /// True when the multiplayer services could not recover, so online play needs a restart of the game.
        /// </summary>
        public bool RestartRequired { get; init; }

        /// <summary>
        /// True when this player hosts the play session and its network takes no new players:
        /// while a round opens or closes, and while a match runs. The host's lobby then says that the match is
        /// closed to new players, as Godot's does. False on every other player, and before the play session.
        /// </summary>
        public bool IsClosedToNewPlayers { get; init; }

        /// <summary>What this player's activity may offer.</summary>
        public QuickMatchActivity Activity { get; init; }

        /// <summary>True from the freeze of a search until the search ends.</summary>
        public bool IsSearching => QuickMatchPhases.IsSearching(Phase);

        /// <summary>True while the group is frozen: Ready, the ship's look and the members stay as they are.</summary>
        public bool IsFrozen => QuickMatchPhases.IsFrozen(Phase);

        /// <summary>
        /// True when the player may change Ready and the ship's look: while the group gathers and this
        /// player knows the owner's state, and in a play session between and during its matches.
        /// </summary>
        public bool AllowsCustomization => Phase == GroupFlowPhase.Gathering
            ? IsSynced
            : Phase == GroupFlowPhase.RematchGathering || Phase == GroupFlowPhase.Gameplay;

        /// <summary>True on the way into a private match, or in one.</summary>
        public bool IsPrivateRoute => Phase == GroupFlowPhase.PrivatePreparing || Origin == PlayOrigin.Private;

        /// <summary>True when <see cref="Reason"/> is about a private start, not a search.</summary>
        public bool IsPrivateOutcome => Reason == GroupFlowReason.PrivateGroupChanged
            || Reason == GroupFlowReason.PrivateStartFailed
            || Reason == GroupFlowReason.PrivateStartCancelled;

        /// <summary>True when the view has a reason that no screen has shown yet.</summary>
        public bool HasReasonToShow => Reason != GroupFlowReason.None && ReasonAttempt > PresentedReasonAttempt;
    }
}
