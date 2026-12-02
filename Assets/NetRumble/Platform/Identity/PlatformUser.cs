// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Platform/Identity/PlatformUser.cs at ff49202 (MIT).
#nullable enable

using System;

namespace NetRumble.Platform.Identity
{
    /// <summary>
    /// The signed-in local player, as NetRumble sees it. It holds no native handle.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each sign-in makes a new object, also for the same account. So an object stands for
    /// one sign-in, and the saves bind to that object
    /// (<see cref="Storage.IGameSaveService.PrepareAsync"/>). Compare accounts with
    /// <see cref="LocalId"/>.
    /// </para>
    /// <para>
    /// The display name follows the account. An XBOX player's name is the gamertag, which the
    /// player can change in the system during play: the account then reads it again, and the
    /// same object gives the new name, so the saves stay bound. To follow the name, read it
    /// again each time it shows. A lobby or a match copies the name when it starts.
    /// </para>
    /// </remarks>
    public sealed class PlatformUser
    {
        /// <summary>The longest <see cref="LocalId"/>, in characters.</summary>
        public const int MaxLocalIdLength = 64;

        /// <summary>A player whose display name is <paramref name="name"/>, which follows the account.</summary>
        /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
        /// <exception cref="ArgumentException">A value is not valid.</exception>
        public PlatformUser(string localId, IAccountName name, string xboxUserId)
        {
            if (!IsLocalId(localId))
            {
                throw new ArgumentException("A local ID has 1 to 64 letters, digits, '-' and '_'.", nameof(localId));
            }

            if (name is null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            if (string.IsNullOrWhiteSpace(name.Current))
            {
                throw new ArgumentException("A player needs a display name.", nameof(name));
            }

            if (!IsXboxUserId(xboxUserId))
            {
                throw new ArgumentException("An XBOX user ID is a nonempty decimal number.", nameof(xboxUserId));
            }

            LocalId = localId;
            AccountName = name;
            XboxUserId = xboxUserId;
        }

        /// <summary>
        /// The provider's stable ID for the account. It is safe as a file or folder name.
        /// Never parse it, and never show it to a player.
        /// </summary>
        public string LocalId { get; }

        /// <summary>
        /// The name that the roster shows: the gamertag in packaged builds, as in Godot. It is the
        /// account's name now, so it can change during play (<see cref="AccountName"/>).
        /// </summary>
        public string DisplayName => AccountName.Current;

        /// <summary>
        /// The player's name as the account has it now. The players that one sign-in makes for
        /// the account share it, so all of them follow a change.
        /// </summary>
        public IAccountName AccountName { get; }

        /// <summary>
        /// The XBOX user ID as a nonempty decimal number.
        /// </summary>
        public string XboxUserId { get; }

        /// <summary>
        /// True when <paramref name="text"/> can be a <see cref="LocalId"/>: 1 to
        /// <see cref="MaxLocalIdLength"/> letters, digits, '-' and '_'. Such a text is safe as a
        /// folder name, so check a name with this rule before it reaches a path.
        /// </summary>
        public static bool IsLocalId(string? text)
        {
            if (string.IsNullOrEmpty(text) || text!.Length > MaxLocalIdLength)
            {
                return false;
            }

            foreach (var character in text)
            {
                var allowed = (character >= 'a' && character <= 'z')
                    || (character >= 'A' && character <= 'Z')
                    || (character >= '0' && character <= '9')
                    || character == '-'
                    || character == '_';

                if (!allowed)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsXboxUserId(string? text)
        {
            if (text is null || text.Length == 0)
            {
                return false;
            }

            foreach (var character in text)
            {
                if (character < '0' || character > '9')
                {
                    return false;
                }
            }

            return true;
        }
    }
}
