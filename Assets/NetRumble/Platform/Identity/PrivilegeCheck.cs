// The answer of a check of one XBOX privilege: allowed, denied with a reason, not checked, or a check that failed.
// Ported from Godot NetRumble privilege_service.gd.
#nullable enable

using System;

namespace NetRumble.Platform.Identity
{
    /// <summary>An XBOX privilege that the game checks before the feature that needs it.</summary>
    /// <remarks>Zero is not a privilege, so an unset value never reads as one.</remarks>
    public enum PlayerPrivilege : byte
    {
        /// <summary>The player may host or join an online session.</summary>
        Multiplayer = 1,

        /// <summary>The player may use voice and text chat.</summary>
        Communications = 2,
    }

    /// <summary>What a check of a privilege found.</summary>
    /// <remarks>Zero is not an outcome, so an unset check never reads as one.</remarks>
    public enum PrivilegeOutcome : byte
    {
        /// <summary>The platform says that the player has the privilege.</summary>
        Allowed = 1,

        /// <summary>The platform says that the player does not have the privilege.</summary>
        Denied = 2,

        /// <summary>
        /// The check could not run, because the game has no XBOX platform or no XBOX user: a build
        /// without the GDK, a Gaming Runtime that does not run, or no signed-in XBOX user. The game
        /// lets the player go on, because no XBOX account can be checked then.
        /// </summary>
        NotChecked = 3,

        /// <summary>
        /// The platform's check ran and failed, for example because XBOX services could not be
        /// reached. The XBOX rules ask the game to block the feature then (XR-045), so the player
        /// cannot use it.
        /// </summary>
        CheckFailed = 4,
    }

    /// <summary>Why the platform denied a privilege.</summary>
    public enum PrivilegeDenyReason : byte
    {
        /// <summary>No denial.</summary>
        None = 0,

        /// <summary>The account needs a subscription for the feature.</summary>
        PurchaseRequired = 1,

        /// <summary>The account's settings, or the settings of its family group, do not allow the feature.</summary>
        Restricted = 2,

        /// <summary>The account is suspended from XBOX services. The system's window cannot fix this.</summary>
        Banned = 3,

        /// <summary>Another reason, or a reason that the platform did not name.</summary>
        Other = 4,
    }

    /// <summary>
    /// The answer of a check of one privilege of the signed-in player: allowed, denied with a reason,
    /// not checked, or a check that failed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>A check that failed.</b> <see cref="PrivilegeOutcome.CheckFailed"/> does not let the player
    /// go on (<see cref="AllowsUse"/>): when the platform cannot say whether the player has the
    /// privilege, the XBOX rules ask the game to block the feature. Only
    /// <see cref="PrivilegeOutcome.NotChecked"/>, with no XBOX platform or user to check, lets the
    /// player go on.
    /// </para>
    /// <para>
    /// <b>The system's window.</b> A denial for any reason other than
    /// <see cref="PrivilegeDenyReason.Banned"/> can go to the platform's window that can fix it
    /// (<see cref="CanResolve"/>). A suspended account never does.
    /// </para>
    /// <para>
    /// The check carries no words. The game words a denial from its string table, by the privilege and
    /// the reason. <see cref="Diagnostics"/> is raw detail for the log only.
    /// </para>
    /// </remarks>
    public readonly struct PrivilegeCheck
    {
        private readonly string? _diagnostics;

        private PrivilegeCheck(
            PlayerPrivilege privilege,
            PrivilegeOutcome outcome,
            PrivilegeDenyReason denyReason,
            string? diagnostics)
        {
            if (!Enum.IsDefined(typeof(PlayerPrivilege), privilege))
            {
                throw new ArgumentOutOfRangeException(nameof(privilege), privilege, "The value is not a privilege.");
            }

            Privilege = privilege;
            Outcome = outcome;
            DenyReason = denyReason;
            _diagnostics = diagnostics;
        }

        /// <summary>The privilege that the check was about.</summary>
        public PlayerPrivilege Privilege { get; }

        /// <summary>What the check found.</summary>
        public PrivilegeOutcome Outcome { get; }

        /// <summary>
        /// Why the platform denied the privilege. <see cref="PrivilegeDenyReason.None"/>
        /// unless the outcome is <see cref="PrivilegeOutcome.Denied"/>.
        /// </summary>
        public PrivilegeDenyReason DenyReason { get; }

        /// <summary>
        /// Raw detail for the log, such as the code of a query that failed.
        /// Never branch on it, and never show it to a player.
        /// </summary>
        public string Diagnostics => _diagnostics ?? string.Empty;

        /// <summary>
        /// True when the player may go on: the privilege is allowed, or the game has no XBOX platform or
        /// user to check it with. False for a denial, and for a check that failed.
        /// </summary>
        public bool AllowsUse => Outcome == PrivilegeOutcome.Allowed || Outcome == PrivilegeOutcome.NotChecked;

        /// <summary>
        /// True for a denial that the platform's window can fix:
        /// every reason except <see cref="PrivilegeDenyReason.Banned"/>.
        /// </summary>
        public bool CanResolve => Outcome == PrivilegeOutcome.Denied && DenyReason != PrivilegeDenyReason.Banned;

        /// <summary>The platform says that the player has the privilege.</summary>
        public static PrivilegeCheck Allowed(PlayerPrivilege privilege)
            => new PrivilegeCheck(privilege, PrivilegeOutcome.Allowed, PrivilegeDenyReason.None, null);

        /// <summary>
        /// The platform says that the player does not have the privilege, for <paramref name="reason"/>.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">The reason is
        /// <see cref="PrivilegeDenyReason.None"/>, or it is not a reason.</exception>
        public static PrivilegeCheck Denied(PlayerPrivilege privilege, PrivilegeDenyReason reason)
        {
            if (reason == PrivilegeDenyReason.None || !Enum.IsDefined(typeof(PrivilegeDenyReason), reason))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(reason),
                    reason,
                    "A denial has a reason. Use Other for a reason that the platform did not name.");
            }

            return new PrivilegeCheck(privilege, PrivilegeOutcome.Denied, reason, null);
        }

        /// <summary>
        /// The check could not run, because the game has no XBOX platform or user. The player may go on.
        /// </summary>
        /// <param name="privilege">The privilege that the check was about.</param>
        /// <param name="diagnostics">Raw detail for the log: why the check could not run.</param>
        public static PrivilegeCheck NotChecked(PlayerPrivilege privilege, string diagnostics)
            => new PrivilegeCheck(
                privilege,
                PrivilegeOutcome.NotChecked,
                PrivilegeDenyReason.None,
                diagnostics ?? throw new ArgumentNullException(nameof(diagnostics)));

        /// <summary>The platform's check ran and failed. The player may not go on.</summary>
        /// <param name="privilege">The privilege that the check was about.</param>
        /// <param name="diagnostics">Raw detail for the log: the call that failed, and its code.</param>
        public static PrivilegeCheck CheckFailed(PlayerPrivilege privilege, string diagnostics)
            => new PrivilegeCheck(
                privilege,
                PrivilegeOutcome.CheckFailed,
                PrivilegeDenyReason.None,
                diagnostics ?? throw new ArgumentNullException(nameof(diagnostics)));

        /// <summary>
        /// The check as one log line: the privilege, the outcome and the reason of a denial, then the
        /// raw detail, which loses its control characters first. It names no player.
        /// </summary>
        public override string ToString()
        {
            var line = Privilege + " " + Outcome;
            if (Outcome == PrivilegeOutcome.Denied)
            {
                line += " (" + DenyReason + ")";
            }

            return _diagnostics is null ? line : line + " [" + LogText.WithoutControlCharacters(_diagnostics) + "]";
        }
    }
}
