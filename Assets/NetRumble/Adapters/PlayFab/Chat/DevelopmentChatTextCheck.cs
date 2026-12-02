#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Chat
{
    /// <summary>
    /// DEVELOPMENT ONLY. A text check for development runs that accepts every text.
    /// </summary>
    /// <remarks>
    /// It checks nothing, so it gives no protection. It exists only in the Editor and in development builds,
    /// so that a release build cannot use it by mistake. A game uses its own <see cref="IChatTextCheck"/>,
    /// for example the string verification of Xbox services. Each check answers at once, in <see cref="Start"/>.
    /// It allocates nothing.
    /// </remarks>
    public sealed class DevelopmentChatTextCheck : IChatTextCheck
    {
        private bool _finished;

        /// <inheritdoc/>
        public bool IsFinished
        {
            [HotPath]
            get => _finished;
        }

        /// <inheritdoc/>
        /// <returns>Success, or <see cref="KitErrorCode.InvalidState"/> when a check runs already.</returns>
        [HotPath]
        public KitResult Start(ReadOnlySpan<char> text)
        {
            if (_finished)
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            _finished = true;
            return KitResult.Success;
        }

        /// <inheritdoc/>
        /// <returns>
        /// Success with an acceptable text, or <see cref="KitErrorCode.InvalidState"/> when no check has finished.
        /// </returns>
        [HotPath]
        public KitResult ReadVerdict(out bool acceptable)
        {
            acceptable = _finished;
            return _finished ? KitResult.Success : KitResult.Failure(KitErrorCode.InvalidState);
        }

        /// <inheritdoc/>
        [HotPath]
        public void Release() => _finished = false;
    }
}
#endif
