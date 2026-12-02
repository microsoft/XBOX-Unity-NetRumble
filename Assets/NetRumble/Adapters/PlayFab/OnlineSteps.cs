// The ends of the sign-in steps and of the PlayFab adapter's shutdown, with their codes, for the start-up's outcome
// lines.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Adapters.Xbox;
using NetRumble.Platform;
using NetRumble.Platform.Networking;
using ConnectivityStatus = NetRumble.Platform.Networking.ConnectivityStatus;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>
    /// A step of a sign-in that ends with an outcome: a step of the online account.
    /// </summary>
    public enum AccountStep : byte
    {
        /// <summary>The check of the title and the sandbox, at the start of each attempt.</summary>
        TitleCheck = 1,

        /// <summary>The add of the XBOX user who started the game.</summary>
        XboxUser = 2,

        /// <summary>The sign-in of the XBOX user to PlayFab.</summary>
        PlayFabSignIn = 3,

        /// <summary>The change of the PlayFab display name to the classic gamertag.</summary>
        DisplayName = 4,

        /// <summary>A whole attempt, with its one result.</summary>
        SignIn = 5,

        /// <summary>
        /// The sign-out of a signed-in player, also when the player's XBOX account has signed out of the system.
        /// </summary>
        SignOut = 6,

        /// <summary>
        /// The preparation of the player's XBOX saves and the reads of the three saves, before the player is ready.
        /// </summary>
        Saves = 7,

        /// <summary>
        /// The removal of an XBOX user who has signed out of the system, once the PlayFab adapter no longer uses the
        /// user.
        /// </summary>
        XboxUserRemoval = 8,

        /// <summary>
        /// The check of the communications privilege after the privileges of the player's XBOX account changed.
        /// </summary>
        Communications = 9,
    }

    /// <summary>How a step of a sign-in ended.</summary>
    public enum StepOutcome : byte
    {
        /// <summary>The step did what it should.</summary>
        Worked = 1,

        /// <summary>The step failed. Its status and its codes say why.</summary>
        Failed = 2,

        /// <summary>A sign-out or the end of the game stopped the step.</summary>
        Canceled = 3,

        /// <summary>The step ended before its service answered, so nobody knows whether its call took effect.</summary>
        NotKnown = 4,

        /// <summary>
        /// The PlayFab adapter's shutdown had already ended the sign-in, so the sign-out had nothing left to end.
        /// </summary>
        EndedByShutdown = 5,

        /// <summary>
        /// The step did not run, or it failed, and the account went on without it: a sign-in without PlayFab.
        /// Its status, and its codes when a call ran, say why. The first online choice tries PlayFab again,
        /// unless the status is Unavailable: no retry changes that refusal before the player signs in again.
        /// </summary>
        Deferred = 6,
    }

    /// <summary>
    /// The end of one step of a sign-in, for the start-up's outcome line. It holds a status,
    /// a part of the title check, codes and a time: never a name, an ID or text from a service.
    /// </summary>
    /// <remarks>
    /// The codes are the ones that <see cref="PlatformResult"/> deliberately does not carry: the HRESULT of a GDK or
    /// the PlayFab adapter call, and the name of the PlayFab adapter's error code. Only the start-up sees them. The
    /// screens never do.
    /// </remarks>
    public readonly struct AccountStepEnd
    {
        internal AccountStepEnd(
            AccountStep step,
            StepOutcome outcome,
            PlatformStatus status,
            TitleCheckPart part,
            int code,
            string? kitError,
            TimeSpan duration)
            : this(
                step,
                outcome,
                status,
                part,
                code,
                kitError,
                duration,
                ConnectivityStatus.Unknown,
                withoutPlayFab: false,
                withoutAccountCreation: false)
        {
        }

        private AccountStepEnd(
            AccountStep step,
            StepOutcome outcome,
            PlatformStatus status,
            TitleCheckPart part,
            int code,
            string? kitError,
            TimeSpan duration,
            ConnectivityStatus connectivity,
            bool withoutPlayFab,
            bool withoutAccountCreation)
        {
            Step = step;
            Outcome = outcome;
            Status = status;
            Part = part;
            Code = code;
            KitError = kitError;
            Duration = duration;
            Connectivity = connectivity;
            WithoutPlayFab = withoutPlayFab;
            WithoutAccountCreation = withoutAccountCreation;
        }

        /// <summary>The step that ended.</summary>
        public AccountStep Step { get; }

        /// <summary>How it ended.</summary>
        public StepOutcome Outcome { get; }

        /// <summary>The status of its result.</summary>
        public PlatformStatus Status { get; }

        /// <summary>For the title check, the part that failed. None otherwise.</summary>
        public TitleCheckPart Part { get; }

        /// <summary>The HRESULT of the GDK or the PlayFab adapter call that ended the step, or 0.</summary>
        public int Code { get; }

        /// <summary>
        /// The name of the PlayFab adapter's error code of the call that ended the step,
        /// or null for a step without a PlayFab adapter call.
        /// </summary>
        public string? KitError { get; }

        /// <summary>How long the step ran, or zero when nobody measured it.</summary>
        public TimeSpan Duration { get; }

        /// <summary>
        /// For a PlayFab sign-in that the account skipped because the device
        /// was surely offline, the device's connection then. Unknown otherwise.
        /// </summary>
        public ConnectivityStatus Connectivity { get; }

        /// <summary>True for a sign-in or a sign-out of a player who has no PlayFab sign-in.</summary>
        public bool WithoutPlayFab { get; }

        /// <summary>
        /// True for the add of an XBOX user whose PlayFab sign-ins may make no PlayFab account,
        /// because of the user's age group (XR-013). It never says which age group.
        /// </summary>
        public bool WithoutAccountCreation { get; }

        /// <summary>
        /// The PlayFab sign-in of an attempt did not happen now: the account skipped it,
        /// because the device was surely offline (<paramref name="connectivity"/> says how),
        /// or its call failed (the codes say how). The attempt goes on without it.
        /// </summary>
        internal static AccountStepEnd PlayFabDeferred(
            PlatformStatus status,
            ConnectivityStatus connectivity,
            int code,
            string? kitError,
            TimeSpan duration)
            => new AccountStepEnd(
                AccountStep.PlayFabSignIn,
                StepOutcome.Deferred,
                status,
                TitleCheckPart.None,
                code,
                kitError,
                duration,
                connectivity,
                withoutPlayFab: false,
                withoutAccountCreation: false);

        /// <summary>A whole attempt, or a sign-out, of a player who has no PlayFab sign-in. It worked.</summary>
        internal static AccountStepEnd WorkedWithoutPlayFab(AccountStep step, TimeSpan duration)
            => new AccountStepEnd(
                step,
                StepOutcome.Worked,
                PlatformStatus.Ok,
                TitleCheckPart.None,
                0,
                null,
                duration,
                ConnectivityStatus.Unknown,
                withoutPlayFab: true,
                withoutAccountCreation: false);

        /// <summary>
        /// The add of an XBOX user whose PlayFab sign-ins may make no PlayFab account (XR-013). It worked.
        /// </summary>
        internal static AccountStepEnd XboxUserWithoutAccountCreation(TimeSpan duration)
            => new AccountStepEnd(
                AccountStep.XboxUser,
                StepOutcome.Worked,
                PlatformStatus.Ok,
                TitleCheckPart.None,
                0,
                null,
                duration,
                ConnectivityStatus.Unknown,
                withoutPlayFab: false,
                withoutAccountCreation: true);

        /// <summary>
        /// A step without a call of the PlayFab adapter, with its result.
        /// A step of the XBOX side gives the HRESULT of its GDK call, or 0.
        /// </summary>
        internal static AccountStepEnd Of(AccountStep step, PlatformResult result, TimeSpan duration, int code = 0)
            => new AccountStepEnd(step, OutcomeOf(result), result.Status, TitleCheckPart.None, code, null, duration);

        /// <summary>A step with a call of the PlayFab adapter, with its result and the codes of the call's
        /// result.</summary>
        internal static AccountStepEnd OfKitCall(
            AccountStep step,
            PlatformResult result,
            KitResult call,
            TimeSpan duration)
            => new AccountStepEnd(
                step,
                OutcomeOf(result),
                result.Status,
                TitleCheckPart.None,
                call.HResult,
                KitResults.ErrorName(call),
                duration);

        /// <summary>
        /// The change of the display name, with the codes of the call's result.
        /// A call that ended before PlayFab answered may have taken effect, so its outcome is not known.
        /// </summary>
        internal static AccountStepEnd OfDisplayName(KitResult call, TimeSpan duration)
        {
            var outcome = call.Succeeded
                ? StepOutcome.Worked
                : KitResults.EndedBeforeAnswer(call) ? StepOutcome.NotKnown : StepOutcome.Failed;
            var status = KitResults.ToSignInStep("PlayerSignIn.SetDisplayName", call).Status;
            return new AccountStepEnd(
                AccountStep.DisplayName,
                outcome,
                status,
                TitleCheckPart.None,
                call.HResult,
                KitResults.ErrorName(call),
                duration);
        }

        /// <summary>
        /// How a step with <paramref name="result"/> ended:
        /// it worked, a sign-out or the end of the game canceled it, or it failed.
        /// </summary>
        internal static StepOutcome OutcomeOf(PlatformResult result)
            => result.Succeeded ? StepOutcome.Worked : result.WasCanceled ? StepOutcome.Canceled : StepOutcome.Failed;
    }

    /// <summary>How the PlayFab adapter's shutdown ended, and so whether the XBOX side may stop.</summary>
    public enum ShutdownOutcome : byte
    {
        /// <summary>The PlayFab adapter shut down with success, so the XBOX side stops.</summary>
        Worked = 1,

        /// <summary>
        /// The PlayFab adapter could not confirm that its shutdown closed everything, so the XBOX side stays open.
        /// </summary>
        NotConfirmed = 2,

        /// <summary>
        /// Native work of the PlayFab adapter still runs after its time limit, so the XBOX side stays open.
        /// In the Editor, a second end follows when the work has ended.
        /// </summary>
        NativeWorkRuns = 3,

        /// <summary>The PlayFab adapter never ran in this session, so the XBOX side stops.</summary>
        NotRunning = 4,

        /// <summary>
        /// The start of the PlayFab adapter failed, and it can still be closing what it started, so the XBOX side stays
        /// open.
        /// </summary>
        StartFailed = 5,
    }

    /// <summary>
    /// The end of the PlayFab adapter's shutdown, for the start-up's outcome lines: an outcome, codes and a time.
    /// </summary>
    public readonly struct PlayFabShutdown
    {
        internal PlayFabShutdown(ShutdownOutcome outcome, int code, string? kitError, TimeSpan duration)
        {
            Outcome = outcome;
            Code = code;
            KitError = kitError;
            Duration = duration;
        }

        /// <summary>How the shutdown ended.</summary>
        public ShutdownOutcome Outcome { get; }

        /// <summary>The HRESULT of the shutdown's result, or 0.</summary>
        public int Code { get; }

        /// <summary>The name of the PlayFab adapter's error code of the shutdown's result, or null when it had
        /// none.</summary>
        public string? KitError { get; }

        /// <summary>The time from the start of the stop to this end.</summary>
        public TimeSpan Duration { get; }

        /// <summary>True when the XBOX side stops after this end.</summary>
        public bool LetsXboxSideStop => Outcome == ShutdownOutcome.Worked || Outcome == ShutdownOutcome.NotRunning;
    }
}
