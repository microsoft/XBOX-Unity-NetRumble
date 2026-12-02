// Turns the results of the PlayFab adapter into NetRumble's platform results, for the adapters over the PlayFab
// adapter.
#nullable enable

using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Platform;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>Turns the result of a PlayFab adapter call into a <see cref="PlatformResult"/>.</summary>
    /// <remarks>
    /// The screens word a platform result from its status, so the status says what the player can do:
    /// the device is offline, the call ran out of time, the PlayFab adapter does not run, or the call failed.
    /// The raw detail names the call and the PlayFab adapter's code for the log.
    /// A result of the PlayFab adapter holds no ID, name or token, so the detail is safe for the log.
    /// </remarks>
    internal static class KitResults
    {
        /// <summary>The platform result of <paramref name="result"/>, from <paramref name="call"/>.</summary>
        public static PlatformResult ToPlatform(string call, KitResult result)
        {
            if (result.Succeeded)
            {
                return PlatformResult.Ok();
            }

            return result.Code switch
            {
                KitErrorCode.Canceled => PlatformResult.Canceled(),
                KitErrorCode.TimedOut => PlatformResult.Fail(
                    PlatformStatus.TimedOut,
                    KitCallText.Describe(call, result)),
                KitErrorCode.Offline => PlatformResult.Fail(
                    PlatformStatus.NetworkFailure,
                    KitCallText.Describe(call, result)),
                KitErrorCode.FeatureUnavailable => PlatformResult.Fail(
                    PlatformStatus.Unavailable,
                    KitCallText.Describe(call, result)),
                KitErrorCode.ShutDown => PlatformResult.Fail(
                    PlatformStatus.Unavailable,
                    KitCallText.Describe(call, result)),
                _ => PlatformResult.Fail(PlatformStatus.Failed, KitCallText.Describe(call, result)),
            };
        }

        /// <summary>
        /// True for a refusal that the same call can overcome in a later frame: the PlayFab adapter says that a retry
        /// may help, and the reason is a busy state or a full pool. An offline device is not retried: its request ends
        /// at once.
        /// </summary>
        public static bool IsWorthRetry(KitResult result)
            => result.Failed
                && result.RetryMayHelp
                && (result.Code == KitErrorCode.InvalidState || result.Code == KitErrorCode.PoolFull);

        /// <summary>
        /// The platform result of a call of a sign-in step, such as a PlayFab sign-in or the change of
        /// the display name, from <paramref name="call"/>. The raw detail names the call and its code.
        /// </summary>
        /// <remarks>
        /// The game ends a sign-in step itself: a cancel at a sign-out, or the shutdown of the PlayFab adapter when the
        /// game quits. So both give Canceled here, where <see cref="ToPlatform"/> calls a shutdown Unavailable.
        /// </remarks>
        public static PlatformResult ToSignInStep(string call, KitResult result)
        {
            if (result.Succeeded)
            {
                return PlatformResult.Ok();
            }

            switch (result.Code)
            {
                // The game ended the call: a sign-out, or the shutdown of the PlayFab adapter when the game quits.
                case KitErrorCode.Canceled:
                case KitErrorCode.ShutDown:
                    return PlatformResult.Canceled();

                case KitErrorCode.TimedOut:
                    return PlatformResult.Fail(PlatformStatus.TimedOut, KitCallText.Describe(call, result));

                // The PlayFab adapter's gate says that the device has no connection.
                case KitErrorCode.Offline:
                    return PlatformResult.Fail(PlatformStatus.NetworkFailure, KitCallText.Describe(call, result));

                // The settings turn the sign-in off, or this build does not have it.
                case KitErrorCode.FeatureUnavailable:
                    return PlatformResult.Fail(PlatformStatus.Unavailable, KitCallText.Describe(call, result));

                // A PlayFab sign-in that may make no account found none (XR-013). No retry changes that before the
                // player signs in again, so online play is unavailable for the player, as MonoGame NetRumble says.
                case KitErrorCode.NotFound:
                    return PlatformResult.Fail(PlatformStatus.Unavailable, KitCallText.Describe(call, result));

                // The PlayFab adapter cannot tell from an HRESULT of PlayFab
                // whether a retry helps, so every refusal offers one.
                default:
                    return PlatformResult.Fail(PlatformStatus.Failed, KitCallText.Describe(call, result));
            }
        }

        /// <summary>
        /// True for a final result of a PlayFab call that ended before PlayFab answered. Its call goes on.
        /// </summary>
        public static bool EndedBeforeAnswer(KitResult result)
            => result.Code == KitErrorCode.Canceled
                || result.Code == KitErrorCode.TimedOut
                || result.Code == KitErrorCode.ShutDown;

        /// <summary>
        /// The name of the PlayFab adapter's error code of a call that failed,
        /// for an outcome line, or null for a call that worked.
        /// </summary>
        public static string? ErrorName(KitResult result) => result.Failed ? result.Code.ToString() : null;
    }
}
