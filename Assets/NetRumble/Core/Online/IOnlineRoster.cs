// The players of the online session that runs, with the key of each one, as the screens read them.
#nullable enable

using NetRumble.Core.Net;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Online
{
    /// <summary>
    /// The players of the online session that runs, as the screens read them:
    /// the match network of the session, and the key of each player from the player's authenticated Party endpoint.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Host Match and Join Match (<see cref="HostAndJoin"/>) give one, and so does Quick Match.
    /// Only one online session runs at a time, so the screens ask each one, and only the session that runs answers.
    /// </para>
    /// <para>
    /// A key names a player: never write it to a log.
    /// Call the members on the game's main thread. They allocate nothing.
    /// </para>
    /// </remarks>
    public interface IOnlineRoster
    {
        /// <summary>The match network of the session that runs, or null while none runs.</summary>
        IMatchNetwork? Network { get; }

        /// <summary>
        /// Gets the key of the player of <paramref name="peerId"/> in the session's network.
        /// False while the session does not know the key yet, and while no session runs.
        /// </summary>
        bool TryGetPlayerKey(int peerId, out PlayerKey key);
    }
}
