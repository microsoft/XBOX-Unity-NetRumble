using System;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// One allowed change of state, for a <see cref="StateMachine{TState}"/>.
    /// </summary>
    /// <typeparam name="TState">The enum of the states.</typeparam>
    public readonly struct StateTransition<TState>
        where TState : unmanaged, Enum
    {
        /// <summary>
        /// Makes an allowed change of state.
        /// </summary>
        /// <param name="from">The state that the change starts from.</param>
        /// <param name="to">The state that the change goes to.</param>
        public StateTransition(TState from, TState to)
        {
            From = from;
            To = to;
        }

        /// <summary>
        /// Gets the state that the change starts from.
        /// </summary>
        public TState From { get; }

        /// <summary>
        /// Gets the state that the change goes to.
        /// </summary>
        public TState To { get; }
    }
}
