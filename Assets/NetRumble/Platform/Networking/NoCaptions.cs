// The captions of a session without a chat service that transcribes voice: none, and the screens say so.
#nullable enable

using System;

namespace NetRumble.Platform.Networking
{
    /// <summary>
    /// The captions of a session without a chat service that transcribes voice, such as a session in
    /// which the multiplayer side of the PlayFab adapter does not run. <see cref="IsAvailable"/> is false,
    /// so the options say that captions are not available, and no phrase ever comes.
    /// </summary>
    public sealed class NoCaptions : ICaptionSource
    {
        /// <inheritdoc />
        public event Action<CaptionLine>? LineReceived
        {
            add { }
            remove { }
        }

        /// <inheritdoc />
        public event Action<PlayerKey>? LineFailed
        {
            add { }
            remove { }
        }

        /// <inheritdoc />
        public bool IsAvailable => false;

        /// <inheritdoc />
        public CaptionMode Mode { get; private set; } = CaptionMode.Off;

        /// <inheritdoc />
        /// <remarks>No chat service takes the mode, so it only keeps it.</remarks>
        public void SetMode(CaptionMode mode) => Mode = mode;
    }
}
