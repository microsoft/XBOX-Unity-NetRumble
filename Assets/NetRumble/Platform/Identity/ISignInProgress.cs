// The step that a sign-in is on, for the sign-in screen.
// Ported from Godot NetRumble services.gd.
#nullable enable

using System;

namespace NetRumble.Platform.Identity
{
    /// <summary>The step that a sign-in is on, so that the sign-in screen can name it.</summary>
    /// <remarks>
    /// <para>
    /// It reports on the sign-in of the identity service that it comes with. The thread rules
    /// of <see cref="IIdentityService"/> apply: the implementation raises
    /// <see cref="StageChanged"/> on the game's main thread, from its own update, and never
    /// while a call into it runs.
    /// </para>
    /// <para>
    /// The values are steps, not words. The screen gets the words of each step from the string
    /// table, so the words stay in one place and can be translated.
    /// </para>
    /// </remarks>
    public interface ISignInProgress
    {
        /// <summary>The step that the sign-in is on now, or <see cref="SignInStage.None"/> when no step runs.</summary>
        SignInStage CurrentStage { get; }

        /// <summary>
        /// The sign-in moved to another step. <see cref="SignInStage.None"/> means that the
        /// sign-in has ended, or stopped.
        /// </summary>
        event Action<SignInStage>? StageChanged;
    }
}
