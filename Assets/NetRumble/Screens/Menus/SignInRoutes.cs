// The ways to sign the player in that the sign-in screen offers, each with the steps that it reports.
#nullable enable

using System;
using System.Threading.Tasks;
using NetRumble.Platform;
using NetRumble.Platform.Identity;

namespace NetRumble.Screens.Menus
{
    /// <summary>One way to sign the player in: an identity service, and the steps of its sign-in.</summary>
    public sealed class SignInRoute
    {
        private readonly IIdentityService _identity;
        private readonly ISignInProgress _progress;

        /// <param name="identity">The identity service that signs the player in.</param>
        /// <param name="progress">The steps of the sign-in of <paramref name="identity"/>.</param>
        /// <param name="sandbox">
        /// The sandbox of the title, which the device must be in for this sign-in, or null when the
        /// sign-in needs no sandbox. The message for a wrong sandbox names it.
        /// </param>
        /// <exception cref="ArgumentException"><paramref name="sandbox"/> is empty or blank.</exception>
        public SignInRoute(IIdentityService identity, ISignInProgress progress, string? sandbox = null)
        {
            _identity = identity ?? throw new ArgumentNullException(nameof(identity));
            _progress = progress ?? throw new ArgumentNullException(nameof(progress));

            if (sandbox is not null && string.IsNullOrWhiteSpace(sandbox))
            {
                throw new ArgumentException("A sandbox has a name.", nameof(sandbox));
            }

            Sandbox = sandbox;
        }

        /// <summary>The signed-in player, or null.</summary>
        internal PlatformUser? Player => _identity.CurrentUser;

        /// <summary>The sandbox of the title for the message of a wrong sandbox, or null.</summary>
        internal string? Sandbox { get; }

        /// <summary>The step that the sign-in is on.</summary>
        internal SignInStage Stage => _progress.CurrentStage;

        /// <summary>Starts the sign-in, or joins the one that runs.</summary>
        internal Task<PlatformResult> SignIn() => _identity.SignInAsync();

        /// <summary>Stops a sign-in that runs, and signs the player out of the game.</summary>
        internal void Cancel() => _identity.SignOut();

        /// <summary>Calls <paramref name="handler"/> with each new step, on the main thread.</summary>
        internal void FollowSteps(Action<SignInStage> handler) => _progress.StageChanged += handler;

        /// <summary>Stops the calls of <see cref="FollowSteps"/>.</summary>
        internal void StopFollowingSteps(Action<SignInStage> handler) => _progress.StageChanged -= handler;
    }

    /// <summary>The ways to sign the player in that the sign-in screen offers.</summary>
    public sealed class SignInRoutes
    {
        /// <param name="platform">
        /// The sign-in of the platform. Until the XBOX sign-in comes, it answers that this build
        /// does not have the feature.
        /// </param>
        public SignInRoutes(SignInRoute platform)
        {
            Platform = platform ?? throw new ArgumentNullException(nameof(platform));
        }

        internal SignInRoute Platform { get; }

        internal bool AllowsQuickStart(SignInRoute route) => ReferenceEquals(route, Platform);
    }
}
