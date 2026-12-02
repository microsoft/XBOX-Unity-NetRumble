// The request rules of the lobby and Party network services, and how a caller gives a request back.
// Ported from Godot NetRumble matchmaking_flow.gd and matchmaking.md.
#nullable enable

namespace NetRumble.Platform
{
    /// <summary>
    /// The request rules of the lobby and Party network services: how each request ends, and how a
    /// caller gives back a request that it no longer waits for.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Requests.</b> A call that starts work returns a <see cref="RequestId"/> at once. The call
    /// starts no native work itself: the service starts it in its own next update, so a caller may
    /// call from inside any event. The service answers each request exactly once, with the event of
    /// its seam, on the game's main thread, from its own update, and never while a call into the
    /// service runs. The answer holds a <see cref="PlatformResult"/>: a status, and raw detail for
    /// the log only.
    /// </para>
    /// <para>
    /// <b>Deadlines.</b> Each request carries a <see cref="Deadline"/>. A request that is still open
    /// when its deadline passes ends with <see cref="PlatformStatus.TimedOut"/>. Its native work can
    /// run on after that answer. The service then owns that work, as if the caller had abandoned
    /// the request.
    /// </para>
    /// <para>
    /// <b>Abandon.</b> A caller that stops waiting for an open request calls <see cref="Abandon"/>.
    /// To drop the number is not enough: that releases nothing. From the call on, these rules hold:
    /// </para>
    /// <list type="number">
    /// <item><description>
    /// The service owes the request at once, inside the call and before any update:
    /// <see cref="IServiceCleanup.OwesCleanup"/> is true, and <see cref="IsSettled"/> is false for
    /// the request.
    /// </description></item>
    /// <item><description>
    /// The call starts no native work. The service acts on it in its next update. So a caller can
    /// abandon a request from a callback in which no service work may start, such as the end of a
    /// session for a sign-out or a suspend.
    /// </description></item>
    /// <item><description>
    /// The service never answers the request. So no success reaches the caller, and the caller
    /// never takes what the request makes.
    /// </description></item>
    /// <item><description>
    /// When the native work ends, the service cleans up what the request made, through that
    /// object's own handle, exactly once: it leaves the lobby or the network that the request made,
    /// and nothing else.
    /// </description></item>
    /// <item><description>
    /// A second abandon of the same request does nothing. So does an abandon of a request that has
    /// its answer, of an unknown request, and of <see cref="RequestId.None"/>. So the cleanup
    /// happens once, also when a cancel and then a retire both give back the same request.
    /// </description></item>
    /// </list>
    /// <para>
    /// The debt of the request ends when its native work has ended and every object that it made is
    /// left and settled, or when a confirmed restart of the multiplayer services ends it.
    /// </para>
    /// </remarks>
    public interface IServiceRequests : IServiceCleanup
    {
        /// <summary>
        /// Gives an open request back to the service, which then cleans up what the request makes.
        /// The rules are in the remarks of this interface.
        /// </summary>
        void Abandon(RequestId request);

        /// <summary>
        /// True when the request has ended and left nothing behind. That is so when it got an answer
        /// other than <see cref="PlatformStatus.TimedOut"/>, or when its abandoned or timed-out work
        /// has ended and every object that it made is cleaned up. True for an unknown request and for
        /// <see cref="RequestId.None"/>.
        /// </summary>
        bool IsSettled(RequestId request);
    }
}
