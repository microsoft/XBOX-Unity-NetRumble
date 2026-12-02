// The system keyboard of the signed-in player: the XBOX adapter.
// Ported from MonoGame NetRumble GameCorePlatformUiService.cs.
#nullable enable

using System;
using NetRumble.Adapters.Xbox;
using NetRumble.Platform;

namespace NetRumble.Startup
{
    /// <summary>
    /// The system keyboard of the signed-in player, for the entries of a join code and of a chat message:
    /// the window of the GDK for the XBOX account.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This object updates the keyboard, and it ends the XBOX adapter at the end of the game:
    /// the windows that wait never open, and no answer goes out any more. Use it on the main thread only.
    /// </para>
    /// </remarks>
    internal sealed class PlayerSystemKeyboard : ISystemKeyboard, IDisposable
    {
        private readonly XboxSystemKeyboard _xbox;

        /// <param name="xbox">The XBOX adapter of the system keyboard, which this object updates and ends.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public PlayerSystemKeyboard(XboxSystemKeyboard xbox)
        {
            _xbox = xbox ?? throw new ArgumentNullException(nameof(xbox));
            _xbox.Closed += OnXboxClosed;
        }

        /// <inheritdoc />
        public event Action<RequestId, TextEntryResult>? Closed;

        /// <inheritdoc />
        public bool IsAvailable => _xbox.IsAvailable;

        /// <inheritdoc />
        public RequestId Show(in TextEntryRequest request) => _xbox.Show(request);

        /// <inheritdoc />
        public void Abandon(RequestId request) => _xbox.Abandon(request);

        /// <summary>
        /// Lets the keyboard answer its requests. Call it once a frame,
        /// after the dispatch of the host of the Gaming Runtime.
        /// </summary>
        public void Update() => _xbox.Update();

        /// <summary>
        /// The end of the game: the XBOX adapter opens no window any more,
        /// and no answer goes out. A second call does nothing.
        /// </summary>
        public void Dispose()
        {
            _xbox.Closed -= OnXboxClosed;
            _xbox.Dispose();
        }

        private void OnXboxClosed(RequestId request, TextEntryResult result) => Closed?.Invoke(request, result);
    }
}
