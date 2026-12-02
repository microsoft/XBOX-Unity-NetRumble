using NetRumble.Adapters.PlayFab.Networking;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Privacy
{
    /// <summary>
    /// Asks PlayFab which title player account owns an Xbox user ID,
    /// so that the PlayFab adapter can check another player's XUID claim.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The <see cref="PartyOwner"/> compares the owner with the PlayFab entity that Party authenticated
    /// for the player who sent the claim. The claim holds only when both are the same entity.
    /// Only then does the PlayFab adapter check Xbox privacy for that XUID and allow chat.
    /// </para>
    /// <para>
    /// An implementation asks PlayFab for the title player account of the XUID with the local player's entity,
    /// for example through the SDK's <c>AccountManagementGetTitlePlayersFromXboxLiveIDsAsync</c>,
    /// as Godot NetRumble does. The Party owner runs one lookup at a time, on the main thread, during its pump.
    /// It calls <see cref="Start"/>, reads <see cref="IsFinished"/> once each frame,
    /// reads the answer with <see cref="ReadOwner"/>, and then calls <see cref="Release"/>.
    /// It also calls <see cref="Release"/> to drop a lookup that took too long, or that belongs to an ended session.
    /// </para>
    /// <para>
    /// Every member runs in steady state, so an implementation allocates nothing in its own code, with one exception.
    /// Each call of <see cref="Start"/> may create the text of the XUID once, for its request to PlayFab,
    /// because the SDK takes XUIDs only as strings. It creates the text with <see cref="XboxUserId.CopyToString"/>,
    /// an API whose name says it creates a managed object. The Party owner calls <see cref="Start"/> once
    /// for each claim check, never each frame. So the text costs at most one string for each claim check.
    /// <see cref="IsFinished"/>, <see cref="ReadOwner"/>, <see cref="Release"/> and the rest of
    /// <see cref="Start"/> allocate nothing. So nothing allocates on a path that runs each frame.
    /// </para>
    /// </remarks>
    public interface IXboxIdOwnerLookup
    {
        /// <summary>
        /// Gets a value that is true when the running lookup has finished. It is false when no lookup runs.
        /// </summary>
        bool IsFinished
        {
            [HotPath]
            get;
        }

        /// <summary>
        /// Starts a lookup of the title player account that owns an XUID.
        /// </summary>
        /// <param name="xboxUserId">The XUID that another player claimed. It is not empty.</param>
        /// <returns>Success, or a failure. After a failure, no lookup runs.</returns>
        [HotPath]
        KitResult Start(XboxUserId xboxUserId);

        /// <summary>
        /// Reads the answer of the finished lookup. It changes nothing.
        /// </summary>
        /// <param name="owner">
        /// The ID of the title player account that owns the XUID.
        /// It is the default value when no account of the title owns the XUID, or when the lookup failed.
        /// </param>
        /// <returns>
        /// Success, or the failure of the lookup.
        /// A failure means that PlayFab gave no answer. It does not mean that the claim is false.
        /// </returns>
        [HotPath]
        KitResult ReadOwner(out EntityId owner);

        /// <summary>
        /// Ends the lookup, so that the next lookup can start.
        /// </summary>
        /// <remarks>
        /// A lookup that has not finished goes on in PlayFab, and its answer is dropped.
        /// </remarks>
        [HotPath]
        void Release();
    }
}
