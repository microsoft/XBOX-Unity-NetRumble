using System;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    /// <summary>
    /// The game's check of lobby names. The PlayFab adapter runs it before it sends a name and before it shows a name.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A lobby name is text from a player, so the game checks it with its own rules, for example with the
    /// text verification of Xbox services. The PlayFab adapter asks the check when the game creates a lobby with
    /// a name or changes the name, and when the game copies a name out of a lobby or a search result.
    /// A name that the check does not allow is never sent and never copied out.
    /// Then the request fails with <see cref="Runtime.KitErrorCode.TextRefused"/>.
    /// </para>
    /// <para>
    /// The check answers at once. A game whose check runs asynchronously answers
    /// <see cref="LobbyNameVerdict.NotChecked"/> until it has an answer,
    /// and keeps the answers that it has. Then the result of the PlayFab adapter says that a retry may help.
    /// </para>
    /// <para>
    /// The check must not throw. When it throws, the PlayFab adapter logs fixed text with the HRESULT
    /// of the exception, never the text of the exception. It logs only the first exception.
    /// It counts the later ones and logs their number when the lobbies shut down, so a check that throws in
    /// each frame does not fill the log. The check then fails closed: the name is not sent and not shown,
    /// and the request fails with <see cref="Runtime.KitErrorCode.TextCheckFailed"/>.
    /// </para>
    /// <para>
    /// The PlayFab adapter calls the check on the main thread, in steady state, so an implementation must not allocate.
    /// <c>DevelopmentLobbyNameCheck</c> is a simple implementation for development runs,
    /// in the Editor and in development builds.
    /// </para>
    /// </remarks>
    public interface ILobbyNameCheck
    {
        /// <summary>
        /// Checks a lobby name.
        /// </summary>
        /// <param name="name">The name. It is valid only during the call. It can come from another player.</param>
        /// <returns>The answer of the check.</returns>
        [HotPath]
        LobbyNameVerdict Check(ReadOnlySpan<char> name);
    }
}
