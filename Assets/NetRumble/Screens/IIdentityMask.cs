// What the screens show in place of a player's name or a value that identifies an account, a device or a title.
#nullable enable

namespace NetRumble.Screens
{
    /// <summary>
    /// What the screens show in place of a player's name or a value that identifies an account, a device or a title,
    /// so that a screenshot holds no identity (<see cref="ScreenText"/>, <see cref="PlayerPictures"/>).
    /// </summary>
    public interface IIdentityMask
    {
        /// <summary>
        /// True when the mask names each player whose Xbox ID it knows with a label, in place of X characters.
        /// </summary>
        bool LabelsPlayers { get; }

        /// <summary>The masked form of <paramref name="value"/>.</summary>
        /// <param name="value">A name or an identifying value.</param>
        /// <param name="xboxUserId">The confirmed Xbox ID behind the value,
        /// or an empty string. Never write it to a log.</param>
        string Show(string value, string xboxUserId);

        /// <summary>The masked form of the local player's name.</summary>
        string ShowLocal(string name);
    }
}