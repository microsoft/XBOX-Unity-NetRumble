// The steps of a sign-in, which the sign-in screen names while the player waits.
// Ported from Godot NetRumble identity_service.gd and services.gd.
#nullable enable

namespace NetRumble.Platform.Identity
{
    /// <summary>The step that a sign-in is on.</summary>
    /// <remarks>
    /// <para>
    /// A sign-in is a chain of platform calls, and some of them take seconds. The sign-in
    /// screen names the current step under its spinner, so a step that stalls names itself
    /// without a debugger. The screen gets the words of each step from the string table.
    /// </para>
    /// <para>
    /// The steps are the steps of Godot NetRumble's sign-in, in their order: the start, the
    /// end of the previous player's session, the XBOX sign-in, the PlayFab sign-in, and then
    /// the saves. A sign-in reports only the steps that it takes.
    /// </para>
    /// </remarks>
    public enum SignInStage
    {
        /// <summary>No step of a sign-in runs.</summary>
        None = 0,

        /// <summary>The sign-in has started.</summary>
        Starting,

        /// <summary>
        /// The previous sign-in ends first: the match session of the previous player,
        /// or PlayFab's use of an XBOX user who has signed out, which the game removes before it adds a user again.
        /// </summary>
        FinishingPreviousSession,

        /// <summary>The Microsoft GDK starts.</summary>
        StartingGdk,

        /// <summary>The game looks for an XBOX account that is signed in on the device.</summary>
        FindingXboxAccount,

        /// <summary>The game signs in the device's default XBOX account, without a question to the player.</summary>
        SigningInToXbox,

        /// <summary>The system's XBOX sign-in screen waits for the player.</summary>
        WaitingForXboxSignIn,

        /// <summary>PlayFab starts.</summary>
        StartingPlayFab,

        /// <summary>The XBOX account signs in to PlayFab.</summary>
        SigningInToPlayFab,

        /// <summary>The game gives the player's gamertag to PlayFab, as the display name.</summary>
        PublishingGamertag,

        /// <summary>The game prepares the player's saves and reads them.</summary>
        SyncingSaves,
    }
}
