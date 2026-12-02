namespace NetRumble.Adapters.PlayFab.Runtime
{
    // The target that the answer of each running SDK call fills: a buffer that the game owns,
    // such as a leaderboard page or a value of the player's user data. A feature adds a target when such a call starts,
    // and it takes the target when the call ends, also when the operation of the call ended before:
    // then the answer reaches no target. The capacity equals the capacity of the feature's queue of such calls,
    // so each call that the queue keeps finds room here. It allocates its arrays when it is made,
    // at start-up, so that it makes no garbage later. Use it on the main thread only.
    internal sealed class SdkTaskTargets<TTarget>
        where TTarget : class
    {
        private readonly OperationHandle[] _operations;
        private readonly TTarget[] _targets;

        // capacity: from 1 up.
        internal SdkTaskTargets(int capacity)
        {
            _operations = new OperationHandle[capacity];
            _targets = new TTarget[capacity];
        }

        // False when every place is taken. That happens only for a bug,
        // because the queue of the calls has the same capacity.
        [HotPath]
        internal bool TryAdd(OperationHandle operation, TTarget target)
        {
            for (int index = 0; index < _targets.Length; index++)
            {
                if (_targets[index] == null)
                {
                    _operations[index] = operation;
                    _targets[index] = target;
                    return true;
                }
            }

            return false;
        }

        // Removes the target of the call of this operation, and returns it, or null when the call has none.
        [HotPath]
        internal TTarget Take(OperationHandle operation)
        {
            for (int index = 0; index < _targets.Length; index++)
            {
                if (_targets[index] != null && _operations[index] == operation)
                {
                    TTarget target = _targets[index];
                    _targets[index] = null;
                    _operations[index] = default;
                    return target;
                }
            }

            return null;
        }

        // Forgets every target, when no answer can reach a target any more: at the end of the shutdown.
        internal void Clear()
        {
            for (int index = 0; index < _targets.Length; index++)
            {
                _targets[index] = null;
                _operations[index] = default;
            }
        }
    }
}