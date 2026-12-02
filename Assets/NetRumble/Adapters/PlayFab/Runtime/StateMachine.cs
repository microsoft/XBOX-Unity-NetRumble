using System;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// A small state machine with a fixed set of allowed changes.
    /// </summary>
    /// <typeparam name="TState">The enum of the states.
    /// Its values must be from 0 to <see cref="MaxStateValue"/>.</typeparam>
    /// <remarks>
    /// <para>
    /// Each feature keeps one, for example a lobby with the states Idle, Creating, Joined and Leaving.
    /// The game can read <see cref="Current"/> at any time.
    /// <see cref="MoveTo"/> checks each change against the allowed changes, and it refuses every other change.
    /// </para>
    /// <para>
    /// The machine allocates only when it is made. Reads and changes allocate nothing.
    /// It raises no events: the feature that owns it tells its listeners about a change.
    /// Use it on the main thread only.
    /// </para>
    /// </remarks>
    public sealed class StateMachine<TState>
        where TState : unmanaged, Enum
    {
        /// <summary>
        /// The largest value that a state may have.
        /// </summary>
        public const int MaxStateValue = 63;

        private const int NotAState = -1;

        // One row for each state value. Bit n of a row allows the change to the state with value n.
        private readonly ulong[] _allowed;
        private TState _current;

        /// <summary>
        /// Makes a state machine.
        /// </summary>
        /// <param name="initial">The first state.</param>
        /// <param name="allowed">Every allowed change. A change that is not
        /// in this list is refused, also a change to the same state.</param>
        /// <exception cref="ArgumentNullException"><paramref name="allowed"/> is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">A state has a
        /// value outside 0 to <see cref="MaxStateValue"/>.</exception>
        public StateMachine(TState initial, params StateTransition<TState>[] allowed)
        {
            if (allowed == null)
            {
                throw new ArgumentNullException(nameof(allowed));
            }

            int rowCount = ValidValueOf(initial, nameof(initial)) + 1;
            foreach (StateTransition<TState> transition in allowed)
            {
                rowCount = Math.Max(rowCount, ValidValueOf(transition.From, nameof(allowed)) + 1);
                ValidValueOf(transition.To, nameof(allowed));
            }

            _allowed = new ulong[rowCount];
            foreach (StateTransition<TState> transition in allowed)
            {
                _allowed[ValueOf(transition.From)] |= 1UL << ValueOf(transition.To);
            }

            _current = initial;
        }

        /// <summary>
        /// Gets the current state.
        /// </summary>
        public TState Current
        {
            [HotPath]
            get => _current;
        }

        /// <summary>
        /// Tells whether the change from the current state to another state is allowed.
        /// </summary>
        /// <param name="next">The state to change to.</param>
        /// <returns>True when the change is allowed.</returns>
        [HotPath]
        public bool CanMoveTo(TState next)
        {
            int from = ValueOf(_current);
            int to = ValueOf(next);
            return to != NotAState && from < _allowed.Length && (_allowed[from] & (1UL << to)) != 0;
        }

        /// <summary>
        /// Changes to another state, when the change is allowed.
        /// </summary>
        /// <param name="next">The state to change to.</param>
        /// <returns>
        /// Success, or <see cref="KitErrorCode.InvalidState"/> when
        /// the change is not allowed. Then the state does not change.
        /// </returns>
        [HotPath]
        public KitResult MoveTo(TState next)
        {
            if (!CanMoveTo(next))
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            _current = next;
            return KitResult.Success;
        }

        private static int ValidValueOf(TState state, string parameterName)
        {
            int value = ValueOf(state);
            if (value == NotAState)
            {
                throw new ArgumentOutOfRangeException(
                    parameterName,
                    "Each state must have a value from 0 to StateMachine.MaxStateValue.");
            }

            return value;
        }

        // Reads the value of the enum without boxing. Returns NotAState for a value outside 0 to MaxStateValue.
        private static unsafe int ValueOf(TState state)
        {
            ulong value;
            switch (sizeof(TState))
            {
                case sizeof(byte):
                    value = *(byte*)&state;
                    break;
                case sizeof(ushort):
                    value = *(ushort*)&state;
                    break;
                case sizeof(uint):
                    value = *(uint*)&state;
                    break;
                default:
                    value = *(ulong*)&state;
                    break;
            }

            return value <= MaxStateValue ? (int)value : NotAState;
        }
    }
}
