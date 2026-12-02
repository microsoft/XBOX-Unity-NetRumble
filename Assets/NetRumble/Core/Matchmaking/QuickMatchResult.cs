// The result that ends a Quick Match: why it ended and, for a failed service call, the status of the call.
// Ported from Godot NetRumble net_manager.gd.
#nullable enable

using System;
using NetRumble.Platform;

namespace NetRumble.Core.Matchmaking
{
    /// <summary>
    /// The result that ends a Quick Match: why it ended and, for a failed service call, the status of the call.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The flow gives exactly one result for each Quick Match, when it ends. A screen words the result
    /// from the string table. The result carries no words, so a service's own text never reaches a
    /// player.
    /// </para>
    /// <para>
    /// The log gets one record for each end, with <see cref="LogKey"/>: never the words, an ID or a
    /// name. The status names only a kind of failure, so it can go to the log too.
    /// </para>
    /// </remarks>
    public readonly struct QuickMatchResult
    {
        private QuickMatchResult(QuickMatchEnd end, PlatformStatus status)
        {
            End = end;
            Status = status;
        }

        /// <summary>Why the Quick Match ended.</summary>
        public QuickMatchEnd End { get; }

        /// <summary>
        /// The status of the failed call when <see cref="End"/> is <see cref="QuickMatchEnd.ServiceFailed"/>.
        /// <see cref="PlatformStatus.Ok"/> for every other end.
        /// </summary>
        public PlatformStatus Status { get; }

        /// <summary>True for an end that shows no message.</summary>
        public bool IsSilent => QuickMatchEnds.IsSilent(End);

        /// <summary>The stable key of the end for a log record.</summary>
        public string LogKey => QuickMatchEnds.LogKey(End);

        /// <summary>The result of an end that has its own words, or of a silent end.</summary>
        /// <exception cref="ArgumentOutOfRangeException">
        /// The end is <see cref="QuickMatchEnd.ServiceFailed"/>, which needs a status: use
        /// <see cref="ServiceFailed"/>. Or the end is not an end.
        /// </exception>
        public static QuickMatchResult Of(QuickMatchEnd end)
        {
            if (end == QuickMatchEnd.ServiceFailed)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(end),
                    end,
                    "A failed call needs its status: use ServiceFailed.");
            }

            if (!Enum.IsDefined(typeof(QuickMatchEnd), end))
            {
                throw new ArgumentOutOfRangeException(nameof(end), end, "The value is not an end.");
            }

            return new QuickMatchResult(end, PlatformStatus.Ok);
        }

        /// <summary>The result of a failed call to an online service, at a step that has no words of its own.</summary>
        /// <exception cref="ArgumentOutOfRangeException">The status is <see cref="PlatformStatus.Ok"/>,
        /// so nothing failed, or the value is not a status.</exception>
        public static QuickMatchResult ServiceFailed(PlatformStatus status)
        {
            if (status == PlatformStatus.Ok || !Enum.IsDefined(typeof(PlatformStatus), status))
            {
                throw new ArgumentOutOfRangeException(nameof(status), status, "A failed call has a failure status.");
            }

            return new QuickMatchResult(QuickMatchEnd.ServiceFailed, status);
        }

        /// <summary>The result for a log line: the key, and the status of a failed call.</summary>
        public override string ToString()
            => End == QuickMatchEnd.ServiceFailed ? LogKey + " (" + Status + ")" : LogKey;
    }
}
