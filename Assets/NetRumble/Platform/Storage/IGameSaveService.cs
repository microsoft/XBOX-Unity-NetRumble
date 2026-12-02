// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Platform/Storage/IGameSaveService.cs at ff49202 (MIT).
#nullable enable

using System;
using System.Threading.Tasks;
using NetRumble.Platform.Identity;

namespace NetRumble.Platform.Storage
{
    /// <summary>The player's saves: the three files of <see cref="SaveFile"/>.</summary>
    /// <remarks>
    /// <para>
    /// NetRumble owns this interface. In every build, <c>XboxGameSaves</c> of the XBOX adapter
    /// implements it over XBOX saves with <c>XGameSaveFiles</c>, as Godot does, and the online
    /// account uses it.
    /// </para>
    /// <para>
    /// Play starts only after the saves have loaded. The game prepares the
    /// saves for the signed-in player, reads the three files, and checks each payload, as
    /// Godot's <c>valid_payload</c> does. A failure offers
    /// Retry and Back, never play without saves.
    /// </para>
    /// <para>
    /// The service stores bytes, and the game owns the payload format. The service for XBOX
    /// saves also keeps Godot's integrity format: two slots for each file, with a sequence
    /// and a SHA-256.
    /// </para>
    /// <para>
    /// The thread and task rules of <see cref="IIdentityService"/> apply. Reads and writes are
    /// short file calls on the main thread, as in Godot.
    /// </para>
    /// </remarks>
    public interface IGameSaveService
    {
        /// <summary>Binds the saves to <paramref name="user"/>, as in Godot.</summary>
        /// <returns>
        /// A task that ends with Ok when the saves can be read and written, with Failed and a
        /// reason, or with Stale when <see cref="Release"/> ran first. A call while a
        /// preparation for the same player runs gets the same task. A call for another player
        /// while one runs ends with Stale.
        /// </returns>
        Task<SaveResult> PrepareAsync(PlatformUser user);

        /// <summary>Reads one save.</summary>
        /// <returns>
        /// Ok with the payload, Missing when the save does not exist, Failed, or Stale when the
        /// saves are not prepared.
        /// </returns>
        SaveResult Read(SaveFile file);

        /// <summary>Replaces one save. When the write fails, the previous save stays whole.</summary>
        /// <returns>Ok, Failed, or Stale when the saves are not prepared.</returns>
        SaveResult Write(SaveFile file, ReadOnlySpan<byte> payload);

        /// <summary>
        /// Unbinds the saves, as in Godot. Call it on a sign-out, a
        /// user change and a resume. A preparation that runs ends with Stale. Reads and writes
        /// end with Stale until the next preparation.
        /// </summary>
        void Release();
    }
}
