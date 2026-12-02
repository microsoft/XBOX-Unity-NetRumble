namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// The part of a listener registry that the game uses: it adds and removes listeners.
    /// </summary>
    /// <typeparam name="TListener">The listener interface of the feature.</typeparam>
    /// <remarks>
    /// Add each listener once, for example at start-up. The feature then calls it for each event, during the pump.
    /// No call takes a callback, so no call allocates.
    /// </remarks>
    public interface IListenerRegistry<TListener>
        where TListener : class
    {
        /// <summary>
        /// Gets the number of listeners.
        /// </summary>
        int Count
        {
            [HotPath]
            get;
        }

        /// <summary>
        /// Gets the largest number of listeners.
        /// </summary>
        int Capacity
        {
            [HotPath]
            get;
        }

        /// <summary>
        /// Adds a listener.
        /// </summary>
        /// <param name="listener">The listener.</param>
        /// <returns>
        /// Success, <see cref="KitErrorCode.InvalidArgument"/> for null,
        /// <see cref="KitErrorCode.AlreadyExists"/> when it is added already, <see cref="KitErrorCode.PoolFull"/>
        /// when the registry is full, or <see cref="KitErrorCode.ShutDown"/> after shutdown.
        /// </returns>
        /// <remarks>
        /// A listener that is added while an event is raised gets the next event, not the current one.
        /// While an event is raised, the place of a removed listener comes free only after the event.
        /// </remarks>
        [HotPath]
        KitResult Add(TListener listener);

        /// <summary>
        /// Removes a listener.
        /// </summary>
        /// <param name="listener">The listener.</param>
        /// <returns>
        /// Success, <see cref="KitErrorCode.InvalidArgument"/> for null,
        /// or <see cref="KitErrorCode.NotFound"/> when it is not added.
        /// </returns>
        /// <remarks>
        /// A listener that is removed while an event is raised gets no further call.
        /// </remarks>
        [HotPath]
        KitResult Remove(TListener listener);

        /// <summary>
        /// Tells whether a listener is added.
        /// </summary>
        /// <param name="listener">The listener.</param>
        /// <returns>True when the listener is added.</returns>
        [HotPath]
        bool Contains(TListener listener);
    }
}
