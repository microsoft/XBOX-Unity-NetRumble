// NetRumble's seam for gamer pictures: the signed-in player's own, and each other player with a known Xbox ID.
// Ported from MonoGame NetRumble ISocialService.cs and GamerPictureCache.cs.
#nullable enable

using System;

namespace NetRumble.Platform.Social
{
    /// <summary>One gamer picture of a player, as the platform gave it: an encoded PNG image.</summary>
    /// <remarks>
    /// A picture shows who a player is, as a gamertag does: never write it to a log, never send it to
    /// another device or a service, and never store it. <see cref="ToString"/> gives only the size.
    /// </remarks>
    public readonly struct PlayerPicture
    {
        /// <param name="stamp">A number that is new for each picture
        /// that the platform gives, also for the same player.</param>
        /// <param name="image">The encoded PNG image. The owner never changes its bytes.</param>
        public PlayerPicture(int stamp, ReadOnlyMemory<byte> image)
        {
            Stamp = stamp;
            Image = image;
        }

        /// <summary>A number that is new for each picture, so a screen decodes each picture once.</summary>
        public int Stamp { get; }

        /// <summary>
        /// The encoded PNG image, read-only. Never write it to a log, never send it, and never store it.
        /// </summary>
        public ReadOnlyMemory<byte> Image { get; }

        /// <summary>A text for a log line: the size only.</summary>
        public override string ToString() => "a gamer picture of " + Image.Length + " bytes";
    }

    /// <summary>
    /// NetRumble's seam for the gamer pictures of players: the picture of the signed-in player,
    /// and of each other player whose Xbox ID the game knows, for the rows that show the player's name.
    /// </summary>
    /// <remarks>
    /// <para>
    /// NetRumble owns this interface. The XBOX adapter implements it through Unity's GDK package:
    /// the platform's own picture of the signed-in user, and for every other player the picture address
    /// of the player's profile on XBOX services, which it downloads. Godot NetRumble shows no pictures;
    /// MonoGame NetRumble shows them in its friend list and its lists of players (XR-046).
    /// </para>
    /// <para>
    /// <b>Everything is optional.</b> A row asks for a picture and shows one when it comes, or shows only the name, as
    /// before. Nothing waits for a picture, and a build or a player with no picture simply never gets one.
    /// </para>
    /// <para>
    /// <b>Rows hold pictures.</b> A row that shows a player's picture calls <see cref="Hold"/> once,
    /// and <see cref="Release"/> when it goes. The first hold starts the read in a later update of the adapter.
    /// The adapter keeps a bounded number of pictures; it never drops a picture that a row holds,
    /// and a hold that finds no room gives that row no picture. <see cref="Version"/> tells a row when to look again.
    /// </para>
    /// <para>
    /// <b>Confirmed IDs only.</b> Ask only for the signed-in player's own Xbox ID,
    /// for an Xbox ID that XBOX services confirmed for a player of an online session,
    /// or for the Xbox ID of a friend that the platform's friend list gave, as decimal text.
    /// A picture names a player as a gamertag does, so never write an ID, a picture or its address to a log.
    /// </para>
    /// <para><b>Threads.</b> Call every member on the game's main thread.</para>
    /// </remarks>
    public interface IPlayerPictures
    {
        /// <summary>
        /// A number that changes each time a picture arrives, changes or goes.
        /// Look at the pictures again when it changes.
        /// </summary>
        int Version { get; }

        /// <summary>
        /// A row starts to show the picture of a player.
        /// The first hold of a picture that is not kept starts its read in a later update;
        /// a kept picture that was read long ago is read again. Call <see cref="Release"/> once for each hold.
        /// </summary>
        /// <param name="xboxUserId">The player's Xbox ID, as a decimal number.</param>
        void Hold(string xboxUserId);

        /// <summary>
        /// A row no longer shows the picture of the player. The picture stays kept for a later row while there is room.
        /// </summary>
        /// <param name="xboxUserId">The player's Xbox ID, as a decimal number.</param>
        void Release(string xboxUserId);

        /// <summary>
        /// Gets the kept picture of a player. False while it has not arrived, when the player has none,
        /// and after the pictures went with a change of the account. Starts nothing, and allocates nothing.
        /// </summary>
        /// <param name="xboxUserId">The player's Xbox ID, as a decimal number.</param>
        /// <param name="picture">The picture, when there is one.</param>
        bool TryGetPicture(string xboxUserId, out PlayerPicture picture);
    }
}
