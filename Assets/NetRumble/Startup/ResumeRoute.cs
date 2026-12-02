// The screens after a resume: sign-in after a suspend, the same screens after PC sleep, or the menu with a notice.
// Godot NetRumble routes the player after a resume in main.gd.
#nullable enable

using System;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Screens;
using Debug = UnityEngine.Debug;

namespace NetRumble.Startup
{
    /// <summary>The screens that the route chose after a resume, as its outcome line names them.</summary>
    /// <remarks>Zero is not a route, so an unset value never reads as one.</remarks>
    internal enum ResumeRouteChoice
    {
        /// <summary>The screens stay as they were, and a Practice match goes on.</summary>
        Kept = 1,

        /// <summary>A new main menu, for a player whose saves need no new load.</summary>
        MainMenu,

        /// <summary>A new sign-in screen, which loads the player's saves again, then the main menu.</summary>
        SignInReload,

        /// <summary>Nobody is signed in, so the sign-in screen stays.</summary>
        SignInStays,
    }

    /// <summary>
    /// The screens after a resume. After the platform's suspend, every match has ended,
    /// and the online player's saves were released, so the screens start again from a known place.
    /// After the sleep of a PC, the screens stay where they were, unless the sleep ended an online match.
    /// </summary>
    /// <remarks>
    /// <para>After the platform's suspend:</para>
    /// <list type="bullet">
    /// <item>An online player is still signed in: the sign-in screen loads the player's saves
    /// again at once, and then the main menu opens.</item>
    /// <item>Nobody is signed in: the sign-in screen stays, and a sign-in that the suspend ended
    /// gets its result in this update.</item>
    /// </list>
    /// <para>After the sleep of a PC, the saves of a signed-in player stay bound when they were ready:</para>
    /// <list type="bullet">
    /// <item>No match ended: the screens stay as they were, and a Practice match goes on.</item>
    /// <item>An online match ended: the main menu opens, and it says so.</item>
    /// <item>The online player's saves were not ready: as after a suspend, the sign-in screen loads them.</item>
    /// <item>Nobody is signed in: the sign-in screen stays.</item>
    /// </list>
    /// <para>
    /// When the suspend or the sleep ended a match, the main menu then says so.
    /// The route runs before the account's update of the same frame. When the account then finds
    /// that the player's XBOX account signed out meanwhile, the account reactions show the sign-in
    /// screen with their own notice, after this route. Each route writes its outcome line.
    /// </para>
    /// </remarks>
    internal sealed class ResumeRoute
    {
        private readonly SignInServices _signIn;
        private readonly ScreenStack _stack;
        private readonly GameScreens _screens;

        /// <param name="signIn">The ways to sign in, which tell who is signed in.</param>
        /// <param name="stack">The screens, which the route replaces.</param>
        /// <param name="screens">The screens of the game, for the sign-in screen and the main menu.</param>
        public ResumeRoute(SignInServices signIn, ScreenStack stack, GameScreens screens)
        {
            _signIn = signIn ?? throw new ArgumentNullException(nameof(signIn));
            _stack = stack ?? throw new ArgumentNullException(nameof(stack));
            _screens = screens ?? throw new ArgumentNullException(nameof(screens));
        }

        /// <summary>Shows the screens that make sense after the suspend or the sleep.</summary>
        public void Show(ResumeFacts facts)
        {
            if (facts.Kind == SuspendKind.Sleep)
            {
                ShowAfterSleep(facts.MatchEnded);
                return;
            }

            ShowAfterSuspend(facts.MatchEnded);
        }

        private void ShowAfterSuspend(bool matchEnded)
        {
            if (_signIn.Online.CurrentUser is not null)
            {
                Debug.Log(
                    "NetRumble lifecycle: "
                        + "after the resume, the sign-in screen loads the player's saves again, and then the main menu "
                        + "opens.");
                _stack.ReplaceAll(_screens.AcquireUserAfterResume(matchEnded));
                LifecycleOutcomes.ResumeRouted(ResumeRouteChoice.SignInReload, matchEnded);
                return;
            }

            Debug.Log("NetRumble lifecycle: after the resume, nobody is signed in, so the sign-in screen stays.");
            LifecycleOutcomes.ResumeRouted(ResumeRouteChoice.SignInStays, notice: false);
        }

        private void ShowAfterSleep(bool matchEnded)
        {
            if (_signIn.Online.CurrentUser is { } player)
            {
                if (!_signIn.HasReadySaves(player))
                {
                    Debug.Log(
                        "NetRumble lifecycle: "
                            + "after the wake, the player's saves were not ready, so the sign-in screen loads them.");
                    _stack.ReplaceAll(_screens.AcquireUserAfterResume(matchEnded));
                    LifecycleOutcomes.ResumeRouted(ResumeRouteChoice.SignInReload, matchEnded);
                    return;
                }

                KeepOrShowMainMenu(player, matchEnded);
                return;
            }

            Debug.Log("NetRumble lifecycle: after the wake, nobody is signed in, so the sign-in screen stays.");
            LifecycleOutcomes.ResumeRouted(ResumeRouteChoice.SignInStays, notice: false);
        }

        /// <summary>
        /// After a sleep, for a player with ready saves:
        /// the main menu that says that a match ended, or else the screens as they were.
        /// </summary>
        private void KeepOrShowMainMenu(PlatformUser player, bool matchEnded)
        {
            if (matchEnded)
            {
                Debug.Log("NetRumble lifecycle: the sleep ended an online match, so the main menu opens and says so.");
                _stack.ReplaceAll(_screens.MainMenuAfterResume(player, matchEnded: true));
                LifecycleOutcomes.ResumeRouted(ResumeRouteChoice.MainMenu, notice: true);
                return;
            }

            Debug.Log("NetRumble lifecycle: after the wake, the screens stay as they were.");
            LifecycleOutcomes.ResumeRouted(ResumeRouteChoice.Kept, notice: false);
        }
    }
}
