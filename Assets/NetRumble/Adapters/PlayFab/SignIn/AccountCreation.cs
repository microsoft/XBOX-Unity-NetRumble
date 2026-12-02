namespace NetRumble.Adapters.PlayFab.SignIn
{
    /// <summary>
    /// Whether an Xbox sign-in may create a PlayFab account for an Xbox user who has no account in the title.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Give it to <see cref="PlayerSignIn.SignInWithXboxUser"/>.
    /// <see cref="PlayerSignIn.Refresh"/> uses the value of that sign-in.
    /// </para>
    /// <para>
    /// Your game decides. The XBOX Requirement XR-013 asks a title to check the user's age group before it creates
    /// or links a publisher account, because a child account needs parental consent through the publisher's
    /// own account flow. MonoGame NetRumble reads the age group with <c>XUserGetAgeGroup</c> of the GDK,
    /// and it creates no account for a child or for a user whose age group is unknown. The PlayFab adapter does not
    /// read the age group.
    /// </para>
    /// </remarks>
    public enum AccountCreation
    {
        /// <summary>
        /// PlayFab signs the player in only to an account that exists. When the Xbox user has no account in the title,
        /// PlayFab creates none, and the sign-in ends with <see cref="Runtime.KitErrorCode.NotFound"/>.
        /// </summary>
        ExistingAccountOnly = 0,

        /// <summary>
        /// When the Xbox user has no account in the title, PlayFab creates one.
        /// Godot NetRumble signs every player in this way.
        /// </summary>
        CreateWhenMissing = 1,
    }
}
