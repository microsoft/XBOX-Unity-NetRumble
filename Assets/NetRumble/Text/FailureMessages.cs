// Gives each failure that reaches a screen a plain message and a next step.
// Ported from Godot NetRumble net_manager.gd, party_service.gd, services.gd, main_menu_screen.gd and invite_router.gd:
// the words of a match that ended offline, of a refused online entry, of a failed opening of Host
// Match or Join Match, of the end of their session, of the host's lobby changes that failed,
// and of an invitation that did not lead into its match.
#nullable enable

using System;
using NetRumble.Core.Matchmaking;
using NetRumble.Core.Net;
using NetRumble.Core.Online;
using NetRumble.Platform;
using NetRumble.Platform.Networking;

namespace NetRumble.Text
{
    /// <summary>
    /// Gives each failure that reaches a screen a plain message from the string table and a
    /// next step.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A failure reaches a screen as a value, never as text: a <see cref="PlatformStatus"/>, a
    /// <see cref="JoinRefusal"/>, a <see cref="LobbyCheck"/>, a <see cref="ConnectionEnd"/>, a
    /// <see cref="QuickMatchResult"/>, a <see cref="CleanupReadiness"/>, a
    /// <see cref="QuickMatchRefusal"/>, an <see cref="InviteDestination"/>, an
    /// <see cref="OnlineEntryResult"/>, an <see cref="OpeningResult"/>, a <see cref="HostedSessionResult"/>, an
    /// <see cref="InviteJoinResult"/> or an <see cref="InvitationOutcome"/>. Seven failures have their
    /// own methods: the wrong sandbox, whose message names the sandbox, game content that did not
    /// load, a match that a suspend ended, a session of the game with no online play, an online
    /// attempt that another online entry blocks, a lock or an unlock of the host's lobby that
    /// failed, and a sign-in to the online service that a screen of its own asked for. The raw
    /// detail of a failure stays in the log.
    /// </para>
    /// <para>
    /// Each switch has an arm for every named value and no default arm, so a new value without
    /// a message shows as warning CS8509 in the build report. A value outside its enumeration
    /// has no message, so that warning, CS8524, is off for these switches.
    /// </para>
    /// </remarks>
    public static class FailureMessages
    {
        /// <summary>
        /// The message for a failed platform call. False for a call that worked, and for a call
        /// that the player canceled: neither shows a message.
        /// </summary>
        /// <exception cref="ArgumentException">
        /// The status is <see cref="PlatformStatus.WrongSandbox"/>. Its message names the sandbox
        /// to use, which a status does not carry, so use <see cref="ForWrongSandbox"/>.
        /// </exception>
        public static bool TryFor(PlatformStatus status, out FailureMessage message)
        {
            var found = MessageFor(status);
            message = found.GetValueOrDefault();
            return found.HasValue;
        }

        /// <summary>The message when this device is not in the sandbox of NetRumble's title.</summary>
        /// <param name="sandbox">The sandbox to use: the sandbox of the title.</param>
        public static FailureMessage ForWrongSandbox(string sandbox)
        {
            if (string.IsNullOrWhiteSpace(sandbox))
            {
                throw new ArgumentException("The message names the sandbox to use.", nameof(sandbox));
            }

            return new FailureMessage(TextId.WrongSandbox, NextStep.RetryOrQuit, TextArgument.Text("sandbox", sandbox));
        }

        /// <summary>
        /// The message when the game content did not load, so a match cannot start. The log
        /// names the file that is missing or wrongly imported.
        /// </summary>
        public static FailureMessage ForContentNotLoaded()
            => new FailureMessage(TextId.ContentNotLoaded, NextStep.Back);

        /// <summary>
        /// The message after a resume, when the suspend ended a match:
        /// the game ends every match at a suspend, and it never brings one back.
        /// </summary>
        public static FailureMessage ForMatchLeftAtSuspend()
            => new FailureMessage(TextId.MatchLeftAtSuspend, NextStep.Back);

        /// <summary>
        /// The message when the player chose Host Match or Join Match in a session of the
        /// game with no online play: the PlayFab adapter or its multiplayer side did not start.
        /// </summary>
        public static FailureMessage ForOnlinePlayUnavailable()
            => new FailureMessage(TextId.OnlinePlayUnavailable, NextStep.Back);

        /// <summary>
        /// The message when Host Match or Join Match started no attempt,
        /// because another online entry runs, such as the join of an invitation.
        /// </summary>
        public static FailureMessage ForOnlineSessionBusy()
            => new FailureMessage(TextId.OnlineSessionBusy, NextStep.Back);

        /// <summary>
        /// Why a lock or an unlock of the host's lobby failed, for the host's dialog:
        /// no answer in time, or a refusal of the match service. The dialog offers Try Again.
        /// </summary>
        /// <exception cref="ArgumentException">The status is
        /// <see cref="PlatformStatus.Ok"/>, so nothing failed.</exception>
        public static FailureMessage ForLobbyChange(PlatformStatus status)
        {
            if (status == PlatformStatus.Ok)
            {
                throw new ArgumentException("A lobby change that worked is not a failure.", nameof(status));
            }

            return new FailureMessage(
                status == PlatformStatus.TimedOut ? TextId.LobbyChangeNotConfirmed : TextId.LobbyChangeRefused,
                NextStep.RetryOrBack);
        }

        /// <summary>
        /// The message when a screen of its own, such as the Leaderboards screen, could not get the
        /// player's sign-in to the online service: the words that the online entry gives the same
        /// failure (<see cref="OnlineEntryEnd.NoOnlineSignIn"/>), so every online choice says the same.
        /// A player who has no PlayFab account that the game may make (XR-013) reads
        /// "Online play is unavailable.", as at Host Match. Unavailable and NotSignedIn,
        /// which no new sign-in changes, offer only Back; every other failure offers to try again.
        /// </summary>
        /// <exception cref="ArgumentException">The status is
        /// <see cref="PlatformStatus.Ok"/>, so nothing failed.</exception>
        public static FailureMessage ForOnlineSignIn(PlatformStatus failure)
        {
            if (failure == PlatformStatus.Ok)
            {
                throw new ArgumentException("A sign-in that worked is not a failure.", nameof(failure));
            }

            var standing = failure == PlatformStatus.Unavailable || failure == PlatformStatus.NotSignedIn;
            return new FailureMessage(OnlineSignInText(failure), standing ? NextStep.Back : NextStep.RetryOrBack);
        }

        /// <summary>
        /// The message when a Quick Match ended. The group and its lobbies are gone, so the next step
        /// is the main menu. False for the silent ends: the player's own leave, a Quick Match that a
        /// newer one replaced, and a sign-out, an account change or a suspend, which show their own
        /// message.
        /// </summary>
        public static bool TryFor(QuickMatchResult result, out FailureMessage message)
        {
            var text = QuickMatchEndText(result);
            message = text.HasValue ? new FailureMessage(text.Value, NextStep.BackToMainMenu) : default;
            return text.HasValue;
        }

        /// <summary>
        /// The message when earlier online work stands in the way of a new online session. False when
        /// nothing does. Each online entry shows it: Quick Match, Host Match, Join Match and an
        /// invitation.
        /// </summary>
        public static bool TryFor(CleanupReadiness readiness, out FailureMessage message)
        {
            var text = ReadinessText(readiness);
            message = text.HasValue ? new FailureMessage(text.Value, NextStep.Back) : default;
            return text.HasValue;
        }

        /// <summary>
        /// The message when Quick Match cannot start. False for <see cref="QuickMatchRefusal.None"/>:
        /// nothing stands in the way.
        /// </summary>
        public static bool TryFor(QuickMatchRefusal refusal, out FailureMessage message)
        {
            var text = QuickMatchRefusalText(refusal);
            message = text.HasValue ? new FailureMessage(text.Value, NextStep.Back) : default;
            return text.HasValue;
        }

        /// <summary>
        /// The message when an invitation cannot lead into its lobby. False when the rule accepted the
        /// lobby, or when the lobby is a hosted match, which its own join checks.
        /// </summary>
        public static bool TryFor(InviteDestination destination, out FailureMessage message)
        {
            if (destination.Refusal == InviteRefusal.DifferentVersion)
            {
                message = VersionMismatch(destination.LobbyVersion, destination.LobbyBuild);
                return true;
            }

            var text = InviteRefusalText(destination.Refusal);
            message = text.HasValue ? new FailureMessage(text.Value, NextStep.Back) : default;
            return text.HasValue;
        }

        // A value outside the enumeration has no message. A missing message still shows as CS8509.
#pragma warning disable CS8524
        /// <summary>The message when a host refused this player.</summary>
        public static FailureMessage For(JoinRefusal refusal) => refusal.Reason switch
        {
            JoinRefusalReason.MatchInProgress => new FailureMessage(TextId.JoinRefusedMatchInProgress, NextStep.Back),
            JoinRefusalReason.ProtocolMismatch => VersionMismatch(refusal.HostVersion, refusal.HostBuild),
            JoinRefusalReason.SessionFull => new FailureMessage(TextId.JoinRefusedSessionFull, NextStep.Back),
            JoinRefusalReason.GroupSearching => new FailureMessage(TextId.JoinRefusedGroupSearching, NextStep.Back),
            JoinRefusalReason.MatchAlreadyStarted => new FailureMessage(
                TextId.JoinRefusedMatchAlreadyStarted,
                NextStep.Back),
        };

        /// <summary>The message when the game refuses a lobby before its network connects.</summary>
        /// <exception cref="ArgumentException">The lobby is compatible, so nothing failed.</exception>
        public static FailureMessage For(LobbyCheck check) => check.Compatibility switch
        {
            LobbyCompatibility.Compatible => throw new ArgumentException(
                "A compatible lobby is not a failure.",
                nameof(check)),

            // A lobby of another game reads as a version mismatch, as Godot words a refused lobby.
            LobbyCompatibility.OtherGame => VersionMismatch(check.AdvertisedVersion, check.AdvertisedBuild),
            LobbyCompatibility.MissingVersion => VersionMismatch(check.AdvertisedVersion, check.AdvertisedBuild),
            LobbyCompatibility.DifferentVersion => VersionMismatch(check.AdvertisedVersion, check.AdvertisedBuild),
        };

        /// <summary>
        /// The message when a match connection ended, or could not start. False for a connection that
        /// ended with a suspend: the game shows its own notice after the resume.
        /// </summary>
        public static bool TryFor(ConnectionEnd end, out FailureMessage message)
        {
            var text = ConnectionEndText(end.Reason);
            message = text.HasValue ? new FailureMessage(text.Value, NextStep.BackToMainMenu) : default;
            return text.HasValue;
        }

        /// <summary>
        /// The message when an online entry refused the player. False for an entry that passed, and for
        /// an entry that a suspend, a sign-out, a quit or a change of account ended, which shows its own
        /// message.
        /// </summary>
        public static bool TryFor(OnlineEntryResult result, out FailureMessage message)
        {
            var text = OnlineEntryText(result);
            message = text.HasValue ? new FailureMessage(text.Value, NextStep.Back) : default;
            return text.HasValue;
        }

        /// <summary>
        /// The message when the opening of a hosted match or of a join failed. False for the two successes
        /// and for the silent ends: the player's cancel, a join that a newer one replaced, a suspend, a
        /// sign-out, a quit or a change of account, and a network that a suspend ended. Each of those shows
        /// its own message or none.
        /// </summary>
        public static bool TryFor(OpeningResult result, out FailureMessage message)
        {
            var found = OpeningMessage(result);
            message = found.GetValueOrDefault();
            return found.HasValue;
        }

        /// <summary>
        /// The message when a hosted session ended. The session and its lobby are gone, so the next step is the
        /// main menu. False for the silent ends: the player's leave, a suspend, a sign-out, a quit or a change
        /// of account, and a network that a suspend ended.
        /// </summary>
        public static bool TryFor(HostedSessionResult result, out FailureMessage message)
        {
            var text = HostedSessionEndText(result);
            message = text.HasValue ? new FailureMessage(text.Value, NextStep.BackToMainMenu) : default;
            return text.HasValue;
        }

        /// <summary>
        /// The message when the join of an invitation ended before Host Match or Quick Match took the player. A refused
        /// join has the exact words of its reason when the game knows it, and the words of a match that is full or has
        /// started when it does not. False for a hand-over, whose flow shows its own messages, and for the silent ends:
        /// the player's cancel, and a suspend, a sign-out, a quit or a change of account. No message offers Retry:
        /// the game keeps no invitation to try again, and the player can accept the invitation again.
        /// </summary>
        public static bool TryFor(InviteJoinResult result, out FailureMessage message)
        {
            var found = InviteJoinMessage(result);
            message = found.HasValue ? WithoutRetry(found.Value) : default;
            return found.HasValue;
        }

        /// <summary>
        /// The message when the opening of a hosted match failed after the join of an invitation handed the player to
        /// Host Match: the words of <see cref="TryFor(OpeningResult, out FailureMessage)"/>. No message offers Retry,
        /// because the game keeps no invitation to try again, and the player can accept the invitation again.
        /// </summary>
        public static bool TryForInvitation(OpeningResult result, out FailureMessage message)
        {
            var found = OpeningMessage(result);
            message = found.HasValue ? WithoutRetry(found.Value) : default;
            return found.HasValue;
        }

        /// <summary>
        /// The message when a kept invitation ended without its join. An invitation that waited its
        /// whole time for earlier online work shows the words of that work, because they say why;
        /// after any other wait, it shows the words of an expired invitation. A look-up that found no
        /// match shows the words of a match that is not there. False for the ends that show no message:
        /// the start of its join, the lobby that the player is in already, a newer request,
        /// the player's cancel, and a sign-out, a change of account or a quit, which show their own message.
        /// </summary>
        public static bool TryFor(InvitationOutcome outcome, out FailureMessage message)
        {
            var text = InvitationEndText(outcome);
            message = text.HasValue ? new FailureMessage(text.Value, NextStep.Back) : default;
            return text.HasValue;
        }

        // The game keeps no invitation to try again,
        // so a message on the path of an invitation offers Back in place of Retry.
        private static FailureMessage WithoutRetry(FailureMessage found)
            => found.OffersRetry ? found.WithNextStep(NextStep.Back) : found;

        private static FailureMessage? MessageFor(PlatformStatus status) => status switch
        {
            // A call that worked, or that the player canceled, shows no message.
            PlatformStatus.Ok => null,
            PlatformStatus.Canceled => null,

            PlatformStatus.Unavailable => new FailureMessage(TextId.NotInThisBuild, NextStep.Back),
            PlatformStatus.NotSignedIn => new FailureMessage(TextId.NotSignedIn, NextStep.Back),
            PlatformStatus.NoPrivilege => new FailureMessage(TextId.NoPrivilege, NextStep.Back),
            PlatformStatus.NetworkFailure => new FailureMessage(TextId.Offline, NextStep.RetryOrBack),
            PlatformStatus.TimedOut => new FailureMessage(TextId.TimedOut, NextStep.RetryOrBack),
            PlatformStatus.NoPackageIdentity => new FailureMessage(TextId.NoPackageIdentity, NextStep.Quit),
            PlatformStatus.WrongSandbox => throw new ArgumentException(
                "The message for a wrong sandbox names the sandbox to use. Call ForWrongSandbox.", nameof(status)),
            PlatformStatus.Failed => new FailureMessage(TextId.ServiceError, NextStep.RetryOrBack),
        };

        private static TextId? QuickMatchEndText(QuickMatchResult result) => result.End switch
        {
            // A silent end shows no message.
            QuickMatchEnd.Left => null,
            QuickMatchEnd.Replaced => null,
            QuickMatchEnd.Retired => null,

            QuickMatchEnd.Unavailable => TextId.QuickMatchEndUnavailable,
            QuickMatchEnd.EntryTimedOut => TextId.QuickMatchEndEntryTimedOut,
            QuickMatchEnd.ProfileChanged => TextId.QuickMatchEndProfileChanged,
            QuickMatchEnd.LobbyLost => TextId.QuickMatchEndLobbyLost,
            QuickMatchEnd.GroupHostLeft => TextId.QuickMatchEndGroupHostLeft,
            QuickMatchEnd.GroupHostChanged => TextId.QuickMatchEndGroupHostChanged,
            QuickMatchEnd.GroupHostSilent => TextId.QuickMatchEndGroupHostSilent,
            QuickMatchEnd.MatchAbandoned => TextId.QuickMatchEndMatchAbandoned,
            QuickMatchEnd.MatchJoinUnproven => TextId.QuickMatchEndMatchJoinUnproven,
            QuickMatchEnd.MatchFull => TextId.QuickMatchEndMatchFull,

            // This end and the join refusal have the same words.
            QuickMatchEnd.MatchAlreadyStarted => TextId.JoinRefusedMatchAlreadyStarted,
            QuickMatchEnd.MatchHostChanged => TextId.QuickMatchEndMatchHostChanged,
            QuickMatchEnd.MatchHostLeftBeforeStart => TextId.QuickMatchEndMatchHostLeftBeforeStart,
            QuickMatchEnd.MatchIncompatible => TextId.QuickMatchEndMatchIncompatible,
            QuickMatchEnd.MatchMemberLost => TextId.QuickMatchEndMatchMemberLost,
            QuickMatchEnd.MatchLate => TextId.QuickMatchEndMatchLate,
            QuickMatchEnd.MatchUnsealed => TextId.QuickMatchEndMatchUnsealed,
            QuickMatchEnd.MatchMismatch => TextId.QuickMatchEndMatchMismatch,
            QuickMatchEnd.ArrangedChanged => TextId.QuickMatchEndArrangedChanged,
            QuickMatchEnd.GroupNotRetired => TextId.QuickMatchEndGroupNotRetired,
            QuickMatchEnd.OldNetworkNotLeft => TextId.QuickMatchEndOldNetworkNotLeft,
            QuickMatchEnd.CommitTimedOut => TextId.QuickMatchEndCommitTimedOut,
            QuickMatchEnd.PrivateNotStarted => TextId.QuickMatchEndPrivateNotStarted,
            QuickMatchEnd.MatchHostLeft => TextId.QuickMatchEndMatchHostLeft,
            QuickMatchEnd.MatchOwnerChanged => TextId.QuickMatchEndMatchOwnerChanged,
            QuickMatchEnd.HostDidNotReturn => TextId.QuickMatchEndHostDidNotReturn,
            QuickMatchEnd.RematchHostLeft => TextId.QuickMatchEndRematchHostLeft,
            QuickMatchEnd.RematchHostChanged => TextId.QuickMatchEndRematchHostChanged,
            QuickMatchEnd.RematchMoved => TextId.QuickMatchEndRematchMoved,
            QuickMatchEnd.MultiplayerRecovered => TextId.QuickMatchEndMultiplayerRecovered,
            QuickMatchEnd.ServiceFailed => ServiceFailureText(result.Status),
        };

        // Godot NetRumble words every kind of earlier work that is still pending in one of three ways.
        // The shared cleanup has one pending state, so it shows the words of earlier multiplayer work.
        private static TextId? ReadinessText(CleanupReadiness readiness) => readiness switch
        {
            CleanupReadiness.Clear => null,
            CleanupReadiness.Pending => TextId.OnlineCleanupPending,
            CleanupReadiness.RecoveryLimitMissing => TextId.OnlineCleanupStuck,
            CleanupReadiness.RestartRequired => TextId.OnlineRestartRequired,
        };

        private static TextId? QuickMatchRefusalText(QuickMatchRefusal refusal) => refusal switch
        {
            QuickMatchRefusal.None => null,
            QuickMatchRefusal.QueueMissing => TextId.QuickMatchQueueMissing,
            QuickMatchRefusal.ProfileMismatch => TextId.QuickMatchProfileMismatch,
            QuickMatchRefusal.GroupActive => TextId.QuickMatchGroupActive,
            QuickMatchRefusal.CleanupPending => TextId.OnlineCleanupPending,
            QuickMatchRefusal.CleanupStuck => TextId.OnlineCleanupStuck,
            QuickMatchRefusal.RestartRequired => TextId.OnlineRestartRequired,
            QuickMatchRefusal.SessionActive => TextId.OnlineSessionBusy,
        };

        private static TextId? InviteRefusalText(InviteRefusal refusal) => refusal switch
        {
            InviteRefusal.None => null,
            InviteRefusal.UnknownKind => TextId.InviteUnknownDestination,
            InviteRefusal.LobbyGone => TextId.InviteLobbyGone,
            InviteRefusal.LobbyLocked => TextId.InviteLobbyLocked,

            // The refusal of a group that searches has the words of the host's refusal of a joiner.
            InviteRefusal.GroupSearching => TextId.JoinRefusedGroupSearching,

            // A version needs the versions in its words: TryFor(InviteDestination) gives it its message.
            InviteRefusal.DifferentVersion => null,
            InviteRefusal.ArrangedNotAccepting => TextId.InviteArrangedNotAccepting,
            InviteRefusal.ArrangedNotInRematch => TextId.InviteArrangedNotInRematch,
            InviteRefusal.ArrangedNoOwner => TextId.InviteArrangedNoOwner,
            InviteRefusal.ArrangedIncompatible => TextId.InviteArrangedIncompatible,
            InviteRefusal.ArrangedOwnerGone => TextId.InviteArrangedOwnerGone,
            InviteRefusal.ArrangedChanged => TextId.InviteArrangedChanged,
            InviteRefusal.PrivateNotAccepting => TextId.InvitePrivateNotAccepting,
            InviteRefusal.PrivateNotInRematch => TextId.InvitePrivateNotInRematch,
            InviteRefusal.PrivateNoOwner => TextId.InvitePrivateNoOwner,
            InviteRefusal.PrivateIncompatible => TextId.InvitePrivateIncompatible,
            InviteRefusal.PrivateNotCurrent => TextId.InvitePrivateNotCurrent,
            InviteRefusal.PrivateOwnerGone => TextId.InvitePrivateOwnerGone,
            InviteRefusal.PrivateChanged => TextId.InvitePrivateChanged,
        };

        private static TextId? ConnectionEndText(ConnectionEndReason reason) => reason switch
        {
            ConnectionEndReason.HostLeft => TextId.ConnectionHostLeft,
            ConnectionEndReason.CouldNotConnect => TextId.ConnectionCouldNotConnect,
            ConnectionEndReason.Lost => TextId.ConnectionLost,
            ConnectionEndReason.Failed => TextId.ConnectionFailed,
            ConnectionEndReason.NoPort => TextId.ConnectionNoPort,

            // Godot words a match that ended offline with the reason of the device's connection.
            // A hosted session keeps that connection with its end, so its words come from OfflineText.
            // An end without it gets Godot's words for a reason that the code cannot name.
            ConnectionEndReason.ConnectivityLost => TextId.OfflineNoInternet,

            // A suspend shows its own notice after the resume.
            ConnectionEndReason.Suspended => null,
        };

        // The words of a device that is surely offline: no network at all, or a network with no internet. Every other
        // status, such as a connection that came back at that moment, gets the words of no internet, as Godot words a
        // reason that it cannot name.
        private static TextId OfflineText(ConnectivityStatus connectivity)
            => connectivity == ConnectivityStatus.NoNetwork ? TextId.OfflineNoNetwork : TextId.OfflineNoInternet;

        private static TextId? OnlineEntryText(OnlineEntryResult result) => result.End switch
        {
            OnlineEntryEnd.Passed => null,
            OnlineEntryEnd.Retired => null,
            OnlineEntryEnd.Offline => OfflineText(result.Connectivity),
            OnlineEntryEnd.NoPrivilege => PrivilegeTexts.DenialText(result.Multiplayer.Check),
            OnlineEntryEnd.PrivilegeCheckFailed => PrivilegeTexts.RefusalText(result.Multiplayer.Check),
            OnlineEntryEnd.EarlierWork => ReadinessText(result.Cleanup),
            OnlineEntryEnd.SessionBusy => TextId.OnlineSessionBusy,
            OnlineEntryEnd.NoOnlineSignIn => OnlineSignInText(result.OnlineSignInFailure),
        };

        // The words when the sign-in to the online service that an entry asked for did not work.
        // The device's gate did not say offline then, so a failure of the network gets the words of a
        // device with no internet. No words blame the XBOX network for a failure of the online service.
        private static TextId OnlineSignInText(PlatformStatus failure) => failure switch
        {
            PlatformStatus.NetworkFailure => TextId.OfflineNoInternet,
            PlatformStatus.TimedOut => TextId.TimedOut,
            PlatformStatus.NotSignedIn => TextId.NotSignedIn,
            PlatformStatus.Unavailable => TextId.OnlinePlayUnavailable,
            _ => TextId.ServiceError,
        };

        private static FailureMessage? OpeningMessage(OpeningResult result) => result.End switch
        {
            // A success and a silent end show no message.
            OpeningEnd.Hosted => null,
            OpeningEnd.Joined => null,
            OpeningEnd.Canceled => null,
            OpeningEnd.Replaced => null,
            OpeningEnd.Retired => null,

            OpeningEnd.TimedOut => Back(
                result.Kind == OpeningKind.Host ? TextId.HostCreateTimedOut : TextId.JoinTimedOut),
            OpeningEnd.Offline => Back(OfflineText(result.Connectivity)),
            OpeningEnd.ServiceFailed => OpeningServiceMessage(result.Status),
            OpeningEnd.BadCode => new FailureMessage(
                TextId.JoinCodeLength,
                NextStep.Back,
                TextArgument.Number("count", JoinCode.Length)),
            OpeningEnd.JoinFailed => JoinFailureMessage(result.JoinFailure, result.Code),
            OpeningEnd.Incompatible => For(result.Check),
            OpeningEnd.Refused => For(result.Refusal),
            OpeningEnd.HostChangedBeforeJoin => Back(TextId.HostChangedBeforeJoin),
            OpeningEnd.HostLeftBeforeJoin => Back(TextId.HostLeftBeforeJoin),

            // Godot words a lobby that offers no network as a lobby that
            // takes no new players, and its log tells the two apart.
            OpeningEnd.NoNetwork => Back(TextId.JoinNotJoinable),

            // A network that a suspend ended shows the suspend's own notice.
            OpeningEnd.NetworkLost => ConnectionEndText(result.Connection.Reason) is { } text
                ? Back(text)
                : (FailureMessage?)null,
        };

        // A failed join of a lobby has Godot's words for each kind.
        // A lobby full at the search keeps the host's words for a full match.
        private static FailureMessage JoinFailureMessage(LobbyJoinFailure failure, JoinCode code) => failure switch
        {
            // A join with no kind failed in another way, which its status words.
            LobbyJoinFailure.None => OpeningServiceMessage(PlatformStatus.Failed),

            LobbyJoinFailure.NotFound => code.IsEmpty
                ? Back(TextId.InviteMatchUnavailable)
                : new FailureMessage(TextId.JoinCodeNotFound, NextStep.Back, TextArgument.Text("code", code.Text)),
            LobbyJoinFailure.Full => Back(TextId.JoinRefusedSessionFull),

            // A join with no code, by an invitation's connection string, gets words that name no code.
            LobbyJoinFailure.SearchFailed => Back(code.IsEmpty ? TextId.JoinFailedUnknown : TextId.JoinSearchFailed),
            LobbyJoinFailure.Ended => Back(TextId.JoinMatchEnded),
            LobbyJoinFailure.NotJoinable => Back(TextId.JoinNotJoinable),
            LobbyJoinFailure.AlreadyIn => Back(TextId.JoinAlreadyIn),
            LobbyJoinFailure.InAnotherLobby => Back(TextId.JoinInAnotherLobby),
            LobbyJoinFailure.Banned => Back(TextId.JoinBanned),
            LobbyJoinFailure.NotAllowed => Back(TextId.JoinNotAllowed),
            LobbyJoinFailure.SignedOut => Back(TextId.JoinSignedOut),
            LobbyJoinFailure.Busy => Back(TextId.JoinBusy),
            LobbyJoinFailure.ServiceError => Back(TextId.JoinServiceUnavailable),
            LobbyJoinFailure.Unknown => Back(TextId.JoinFailedUnknown),
        };

        private static TextId? HostedSessionEndText(HostedSessionResult result) => result.End switch
        {
            // A silent end shows no message.
            HostedSessionEnd.Left => null,
            HostedSessionEnd.Retired => null,

            HostedSessionEnd.HostLeft => TextId.SessionHostLeft,
            HostedSessionEnd.HostChanged => TextId.SessionHostChanged,

            // A network that a suspend ended shows the suspend's own notice.
            // A network that the device's loss ended says whether the device has no network or no internet.
            HostedSessionEnd.ConnectionLost => result.Connection.Reason == ConnectionEndReason.ConnectivityLost
                ? OfflineText(result.Connectivity)
                : ConnectionEndText(result.Connection.Reason),
            HostedSessionEnd.LobbyLost => TextId.SessionLobbyLost,
            HostedSessionEnd.LobbyUnconfirmed => TextId.SessionLobbyUnconfirmed,
        };

        private static FailureMessage? InviteJoinMessage(InviteJoinResult result) => result.End switch
        {
            // A hand-over shows the messages of the flow that took the player, and a silent end shows none.
            InviteJoinEnd.HandedOver => null,
            InviteJoinEnd.Canceled => null,
            InviteJoinEnd.Retired => null,

            InviteJoinEnd.EntryRefused => OnlineEntryText(result.Entry) is { } entryText
                ? Back(entryText)
                : (FailureMessage?)null,

            // A failed join with no kind failed in another way, which its status words.
            InviteJoinEnd.LobbyJoinFailed => result.JoinFailure == LobbyJoinFailure.None
                ? OpeningServiceMessage(result.Status)
                : JoinFailureMessage(result.JoinFailure, default),
            InviteJoinEnd.Refused => InviteDestinationMessage(result.Destination),
            InviteJoinEnd.QuickMatchRefused => QuickMatchRefusalText(result.QuickMatchRefusal) is { } refusalText
                ? Back(refusalText)
                : (FailureMessage?)null,
            InviteJoinEnd.ReceiverBusy => Back(TextId.OnlineSessionBusy),
            InviteJoinEnd.AdmissionRefused => For(result.Refusal),
            InviteJoinEnd.HostLeft => Back(TextId.HostLeftBeforeJoin),

            // A network that a suspend ended shows the suspend's own notice.
            InviteJoinEnd.NetworkLost => ConnectionEndText(result.Connection.Reason) is { } connectionText
                ? Back(connectionText)
                : (FailureMessage?)null,
            InviteJoinEnd.Offline => Back(OfflineText(result.Connectivity)),
            InviteJoinEnd.ServiceFailed => OpeningServiceMessage(result.Status),
            InviteJoinEnd.TimedOut => Back(TextId.JoinTimedOut),
        };

        private static TextId? InvitationEndText(InvitationOutcome outcome) => outcome.End switch
        {
            // The start of the join, a request for the lobby that
            // the player is in, and the silent ends show no message.
            InvitationEnd.JoinStarts => null,
            InvitationEnd.AlreadyInLobby => null,
            InvitationEnd.Replaced => null,
            InvitationEnd.Canceled => null,
            InvitationEnd.Dropped => null,

            InvitationEnd.Expired => ExpiredInvitationText(outcome.LastWait),
            InvitationEnd.RestartRequired => ReadinessText(CleanupReadiness.RestartRequired),
            InvitationEnd.NoMatch => TextId.InviteMatchUnavailable,
        };

        private static TextId ExpiredInvitationText(InvitationWait lastWait) => lastWait switch
        {
            InvitationWait.None => TextId.InviteExpired,
            InvitationWait.SignIn => TextId.InviteExpired,
            InvitationWait.Saves => TextId.InviteExpired,
            InvitationWait.Screen => TextId.InviteExpired,
            InvitationWait.JoinRunning => TextId.InviteExpired,
            InvitationWait.PlayEnding => TextId.InviteExpired,
            InvitationWait.CleanupPending => TextId.OnlineCleanupPending,
            InvitationWait.RecoveryLimitMissing => TextId.OnlineCleanupStuck,
            InvitationWait.LookUp => TextId.InviteExpired,
            InvitationWait.Network => TextId.InviteExpired,
        };
#pragma warning restore CS8524

        /// <summary>
        /// The words of a failed service call: the words of its status, or the general words of a
        /// group that ended when the status has none. A wrong sandbox gets the general words too,
        /// because its own message needs the sandbox's name.
        /// </summary>
        private static TextId ServiceFailureText(PlatformStatus status)
            => status == PlatformStatus.WrongSandbox
                ? TextId.QuickMatchEnded
                : MessageFor(status)?.Text ?? TextId.QuickMatchEnded;

        /// <summary>
        /// The message of a failed service call in an opening: the message of its status, or the general
        /// words of a service that did not work when the status has none. A wrong sandbox gets the general
        /// words too, because its own message needs the sandbox's name.
        /// </summary>
        private static FailureMessage OpeningServiceMessage(PlatformStatus status)
            => status == PlatformStatus.WrongSandbox
                ? new FailureMessage(TextId.ServiceError, NextStep.RetryOrBack)
                : MessageFor(status) ?? new FailureMessage(TextId.ServiceError, NextStep.RetryOrBack);

        private static FailureMessage Back(TextId text) => new FailureMessage(text, NextStep.Back);

        private static FailureMessage? InviteDestinationMessage(InviteDestination destination)
            => TryFor(destination, out var message) ? message : (FailureMessage?)null;

        /// <summary>
        /// The message for a match on another protocol version. It names both versions, and
        /// the host's build when the build is known, so that the player can report it.
        /// </summary>
        private static FailureMessage VersionMismatch(string matchVersion, BuildId hostBuild)
        {
            var yourVersion = TextArgument.Text("yourVersion", NetProtocol.VersionString);

            // Only a build with no version check publishes no version, so that match is older.
            if (matchVersion.Length == 0)
            {
                return new FailureMessage(TextId.JoinRefusedOlderVersion, NextStep.Back, yourVersion);
            }

            var match = TextArgument.Text("matchVersion", matchVersion);

            return hostBuild.IsEmpty
                ? new FailureMessage(TextId.JoinRefusedDifferentVersion, NextStep.Back, match, yourVersion)
                : new FailureMessage(
                    TextId.JoinRefusedDifferentVersionAndBuild,
                    NextStep.Back,
                    match,
                    yourVersion,
                    TextArgument.Text("hostBuild", hostBuild.Value));
        }
    }
}
