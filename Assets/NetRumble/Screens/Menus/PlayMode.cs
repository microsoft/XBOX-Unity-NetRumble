// One way to play that the main menu offers, such as Practice, and the place of its row.
// Ported from Godot NetRumble main_menu_screen.gd.
#nullable enable

using System;
using NetRumble.Platform.Identity;
using NetRumble.Text;

namespace NetRumble.Screens.Menus
{
    /// <summary>Where the main menu shows the row of a play mode.</summary>
    /// <remarks>Zero is not a place, so an unset value never reads as one.</remarks>
    public enum PlayModeGroup : byte
    {
        /// <summary>A row of the main menu itself.</summary>
        Main = 1,

        /// <summary>A row of Join Match: the main menu's rows for the ways to join a match.</summary>
        Join = 2,
    }

    /// <summary>The connection that a play mode needs.</summary>
    /// <remarks>Zero is not a value, so an unset value never reads as one.</remarks>
    public enum PlayModeConnection : byte
    {
        /// <summary>The mode plays on this device alone, such as Practice.</summary>
        None = 1,

        /// <summary>
        /// The mode plays online, so the main menu turns its row off while the device is surely offline.
        /// </summary>
        Online = 2,
    }

    /// <summary>One way to play that the main menu offers, such as Practice.</summary>
    /// <remarks>
    /// A mode that this build does not have yet still has its row. The main menu answers the
    /// row with the message that this build does not have the feature. The tasks that bring the
    /// online modes replace those entries.
    /// </remarks>
    public sealed class PlayMode
    {
        private readonly Action<PlatformUser>? _start;

        private PlayMode(TextId name, PlayModeGroup group, PlayModeConnection connection, Action<PlatformUser>? start)
        {
            if (name == default)
            {
                throw new ArgumentException("A play mode needs a name.", nameof(name));
            }

            if (group != PlayModeGroup.Main && group != PlayModeGroup.Join)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(group),
                    group,
                    "A play mode shows on the main menu or under Join Match.");
            }

            if (connection != PlayModeConnection.None && connection != PlayModeConnection.Online)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(connection),
                    connection,
                    "A play mode plays on this device or online.");
            }

            Name = name;
            Group = group;
            Connection = connection;
            _start = start;
        }

        /// <summary>The name of the mode, which its row shows.</summary>
        public TextId Name { get; }

        /// <summary>Where the main menu shows the row of the mode.</summary>
        public PlayModeGroup Group { get; }

        /// <summary>The connection that the mode needs.</summary>
        public PlayModeConnection Connection { get; }

        /// <summary>True when this build can start the mode.</summary>
        public bool IsAvailable => _start != null;

        /// <summary>A mode that this build can start.</summary>
        /// <param name="start">
        /// Starts the mode for the signed-in player, in the frame of the choice. When the mode
        /// cannot start, it leaves the screens as they are and shows why over them.
        /// </param>
        public static PlayMode Available(
            TextId name,
            PlayModeGroup group,
            PlayModeConnection connection,
            Action<PlatformUser> start)
            => new PlayMode(name, group, connection, start ?? throw new ArgumentNullException(nameof(start)));

        /// <summary>A mode that this build does not have yet.</summary>
        public static PlayMode Unavailable(TextId name, PlayModeGroup group, PlayModeConnection connection)
            => new PlayMode(name, group, connection, null);

        /// <summary>Starts the mode for the signed-in player.</summary>
        /// <exception cref="InvalidOperationException">This build cannot start the mode.</exception>
        internal void Start(PlatformUser player)
        {
            if (player is null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            if (_start is null)
            {
                throw new InvalidOperationException($"This build cannot start the play mode {Name}.");
            }

            _start(player);
        }
    }
}
