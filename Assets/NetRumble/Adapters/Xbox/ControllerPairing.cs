// What the system has said about the controllers that it pairs with the game's XBOX user.
#nullable enable

namespace NetRumble.Adapters.Xbox
{
    /// <summary>What the system has said about the controllers that it pairs with the game's XBOX user.</summary>
    /// <remarks>
    /// The GDK reports each change of a pairing, but Unity's GDK package has no call that lists
    /// the controllers of a user. So the pairing is unknown until the first change names the
    /// user. Zero is not a value, so an unset value never reads as one.
    /// </remarks>
    public enum ControllerPairing : byte
    {
        /// <summary>The system has not reported a pairing for the user yet, or no user is there.</summary>
        Unknown = 1,

        /// <summary>The system has paired no controller with the user.</summary>
        NoController = 2,

        /// <summary>The system has paired at least one controller with the user.</summary>
        HasController = 3,
    }
}
