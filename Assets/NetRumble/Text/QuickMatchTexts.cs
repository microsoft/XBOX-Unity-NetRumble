// The words of why a Quick Match search or private start stopped, which the group's lobby shows.
// Ported from Godot NetRumble matchmaking_flow.gd.
#nullable enable

using NetRumble.Core.Net;

namespace NetRumble.Text
{
    /// <summary>The words of why a Quick Match search or private start stopped.</summary>
    /// <remarks>
    /// <para>
    /// After such a stop the group stays together in its lobby, so the lobby shows the words, and
    /// the players can get ready again. The group messages and the search envelope carry only the
    /// reason's code. Each game words the code from its own string table.
    /// </para>
    /// <para>
    /// The switch has an arm for each reason and no default arm, so a reason without words shows as
    /// warning CS8509 in the build report.
    /// </para>
    /// </remarks>
    public static class QuickMatchTexts
    {
        /// <summary>Gets the words of a stop. False for <see cref="GroupFlowReason.None"/>: nothing stopped.</summary>
        public static bool TryForStop(GroupFlowReason reason, out TextId text)
        {
            var found = StopText(reason);
            text = found.GetValueOrDefault();
            return found.HasValue;
        }

#pragma warning disable CS8524 // A value outside the enumeration has no words. A missing entry still shows as CS8509.
        private static TextId? StopText(GroupFlowReason reason) => reason switch
        {
            GroupFlowReason.None => null,
            GroupFlowReason.SearchCancelled => TextId.QuickMatchStopSearchCancelled,
            GroupFlowReason.GroupChanged => TextId.QuickMatchStopGroupChanged,
            GroupFlowReason.FreezeFailed => TextId.QuickMatchStopFreezeFailed,
            GroupFlowReason.MemberLeft => TextId.QuickMatchStopMemberLeft,
            GroupFlowReason.GuestJoinFailed => TextId.QuickMatchStopGuestJoinFailed,
            GroupFlowReason.NoMatch => TextId.QuickMatchStopNoMatch,
            GroupFlowReason.SearchFailed => TextId.QuickMatchStopSearchFailed,
            GroupFlowReason.PrivateGroupChanged => TextId.QuickMatchStopPrivateGroupChanged,
            GroupFlowReason.PrivateStartFailed => TextId.QuickMatchStopPrivateStartFailed,
            GroupFlowReason.PrivateStartCancelled => TextId.QuickMatchStopPrivateStartCancelled,
        };
#pragma warning restore CS8524
    }
}
