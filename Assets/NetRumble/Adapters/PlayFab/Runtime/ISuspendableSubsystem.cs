// The contract of a subsystem that drops its online sessions when the platform suspends the game.
// The runtime calls it from its suspend step, and the subsystem finishes the work in its pump after the resume.

namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// A subsystem that has work to do when the platform suspends the game,
    /// for example a subsystem with an online session.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The game tells the runtime of the PlayFab adapter that the platform suspends it.
    /// The runtime then calls <see cref="Suspend"/> on each subsystem that implements
    /// this interface, on the main thread, in reverse start order, like the shutdown.
    /// </para>
    /// <para>
    /// A suspended process may not get another frame, and the platform may end it. So the suspend work is
    /// short and synchronous: the subsystem drops its online sessions at once, and it waits for nothing.
    /// It may start a native call that ends later, such as the leave of a network, but it must not depend on the end
    /// of that call. The subsystem gives the game the results and the events of the dropped sessions in its pump,
    /// after the game resumes. Then it is in a known state again, with no session, and it takes new commands.
    /// </para>
    /// </remarks>
    public interface ISuspendableSubsystem
    {
        /// <summary>
        /// Drops the online sessions of the subsystem at once, because the platform suspends the game.
        /// </summary>
        /// <remarks>
        /// It must not block, wait or throw. It raises no event: the pump gives the events after the resume.
        /// The runtime never calls it during the pump or the shutdown.
        /// </remarks>
        void Suspend();
    }
}
