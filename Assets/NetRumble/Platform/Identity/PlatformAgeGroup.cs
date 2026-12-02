// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Platform/Identity/PlatformUser.cs at ff49202 (MIT).
#nullable enable

namespace NetRumble.Platform.Identity
{
    /// <summary>
    /// The account category that the platform reports for a player, as <c>XUserGetAgeGroup</c> gives it (XR-013).
    /// </summary>
    /// <remarks>
    /// Zero is <see cref="Unknown"/>, so an unset value never says that a player is a teen or an adult.
    /// </remarks>
    public enum PlatformAgeGroup : byte
    {
        /// <summary>
        /// The platform could not tell, or there is no platform to ask.
        /// It is the most restrictive case: an unknown age is not a confirmed adult.
        /// </summary>
        Unknown = 0,

        /// <summary>A child account.</summary>
        Child = 1,

        /// <summary>A teen account.</summary>
        Teen = 2,

        /// <summary>An adult account.</summary>
        Adult = 3,
    }

    /// <summary>The rule of XR-013 for each <see cref="PlatformAgeGroup"/>, as MonoGame NetRumble reads it.</summary>
    public static class PlatformAgeGroupExtensions
    {
        /// <summary>
        /// True when the game may have an account of its online service made for
        /// the player with no separate consent step: only for a teen or an adult.
        /// </summary>
        /// <remarks>
        /// <para>
        /// XR-013 asks a title to check the age group before it creates or links a publisher account.
        /// For a child account, the publisher must get parental consent where the law asks for it, through the
        /// publisher's own compliant account flow, and not take it from the player's use of the XBOX network.
        /// An unknown age group counts as a child, because the game cannot show otherwise.
        /// NetRumble has no such flow, so it has no account made for those players.
        /// </para>
        /// <para>
        /// The rule stops only the creation of an account. A player who has an account
        /// still signs in to it, which is the single sign-on that the same XR asks for.
        /// Whether the PlayFab account of the XBOX sign-in counts as a publisher account is still open
        /// (gap 3 of NetRumble's XR map). Until the answer, NetRumble follows MonoGame NetRumble.
        /// </para>
        /// </remarks>
        public static bool AllowsSilentAccountCreation(this PlatformAgeGroup ageGroup)
            => ageGroup is PlatformAgeGroup.Teen or PlatformAgeGroup.Adult;
    }
}
