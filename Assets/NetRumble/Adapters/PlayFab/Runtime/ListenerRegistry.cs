using System;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// The listeners of one feature. The game adds them once, and the feature raises its events to them.
    /// </summary>
    /// <typeparam name="TListener">The listener interface of the feature.</typeparam>
    /// <remarks>
    /// <para>
    /// The feature keeps the registry and gives the game only <see cref="IListenerRegistry{TListener}"/>.
    /// It raises each event with <see cref="Raise{TEvent}"/>, during its pump step.
    /// The registry has a fixed capacity, and raising allocates nothing.
    /// </para>
    /// <para>
    /// Listeners must not throw. When one throws, the registry logs fixed text with the HRESULT of the exception,
    /// and it gives the event to the other listeners, so the work of the feature in that frame always finishes.
    /// The text of the exception is never logged, because it can hold text from players or the network.
    /// After <see cref="Close"/>, no event reaches the game any more.
    /// Use it on the main thread only.
    /// </para>
    /// </remarks>
    public sealed class ListenerRegistry<TListener> : IListenerRegistry<TListener>
        where TListener : class
    {
        private const string ListenerThrewMessage =
            "A PlayFab adapter listener threw an exception. The other listeners still got the event.";

        private readonly TListener[] _listeners;
        private readonly KitLog _log;

        // The listeners are in _listeners[0 .. _end - 1]. Removing a listener during a raise leaves a hole there.
        private int _end;
        private int _count;
        private int _raiseDepth;
        private bool _closed;

        /// <summary>
        /// Makes an empty registry.
        /// </summary>
        /// <param name="capacity">The largest number of listeners, from 1 up.</param>
        /// <param name="log">The log for exceptions that listeners throw.</param>
        /// <remarks>
        /// The registry allocates its array here, at setup.
        /// </remarks>
        /// <exception cref="ArgumentNullException"><paramref name="log"/> is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> is less than 1.</exception>
        public ListenerRegistry(int capacity, KitLog log)
        {
            if (capacity < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "The capacity must be 1 or more.");
            }

            _log = log ?? throw new ArgumentNullException(nameof(log));
            _listeners = new TListener[capacity];
        }

        /// <inheritdoc/>
        public int Count
        {
            [HotPath]
            get => _count;
        }

        /// <inheritdoc/>
        public int Capacity
        {
            [HotPath]
            get => _listeners.Length;
        }

        /// <summary>
        /// Gets a value that is true while the registry gives an event
        /// to its listeners, so also while a listener handles it.
        /// </summary>
        /// <remarks>
        /// A feature reads it to refuse work that must not run inside its own events.
        /// </remarks>
        public bool IsRaising
        {
            [HotPath]
            get => _raiseDepth > 0;
        }

        /// <inheritdoc/>
        [HotPath]
        public KitResult Add(TListener listener)
        {
            if (listener == null)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (_closed)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            if (IndexOf(listener) >= 0)
            {
                return KitResult.Failure(KitErrorCode.AlreadyExists);
            }

            if (_end == _listeners.Length)
            {
                return KitResult.Failure(KitErrorCode.PoolFull);
            }

            _listeners[_end] = listener;
            _end++;
            _count++;
            return KitResult.Success;
        }

        /// <inheritdoc/>
        [HotPath]
        public KitResult Remove(TListener listener)
        {
            if (listener == null)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            int index = IndexOf(listener);
            if (index < 0)
            {
                return KitResult.Failure(KitErrorCode.NotFound);
            }

            _listeners[index] = null;
            _count--;
            if (_raiseDepth == 0)
            {
                Compact();
            }

            return KitResult.Success;
        }

        /// <inheritdoc/>
        [HotPath]
        public bool Contains(TListener listener) => listener != null && IndexOf(listener) >= 0;

        /// <summary>
        /// Gives an event to each listener, in the order in which they were added.
        /// </summary>
        /// <typeparam name="TEvent">The struct that holds the event.</typeparam>
        /// <param name="listenerEvent">The event.</param>
        /// <remarks>
        /// A listener may add or remove listeners, and raise other events, while it handles the event.
        /// A listener that is added during the call gets the next event, not this one.
        /// </remarks>
        [HotPath]
        public void Raise<TEvent>(in TEvent listenerEvent)
            where TEvent : struct, IListenerEvent<TListener>
        {
            if (_count == 0)
            {
                return;
            }

            TEvent delivery = listenerEvent;
            int end = _end;
            _raiseDepth++;
            try
            {
                for (int index = 0; index < end; index++)
                {
                    TListener listener = _listeners[index];
                    if (listener == null)
                    {
                        continue;
                    }

                    try
                    {
                        delivery.DeliverTo(listener);
                    }
                    catch (Exception exception)
                    {
                        _log.WriteException(LogLevel.Error, ListenerThrewMessage, exception);
                    }
                }
            }
            finally
            {
                _raiseDepth--;
                if (_raiseDepth == 0)
                {
                    Compact();
                }
            }
        }

        /// <summary>
        /// Removes every listener at shutdown. Later events reach no listener,
        /// and <see cref="Add"/> fails with <see cref="KitErrorCode.ShutDown"/>.
        /// </summary>
        /// <remarks>
        /// The registry also drops its references to the listeners, so they can be collected.
        /// </remarks>
        public void Close()
        {
            _closed = true;
            for (int index = 0; index < _end; index++)
            {
                _listeners[index] = null;
            }

            _count = 0;
            if (_raiseDepth == 0)
            {
                _end = 0;
            }
        }

        private int IndexOf(TListener listener)
        {
            for (int index = 0; index < _end; index++)
            {
                if (ReferenceEquals(_listeners[index], listener))
                {
                    return index;
                }
            }

            return -1;
        }

        // Closes the holes that removals left during a raise. The order of the listeners does not change.
        private void Compact()
        {
            int kept = 0;
            for (int index = 0; index < _end; index++)
            {
                TListener listener = _listeners[index];
                if (listener != null)
                {
                    _listeners[kept] = listener;
                    kept++;
                }
            }

            for (int index = kept; index < _end; index++)
            {
                _listeners[index] = null;
            }

            _end = kept;
        }
    }
}
