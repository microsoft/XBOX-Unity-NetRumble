// The end of one call of an XBOX adapter, for the start-up's outcome lines: its result, its HRESULT and its time.
#nullable enable

using System;
using NetRumble.Platform;

namespace NetRumble.Adapters.Xbox
{
    /// <summary>
    /// The end of one call of an XBOX adapter, such as a report of a player or a profile card,
    /// for the start-up's outcome lines. It holds no Xbox ID, no name and no reason.
    /// </summary>
    public readonly struct XboxCallEnd
    {
        internal XboxCallEnd(PlatformResult result, int code, TimeSpan duration)
        {
            Result = result;
            Code = code;
            Duration = duration;
        }

        /// <summary>The result, as the screens get it.</summary>
        public PlatformResult Result { get; }

        /// <summary>
        /// The HRESULT of the GDK call, or 0 when the end came without one,
        /// such as a call that never started or a deadline.
        /// </summary>
        public int Code { get; }

        /// <summary>The time from the request to its end.</summary>
        public TimeSpan Duration { get; }
    }
}
