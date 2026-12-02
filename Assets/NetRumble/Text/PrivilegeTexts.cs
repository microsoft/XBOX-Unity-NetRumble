// The words of a denied privilege, by the privilege and the reason, and of a privilege whose check failed.
// Ported from Godot NetRumble privilege_service.gd.
#nullable enable

using NetRumble.Platform.Identity;

namespace NetRumble.Text
{
    /// <summary>The words of a denied privilege, and of a privilege whose check failed.</summary>
    /// <remarks>
    /// <para>
    /// Each privilege and each reason has a whole sentence in the string table, so a translation can
    /// change the order of its words. The entry of an online session shows the words of the multiplayer
    /// privilege when it refuses; the chat shows the words of the communications privilege when chat is
    /// off for the session. A check that failed has words of its own for each privilege: the platform
    /// could not say whether the player has the privilege, so the game turned the feature off.
    /// </para>
    /// <para>
    /// Each switch has an arm for every reason and no default arm, so a reason without words shows as
    /// warning CS8509 in the build report.
    /// </para>
    /// </remarks>
    public static class PrivilegeTexts
    {
        /// <summary>
        /// Gets the words of a denial. False for a check that is not a denial:
        /// an allowed privilege, a check that could not run, or a check that failed.
        /// </summary>
        public static bool TryForDenial(PrivilegeCheck check, out TextId text)
        {
            var found = DenialText(check);
            text = found.GetValueOrDefault();
            return found.HasValue;
        }

        /// <summary>The words of a denial, or null for a check that is not a denial.</summary>
        internal static TextId? DenialText(PrivilegeCheck check)
        {
            if (check.Outcome != PrivilegeOutcome.Denied)
            {
                return null;
            }

            return check.Privilege == PlayerPrivilege.Communications
                ? CommunicationsText(check.DenyReason)
                : MultiplayerText(check.DenyReason);
        }

        /// <summary>
        /// The words of a check that does not let the player go on: a denial, or a check that failed.
        /// Null for an allowed privilege, and for a check that could not run.
        /// </summary>
        internal static TextId? RefusalText(PrivilegeCheck check)
        {
            if (check.Outcome != PrivilegeOutcome.CheckFailed)
            {
                return DenialText(check);
            }

            return check.Privilege == PlayerPrivilege.Communications
                ? TextId.PrivilegeCommunicationsCheckFailed
                : TextId.PrivilegeMultiplayerCheckFailed;
        }

#pragma warning disable CS8524 // A value outside the enumeration has no words. A missing entry still shows as CS8509.
        // A denial always has a reason. None gets the words of a reason that the platform did not name.
        private static TextId MultiplayerText(PrivilegeDenyReason reason) => reason switch
        {
            PrivilegeDenyReason.None => TextId.PrivilegeMultiplayerOther,
            PrivilegeDenyReason.PurchaseRequired => TextId.PrivilegeMultiplayerPurchaseRequired,
            PrivilegeDenyReason.Restricted => TextId.PrivilegeMultiplayerRestricted,
            PrivilegeDenyReason.Banned => TextId.PrivilegeMultiplayerBanned,
            PrivilegeDenyReason.Other => TextId.PrivilegeMultiplayerOther,
        };

        private static TextId CommunicationsText(PrivilegeDenyReason reason) => reason switch
        {
            PrivilegeDenyReason.None => TextId.PrivilegeCommunicationsOther,
            PrivilegeDenyReason.PurchaseRequired => TextId.PrivilegeCommunicationsPurchaseRequired,
            PrivilegeDenyReason.Restricted => TextId.PrivilegeCommunicationsRestricted,
            PrivilegeDenyReason.Banned => TextId.PrivilegeCommunicationsBanned,
            PrivilegeDenyReason.Other => TextId.PrivilegeCommunicationsOther,
        };
#pragma warning restore CS8524
    }
}
