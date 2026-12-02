namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// One event that a <see cref="ListenerRegistry{TListener}"/> gives to each of its listeners.
    /// </summary>
    /// <typeparam name="TListener">The listener interface of the feature.</typeparam>
    /// <remarks>
    /// Implement it as a struct that holds the data of the event,
    /// and call the method of the listener interface in <see cref="DeliverTo"/>.
    /// The registry calls <see cref="DeliverTo"/> without boxing the struct, so raising the event allocates nothing.
    /// Data that is valid only during the pump, such as a received message, is valid only during the call.
    /// </remarks>
    public interface IListenerEvent<TListener>
        where TListener : class
    {
        /// <summary>
        /// Gives the event to one listener.
        /// </summary>
        /// <param name="listener">The listener.</param>
        [HotPath]
        void DeliverTo(TListener listener);
    }
}
